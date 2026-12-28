using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace Utilo.Addons.Rgb
{
    enum Situacao { Parado, Conectando, SemServidor, SemPecas, Pronto }

    /// <summary>O que a tela precisa saber da conexão, num objeto que nunca muda.</summary>
    sealed record Estado(Situacao Situacao, PcMap Pc, int Protocolo)
    {
        public bool Pronto => Situacao == Situacao.Pronto;
    }

    /// <summary>
    /// Quem fala com o OpenRGB e anima as luzes. Uma linha só, que existe enquanto há o que fazer: a janela aberta, uma luz para aplicar ou um efeito
    /// quadro a quadro em uso. Acabou, ela solta a conexão e termina. Enquanto anima, um quadro não cria nada na memória.
    /// </summary>
    static class RgbEffectEngine
    {
        // o USB acompanha 40 quadros por segundo; memória e placa de vídeo estão num barramento lento, e mais que isso só faria fila
        const double Intervalo = 25, IntervaloLento = 60;

        static readonly object _vez = new();
        static readonly AutoResetEvent _acorda = new(false);
        static readonly Stopwatch _relogio = Stopwatch.StartNew();
        static Thread _linha;
        static bool _fim = true, _tela, _procurar;
        static Cena _cena;
        static bool _salvar;
        static int _pedido, _feito;
        static Dictionary<string, int> _fitas = [];

        public static Estado Atual { get; private set; } = new(Situacao.Parado, PcMap.Vazio, 0);
        /// <summary>Chega da linha do motor.</summary>
        public static event Action<Estado> Mudou;
        /// <summary>Aplicou o último pedido. Verdadeiro: todas as peças guardaram a luz na memória delas.</summary>
        public static event Action<bool> Aplicou;
        /// <summary>O tempo dos efeitos, o mesmo na peça e na prévia da tela.</summary>
        public static double Agora => _relogio.Elapsed.TotalMilliseconds;
        /// <summary>Quantos quadros já foram mandados.</summary>
        public static long Quadros { get; private set; }

        // ---------------- comandos (linha da interface) ----------------

        public static void Iniciar()
        {
            _fim = false; _abrindo = true;      // junto com o Windows, o OpenRGB também acabou de abrir
            var p = RgbProfileStorage.Valor; _viuRam = p.ViuRam; _jaProcurou = p.ProcurouRam;
            Fitas();
            SystemEvents.PowerModeChanged += Energia;
            Aplicou += Guardar;
            // a luz da última vez volta sozinha; se as peças a guardaram, não há o que mandar
            if (p.EmUso == null || p.NaMemoria) return;
            if (p.AbrirOpenRgb) Task.Run(() => { try { OpenRgbApp.AbrirQuieto(); } catch (Exception ex) { Falha.Registrar(ex); } });
            Aplicar(p.EmUso, false);
        }

        public static void Parar()
        {
            SystemEvents.PowerModeChanged -= Energia; Aplicou -= Guardar;
            Thread l;
            lock (_vez) { _fim = true; l = _linha; _cena = null; _acorda.Set(); }
            l?.Join(1500);
        }

        /// <summary>A janela está à vista: conecta e mantém a lista de peças em dia.</summary>
        public static void Tela(bool sim) { lock (_vez) _tela = sim; Acordar(); }

        /// <summary>Tenta de novo já. Conectado, pede ao OpenRGB que procure as peças outra vez.</summary>
        public static void TentarDeNovo() { lock (_vez) { _procurar = true; _buscas = 0; _busca = 0; } Acordar(); }

        /// <param name="salvar">A pessoa pediu agora: quem tem memória própria guarda a luz nela.</param>
        public static void Aplicar(Cena c, bool salvar) { lock (_vez) { _cena = c.Copia(); _salvar = salvar; _pedido++; } Acordar(); }

        /// <summary>O número de LEDs de uma saída mudou.</summary>
        public static void Fitas() { lock (_vez) { _fitas = new(RgbProfileStorage.Valor.Fitas); _refazFitas = true; } Acordar(); }
        static bool _refazFitas;
        public static string ChaveDaFita(Aparelho a, Zona z) => a.Nome + "|" + z.Nome;

        static void Guardar(bool guardou) => Application.Current?.Dispatcher.BeginInvoke(() => { if (RgbProfileStorage.Valor.NaMemoria == guardou) return; RgbProfileStorage.Valor.NaMemoria = guardou; RgbProfileStorage.Touch(); });

        /// <summary>Ao voltar da suspensão as peças acordam na cor de fábrica: a luz em uso é mandada de novo.</summary>
        static async void Energia(object s, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume) return;
            try { await Task.Delay(4000); } catch (TaskCanceledException) { return; }
            lock (_vez) { if (_cena == null || _fim) return; _salvar = false; _pedido++; }
            Acordar();
        }

        static bool Quer => _tela || _cena != null && (_feito != _pedido || _animando || Agora < _escuta || BuscandoRam);

        // o OpenRGB que acabou de abrir vai achando as peças aos poucos, a memória às vezes por último: a linha fica mais um pouco para que nenhuma
        // perca a luz em uso, mesmo que ela seja uma cor parada
        const double Escuta = 45000;
        static double _escuta;
        static bool _abrindo;

        /// <summary>O OpenRGB está sendo aberto agora.</summary>
        public static void VemMaisPecas() { lock (_vez) _abrindo = true; Acordar(); }
        static volatile bool _animando;

        static void Acordar()
        {
            lock (_vez)
            {
                if (_fim) return;
                if (_linha == null && Quer) (_linha = new Thread(Laco) { IsBackground = true, Name = "Utilo RGB", Priority = ThreadPriority.BelowNormal }).Start();
                _acorda.Set();
            }
        }

        // ---------------- a memória que não apareceu ----------------

        // Ligando o PC, o OpenRGB pode fazer a procura dele antes de o barramento da memória responder, mesmo como serviço do Windows, e não tenta de
        // novo: a memória some até alguém pedir outra procura. Aqui ela é pedida sozinha, cada vez mais espaçada, onde a memória já apareceu. Onde
        // ela nunca apareceu, uma vez só na vida: um PC sem luz na memória não pode piscar as outras peças toda vez que liga.
        static readonly double[] Buscas = [4000, 8000, 15000, 30000];
        static int _buscas;
        static double _busca;
        static volatile bool _viuRam, _jaProcurou;
        static int Limite => _viuRam ? Buscas.Length : _jaProcurou ? 0 : 1;

        /// <summary>A memória RAM deste PC não apareceu desta vez, e o Utilo RGB ainda vai pedir outra procura.</summary>
        public static bool BuscandoRam => _buscas < Limite && Atual.Situacao is Situacao.Pronto or Situacao.SemPecas && !Atual.Pc.Tem(Parte.Ram);

        static void BuscarRam()
        {
            if (Atual.Pc.Tem(Parte.Ram))
            {
                if (_buscas > 0) Shell.Log($"memória RAM achada depois de {_buscas} procura(s) a mais");
                _buscas = 0; _busca = 0;
                if (!_viuRam) { _viuRam = true; Guardar(p => p.ViuRam = true); }
                return;
            }
            if (!BuscandoRam) return;
            if (_busca == 0) { _busca = Agora + Buscas[_buscas]; return; }
            if (Agora < _busca) return;
            // sem permissão de administrador, procurar de novo não adianta: só piscaria as luzes
            if (!OpenRgbApp.AlcancaRam()) { _buscas = Buscas.Length; return; }
            Shell.Log($"a memória RAM não apareceu: nova procura ({_buscas + 1} de {Limite})");
            _buscas++; _busca = 0;
            // as peças voltam aos poucos: a linha fica de pé até a última
            lock (_vez) { _procurar = true; _escuta = Math.Max(_escuta, Agora + 20000); }
            if (!_viuRam) { _jaProcurou = true; Guardar(p => p.ProcurouRam = true); }
        }

        static void Guardar(Action<Preferencias> muda) => Application.Current?.Dispatcher.BeginInvoke(() => { muda(RgbProfileStorage.Valor); RgbProfileStorage.Touch(); });

        // ---------------- a linha ----------------

        static OpenRgbClient _c;
        static NoAr[] _noAr = [];

        static void Laco()
        {
            int falhas = 0;
            using var ritmo = new Ritmo();
            try
            {
                while (true)
                {
                    lock (_vez) if (_fim || !Quer) { _linha = null; break; }
                    try
                    {
                        if (_c == null)
                        {
                            if (falhas == 0) Dizer(Situacao.Conectando, PcMap.Vazio);
                            var c = new OpenRgbClient();
                            try { c.Conectar(); } catch { c.Dispose(); throw; }
                            _c = c;
                            lock (_vez) { _procurar = false; _refazFitas = true; if (_abrindo) { _abrindo = false; _escuta = Agora + Escuta; } }
                            Listar();
                            // o servidor caiu e voltou, ou há um efeito andando: a luz em uso é mandada de novo. Uma cor parada que já está na peça, não
                            if (falhas > 0 || _animando) _feito = -1;
                            if (falhas > 0) { _buscas = 0; _busca = 0; }
                            falhas = 0;
                        }
                        Atender();
                        BuscarRam();
                        if (_animando) { Quadro(); ritmo.Esperar(Intervalo); }
                        // nada se mexendo: só escuta se as peças mudaram
                        else _acorda.WaitOne(1000);
                    }
                    catch (Exception ex) when (ex is SocketException or IOException or InvalidDataException or ObjectDisposedException)
                    {
                        if (_c != null) Falha.Registrar(ex);
                        Soltar();
                        Dizer(Situacao.SemServidor, PcMap.Vazio);
                        // com a janela aberta insiste depressa; no início do Windows o servidor pode demorar, e depois disso só de vez em quando
                        falhas++;
                        _acorda.WaitOne(_tela ? 4000 : falhas < 40 ? 3000 : 60000);
                    }
                }
            }
            catch (Exception ex) { Falha.Registrar(ex); lock (_vez) _linha = null; }
            Soltar();
            Dizer(Situacao.Parado, Atual.Pc);
        }

        static void Soltar() { _c?.Dispose(); _c = null; _noAr = []; _animando = _cena != null && _animando; }

        static void Dizer(Situacao s, PcMap pc)
        {
            if (Atual.Situacao == s && ReferenceEquals(Atual.Pc, pc)) return;
            Atual = new(s, pc, _c?.Protocolo ?? 0);
            try { Mudou?.Invoke(Atual); } catch (Exception ex) { Falha.Registrar(ex); }
        }

        static void Listar(bool procurou = false)
        {
            var lista = _c.Ler();
            // a fita ligada em cada saída: o OpenRGB pode ter esquecido o tamanho que a pessoa disse. Sem ninguém dizer, 0 vira um começo que acende
            bool refaz; Dictionary<string, int> fitas;
            lock (_vez) { refaz = _refazFitas; _refazFitas = false; fitas = _fitas; }
            if (refaz || procurou)
            {
                bool mudou = false;
                foreach (var a in lista) foreach (var z in a.Zonas)
                {
                    if (!z.Ajustavel) continue;
                    int n = Math.Clamp(fitas.TryGetValue(ChaveDaFita(a, z), out int dito) ? dito : z.Leds > 0 ? z.Leds : Preferencias.LedsDeInicio, z.Min, z.Max);
                    if (n != z.Leds) { _c.Redimensionar(a, z, n); mudou = true; }
                }
                if (mudou) { Thread.Sleep(150); lista = _c.Ler(); }
            }
            Dizer(lista.Count == 0 ? Situacao.SemPecas : Situacao.Pronto, new PcMap(lista));
            Shell.Log($"OpenRGB (protocolo {_c.Protocolo}): " + (lista.Count == 0 ? "nenhuma peça" : string.Join("; ", lista.Select(a => $"{a.Nome} [{a.Tipo}, {a.Leds} LEDs: {string.Join(", ", a.Zonas.Select(z => z.Nome + "=" + z.Leds))}]"))));
        }

        /// <summary>Os recados do servidor e os pedidos da tela.</summary>
        static void Atender()
        {
            _c.Escutar();
            bool procurar, fitas; Cena cena; int pedido; bool salvar;
            lock (_vez) { procurar = _procurar; _procurar = false; fitas = _refazFitas; cena = _cena; pedido = _pedido; salvar = _salvar; }
            if (procurar) { _c.Procurar(); Thread.Sleep(200); _c.Escutar(); }
            if (_c.Desatualizado || fitas || procurar || Atual.Situacao == Situacao.SemPecas) { Listar(procurar); _feito = -1; }
            if (cena == null || _feito == pedido) return;
            if (Atual.Pc.Pedacos.Count == 0) return;
            bool guardou = Montar(Atual.Pc, cena, salvar);
            // só o clique da pessoa grava na memória da peça: reconectar ou voltar da suspensão repete a luz sem gastá-la
            lock (_vez) if (_pedido == pedido) _salvar = false;
            _feito = pedido;
            if (salvar) Aplicou?.Invoke(guardou);
        }

        // ---------------- o que vai para cada peça ----------------

        sealed class Faixa { public Tocador T; public Ponto[] Leds; public int Inicio; }

        /// <summary>Um aparelho recebendo quadros.</summary>
        sealed class NoAr
        {
            public OpenRgbClient.Quadro Quadro; public uint[] Cores, Rascunho; public Faixa[] Faixas; public double Intervalo, Proximo; public bool Parado, Mandou;
        }

        static bool Montar(PcMap pc, Cena cena, bool salvar)
        {
            var noAr = new List<NoAr>(); bool guardou = true; var paraGravar = new List<(Aparelho, Modo)>();
            var tocadores = new Dictionary<Luz, Tocador>(ReferenceEqualityComparer.Instance);
            var lugares = Lugares(pc, cena);
            foreach (var a in pc.Aparelhos)
            {
                var dele = pc.Pedacos.Where(p => p.Aparelho == a).ToList();
                if (dele.Count == 0) continue;
                var luzes = dele.Select(p => pc.Luz(cena, p)).Distinct().ToList();
                var direto = a.Direto;
                var daPeca = luzes.Count == 1 && luzes[0].Tipo == TipoDeLuz.DaPeca ? PcMap.Igual(a, luzes[0].Modo) : null;
                // sem quadro a quadro, o mais perto do pedido que a peça faz sozinha é a primeira cor
                if (daPeca == null && direto == null) daPeca = a.Fixo;
                if (daPeca != null)
                {
                    var m = Preparar(daPeca, luzes[0]);
                    _c.EscolherModo(a, m); if (salvar && m.Tem(Aceita.SalvaPedindo)) paraGravar.Add((a, m));
                    guardou &= m.Guarda;
                    if (m.Uso == UsoDaCor.PorLed && a.Leds > 0)
                    {
                        var q = new OpenRgbClient.Quadro(a); var cores = new uint[a.Leds]; Array.Fill(cores, RgbEffects.Forca(Tocador.Ler(luzes[0].Cores)[0], luzes[0].Brilho / 100f));
                        q.Por(cores); _c.Mandar(q);
                    }
                    continue;
                }
                guardou = false;
                if (direto == null || a.Leds == 0) continue;
                _c.EscolherModo(a, direto with { Uso = UsoDaCor.PorLed, Bri = direto.BriMax });
                var faixas = dele.Where(p => p.Leds.Length > 0).Select(p =>
                {
                    var l = pc.Luz(cena, p);
                    if (!tocadores.TryGetValue(l, out var t)) tocadores[l] = t = Tocador.De(l);
                    return new Faixa { T = t, Leds = lugares[p], Inicio = p.Zona.Inicio };
                }).ToArray();
                noAr.Add(new NoAr { Quadro = new(a), Cores = new uint[a.Leds], Rascunho = new uint[a.Leds], Faixas = faixas, Intervalo = a.Lento ? IntervaloLento : Intervalo, Parado = faixas.All(f => f.T.Parada) });
            }
            _noAr = [.. noAr];
            _animando = _noAr.Any(n => !n.Parado);
            if (!_animando) Quadro();
            if (paraGravar.Count > 0) { Thread.Sleep(300); foreach (var (a, m) in paraGravar) _c.Salvar(a, m); }
            return guardou;
        }

        /// <summary>
        /// O lugar de cada LED dentro da luz dele: uma luz só para tudo atravessa o PC inteiro; a de uma parte ocupa a parte de ponta a ponta.
        /// </summary>
        public static Dictionary<Pedaco, Ponto[]> Lugares(PcMap pc, Cena cena)
        {
            var d = new Dictionary<Pedaco, Ponto[]>();
            foreach (var g in pc.Pedacos.GroupBy(p => pc.Luz(cena, p), ReferenceEqualityComparer.Instance))
            {
                var todos = g.SelectMany(p => p.Leds).ToList(); if (todos.Count == 0) { foreach (var p in g) d[p] = p.Leds; continue; }
                float x0 = todos.Min(p => p.X), x1 = todos.Max(p => p.X), y0 = todos.Min(p => p.Y), y1 = todos.Max(p => p.Y);
                float X(float x) => x1 - x0 < 0.01f ? 0.5f : (x - x0) / (x1 - x0); float Y(float y) => y1 - y0 < 0.01f ? 0.5f : (y - y0) / (y1 - y0);
                // em pé (as memórias), a altura é o caminho mais comprido: o efeito corre por ela
                bool empe = (y1 - y0) > (x1 - x0) * 1.2f;
                foreach (var p in g) d[p] = Array.ConvertAll(p.Leds, l => empe ? new Ponto(1 - Y(l.Y), X(l.X)) : new Ponto(X(l.X), Y(l.Y)));
            }
            return d;
        }

        /// <summary>O modo da peça com a cor, a velocidade e o brilho escolhidos, nas medidas dela.</summary>
        static Modo Preparar(Modo m, Luz l)
        {
            static uint Entre(uint de, uint ate, int pct) => (uint)Math.Round(de + ((double)ate - de) * pct / 100);
            bool sorteia = l.Aleatoria && m.Tem(Aceita.CorAleatoria);
            var uso = sorteia ? UsoDaCor.Aleatoria : m.Tem(Aceita.CorDoModo) ? UsoDaCor.DoModo : m.Tem(Aceita.CorPorLed) ? UsoDaCor.PorLed : UsoDaCor.Nenhuma;
            var cores = m.Cores;
            if (uso == UsoDaCor.DoModo)
            {
                var pedidas = Tocador.Ler(l.Cores);
                // sem controle de brilho na peça, a cor já vai mais fraca
                if (!m.Tem(Aceita.Brilho)) pedidas = Array.ConvertAll(pedidas, c => RgbEffects.Forca(c, l.Brilho / 100f));
                int n = (int)Math.Clamp(pedidas.Length, Math.Max(1, m.CoresMin), Math.Max(1, Math.Min(64, m.CoresMax)));
                cores = Enumerable.Range(0, n).Select(i => pedidas[i % pedidas.Length]).ToArray();
            }
            return m with
            {
                Uso = uso, Cores = cores,
                Vel = m.Tem(Aceita.Velocidade) ? Entre(m.VelMin, m.VelMax, l.Velocidade) : m.Vel,
                Bri = m.Tem(Aceita.Brilho) ? Entre(m.BriMin, m.BriMax, l.Brilho) : m.Bri,
            };
        }

        static void Quadro()
        {
            double agora = Agora;
            foreach (var n in _noAr)
            {
                if (n.Parado && n.Mandou || agora < n.Proximo) continue;
                n.Proximo = agora + n.Intervalo - 2;
                foreach (var f in n.Faixas)
                {
                    var sai = n.Cores.AsSpan(f.Inicio, f.Leds.Length);
                    f.T.Pintar(f.Leds, sai, n.Rascunho.AsSpan(0, sai.Length), agora);
                    if (f.T.Brilho < 1) for (int i = 0; i < sai.Length; i++) sai[i] = RgbEffects.Forca(sai[i], (float)f.T.Brilho);
                }
                // um quadro igual ao anterior não vai: a peça já está nele
                if (!n.Quadro.Por(n.Cores) && n.Mandou) continue;
                _c.Mandar(n.Quadro); n.Mandou = true; Quadros++;
            }
        }

        // ---------------- o compasso ----------------

        /// <summary>
        /// Espera de alguns milissegundos sem mexer no relógio do Windows inteiro (timeBeginPeriod): o temporizador de alta resolução é só desta linha.
        /// </summary>
        sealed class Ritmo : IDisposable
        {
            readonly IntPtr _t = CreateWaitableTimerExW(IntPtr.Zero, null, 2, 0x1F0003);
            double _alvo;

            public void Esperar(double ms)
            {
                double agora = Agora;
                _alvo = Math.Max(_alvo + ms, agora - ms);       // um quadro atrasado não puxa uma corrida de quadros
                double falta = _alvo - agora;
                if (falta < 0.5) return;
                long quando = -(long)(falta * 10000);
                if (_t == IntPtr.Zero || !SetWaitableTimer(_t, ref quando, 0, IntPtr.Zero, IntPtr.Zero, false)) { Thread.Sleep((int)falta); return; }
                WaitForSingleObject(_t, 200);
            }

            public void Dispose() { if (_t != IntPtr.Zero) CloseHandle(_t); }

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerExW(IntPtr seg, string nome, uint sinais, uint acesso);
            [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr t, ref long quando, int periodo, IntPtr rotina, IntPtr arg, bool acordaOPc);
            [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
            [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        }
    }
}
