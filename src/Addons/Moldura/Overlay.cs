using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Threading;
using static Utilo.Addons.Moldura.Native;

namespace Utilo.Addons.Moldura
{
    /// <summary>
    /// Desenha a moldura em cada monitor. A moldura são 4 faixas finas (ou só os 4 cantos, com espessura 0), cada uma
    /// numa janela em camadas que deixa o clique passar, não pega foco e não aparece no Alt+Tab. As faixas ficam
    /// dentro da área de trabalho do monitor, então nunca cobrem a barra de tarefas.
    /// Nada roda em segundo plano enquanto a tela não muda: tudo é refeito só quando o Windows avisa de uma mudança
    /// (área de trabalho, resolução, escala, tema, papel de parede, Explorer reiniciado) e numa conferência a cada 30 s.
    /// </summary>
    static class Overlay
    {
        sealed class Mon
        {
            public string Key;                  // área do monitor na tela
            public RECT Full, Work;
            public double Scale = 1;
            public readonly List<Piece> Pieces = new();
            public bool FullscreenHidden;
        }

        static readonly List<Mon> _mons = new();
        static Host _host;
        static Dispatcher _ui;
        static DispatcherTimer _render, _check, _fs, _wallSoon, _retry;
        static string _style;
        static bool _recreate, _light, _running;
        static IntPtr _owner;
        static bool _topmost;
        static bool _transparency = true, _acrylicFailed;
        static string _geoKey = "";

        // Mica: fundo desfocado de cada monitor
        static Dictionary<string, Backdrop> _backs = new();
        static string _wallKey;
        static int _wallGen;

        // tela cheia (só quando a moldura fica por cima das janelas)
        static readonly List<IntPtr> _hooks = new();
        static IntPtr _locHook;
        static uint _locPid;
        static WinEventProc _onEvent;

        public static void Start()
        {
            if (_running) return;
            _running = true;
            _ui = Dispatcher.CurrentDispatcher;
            _light = SystemLight();
            _transparency = TransparencyOn();
            Fitter.Recover();
            _host = new Host();
            _render = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            _render.Tick += (_, __) => { _render.Stop(); Sync(); };
            _fs = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
            _fs.Tick += (_, __) => { _fs.Stop(); CheckFullscreen(); Fit(); };
            _wallSoon = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(700) };
            _wallSoon.Tick += (_, __) => { _wallSoon.Stop(); LoadBackdrops(false); };
            _retry = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _retry.Tick += (_, __) => { _retry.Stop(); Schedule(true); };
            _check = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
            _check.Tick += (_, __) => Conference();
            _check.Start();
            Apply();
        }

        public static void Stop()
        {
            if (!_running) return;
            Fitter.RestoreAll();
            _running = false;
            Unhook();
            _render?.Stop(); _fs?.Stop(); _wallSoon?.Stop(); _check?.Stop(); _retry?.Stop();
            foreach (var m in _mons) foreach (var p in m.Pieces) p.Destroy();
            _mons.Clear();
            _host?.DestroyHandle();
            _host = null;
            _backs = new();
            _wallKey = null;
            _style = null;
            _wallGen++;
        }

        /// <summary>As opções mudaram: redesenha (no máximo uma vez por quadro, mesmo arrastando o controle).</summary>
        public static void Apply()
        {
            if (!_running) return;
            var c = Settings.Current;
            // o papel de parede só é lido quando o Nativo precisa dele (sem acrílico); arrastar a espessura não relê nada
            if (c.Style == "mica" && Emulated && (_style != "mica" || _wallKey == null)) LoadBackdrops(false);
            _style = c.Style;
            if (c.OverWindows) Hook(); else Unhook();
            if (!c.Fits) Fitter.RestoreAll();
            Schedule();
        }

        /// <summary>Nativo sem o acrílico do Windows (transparência desligada nas configurações ou recusada): usa o papel de parede desfocado.</summary>
        static bool Emulated => !_transparency || _acrylicFailed;

        public static void Schedule(bool recreate = false)
        {
            if (!_running) return;
            _recreate |= recreate;
            if (!_render.IsEnabled) _render.Start();
        }

        // ---------------- montar as faixas ----------------

