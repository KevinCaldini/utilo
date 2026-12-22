using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Utilo.Addons.Caixas
{
    /// <summary>O que a linha de fundo encontrou: tudo pronto e imutável para a linha da interface.</summary>
    public sealed record Descoberta(string Desk, Grade Grade, IReadOnlySet<(int c, int r)> Icones);

    /// <summary>
    /// Acompanha a Área de Trabalho numa linha própria (STA, com fila de mensagens). Só ela conversa com o Explorer, sempre
    /// com limite de tempo, e só ela lê e apaga os arquivos do menu Novo; a linha da interface recebe uma Descoberta.
    ///
    /// Nada é lido sem motivo. O que acorda a leitura: o FileSystemWatcher da Área de Trabalho, os avisos da lista de ícones
    /// (WinEvent: ícone criado, apagado, renomeado, reordenado ou solto depois de arrastar), mudança de tela ou de opções do
    /// Windows e os pedidos da própria extensão. Avisos seguidos viram uma leitura só.
    /// O Windows não avisa tudo (tamanho dos ícones com Ctrl + roda, Explorer reiniciado): uma conferência leve compara as
    /// medidas da lista a cada 5 s, sem ler ícone nenhum, e só com alguma pasta na tela.
    /// </summary>
    sealed class Vigia : IDisposable
    {
        const int CalmaMs = 200, MaximoMs = 2000;
        static readonly string[] Novos = { Entry.Ext, ".gaveteiro" };

        readonly WorkerThread _linha = new("Utilo.Caixas.Vigia");
        readonly Dispatcher _ui;
        readonly Action<Descoberta> _chegou;
        readonly Action<string, int, int> _pastaNova;
        volatile bool _fim;
        volatile HashSet<(int c, int r)> _ocupadas = new(); // nunca mexido depois de publicado
        int _agendado, _pedido;
        long _primeiro, _ultimo;

        // daqui para baixo, só a linha de fundo mexe
        DispatcherTimer _espera, _confere;
        FileSystemWatcher _fsw;
        string _desk;
        Grade _grade = new();
        (IntPtr lv, (int, int) vaga, System.Drawing.Rectangle area, int n, int baixo) _medida;
        readonly HashSet<string> _tratados = new(StringComparer.OrdinalIgnoreCase);
        int _tentativas;
        readonly List<IntPtr> _hooks = new();
        IntPtr _lvComGancho;
        WinEventProc _aviso;

        /// <summary>chegou e pastaNova (área de trabalho, coluna, linha) são chamados na linha da interface.</summary>
        public Vigia(Dispatcher ui, Action<Descoberta> chegou, Action<string, int, int> pastaNova)
        {
            _ui = ui; _chegou = chegou; _pastaNova = pastaNova;
            Rodar(() =>
            {
                _aviso = (_, ev, h, __, ___, ____, _____) => { if (ev == EVENT_SYSTEM_CAPTUREEND || h == _lvComGancho) Agendar(); };
                _espera = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                _espera.Tick += (_, __) => Protegido(Esperar);
                _confere = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
                _confere.Tick += (_, __) => Protegido(Conferir);
                Interlocked.Exchange(ref _pedido, 1);
                Descobrir();
                _confere.Start();
            });
            SystemEvents.DisplaySettingsChanged += OnSistema;
            SystemEvents.UserPreferenceChanged += OnPreferencia;
        }

        void OnSistema(object s, EventArgs e) => Agendar();
        void OnPreferencia(object s, UserPreferenceChangedEventArgs e) => Agendar();

        /// <summary>As vagas das pastas abertas agora (os ícones que caírem nelas são afastados).</summary>
        public void Ocupar(IEnumerable<(int c, int r)> vagas) => _ocupadas = new HashSet<(int, int)>(vagas);

        /// <summary>Lê a grade e os ícones de novo, mesmo sem aviso do Windows.</summary>
        public void Pedir() { Interlocked.Exchange(ref _pedido, 1); Agendar(); }

        /// <summary>Encerra sem esperar: ganchos, vigia de arquivos e timers são soltos na linha que os criou.</summary>
        public void Dispose()
        {
            if (_fim) return;
            SystemEvents.DisplaySettingsChanged -= OnSistema;
            SystemEvents.UserPreferenceChanged -= OnPreferencia;
            _fim = true;
            _linha.Dispatcher.BeginInvoke(new Action(() => Protegido(() =>
            {
                _espera?.Stop(); _confere?.Stop();
                Desenganchar();
                SoltarFsw();
            })));
            _linha.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
        }

        // ---------------- fila ----------------

        /// <summary>Uma exceção solta nesta linha derrubaria o Utilo.</summary>
        static void Protegido(Action a)
        {
            try { a(); }
            catch (Exception ex) { Shell.Log("área de trabalho: " + ex.Message); global::Utilo.Addons.Falha.Registrar(ex); }
        }

        void Rodar(Action a)
        {
            if (!_fim) _linha.Dispatcher.BeginInvoke(new Action(() => { if (!_fim) Protegido(a); }));
        }

        void NaTela(Action a) => _ui.BeginInvoke(new Action(() => { if (!_fim) a(); }));

        /// <summary>De qualquer linha: marca uma leitura para quando os avisos acalmarem (200 ms sem aviso, no máximo 2 s).</summary>
        void Agendar()
        {
            if (_fim) return;
            long t = Environment.TickCount64;
            Volatile.Write(ref _ultimo, t);
            if (Interlocked.Exchange(ref _agendado, 1) != 0) return; // já há uma marcada: mil avisos não viram mil recados
            Volatile.Write(ref _primeiro, t);
            Rodar(() => _espera.Start());
        }

        void Esperar()
        {
            long t = Environment.TickCount64;
            if (t - Volatile.Read(ref _ultimo) < CalmaMs && t - Volatile.Read(ref _primeiro) < MaximoMs) return;
            _espera.Stop();
            Interlocked.Exchange(ref _agendado, 0); // antes de ler: o que mudar durante a leitura marca outra
            Descobrir();
        }

        // ---------------- leitura ----------------

        void Descobrir()
        {
            var desk = DesktopFolder.Current() ?? _desk;
            if (desk == null) return; // Conferir tenta de novo
            bool trocou = !Mesma(desk, _desk);
            if (trocou)
            {
                _desk = desk;
                _tratados.Clear();
                DesktopIcons.NotifyDeleted(Path.Combine(desk, "~"), desk);
            }
            Vigiar(); // antes de olhar a pasta: nada criado no meio passa despercebido
            if (trocou) Agendar(); // as pastas da área nova abrem primeiro; o menu Novo é olhado em seguida
            else NovasPastas();

            bool pedido = Interlocked.Exchange(ref _pedido, 0) != 0;
            if (trocou || pedido || _ocupadas.Count > 0)
            {
                _medida = Medir();
                var icones = DesktopIcons.Snapshot();
                Publicar(icones);
                if (icones == null) _medida = default; // não respondeu: a próxima conferência tenta de novo
                else if (!trocou) Afastar(icones);
            }
            Enganchar();
            _confere.Interval = TimeSpan.FromSeconds(_medida.lv == IntPtr.Zero ? 2 : _ocupadas.Count > 0 ? 5 : 30);
        }

        static bool Mesma(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        void Publicar(List<DesktopIcons.Item> icones)
        {
            _grade = Grade.Ler(_grade, icones);
            var g = _grade;
            var d = new Descoberta(_desk, g, new HashSet<(int, int)>((icones ?? new()).Where(i => i.Icon.Width > 4).Select(i => g.OfIcon(i.Icon))));
            NaTela(() => _chegou(d));
        }

        static (IntPtr, (int, int), System.Drawing.Rectangle, int, int) Medir()
        {
            var lv = DesktopIcons.ListView();
            return (lv, DesktopIcons.Spacing(), DesktopIcons.Client(), DesktopIcons.Count(lv), System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea.Bottom ?? 0);
        }

        void Conferir()
        {
            bool mudou = DesktopFolder.Current() is { } d && !Mesma(d, _desk);
            mudou |= _desk != null && _fsw == null;
            if (!mudou && (_ocupadas.Count > 0 || _medida.lv == IntPtr.Zero)) mudou = Medir() != _medida;
            if (!mudou) return;
            Interlocked.Exchange(ref _pedido, 1);
            Agendar();
        }

        // ---------------- arquivos da Área de Trabalho ----------------

        void Vigiar()
        {
            if (_fsw != null && Mesma(_fsw.Path, _desk)) return;
            SoltarFsw();
            try
            {
                var w = new FileSystemWatcher(_desk) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName, InternalBufferSize = 16 * 1024 };
                FileSystemEventHandler h = (_, e) => { if (_ocupadas.Count > 0 || DoMenuNovo(e.FullPath)) Agendar(); };
                w.Created += h; w.Deleted += h; w.Renamed += (s, e) => h(s, e);
                // avisos demais de uma vez, ou a pasta sumiu: a lista de avisos não vale mais. Vigia de novo e olha a pasta inteira
                w.Error += (_, e) =>
                {
                    Shell.Log("aviso perdido na área de trabalho: " + e.GetException()?.Message);
                    Rodar(() => { if (_fsw == w) SoltarFsw(); Pedir(); });
                };
                try { w.EnableRaisingEvents = true; } catch { w.Dispose(); throw; }
                _fsw = w;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { global::Utilo.Addons.Falha.Registrar(ex); }
        }

        void SoltarFsw() { var w = _fsw; _fsw = null; w?.Dispose(); }

        static bool DoMenuNovo(string f) => Novos.Any(x => f != null && f.EndsWith(x, StringComparison.OrdinalIgnoreCase));

        /// <summary>Novo > Pasta do Utilo criou um arquivo .pastautilo: vira uma pasta onde o arquivo apareceu.
        /// O arquivo é apagado na hora (cancelando a renomeação que o Windows abre), e o Explorador é avisado para o ícone não ficar para trás.</summary>
        void NovasPastas()
        {
            List<string> made;
            try { made = Directory.EnumerateFiles(_desk).Where(DoMenuNovo).ToList(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { global::Utilo.Addons.Falha.Registrar(ex); return; }
            foreach (var f in made)
            {
                if (_tratados.Contains(f)) { TryDelete(f); continue; }
                _tratados.Add(f);
                // o aviso do arquivo pode chegar antes de o Explorer pôr o ícone na tela
                System.Drawing.Rectangle? at = null;
                for (int i = 0; i < 5 && at == null && !_fim; i++)
                {
                    if (i > 0) Thread.Sleep(80);
                    at = DesktopIcons.Find(Path.GetFileNameWithoutExtension(f), Path.GetFileName(f));
                }
                DesktopIcons.CancelRename();
                TryDelete(f);
                Publicar(DesktopIcons.Snapshot());
                (int c, int r) cell;
                if (at is System.Drawing.Rectangle r) cell = _grade.OfIcon(r);
                else { var p = System.Windows.Forms.Cursor.Position; cell = _grade.Nearest(p.X - _grade.Sx / 2.0, p.Y - _grade.Sy / 2.0); }
                var desk = _desk;
                NaTela(() => _pastaNova(desk, cell.c, cell.r));
            }
            _tratados.RemoveWhere(x => !File.Exists(x));
            // o Explorer ainda segurava algum: tenta apagar de novo daqui a pouco
            if (_tratados.Count > 0 && ++_tentativas <= 20) Agendar(); else _tentativas = 0;
        }

        static void TryDelete(string f)
        {
            try
            {
                if (File.Exists(f))
                {
                    File.SetAttributes(f, FileAttributes.Normal);
                    File.Delete(f);
                }
            }
            catch (Exception ex) { Shell.Log("apagar " + f + ": " + ex.Message); }
            DesktopIcons.NotifyDeleted(f, Path.GetDirectoryName(f));
        }

        // ---------------- ícones embaixo das pastas ----------------

        string _ultimaCena;
        long _ultimaVez;
        int _repetidas;

        /// <summary>Ícones da área de trabalho que ficaram embaixo de uma pasta vão para a vaga livre mais perto,
        /// como o Windows faz com os próprios ícones (não funciona com "Organizar ícones automaticamente" ligado).</summary>
        void Afastar(List<DesktopIcons.Item> snap)
        {
            var occ = _ocupadas;
            if (occ.Count == 0 || snap.Count == 0) return;
            var g = _grade;
            // mesma chave que Apply usa para nomes repetidos (#2, #3...)
            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var icons = new List<(string key, (int c, int r) cell, DesktopIcons.Item it)>();
            foreach (var it in snap)
            {
                seen[it.Name] = seen.TryGetValue(it.Name, out var k) ? k + 1 : 1;
                icons.Add((seen[it.Name] == 1 ? it.Name : it.Name + "#" + seen[it.Name], g.OfIcon(it.Icon), it));
            }
            var taken = new HashSet<(int, int)>(icons.Select(i => i.cell));
            var moves = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
            int cols = g.Cols, rows = g.Rows;
            foreach (var (key, cell, it) in icons)
            {
                if (key.EndsWith(Entry.Ext, StringComparison.OrdinalIgnoreCase) || !occ.Contains(cell)) continue;
                (int, int)? best = null;
                for (int d = 1; d < cols + rows && best == null; d++)
                    for (int dx = -d; dx <= d && best == null; dx++)
                        for (int dy = -d; dy <= d && best == null; dy++)
                        {
                            if (Math.Abs(dx) + Math.Abs(dy) != d) continue;
                            var t = (cell.c + dx, cell.r + dy);
                            if (t.Item1 < 0 || t.Item2 < 0 || t.Item1 >= cols || t.Item2 >= rows || occ.Contains(t) || taken.Contains(t)) continue;
                            best = t;
                        }
                if (best is (int bc, int br)) { taken.Add((bc, br)); moves[key] = new[] { it.X + (bc - cell.c) * g.Sx, it.Y + (br - cell.r) * g.Sy }; }
            }
            if (moves.Count == 0) return;
            // mover ícones gera avisos, que chamam esta leitura de novo. Se o Windows devolve tudo ao mesmo lugar (organização
            // automática), para depois de 3 vezes seguidas, até algo mudar de verdade
            string cena = string.Join("|", icons.Select(i => i.key + i.cell)) + "/" + string.Join("", occ);
            long agora = Environment.TickCount64;
            _repetidas = cena == _ultimaCena && agora - _ultimaVez < 10000 ? _repetidas + 1 : 0;
            if (_repetidas >= 3) { _ultimaVez = agora; return; }
            _ultimaCena = cena; _ultimaVez = agora;
            DesktopIcons.Apply(moves);
            Shell.Log("ícones tirados de baixo das pastas: " + moves.Count);
        }

        // ---------------- avisos da lista de ícones ----------------

        const uint EVENT_SYSTEM_CAPTUREEND = 0x0009, EVENT_OBJECT_CREATE = 0x8000, EVENT_OBJECT_DESTROY = 0x8001, EVENT_OBJECT_REORDER = 0x8004, EVENT_OBJECT_NAMECHANGE = 0x800C;

        /// <summary>
        /// Escuta só a linha do Explorer dona da lista de ícones, e só com alguma pasta na tela. EVENT_OBJECT_LOCATIONCHANGE fica
        /// de fora de propósito: ele dispara a cada movimento do mouse. Soltar um ícone arrastado chega como CAPTUREEND.
        /// </summary>
        void Enganchar()
        {
            var lv = _ocupadas.Count > 0 ? _medida.lv : IntPtr.Zero;
            if (lv == _lvComGancho) return;
            Desenganchar();
            if (lv == IntPtr.Zero) return;
            uint tid = GetWindowThreadProcessId(lv, out uint pid);
            if (tid == 0) return;
            foreach (var (a, b) in new[] { (EVENT_SYSTEM_CAPTUREEND, EVENT_SYSTEM_CAPTUREEND), (EVENT_OBJECT_CREATE, EVENT_OBJECT_DESTROY), (EVENT_OBJECT_REORDER, EVENT_OBJECT_REORDER), (EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_NAMECHANGE) })
            {
                var h = SetWinEventHook(a, b, IntPtr.Zero, _aviso, pid, tid, 0 /*WINEVENT_OUTOFCONTEXT*/);
                if (h != IntPtr.Zero) _hooks.Add(h);
            }
            _lvComGancho = lv;
        }

        void Desenganchar()
        {
            foreach (var h in _hooks) UnhookWinEvent(h);
            _hooks.Clear();
            _lvComGancho = IntPtr.Zero;
        }

        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    }
}
