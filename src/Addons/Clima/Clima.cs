using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// Liga o efeito em cada monitor e decide onde aparece conforme o modo de visibilidade (na thread da interface).
    /// O quadro a quadro roda no <see cref="Motor"/>, na thread de desenho dele, só enquanto algum monitor está
    /// mostrando: escondido em todos, nada roda (só a escuta da janela da frente, que é aviso do Windows, e uma
    /// conferência leve a cada segundo). Desligado, nem isso. As telas só mudam com a trava <see cref="Motor.Sync"/>, e
    /// nenhuma enumeração de janelas acontece com ela.
    /// </summary>
    static class Clima
    {
        static readonly List<Tela> _telas = new();
        static readonly Random _rnd = new();
        static DispatcherTimer _check, _rebuild, _confirmar;
        static Native.WinEventProc _proc, _procOutros;
        static readonly List<IntPtr> _hooks = new();
        static bool _running;
        static string _sig;
        static Dispatcher _disp;
        static bool _agendado;
        static bool _bloqueado, _telaApagada;   // ninguém vendo: tudo escondido e nada desenhando
        static HwndSource _energia;             // janela só de mensagens: avisos de tela apagada / acesa
        static IntPtr _avisoTela;

        static void Agendar()
        {
            if (_agendado || _disp == null) return;
            _agendado = true;
            _disp.BeginInvoke(DispatcherPriority.Input, new Action(() => { _agendado = false; if (_running) Visibilidade(); }));
        }

        public static void Start()
        {
            if (_running) return;
            _running = true;
            _check = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _check.Tick += (_, __) => { if (!Settings.Current.Ligado) return; if (Assinatura() != _sig) Refazer(); else Visibilidade(); };
            _rebuild = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _rebuild.Tick += (_, __) => { _rebuild.Stop(); Montar(); };
            _confirmar = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            _confirmar.Tick += (_, __) => { _confirmar.Stop(); if (_running) Visibilidade(); };
            _disp = Dispatcher.CurrentDispatcher;
            // o aviso do Windows só marca e agenda (nada pesado dentro do gancho); vários avisos seguidos viram um só
            _proc = (h, ev, hwnd, o, c, t, tm) => { if (_running && o == 0) Agendar(); };
            // painéis de outros programas que sobem da bandeja sem pegar o foco (Vitals e afins): só janelas de cima,
            // "sempre por cima", conferidas no próprio aviso (barato) antes de agendar
            _procOutros = (h, ev, hwnd, o, c, t, tm) =>
            {
                if (!_running || o != 0 || hwnd == IntPtr.Zero || Native.GetAncestor(hwnd, 2 /*GA_ROOT*/) != hwnd) return;
                if ((Native.GetWindowLongPtr(hwnd, -20).ToInt64() & 0x8 /*TOPMOST*/) == 0) return;
                Agendar();
            };
            SystemEvents.DisplaySettingsChanged += OnDisplay;
            SystemEvents.UserPreferenceChanged += OnPref;
            SystemEvents.PowerModeChanged += OnPower;
            SystemEvents.SessionSwitch += OnSession;
            _energia = new HwndSource(new HwndSourceParameters("UtiloClimaEnergia") { ParentWindow = new IntPtr(-3) /*HWND_MESSAGE*/, WindowStyle = 0 });
            _energia.AddHook(OnEnergia);
            var tela = TelaDoConsole;
            _avisoTela = RegisterPowerSettingNotification(_energia.Handle, ref tela, 0 /*DEVICE_NOTIFY_WINDOW_HANDLE*/);
            if (_avisoTela == IntPtr.Zero) Shell.Log("aviso de tela apagada: " + Marshal.GetLastWin32Error());
            Motor.Ligar();
            Montar();
        }

        public static void Stop()
        {
            if (!_running) return;
            _running = false;
            _check?.Stop(); _rebuild?.Stop(); _confirmar?.Stop();
            Ganchos(false);
            SystemEvents.DisplaySettingsChanged -= OnDisplay;
            SystemEvents.UserPreferenceChanged -= OnPref;
            SystemEvents.PowerModeChanged -= OnPower;
            SystemEvents.SessionSwitch -= OnSession;
            if (_avisoTela != IntPtr.Zero) { UnregisterPowerSettingNotification(_avisoTela); _avisoTela = IntPtr.Zero; }
            _energia?.Dispose(); _energia = null;
            _bloqueado = _telaApagada = false;
            Limpar();
            Motor.Desligar();
        }

        /// <summary>
        /// Os avisos de janela do Windows, só enquanto o efeito está ligado. Ligar de novo sem ter soltado não registra
        /// outra vez. Sempre na thread da interface (é nela que o Windows deixa soltar).
        /// </summary>
        static void Ganchos(bool ligar)
        {
            if (!ligar)
            {
                foreach (var h in _hooks) if (!Native.UnhookWinEvent(h)) Shell.Log("soltar gancho de janela: não deu");
                _hooks.Clear();
                return;
            }
            if (_hooks.Count > 0) return;
            void Gancho(uint min, uint max, Native.WinEventProc proc, uint pid, uint flags)
            {
                var h = Native.SetWinEventHook(min, max, IntPtr.Zero, proc, pid, 0, flags);
                if (h != IntPtr.Zero) _hooks.Add(h);
            }
            foreach (var (a, b) in new[] { (3u, 3u) /*FOREGROUND*/, (0x16u, 0x17u) /*MINIMIZE*/, (0x0Bu, 0x0Bu) /*MOVESIZEEND*/ })
                Gancho(a, b, _proc, 0, 0 /*OUTOFCONTEXT: avisa também quando o próprio Utilo ganha o foco*/);
            // painéis e menus do próprio Utilo aparecendo: confere a camada na hora (o efeito fica sempre atrás deles)
            Gancho(0x8002, 0x8002 /*OBJECT_SHOW*/, _proc, (uint)Environment.ProcessId, 0);
            Gancho(0x8002, 0x8003 /*OBJECT_SHOW, OBJECT_HIDE*/, _procOutros, 0, 2 /*SKIPOWNPROCESS*/);
        }

        /// <summary>A conferência de 1 s só roda com o efeito ligado e alguém vendo a tela.</summary>
        static void Conferencia()
        {
            if (Settings.Current.Ligado && !_bloqueado && !_telaApagada) _check.Start(); else _check.Stop();
        }

        static void OnDisplay(object s, EventArgs e) => Refazer();
        // voltou da suspensão ou desbloqueou: a placa de vídeo pode ter sido reiniciada; monta as janelas de novo
        static void OnPower(object s, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) _disp?.BeginInvoke(new Action(Refazer));
            // tomada / bateria (WM_POWERBROADCAST): só o perfil do modo leve muda
            if (e.Mode == PowerModes.StatusChange) Motor.Perfil.Conferir();
        }
        static void OnSession(object s, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock) _disp?.BeginInvoke(new Action(() => Pausar(true, _telaApagada)));
            else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
                _disp?.BeginInvoke(new Action(() => { Pausar(false, _telaApagada); Refazer(); }));
        }

        static readonly Guid TelaDoConsole = new("6fe69556-704a-47a0-8f24-c28d936fda47"); // GUID_CONSOLE_DISPLAY_STATE

        static IntPtr OnEnergia(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            // POWERBROADCAST_SETTING: GUID (16 bytes), tamanho (4) e o estado: 0 apagada, 1 acesa, 2 escurecida
            if (msg == 0x0218 /*WM_POWERBROADCAST*/ && w.ToInt64() == 0x8013 /*PBT_POWERSETTINGCHANGE*/
                && Marshal.PtrToStructure<Guid>(l) == TelaDoConsole)
            {
                bool apagada = Marshal.ReadInt32(l, 20) == 0;
                // fora do aviso do Windows; uma tela religada também volta a ser conferida pela visibilidade
                _disp?.BeginInvoke(new Action(() => Pausar(_bloqueado, apagada)));
            }
            return IntPtr.Zero;
        }

        /// <summary>
        /// Bloqueado ou com a tela apagada: esconde as camadas (a thread de desenho dorme) e para a conferência de 1 s.
        /// Na volta, mostra de novo de onde parou.
        /// </summary>
        static void Pausar(bool bloqueado, bool apagada)
        {
            if (!_running) return;
            bool antes = _bloqueado || _telaApagada, soTela = _bloqueado == bloqueado;
            _bloqueado = bloqueado; _telaApagada = apagada;
            bool agora = bloqueado || apagada;
            if (antes == agora) return;
            Conferencia();
            // no desbloqueio as janelas são montadas de novo (Refazer): não mostra as antigas antes
            if (agora || soTela) Visibilidade();
        }

        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid setting, int flags);
        [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr h);
        static void OnPref(object s, UserPreferenceChangedEventArgs e) { if (e.Category is UserPreferenceCategory.Desktop or UserPreferenceCategory.General) Refazer(); }

        /// <summary>Monitor, escala ou barra mudou: monta de novo (agrupando avisos seguidos).</summary>
        public static void Refazer()
        {
            if (!_running) return;
            _rebuild.Stop(); _rebuild.Start();
        }

        /// <summary>As opções mudaram (efeito, modo): monta de novo na hora.</summary>
        public static void Aplicar()
        {
            if (!_running) return;
            Montar();
        }

        /// <summary>Recomeça do zero: monta tudo de novo (solta partículas, monte e poça presos).</summary>
        public static void Reiniciar()
        {
            if (!_running) return;
            Montar();
        }

        /// <summary>Esvazia o monte de neve ou a poça (com a queda para trás da barra).</summary>
        public static void Resetar()
        {
            lock (Motor.Sync) foreach (var t in _telas) t.Efeito.Resetar();
        }

        static void Limpar()
        {
            // a trava fica só o tempo de tirar as telas da lista e soltar o que é da placa de vídeo; esconder e destruir
            // as janelas (mensagens do Windows) acontece fora dela, sem a interface esperar a thread de desenho
            List<Tela> velhas;
            lock (Motor.Sync)
            {
                velhas = new List<Tela>(_telas);
                _telas.Clear();
                foreach (var t in velhas) t.SoltarGpu();
            }
            foreach (var t in velhas)
            {
                try { t.Fechar(); }
                catch (Exception ex) { Falha.Registrar(ex); }
            }
        }

        // ---------------- chamados pela thread de desenho (com a trava) ----------------

        /// <summary>A maior tela (em pixels) com o efeito: para o modo leve saber se é 1440p/4K.</summary>
        internal static long MaiorTela()
        {
            long m = 0;
            foreach (var t in _telas) m = Math.Max(m, (long)t.W * t.H);
            return m;
        }

        internal static bool AlgumaMostrando()
        {
            for (int i = 0; i < _telas.Count; i++) if (_telas[i].Mostrando) return true;
            return false;
        }

        internal static void Quadro(double dt)
        {
            for (int i = 0; i < _telas.Count; i++) _telas[i].Quadro(dt);
        }

        internal static void SoltarGpu()
        {
            foreach (var t in _telas) t.SoltarGpu();
        }

        static void Montar()
        {
            Limpar();
            _sig = Assinatura();
            var c = Settings.Current;
            Ganchos(c.Ligado);
            Conferencia();
            if (!c.Ligado) return;
            foreach (var (mon, full, work) in Monitores())
            {
                try
                {
                    var area = new Native.RECT { Left = full.Left, Top = full.Top, Right = full.Right, Bottom = Beira(full, work) };
                    if (area.Bottom - area.Top < 50) continue;
                    double scale = Native.GetDpiForMonitor(mon, 0, out uint dx, out _) == 0 ? dx / 96.0 : 1;
                    var tela = new Tela(mon, area, scale, c.Efeito, _rnd);
                    lock (Motor.Sync) _telas.Add(tela);
                }
                catch (Exception ex) { Shell.Log("monitor: " + ex.Message); }
            }
            Visibilidade();
        }

        /// <summary>
        /// A linha de baixo: a beira de cima da barra de tarefas deste monitor (se ela estiver embaixo e fixa); sem ela,
        /// o fim da área de trabalho.
        /// </summary>
        static int Beira(Native.RECT full, Native.RECT work)
        {
            foreach (var bar in Barras())
            {
                if (!Native.GetWindowRect(bar, out var r)) continue;
                int cx = (r.Left + r.Right) / 2, cy = (r.Top + r.Bottom) / 2;
                if (cx < full.Left || cx >= full.Right || cy < full.Top || cy >= full.Bottom) continue; // outro monitor
                bool bottom = r.Right - r.Left > r.Bottom - r.Top && r.Top > (full.Top + full.Bottom) / 2;
                if (bottom && r.Top < full.Bottom - 2) return Math.Min(work.Bottom, r.Top);
            }
            return work.Bottom;
        }

        static IEnumerable<IntPtr> Barras()
        {
            var main = Native.FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero) yield return main;
            for (IntPtr h = Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_SecondaryTrayWnd", null); h != IntPtr.Zero; h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null))
                yield return h;
        }

        static List<(IntPtr, Native.RECT, Native.RECT)> Monitores()
        {
            var list = new List<(IntPtr, Native.RECT, Native.RECT)>();
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref Native.RECT r, IntPtr d) =>
            {
                var mi = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
                if (Native.GetMonitorInfo(h, ref mi)) list.Add((h, mi.rcMonitor, mi.rcWork));
                return true;
            }, IntPtr.Zero);
            return list;
        }

        /// <summary>Monitores, áreas de trabalho, barras e escalas: se algo mudar, monta de novo.</summary>
        static string Assinatura()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var (h, f, w) in Monitores())
            {
                Native.GetDpiForMonitor(h, 0, out uint dx, out _);
                sb.Append($"{f.Left},{f.Top},{f.Right},{f.Bottom}/{w.Left},{w.Top},{w.Right},{w.Bottom}/{dx}/{Beira(f, w)};");
            }
            return sb.ToString();
        }

        // ---------------- visibilidade ----------------

        static IntPtr _ancora;          // a janela de trabalho atual (a camada de trás fica logo atrás dela)
        static bool _focadoAntes;

        /// <summary>A foto de como o efeito deve ficar: montada sem a trava e nunca alterada depois.</summary>
        sealed record Cena(bool Desktop, IntPtr Acima, IntPtr Ancora, IntPtr Teto, IntPtr Topo, IReadOnlyList<IntPtr> Fundos, IReadOnlyList<Vista> Telas);
        readonly record struct Vista(Tela Tela, bool Mostrar, bool Focado);

        /// <summary>
        /// Três passos, todos na thread da interface: consultar o Windows e enumerar as janelas sem a trava; publicar a
        /// foto nas telas de uma vez, com a trava (o desenho vê o estado antigo ou o novo, nunca metade); e só então
        /// acertar a pilha de janelas, já sem a trava. O desenho nunca espera uma enumeração.
        /// </summary>
        static void Visibilidade()
        {
            if (!_running || _telas.Count == 0) return;
            var cena = Coletar();
            // a thread de desenho está no meio de um quadro: tenta de novo logo depois, sem travar a interface
            if (!System.Threading.Monitor.TryEnter(Motor.Sync, 30)) { _confirmar?.Stop(); _confirmar?.Start(); return; }
            try { Publicar(cena); }
            finally { System.Threading.Monitor.Exit(Motor.Sync); }
            foreach (var v in cena.Telas) if (v.Mostrar) v.Tela.Empilhar(cena.Acima, cena.Teto, cena.Topo, cena.Fundos);
            Motor.Acordar();
        }

        /// <summary>Sem a trava. A lista de telas só é mudada por esta mesma thread, então ler aqui é seguro.</summary>
        static Cena Coletar()
        {
            var vistas = new List<Vista>(_telas.Count);
            if (_bloqueado || _telaApagada)
            {
                foreach (var t in _telas) vistas.Add(new Vista(t, false, false));
                return new Cena(false, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, Array.Empty<IntPtr>(), vistas);
            }
            var c = Settings.Current;
            var fg = Native.GetAncestor(Native.GetForegroundWindow(), 2);
            var tipo = Tipo(fg);
            // a janela de trabalho muda só com uma janela de verdade em foco; Iniciar, barra, Área de Trabalho, menus e
            // painéis do Utilo não a trocam: ela só perde o foco (e aí o que entra por cima dela passa pela frente)
            if (tipo == Foco_.App) _ancora = fg;
            if (_ancora != IntPtr.Zero && (!Native.IsWindowVisible(_ancora) || Native.IsIconic(_ancora))) _ancora = IntPtr.Zero;
            var foco = _ancora;
            // painel ou menu do próprio Utilo abrindo não conta como "perdeu o foco": mantém o estado de antes
            // (Iniciar, barra, Área de Trabalho e qualquer outra janela contam)
            bool nossoPainel = tipo == Foco_.Passageira && fg != IntPtr.Zero && Nosso(fg);
            bool focado = nossoPainel ? _focadoAntes && foco != IntPtr.Zero : foco != IntPtr.Zero && fg == foco;
            _focadoAntes = focado;
            bool desempenho = c.Desempenho && c.Visibilidade != "todas";
            bool desktop = c.Visibilidade == "desktop";
            IntPtr acima = desktop ? AcimaDoFundo() : IntPtr.Zero;
            IntPtr teto = desktop ? IntPtr.Zero : Teto();
            var fundos = new List<IntPtr>();
            IntPtr topo = desktop ? IntPtr.Zero : AbaixoDosPaineis(fundos);
            foreach (var t in _telas)
            {
                bool show = c.Visibilidade switch
                {
                    "desktop" => !Coberto(t.Monitor),
                    // todas: aparece também por cima de tela cheia / F11 (camada da frente na faixa "sempre por cima")
                    "todas" => true,
                    _ => !(foco != IntPtr.Zero && TelaCheia(foco, t.Monitor)) && !AlgumaTelaCheia(t.Monitor),
                };
                // modo desempenho: pausa com tela cheia (e, se pedido, com janela maximizada) neste monitor
                if (show && desempenho && (AlgumaTelaCheia(t.Monitor) || (c.DesempenhoMaximizadas && AlgumaMaximizada(t.Monitor)))) show = false;
                // tela cheia / F11 em foco com "todas": o que entra passa pela frente dela
                bool cheia = show && c.Visibilidade == "todas" && foco != IntPtr.Zero && TelaCheia(foco, t.Monitor);
                vistas.Add(new Vista(t, show, focado && !cheia));
            }
            return new Cena(desktop, acima, foco, teto, topo, fundos, vistas);
        }

        /// <summary>Com a trava: mostra ou esconde cada tela e entrega ao desenho a janela de trabalho.</summary>
        static void Publicar(Cena cena)
        {
            foreach (var v in cena.Telas)
            {
                if (!v.Mostrar) { v.Tela.Esconder(); continue; }
                v.Tela.Mostrar();
                v.Tela.Ordem(cena.Desktop, cena.Ancora, v.Focado);
            }
        }

        /// <summary>
        /// O "teto" da camada da frente: o painel ou menu mais baixo (na pilha de janelas) que precisa ficar por cima
        /// do efeito e não é "sempre por cima" (painéis e menus do Utilo, menus e painéis do Windows). Procura de cima
        /// para baixo até a primeira janela comum. Zero: o alto da faixa comum já basta (as "sempre por cima", como a
        /// barra, o Iniciar e os painéis que sobem da barra, ficam acima de qualquer forma).
        /// </summary>
        static IntPtr Teto()
        {
            IntPtr teto = IntPtr.Zero;
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || Nossa(h) || DeFundo(h)) return true;
                if (Native.DwmGetWindowAttribute(h, 14, out int cloak, 4) == 0 && cloak != 0) return true;
                long ex = Native.GetWindowLongPtr(h, -20).ToInt64();
                if ((ex & 0x8) != 0) return true;                 // sempre por cima: já está acima
                var cls = Native.ClassOf(h);
                if (cls is "Progman" or "WorkerW") return false;  // chegou no fundo
                if (Passageira(h, cls, ex)) { teto = h; return true; }
                return false;                                      // a primeira janela comum: para aqui
            }, IntPtr.Zero);
            return teto;
        }

        /// <summary>
        /// Onde a camada da frente fica: na faixa "sempre por cima" (só assim o Windows deixa um programa que não
        /// está em foco ficar na frente da janela que está, como o Explorador sem foco, e por cima de tela cheia),
        /// mas logo abaixo do último painel que precisa ficar por cima: barra de tarefas, Iniciar, bandeja, menus,
        /// dicas e todos os painéis e menus do Utilo. Zero: ninguém assim, vai para o alto da faixa.
        /// </summary>
        static IntPtr AbaixoDosPaineis(List<IntPtr> fundos)
        {
            IntPtr ultimo = IntPtr.Zero;
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || Nossa(h)) return true;
                long ex = Native.GetWindowLongPtr(h, -20).ToInt64();
                if ((ex & 0x8) == 0) return false;               // acabou a faixa "sempre por cima"
                if (Native.DwmGetWindowAttribute(h, 14, out int cloak, 4) == 0 && cloak != 0) return true;
                if (DeFundo(h)) { fundos.Add(h); return true; }  // não é painel: a neve passa por cima
                var cls = Native.ClassOf(h);
                if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "ForegroundStaging" or "MultitaskingViewFrame"
                    || Passageira(h, cls, ex) || Nosso(h) || Flutuante(h, ex)) ultimo = h;
                return true;
            }, IntPtr.Zero);
            return ultimo;
        }

        /// <summary>
        /// Painel ou menu flutuante de outro programa (o Vitals, painéis que sobem da bandeja, menus de apps): janela de
        /// ferramenta ou popup sem barra de título, menor que o monitor. O efeito fica sempre atrás deles.
        /// </summary>
        static bool Flutuante(IntPtr h, long ex)
        {
            long st = Native.GetWindowLongPtr(h, -16).ToInt64();
            bool ferramenta = (ex & 0x80 /*TOOLWINDOW*/) != 0;
            bool popupSemTitulo = (st & 0x80000000L /*POPUP*/) != 0 && (st & 0x00C00000L /*CAPTION*/) != 0x00C00000L;
            if (!ferramenta && !popupSemTitulo) return false;
            if ((ex & 0x20 /*TRANSPARENT*/) != 0) return false;   // camada que deixa o clique passar (sobreposições)
            if (!Native.GetWindowRect(h, out var r)) return false;
            int w = r.Right - r.Left, hh = r.Bottom - r.Top;
            if (w < 24 || hh < 24) return false;
            var mi = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
            if (!Native.GetMonitorInfo(Native.MonitorFromWindow(h, 2), ref mi)) return false;
            int mw = mi.rcMonitor.Right - mi.rcMonitor.Left, mh = mi.rcMonitor.Bottom - mi.rcMonitor.Top;
            return w < mw * 0.8 && hh < mh * 0.9;                 // não é tela cheia nem a moldura inteira
        }

        /// <summary>
        /// Janela que só repõe o fundo (a Moldura de tela no estilo Transparente, que pinta o papel de parede nos cantos):
        /// o efeito fica na frente dela, senão os cantos recortariam a neve.
        /// </summary>
        static bool DeFundo(IntPtr h) => Native.GetProp(h, "Utilo.Fundo") != IntPtr.Zero;

        static bool Nossa(IntPtr h)
        {
            foreach (var t in _telas) if (t.EhNossa(h)) return true;
            return false;
        }

        static bool Passageira(IntPtr h, string cls, long ex) =>
            cls is "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "TopLevelWindowForOverflowXamlIsland" or "NotifyIconOverflowWindow"
                or "tooltips_class32" or "#32768" or "DropDown" or "SysShadow" or "TaskListThumbnailWnd" or "Shell_InputSwitchTopLevelWindow"
            || (Nosso(h) && (ex & 0x80 /*TOOLWINDOW*/) != 0);

        enum Foco_ { App, Fundo, Passageira }

        /// <summary>
        /// App: uma janela de trabalho de verdade. Fundo: barra de tarefas ou Área de Trabalho. Passageira: tudo o que
        /// abre por cima por um instante (menu e painéis do Utilo, Iniciar, pesquisa, ícones escondidos da bandeja,
        /// menus, dicas, janelas "sempre por cima"): não muda a camada da neve.
        /// </summary>
        static Foco_ Tipo(IntPtr fg)
        {
            if (fg == IntPtr.Zero || !Native.IsWindowVisible(fg) || Native.IsIconic(fg)) return Foco_.Passageira;
            if (Nossa(fg)) return Foco_.Passageira;
            var cls = Native.ClassOf(fg);
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return Foco_.Fundo;
            if (Native.DwmGetWindowAttribute(fg, 14 /*DWMWA_CLOAKED*/, out int cloak, 4) == 0 && cloak != 0) return Foco_.Passageira;
            if ((Native.GetWindowLongPtr(fg, -20).ToInt64() & 0x8 /*TOPMOST*/) != 0) return Foco_.Passageira;
            if (cls is "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "TopLevelWindowForOverflowXamlIsland" or "NotifyIconOverflowWindow"
                or "tooltips_class32" or "#32768" or "ForegroundStaging" or "MultitaskingViewFrame" or "TaskListThumbnailWnd" or "Shell_InputSwitchTopLevelWindow"
                or "DropDown" or "SysShadow") return Foco_.Passageira;
            // painéis e menus do próprio Utilo (janelas de ferramenta sem barra de título)
            if (Nosso(fg) && (Native.GetWindowLongPtr(fg, -20).ToInt64() & 0x80 /*TOOLWINDOW*/) != 0) return Foco_.Passageira;
            return Foco_.App;
        }

        /// <summary>
        /// A janela visível logo acima do fundo (Progman/WorkerW, os de baixo da pilha): a neve vai logo abaixo dela,
        /// ou seja, abaixo de todas as janelas abertas. Zero quando não há nenhuma janela comum aberta.
        /// </summary>
        static IntPtr AcimaDoFundo()
        {
            IntPtr ultima = IntPtr.Zero, achada = IntPtr.Zero;
            Native.EnumWindows((h, _) =>
            {
                if (Nossa(h) || DeFundo(h) || !Native.IsWindowVisible(h)) return true;
                var cls = Native.ClassOf(h);
                if (cls is "Progman" or "WorkerW") { achada = ultima; return false; }
                if (Native.DwmGetWindowAttribute(h, 14, out int cloak, 4) == 0 && cloak != 0) return true;
                ultima = h;
                return true;
            }, IntPtr.Zero);
            return achada;
        }

        /// <summary>Alguma janela comum maximizada neste monitor?</summary>
        static bool AlgumaMaximizada(IntPtr mon)
        {
            bool found = false;
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || !Native.IsZoomed(h) || Shell_(h)) return true;
                if (Native.DwmGetWindowAttribute(h, 14, out int cloak, 4) == 0 && cloak != 0) return true;
                if (Native.MonitorFromWindow(h, 2) != mon) return true;
                found = true; return false;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>Alguma janela visível cobre este monitor inteiro sem ser uma maximizada comum?</summary>
        static bool AlgumaTelaCheia(IntPtr mon)
        {
            bool found = false;
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Nosso(h) || Shell_(h)) return true;
                if (Native.DwmGetWindowAttribute(h, 14, out int cloak, 4) == 0 && cloak != 0) return true;
                if ((Native.GetWindowLongPtr(h, -20).ToInt64() & 0x80 /*TOOLWINDOW*/) != 0) return true;
                if (TelaCheia(h, mon)) { found = true; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        static bool Nosso(IntPtr h)
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            return pid == (uint)Environment.ProcessId;
        }

        static bool Shell_(IntPtr h) => Native.ClassOf(h) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";

        /// <summary>A janela da frente ocupa o monitor inteiro sem ser uma maximizada comum (F11, vídeo, jogo).</summary>
        static bool TelaCheia(IntPtr fg, IntPtr mon)
        {
            if (fg == IntPtr.Zero || Shell_(fg) || !Native.IsWindowVisible(fg) || Native.IsIconic(fg)) return false;
            if (Nossa(fg)) return false;
            if (Native.MonitorFromWindow(fg, 2) != mon) return false;
            var mi = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
            if (!Native.GetMonitorInfo(mon, ref mi) || !Native.GetWindowRect(fg, out var r)) return false;
            var m = mi.rcMonitor;
            bool covers = r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
            if (!covers) return false;
            bool plainMax = Native.IsZoomed(fg) && (Native.GetWindowLongPtr(fg, -16).ToInt64() & 0x00C00000) == 0x00C00000;
            return !plainMax;
        }

        /// <summary>Só a Área de Trabalho: alguma janela maximizada ou em tela cheia cobre este monitor?</summary>
        static bool Coberto(IntPtr mon)
        {
            var mi = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
            if (!Native.GetMonitorInfo(mon, ref mi)) return false;
            var w = mi.rcWork;
            long area = (long)(w.Right - w.Left) * (w.Bottom - w.Top);
            bool covered = false;
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Nosso(h) || Shell_(h)) return true;
                if (Native.DwmGetWindowAttribute(h, 14 /*DWMWA_CLOAKED*/, out int cloak, 4) == 0 && cloak != 0) return true; // outra área de trabalho virtual
                if ((Native.GetWindowLongPtr(h, -20).ToInt64() & 0x80 /*TOOLWINDOW*/) != 0) return true;
                if (!Native.GetWindowRect(h, out var r)) return true;
                long ix = Math.Max(0, Math.Min(r.Right, w.Right) - Math.Max(r.Left, w.Left));
                long iy = Math.Max(0, Math.Min(r.Bottom, w.Bottom) - Math.Max(r.Top, w.Top));
                if (ix * iy >= area * 0.92) { covered = true; return false; }
                return true;
            }, IntPtr.Zero);
            return covered;
        }

    }
}