        static void Sync()
        {
            if (!_running) return;
            var c = Settings.Current;
            bool topmost = c.OverWindows;
            IntPtr owner = topmost ? IntPtr.Zero : DesktopHost();
            bool recreate = _recreate || topmost != _topmost || owner != _owner;
            _recreate = false;
            _topmost = topmost; _owner = owner;
            if (!topmost && owner == IntPtr.Zero)
            {
                // Explorer reiniciando: sem a Área de Trabalho a moldura ficaria por cima dos programas; espera ela voltar
                foreach (var m in _mons) foreach (var p in m.Pieces) p.Destroy();
                _mons.Clear();
                _retry.Start();
                return;
            }

            var found = Monitors();
            _geoKey = string.Join(";", found.Select(f => f.Key + "/" + f.Work + "/" + f.Scale));
            // monitores que saíram
            foreach (var m in _mons.Where(m => found.All(f => f.Key != m.Key)).ToList())
            {
                foreach (var p in m.Pieces) p.Destroy();
                _mons.Remove(m);
            }
            foreach (var f in found)
            {
                var m = _mons.FirstOrDefault(x => x.Key == f.Key);
                if (m == null) { m = f; _mons.Add(m); }
                else { m.Full = f.Full; m.Work = f.Work; m.Scale = f.Scale; }
                if (recreate || m.Pieces.Any(p => !p.Alive))
                {
                    foreach (var p in m.Pieces) p.Destroy();
                    m.Pieces.Clear();
                }
                if (!topmost) m.FullscreenHidden = false;
                Layout(m, c);
            }
            if (topmost) CheckFullscreen();
            Fit();
        }

        /// <summary>Encolhe as janelas maximizadas para dentro da moldura (ou devolve, se a opção estiver desligada).</summary>
        static void Fit()
        {
            if (!_running) return;
            var c = Settings.Current;
            if (!c.Fits) { Fitter.RestoreAll(); return; }
            var areas = _mons.Select(m => new Fitter.Area { Full = m.Full, Work = m.Work, Thickness = (int)Math.Round(c.Thickness * m.Scale) }).ToList();
            var ours = new HashSet<IntPtr>(_mons.SelectMany(m => m.Pieces).Select(p => p.Handle));
            try { Fitter.Scan(areas, ours); }
            catch (Exception ex) { Shell.Log("ajustar janelas: " + ex.Message); }
        }

        /// <summary>Faixas do monitor: em cima e embaixo de ponta a ponta, dos lados entre elas; com espessura 0, só os cantos.</summary>
        static void Layout(Mon m, Config c)
        {
            var w = m.Work;
            int S(int v) => (int)Math.Round(v * m.Scale);
            int t = S(c.Thickness), tl = S(c.RadiusTL), tr = S(c.RadiusTR), bl = S(c.RadiusBL), br = S(c.RadiusBR);
            int r = Math.Max(Math.Max(tl, tr), Math.Max(bl, br));
            int W = w.Width, H = w.Height;
            var rects = new List<RECT>();
            if (W > 0 && H > 0 && (t > 0 || r > 0))
            {
                int k = Math.Min(t + r, Math.Min(W, H) / 2);
                int K(int v) => Math.Min(v, Math.Min(W, H) / 2);
                if (t > 0)
                {
                    rects.Add(R(w.Left, w.Top, W, k));
                    rects.Add(R(w.Left, w.Bottom - k, W, k));
                    if (H - 2 * k > 0)
                    {
                        rects.Add(R(w.Left, w.Top + k, k, H - 2 * k));
                        rects.Add(R(w.Right - k, w.Top + k, k, H - 2 * k));
                    }
                }
                else
                {
                    // só os cantos: um quadradinho por canto arredondado, do tamanho do raio dele
                    if (tl > 0) rects.Add(R(w.Left, w.Top, K(tl), K(tl)));
                    if (tr > 0) rects.Add(R(w.Right - K(tr), w.Top, K(tr), K(tr)));
                    if (bl > 0) rects.Add(R(w.Left, w.Bottom - K(bl), K(bl), K(bl)));
                    if (br > 0) rects.Add(R(w.Right - K(br), w.Bottom - K(br), K(br), K(br)));
                }
            }

            while (m.Pieces.Count > rects.Count) { m.Pieces[^1].Destroy(); m.Pieces.RemoveAt(m.Pieces.Count - 1); }
            var look = Look.For(c, _light, !Emulated, m.Key);
            var shape = new Shape(w, t, tl, tr, bl, br);
            for (int i = 0; i < rects.Count; i++)
            {
                bool fresh = i >= m.Pieces.Count;
                if (fresh)
                {
                    try { m.Pieces.Add(new Piece(rects[i], _owner, _topmost)); }
                    catch (Exception ex) { Shell.Log("criar faixa: " + ex.Message); return; }
                }
                var p = m.Pieces[i];
                if (!p.Acrylic(look.Acrylic, look.AccentTint) && look.Acrylic)
                {
                    // o Windows recusou o acrílico: volta para o papel de parede desfocado
                    Shell.Log("acrílico indisponível; usando o fundo desfocado");
                    _acrylicFailed = true;
                    LoadBackdrops(false);
                    look = Look.For(c, _light, false, m.Key);
                }
                p.Paint(rects[i], shape, look, m.Full);
                if (fresh) p.Place(_topmost, _owner, !m.FullscreenHidden);
            }
        }

        static RECT R(int x, int y, int w, int h) => new() { Left = x, Top = y, Right = x + w, Bottom = y + h };

        static List<Mon> Monitors()
        {
            var list = new List<Mon>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref RECT rc, IntPtr d) =>
            {
                var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
                if (GetMonitorInfo(h, ref mi))
                {
                    double scale = 1;
                    if (GetDpiForMonitor(h, 0 /*MDT_EFFECTIVE_DPI*/, out uint dx, out _) == 0 && dx > 0) scale = dx / 96.0;
                    list.Add(new Mon { Key = mi.rcMonitor.ToString(), Full = mi.rcMonitor, Work = mi.rcWork, Scale = scale });
                }
                return true;
            }, IntPtr.Zero);
            return list;
        }

        /// <summary>A janela da Área de Trabalho que tem os ícones: a moldura fica logo acima dela, atrás de todos os programas.</summary>
        static IntPtr DesktopHost()
        {
            var progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero && FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return progman;
            IntPtr w = IntPtr.Zero;
            while ((w = FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
                if (FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return w;
            return progman;
        }

        // ---------------- conferência ----------------

        /// <summary>A cada 30 s: o Windows nem sempre avisa (monitor religado, Explorer trocando a janela dos ícones, slides do papel de parede).</summary>
        static void Conference()
        {
            if (!_running) return;
            var c = Settings.Current;
            bool light = SystemLight();
            if (light != _light) { _light = light; Schedule(); }
            CheckTransparency();
            string geo = string.Join(";", Monitors().Select(f => f.Key + "/" + f.Work + "/" + f.Scale));
            if (geo != _geoKey) Schedule();
            if (!c.OverWindows && DesktopHost() != _owner) Schedule(true);
            if (_mons.Any(m => m.Pieces.Any(p => !p.Alive))) Schedule(true);
            if (c.Style == "mica") LoadBackdrops(false);
            if (c.OverWindows) CheckFullscreen(); // rede de segurança: janela em tela cheia fechada sem trocar a janela ativa
            Fit();
        }

        static void CheckTransparency()
        {
            bool on = TransparencyOn();
            if (on == _transparency) return;
            _transparency = on;
            if (Settings.Current.Style == "mica")
            {
                if (Emulated) LoadBackdrops(false);
                Schedule();
            }
        }

        internal static void OnSettingChange(int wParam, string area)
        {
            if (wParam == 0x14 /*SPI_SETDESKWALLPAPER*/) { if (Settings.Current.Style == "mica") { _wallSoon.Stop(); _wallSoon.Start(); } return; }
            if (wParam == 0x2F /*SPI_SETWORKAREA*/) { Schedule(); return; }
            if (area == "ImmersiveColorSet")
            {
                bool light = SystemLight();
                if (light != _light) { _light = light; Schedule(); }
                CheckTransparency();
            }
        }

        internal static void OnDisplayChange()
        {
            Schedule();
            if (Settings.Current.Style == "mica") { _wallSoon.Stop(); _wallSoon.Start(); }
        }

        internal static void OnExplorerRestart()
        {
            Schedule(true);
            if (Settings.Current.OverWindows) { Unhook(); Hook(); }
        }

        /// <summary>"Efeitos de transparência" ligado nas configurações do Windows.</summary>
        static bool TransparencyOn()
        {
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return !(k?.GetValue("EnableTransparency") is int v && v == 0);
            }
            catch { return true; }
        }

        static bool SystemLight()
        {
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return k?.GetValue("SystemUsesLightTheme") is int v && v == 1;
            }
            catch { return false; }
        }

        // ---------------- Mica ----------------

        /// <summary>Lê o papel de parede de cada monitor e monta o fundo desfocado fora da tela do Utilo; só refaz se mudou.</summary>
        static void LoadBackdrops(bool force)
        {
            var infos = Wallpaper.Current();
            var mons = Monitors();
            var plan = mons.Select(m => (m.Key, info: infos.TryGetValue(m.Key, out var i) ? i : Wallpaper.Fallback(), w: m.Full.Width, h: m.Full.Height)).ToList();
            string key = string.Join(";", plan.Select(p => p.Key + "=" + p.info.Key));
            if (!force && key == _wallKey) return;
            _wallKey = key;
            int gen = ++_wallGen;
            // fora da tela do Utilo, numa thread própria (o leitor de imagens do Windows prefere STA)
            var worker = new System.Threading.Thread(() =>
            {
                var built = new Dictionary<string, Backdrop>();
                foreach (var p in plan)
                {
                    try { built[p.Key] = Backdrop.Build(p.info, p.w, p.h); }
                    catch (Exception ex) { Shell.Log("fundo: " + ex.Message); }
                }
                _ui?.BeginInvoke(new Action(() =>
                {
                    if (gen != _wallGen || !_running) return;
                    _backs = built;
                    if (Settings.Current.Style == "mica") Schedule();
                }));
            }) { IsBackground = true, Name = "Utilo.Moldura.Fundo", Priority = System.Threading.ThreadPriority.BelowNormal };
            worker.SetApartmentState(System.Threading.ApartmentState.STA);
            worker.Start();
        }

        internal static Backdrop BackdropOf(string monKey) => _backs.TryGetValue(monKey, out var b) ? b : null;

        // ---------------- tela cheia ----------------

        const uint EVENT_SYSTEM_MOVESIZEEND = 0x0B;
        const uint EVENT_SYSTEM_FOREGROUND = 3, EVENT_SYSTEM_MINIMIZESTART = 0x16, EVENT_SYSTEM_MINIMIZEEND = 0x17;
        const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        const uint EVENT_OBJECT_CLOAKED = 0x8017, EVENT_OBJECT_UNCLOAKED = 0x8018;
        const uint WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;

        static void Hook()
        {
            if (_hooks.Count > 0) return;
            _onEvent ??= OnEvent;
            void Add(uint a, uint b)
            {
                var h = SetWinEventHook(a, b, IntPtr.Zero, _onEvent, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                if (h != IntPtr.Zero) _hooks.Add(h);
            }
            Add(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND);
            Add(EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MOVESIZEEND);
            Add(EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND);
            Add(EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED);
            WatchForegroundMoves();
        }

        static void Unhook()
        {
            foreach (var h in _hooks) UnhookWinEvent(h);
            _hooks.Clear();
            if (_locHook != IntPtr.Zero) { UnhookWinEvent(_locHook); _locHook = IntPtr.Zero; }
            _locPid = 0;
            _fs?.Stop();
            // de volta para "só na área de trabalho": nada fica escondido
            foreach (var m in _mons) m.FullscreenHidden = false;
        }

        /// <summary>
        /// O F11 só muda o tamanho da janela; para perceber sem ouvir as mudanças de todos os programas, o Utilo escuta
        /// apenas o programa em primeiro plano (trocado a cada troca de janela ativa).
        /// </summary>
        static void WatchForegroundMoves()
        {
            var fg = GetForegroundWindow();
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid == _locPid && _locHook != IntPtr.Zero) return;
            if (_locHook != IntPtr.Zero) { UnhookWinEvent(_locHook); _locHook = IntPtr.Zero; }
            _locPid = pid;
            if (pid == 0 || pid == (uint)Environment.ProcessId) return;
            _locHook = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _onEvent, pid, 0, WINEVENT_OUTOFCONTEXT);
        }

        static void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (!_running || _hooks.Count == 0) return;
            if (idObject != 0 || idChild != 0) return; // só a janela em si (não cursor, cursor de texto, barras...)
            if (ev == EVENT_OBJECT_LOCATIONCHANGE && GetAncestor(hwnd, 2 /*GA_ROOT*/) != hwnd) return;
            if (ev == EVENT_SYSTEM_FOREGROUND) WatchForegroundMoves();
            if (!_fs.IsEnabled) _fs.Start();
        }

        static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "CEF-OSC-WIDGET", "NVIDIA GeForce Overlay",
        };

        /// <summary>
        /// Em cada monitor, a primeira janela de verdade (de cima para baixo) que cobre o meio dele decide: se ela ocupa
        /// o monitor inteiro e não é uma janela maximizada comum, é tela cheia (F11, jogo, vídeo) e a moldura sai dali.
        /// </summary>
        static void CheckFullscreen()
        {
            if (!_running || !Settings.Current.OverWindows || _mons.Count == 0) return;
            var ours = new HashSet<IntPtr>(_mons.SelectMany(m => m.Pieces).Select(p => p.Handle));
            var undecided = _mons.ToDictionary(m => m, m => (bool?)null);
            int left = _mons.Count;
            EnumWindows((h, _) =>
            {
                if (ours.Contains(h) || !IsWindowVisible(h) || IsIconic(h) || Cloaked(h)) return true;
                int ex = GetWindowLong(h, GWL_EXSTYLE);
                if ((ex & WS_EX_TRANSPARENT) != 0) return true; // camadas que deixam o clique passar (sobreposições de jogo, outras molduras)
                if (!GetWindowRect(h, out var r) || r.Width <= 0 || r.Height <= 0) return true;
                string cls = null;
                foreach (var m in _mons)
                {
                    if (undecided[m] != null) continue;
                    int cx = (m.Full.Left + m.Full.Right) / 2, cy = (m.Full.Top + m.Full.Bottom) / 2;
                    if (cx < r.Left || cx >= r.Right || cy < r.Top || cy >= r.Bottom) continue;
                    long ix = Math.Max(0, Math.Min(r.Right, m.Full.Right) - Math.Max(r.Left, m.Full.Left));
                    long iy = Math.Max(0, Math.Min(r.Bottom, m.Full.Bottom) - Math.Max(r.Top, m.Full.Top));
                    if (ix * iy * 2 < (long)m.Full.Width * m.Full.Height) continue; // janelinha por cima (PiP, aviso): olha a de baixo
                    cls ??= ClassOf(h);
                    if (Ignored.Contains(cls)) continue;
                    bool covers = r.Left <= m.Full.Left && r.Top <= m.Full.Top && r.Right >= m.Full.Right && r.Bottom >= m.Full.Bottom;
                    // maximizada com barra de título (inclusive com a barra de tarefas escondida sozinha) não é tela cheia
                    bool plainMax = IsZoomed(h) && (GetWindowLong(h, GWL_STYLE) & WS_CAPTION) == WS_CAPTION;
                    undecided[m] = covers && !plainMax;
                    left--;
                }
                return left > 0;
            }, IntPtr.Zero);

            foreach (var m in _mons)
            {
                bool fs = undecided[m] == true;
                if (fs == m.FullscreenHidden) continue;
                m.FullscreenHidden = fs;
                foreach (var p in m.Pieces) p.Place(true, IntPtr.Zero, !fs);
            }
        }

        // ---------------- janela que ouve o Windows ----------------

        /// <summary>Janela escondida que recebe os avisos gerais do Windows (as janelas só de mensagens não recebem).</summary>
        sealed class Host : NativeWindow
        {
            static readonly int TaskbarCreated = (int)RegisterWindowMessage("TaskbarCreated");

            public Host()
            {
                CreateHandle(new CreateParams { Caption = "Utilo.Moldura.Avisos", Style = WS_POPUP, ExStyle = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE });
            }

            protected override void WndProc(ref Message m)
            {
                switch (m.Msg)
                {
                    case 0x001A: // WM_SETTINGCHANGE
                        string area = null;
                        try { if (m.LParam != IntPtr.Zero) area = Marshal.PtrToStringUni(m.LParam); } catch { }
                        OnSettingChange((int)(long)m.WParam, area);
                        break;
                    case 0x007E: // WM_DISPLAYCHANGE
                        OnDisplayChange();
                        break;
                    case 0x02E0: // WM_DPICHANGED: não deixa o Windows redimensionar; refaz tudo na escala nova
                        Schedule();
                        m.Result = IntPtr.Zero;
                        return;
                    default:
                        if (m.Msg == TaskbarCreated && TaskbarCreated != 0) OnExplorerRestart();
                        break;
                }
                base.WndProc(ref m);
            }
        }
    }
}
