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
            /// <summary>Transparente: cantos com uma janela embaixo (bits de Shape.Canto).</summary>
            public int Cantos;
        }

        static readonly List<Mon> _mons = new();
        static Host _host;
        static Dispatcher _ui;
        static DispatcherTimer _render, _check, _fs, _wallSoon, _retry, _poll;
        static string _fgSig;
        static DispatcherTimer _barCheck;
        static void OnBars() { if (_running && !_barCheck.IsEnabled) _barCheck.Start(); }
        static void OnBarsFullscreen() { if (_running && !_fs.IsEnabled) _fs.Start(); }
        static string _style;
        static bool _recreate, _light, _running;
        static IntPtr _owner;
        static bool _topmost;
        static bool _transparency = true, _acrylicFailed;
        static string _geoKey = "";

        // Mica: fundo desfocado de cada monitor
        static Dictionary<string, Backdrop> _backs = new();
        static Dictionary<string, Photo> _photos = new();
        static bool _wasLive;
        static DispatcherTimer _liveTimer;
        // papel animado parado: confere cada vez mais espaçado; volta ao ritmo normal quando os cantos mudam
        static readonly TimeSpan LiveMin = TimeSpan.FromSeconds(3), LiveMax = TimeSpan.FromSeconds(12);
        static bool _pausada, _escuro, _fotografando;
        static Captura _captura;
        static int _vazias; // fotos vazias seguidas com o papel animado aberto
        /// <summary>Estilos que leem o papel de parede: o Nativo (desfocado) e o Transparente (nítido nos cantos).</summary>
        static bool UsesWallpaper => Settings.Current.Style is "mica" or "transparente";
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
            WorkArea.Recover();
            _host = new Host();
            _captura = new Captura();
            Pausa.Ligar(_host.Handle);
            _pausada = Pausa.Ativa; _escuro = Pausa.Escuro;
            // abaixo do teclado e do mouse (Background < Input): redesenhar a moldura enquanto se arrasta a espessura não
            // pode passar na frente dos cliques e da rolagem do painel (na prioridade Render, o painel parecia morto)
            _render = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(16) };
            _render.Tick += (_, __) => { _render.Stop(); Sync(); };
            _fs = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
            _fs.Tick += (_, __) => { _fs.Stop(); CheckFullscreen(); };
            // rede de segurança da tela cheia: olha só a janela ativa (posição e tamanho) duas vezes por segundo
            _poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
            _poll.Tick += (_, __) => PollForeground();
            _poll.Start();
            _barCheck = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
            _barCheck.Tick += (_, __) => { _barCheck.Stop(); AppBars.Recheck(); Schedule(); };
            AppBars.Repaint -= OnBars; AppBars.Repaint += OnBars;
            AppBars.Fullscreen -= OnBarsFullscreen; AppBars.Fullscreen += OnBarsFullscreen;
            _wallSoon = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(700) };
            _wallSoon.Tick += (_, __) => { _wallSoon.Stop(); LoadBackdrops(false); };
            _liveTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = LiveMin };
            _liveTimer.Tick += (_, __) =>
            {
                _liveTimer.Stop();
                if (Settings.Current.Style != "transparente") { _captura?.Aliviar(); return; }
                if (Pausa.Ativa) return; // quem religa é PausaMudou
                // jogo ou vídeo em tela cheia: a moldura está escondida, não precisa fotografar nada
                if (_mons.Count > 0 && _mons.All(m => m.FullscreenHidden)) { _captura?.Aliviar(); _liveTimer.Interval = LiveMin; _liveTimer.Start(); return; }
                TirarAoVivo();
            };
            _retry = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _retry.Tick += (_, __) => { _retry.Stop(); Schedule(true); };
            _check = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
            _check.Tick += (_, __) => Conference();
            _check.Start();
            // a Tela de Descanso (outra extensão, mesmo processo) avisa quando some: a moldura volta para a frente na hora
            AppDomain.CurrentDomain.SetData("Utilo.Moldura.Reafirmar", (Action)Reafirmar);
            Apply();
        }

        /// <summary>Uma tela cheia do Utilo acabou de sumir: mostra de novo as faixas, por cima, sem pegar o foco.</summary>
        public static void Reafirmar()
        {
            if (!_running) return;
            _ui.BeginInvoke(new Action(() =>
            {
                if (!_running) return;
                foreach (var m in _mons) { m.FullscreenHidden = false; foreach (var p in m.Pieces) p.Place(_topmost, _owner, true); }
                CheckFullscreen();
            }), DispatcherPriority.Background);
        }

        public static void Stop()
        {
            if (!_running) return;
            TravaMouse.Parar(); // primeiro: nada do que vem depois pode deixar o mouse preso
            AppBars.RemoveAll();
            _running = false;
            AppDomain.CurrentDomain.SetData("Utilo.Moldura.Reafirmar", null);
            Unhook();
            _liveTimer?.Stop(); _render?.Stop(); _fs?.Stop(); _poll?.Stop(); _barCheck?.Stop(); _wallSoon?.Stop(); _check?.Stop(); _retry?.Stop();
            foreach (var m in _mons) foreach (var p in m.Pieces) p.Destroy();
            _mons.Clear();
            Pausa.Desligar();
            _host?.DestroyHandle();
            _host = null;
            _captura?.Dispose();
            _captura = null;
            _fotografando = false;
            _backs = new();
            _photos = new();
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
            if (UsesWallpaper && (_style != c.Style || _wallKey == null)) LoadBackdrops(false);
            _style = c.Style;
            Hook();
            if (!c.Fits) AppBars.RemoveAll();
            Schedule();
        }

        /// <summary>Nativo sem o acrílico do Windows (transparência desligada nas configurações ou recusada): usa o papel de parede desfocado.</summary>
        /// <summary>
        /// O Nativo é sempre montado aqui (papel de parede desfocado e tingido, como o Mica faz): o acrílico do Windows em
        /// várias janelas por cima de tudo deixava menus e janelinhas lentos no sistema inteiro e serrilhava a curva.
        /// </summary>
        static bool Emulated => true;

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
                TravaMouse.Soltar();
                _retry.Start();
                return;
            }

            var found = Monitors();
            _geoKey = string.Join(";", found.Select(f => f.Key + "/" + f.Work + "/" + f.Scale));
            // reserva das bordas primeiro (o Windows tira a espessura da área de trabalho e reposiciona as maximizadas)
            // (cada lado com a sua espessura; lado com 0 não reserva nada: com 0 em cima e à esquerda, programas que
            // adivinham a barra de tarefas pela área de trabalho não se confundem)
            // enquanto o botão do mouse está apertado (arrastando a espessura), a reserva espera: cada mudança faz o Explorer
            // reposicionar todas as janelas maximizadas, e isso a cada pixel travava o painel e o sistema
            if (System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed && c.Fits) { _barCheck.Stop(); _barCheck.Start(); }
            else AppBars.Sync(found.Select(f => (f.Key, f.Full, c.Edges(f.Scale))).ToList(), c.Fits);
            // a moldura é desenhada na área de trabalho de verdade: a de agora mais o que as reservas tiraram
            foreach (var f in found)
                if (AppBars.Base(f.Key, f.Work, out var b)) f.Work = Clip(b, f.Full);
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
                Layout(m, c);
            }
            CheckFullscreen();
            TravaMouse.Aplicar(c.LockMouse && c.AnyEdge, AreasDaTrava);
        }

        /// <summary>Os monitores para a trava do mouse. Livre: a moldura não está à vista ali (tela cheia, ou uma janela
        /// maximizada por cima da moldura que fica só na área de trabalho).</summary>
        static List<TravaMouse.Area> AreasDaTrava()
        {
            var c = Settings.Current;
            RECT? max = null;
            if (!c.OverWindows)
            {
                var fg = GetAncestor(GetForegroundWindow(), 2 /*GA_ROOT*/);
                if (fg != IntPtr.Zero && IsZoomed(fg) && GetWindowRect(fg, out var r)) max = r;
            }
            return _mons.Select(m => new TravaMouse.Area(m.Full, m.Work, c.Edges(m.Scale),
                m.FullscreenHidden || m.Pieces.Count == 0 || (max is RECT x && Inside(m.Full, (x.Left + x.Right) / 2, (x.Top + x.Bottom) / 2)))).ToList();
        }

        static RECT Clip(RECT r, RECT m) => new()
        {
            Left = Math.Max(r.Left, m.Left), Top = Math.Max(r.Top, m.Top), Right = Math.Min(r.Right, m.Right), Bottom = Math.Min(r.Bottom, m.Bottom),
        };

        /// <summary>Faixas do monitor: em cima e embaixo de ponta a ponta, dos lados entre elas; com espessura 0, só os cantos.</summary>
        static void Layout(Mon m, Config c)
        {
            var w = m.Work;
            int S(int v) => (int)Math.Round(v * m.Scale);
            int tl = S(c.RadiusTL), tr = S(c.RadiusTR), bl = S(c.RadiusBL), br = S(c.RadiusBR);
            var e = c.Edges(m.Scale);
            int r = Math.Max(Math.Max(tl, tr), Math.Max(bl, br));
            int W = w.Width, H = w.Height;
            var rects = new List<RECT>();
            if (W > 0 && H > 0 && (e.top > 0 || e.bottom > 0 || e.left > 0 || e.right > 0 || r > 0))
            {
                int K(int v) => Math.Min(v, Math.Min(W, H) / 2);
                // uma faixa por borda ligada (em cima e embaixo de ponta a ponta, dos lados entre elas)
                int kT = e.top > 0 ? K(e.top + r) : 0, kB = e.bottom > 0 ? K(e.bottom + r) : 0;
                int kL = e.left > 0 ? K(e.left + r) : 0, kR = e.right > 0 ? K(e.right + r) : 0;
                if (kT > 0) rects.Add(R(w.Left, w.Top, W, kT));
                if (kB > 0) rects.Add(R(w.Left, w.Bottom - kB, W, kB));
                if (kL > 0 && H - kT - kB > 0) rects.Add(R(w.Left, w.Top + kT, kL, H - kT - kB));
                if (kR > 0 && H - kT - kB > 0) rects.Add(R(w.Right - kR, w.Top + kT, kR, H - kT - kB));
                // cantos que nenhuma faixa cobre: um quadradinho do tamanho do raio
                if (tl > 0 && kT == 0 && kL == 0) rects.Add(R(w.Left, w.Top, K(tl), K(tl)));
                if (tr > 0 && kT == 0 && kR == 0) rects.Add(R(w.Right - K(tr), w.Top, K(tr), K(tr)));
                if (bl > 0 && kB == 0 && kL == 0) rects.Add(R(w.Left, w.Bottom - K(bl), K(bl), K(bl)));
                if (br > 0 && kB == 0 && kR == 0) rects.Add(R(w.Right - K(br), w.Bottom - K(br), K(br), K(br)));
            }

            var look = Look.For(c, _light, false, m.Key);
            look.Cantos = m.Cantos;
            var shape = new Shape(w, e, tl, tr, bl, br);
            // o desfoque do Windows ocupa a janela inteira (não respeita recorte): no acrílico cada janela tem que ser só
            // moldura, então a forma vira retângulos (as faixas retas inteiras e, nos cantos, uma linha por degrau da curva)
            if (look.Acrylic && rects.Count > 0) rects = Solid(w, shape);
            while (m.Pieces.Count > rects.Count) { m.Pieces[^1].Destroy(); m.Pieces.RemoveAt(m.Pieces.Count - 1); }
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
                p.Fundo(c.Style == "transparente");
                p.Paint(rects[i], shape, look, m.Full);
                if (fresh) p.Place(_topmost, _owner, !m.FullscreenHidden);
            }
        }

        /// <summary>Retângulos que cobrem só a moldura (linhas iguais seguidas viram um retângulo só).</summary>
        static List<RECT> Solid(RECT w, Shape shape)
        {
            var list = new List<RECT>();
            int W = w.Width;
            int openL = -1, openR = -1;                // retângulo em aberto de cada lado (índice na lista)
            int prevL = -1, prevR = -1;               // fim do lado esquerdo / começo do direito na linha anterior
            for (int y = w.Top; y < w.Bottom; y++)
            {
                double sy = y + 0.5;
                int l = 0;
                while (l < W && shape.Distance(w.Left + l + 0.5, sy) > -0.5) l++;
                int r = W;
                if (l < W) while (r > l && shape.Distance(w.Left + r - 1 + 0.5, sy) > -0.5) r--;
                // linha toda é moldura: um retângulo de ponta a ponta
                if (l >= W) { l = W; r = W; }
                if (l == prevL && r == prevR && (openL >= 0 || openR >= 0))
                {
                    if (openL >= 0) { var x = list[openL]; x.Bottom = y + 1; list[openL] = x; }
                    if (openR >= 0) { var x = list[openR]; x.Bottom = y + 1; list[openR] = x; }
                    continue;
                }
                openL = openR = -1;
                if (l > 0) { list.Add(new RECT { Left = w.Left, Top = y, Right = w.Left + l, Bottom = y + 1 }); openL = list.Count - 1; }
                if (r < W) { list.Add(new RECT { Left = w.Left + r, Top = y, Right = w.Right, Bottom = y + 1 }); openR = list.Count - 1; }
                prevL = l; prevR = r;
            }
            return list;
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
            CheckFullscreen(); // rede de segurança: janela em tela cheia fechada sem trocar a janela ativa
        }

        static void CheckTransparency()
        {
            bool on = TransparencyOn();
            if (on == _transparency) return;
            _transparency = on;
            if (UsesWallpaper)
            {
                LoadBackdrops(false);
                Schedule();
            }
        }

        internal static void OnSettingChange(int wParam, string area)
        {
            if (wParam == 0x14 /*SPI_SETDESKWALLPAPER*/) { if (UsesWallpaper) { _wallSoon.Stop(); _wallSoon.Start(); } return; }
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
            if (UsesWallpaper) { _wallSoon.Stop(); _wallSoon.Start(); }
        }

        internal static void OnExplorerRestart()
        {
            AppBars.RemoveAll(); // o Explorer novo não conhece as reservas antigas
            Schedule(true);
            Unhook(); Hook();
        }

        /// <summary>"Efeitos de transparência" ligado nas configurações do Windows.</summary>
        static bool TransparencyOn()
        {
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return !(k?.GetValue("EnableTransparency") is int v && v == 0);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return true; }
        }

        static bool SystemLight()
        {
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return k?.GetValue("SystemUsesLightTheme") is int v && v == 1;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }

        // ---------------- Mica ----------------

        /// <summary>Lê o papel de parede de cada monitor e monta o fundo desfocado fora da tela do Utilo; só refaz se mudou.</summary>
        static void LoadBackdrops(bool force)
        {
            bool sharp = Settings.Current.Style == "transparente";
            // tela bloqueada ou apagada: não fotografa agora; PausaMudou carrega na volta
            if (sharp && _escuro) { _wallKey = null; return; }
            var captura = _captura;
            if (captura == null) return;
            var infos = Wallpaper.Current();
            var mons = Monitors();
            var plan = mons.Select(m => (m.Key, info: infos.TryGetValue(m.Key, out var i) ? i : Wallpaper.Fallback(), w: m.Full.Width, h: m.Full.Height, full: m.Full)).ToList();
            string key = (sharp ? "nitido;" : "") + string.Join(";", plan.Select(p => p.Key + "=" + p.info.Key));
            if (!force && key == _wallKey) return;
            _wallKey = key;
            if (!force) _vazias = 0;
            int gen = ++_wallGen;
            // fora da tela do Utilo, na linha de fundo da moldura
            captura.Rodar(() =>
            {
                var built = new Dictionary<string, Backdrop>();
                var photos = new Dictionary<string, Photo>();
                // papel de parede animado: fotografa a camada dele, uma vez para todos os monitores
                Dictionary<string, Photo> vivas = null;
                if (sharp)
                    try { vivas = captura.Fotografar(plan.Select(p => (p.Key, p.full)).ToList()); }
                    catch (Exception ex) { Shell.Log("papel de parede animado: " + ex.Message); }
                foreach (var p in plan)
                {
                    try
                    {
                        // sem foto da camada, vale o arquivo do Windows
                        if (sharp) photos[p.Key] = vivas != null && vivas.TryGetValue(p.Key, out var viva) ? viva : captura.DoArquivo(p.Key, p.info, p.w, p.h);
                        else built[p.Key] = Backdrop.Build(p.info, p.w, p.h);
                    }
                    catch (Exception ex) { Shell.Log("fundo: " + ex.Message); }
                }
                _ui?.BeginInvoke(new Action(() =>
                {
                    if (gen != _wallGen || !_running) return;
                    bool live = photos.Values.Any(x => x != null && x.Live);
                    bool same = Iguais(photos);
                    if (live) _vazias = 0;
                    else if (sharp && captura.HaCamada && ++_vazias <= 5)
                    {
                        // o programa está aberto mas ainda não desenhou (logo depois do desbloqueio, por exemplo): tenta de
                        // novo daqui a pouco e, se já havia uma foto boa, fica com ela até lá
                        Proxima(false);
                        if (_wasLive) return;
                    }
                    if (live && !_wasLive) Shell.Log("papel de parede animado: cantos tirados da tela");
                    _wasLive = live;
                    _backs = built;
                    _photos = photos;
                    // animado: confere de novo daqui a pouco (só redesenha se os cantos mudaram)
                    if (live && sharp) Proxima(!same); else if (_vazias is 0 or > 5) { _liveTimer.Stop(); captura.Aliviar(); }
                    if (UsesWallpaper && !same) Schedule();
                }));
            });
        }

        /// <summary>As mesmas fotos que já estão na moldura (nada para redesenhar)?</summary>
        static bool Iguais(Dictionary<string, Photo> photos) => photos.Count > 0 && photos.Count == _photos.Count && photos.All(x =>
            _photos.TryGetValue(x.Key, out var o) && o != null && x.Value != null
            && (ReferenceEquals(o, x.Value) || (o.Live && x.Value.Live && o.Hash == x.Value.Hash)));

        /// <summary>Marca a próxima conferência do papel animado: 3 s se os cantos mudaram, dobrando até 12 s enquanto não mudam.</summary>
        static void Proxima(bool mudou)
        {
            _liveTimer.Stop();
            var dobro = _liveTimer.Interval * 2;
            _liveTimer.Interval = mudou ? LiveMin : dobro < LiveMax ? dobro : LiveMax;
            if (!Pausa.Ativa) _liveTimer.Start(); else _captura?.Aliviar();
        }

        /// <summary>
        /// Conferência periódica do papel animado: só a foto da camada, na linha de fundo. A lista de papéis de parede do
        /// Windows (COM) e o arquivo só são lidos de novo se a camada animada sumiu.
        /// </summary>
        static void TirarAoVivo()
        {
            var captura = _captura;
            if (captura == null || _fotografando) return; // a anterior ainda não voltou: quem marca a próxima é ela
            var mons = Monitors().Select(m => (m.Key, m.Full)).ToList();
            int gen = _wallGen;
            _fotografando = true;
            captura.Rodar(() =>
            {
                Dictionary<string, Photo> fotos = null;
                try { fotos = captura.Fotografar(mons); }
                catch (Exception ex) { Shell.Log("papel de parede animado: " + ex.Message); }
                _ui?.BeginInvoke(new Action(() =>
                {
                    if (captura != _captura) return; // a moldura foi desligada (ou religada) no meio
                    _fotografando = false;
                    if (gen != _wallGen || !_running || Settings.Current.Style != "transparente") return; // uma leitura completa tomou o lugar
                    if (fotos == null || mons.Any(m => !fotos.ContainsKey(m.Key))) { LoadBackdrops(true); return; }
                    bool same = Iguais(fotos);
                    if (!same) { _photos = fotos; Schedule(); }
                    Proxima(!same);
                }));
            });
        }

        /// <summary>Bloqueou, a tela apagou, foi para a bateria, ou o contrário de cada um.</summary>
        static void PausaMudou()
        {
            if (!_running) return;
            bool antes = _pausada, antesEscuro = _escuro;
            _pausada = Pausa.Ativa; _escuro = Pausa.Escuro;
            if (_pausada) { _liveTimer.Stop(); _captura?.Aliviar(); }
            // voltou a dar para ver a tela, ou voltou para a tomada: uma leitura nova, que religa a conferência se for o caso
            if (!_escuro && (antesEscuro || (antes && !_pausada)) && Settings.Current.Style == "transparente")
            {
                _liveTimer.Interval = LiveMin;
                _vazias = 0;
                LoadBackdrops(true);
            }
        }

        internal static Backdrop BackdropOf(string monKey) => _backs.TryGetValue(monKey, out var b) ? b : null;
        internal static Photo PhotoOf(string monKey) => _photos.TryGetValue(monKey, out var p) ? p : null;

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
            if (ev == EVENT_SYSTEM_FOREGROUND) { WatchForegroundMoves(); TravaMouse.Conferir(); } // o Windows solta o mouse a cada troca
            if (!_fs.IsEnabled) _fs.Start();
        }

        static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "CEF-OSC-WIDGET", "NVIDIA GeForce Overlay",
            // telas do próprio Windows que cobrem o monitor sem ser tela cheia: as prévias de um grupo da barra de tarefas,
            // a Visão de Tarefas, o Alt+Tab e a bandeja de ícones escondidos
            "XamlExplorerHostIslandWindow", "TaskListThumbnailWnd", "MultitaskingViewFrame", "ForegroundStaging",
            "TopLevelWindowForOverflowXamlIsland", "Shell_InputSwitchTopLevelWindow",
        };

        /// <summary>
        /// Em cada monitor, a primeira janela de verdade (de cima para baixo) que cobre o meio dele decide: se ela ocupa
        /// o monitor inteiro e não é uma janela maximizada comum, é tela cheia (F11, jogo, vídeo) e a moldura sai dali.
        /// </summary>
        static void CheckFullscreen()
        {
            if (!_running || _mons.Count == 0) return;
            var ours = new HashSet<IntPtr>(_mons.SelectMany(m => m.Pieces).Select(p => p.Handle));
            var undecided = _mons.ToDictionary(m => m, m => (bool?)null);
            int left = _mons.Count;
            uint me = (uint)Environment.ProcessId;

            // 1º a janela ativa: se ela ocupa o monitor inteiro (F11, vídeo, jogo), a moldura sai dali, não importa o que
            // estiver por cima (barras flutuantes, sobreposições invisíveis de outros programas)
            var fg = GetAncestor(GetForegroundWindow(), 2 /*GA_ROOT*/);
            // as telas do próprio Utilo (a Tela de Descanso, por exemplo) nunca escondem a moldura
            uint fgPid = 0;
            if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out fgPid);
            if (fg != IntPtr.Zero && fgPid != me && !ours.Contains(fg) && IsWindowVisible(fg) && !IsIconic(fg) && GetWindowRect(fg, out var fr))
            {
                var fm = _mons.FirstOrDefault(m => Inside(m.Full, (fr.Left + fr.Right) / 2, (fr.Top + fr.Bottom) / 2));
                if (fm != null && !Ignored.Contains(ClassOf(fg)))
                {
                    bool busy = SHQueryUserNotificationState(out int qs) == 0 && (qs == 2 /*QUNS_BUSY*/ || qs == 3 /*QUNS_RUNNING_D3D_FULL_SCREEN*/);
                    if (FullscreenOn(fg, fr, fm.Full) || (busy && Covers(fr, fm.Full, 8))) { undecided[fm] = true; left--; }
                }
            }

            EnumWindows((h, _) =>
            {
                if (ours.Contains(h) || !IsWindowVisible(h) || IsIconic(h) || Cloaked(h)) return true;
                int ex = GetWindowLong(h, GWL_EXSTYLE);
                if ((ex & WS_EX_TRANSPARENT) != 0) return true; // camadas que deixam o clique passar (sobreposições de jogo, outras molduras)
                if ((ex & WS_EX_LAYERED) != 0 && (ex & WS_EX_TOOLWINDOW) != 0) return true; // sobreposições flutuantes
                GetWindowThreadProcessId(h, out uint pid);
                if (pid == me) return true; // as telas do próprio Utilo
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
                    undecided[m] = FullscreenOn(h, r, m.Full);
                    left--;
                }
                return left > 0;
            }, IntPtr.Zero);

            foreach (var m in _mons)
            {
                bool fs = undecided[m] == true;
                if (fs == m.FullscreenHidden) continue;
                m.FullscreenHidden = fs;
                foreach (var p in m.Pieces) p.Place(_topmost, _owner, !fs);
            }
            CheckCorners();
            TravaMouse.Conferir();
        }

        // ---------------- cantos do Transparente ----------------

        /// <summary>
        /// O papel de parede do Transparente só é pintado num canto quando há uma janela ali para arredondar (só acontece
        /// com "por cima das janelas"). Sem janela, o canto fica vazio (alfa 0): o papel de parede de verdade aparece
        /// sozinho e o que estiver entre os dois, como a neve do Clima na Tela, continua à vista.
        /// </summary>
        static void CheckCorners()
        {
            var c = Settings.Current;
            bool pinta = c.Style == "transparente" && c.OverWindows;
            foreach (var m in _mons)
            {
                if (m.FullscreenHidden) continue;
                int cantos = pinta ? CantosComJanela(m, c) : 0;
                if (cantos == m.Cantos) continue;
                m.Cantos = cantos;
                Layout(m, c);
            }
        }

        static int CantosComJanela(Mon m, Config c)
        {
            var e = c.Edges(m.Scale);
            int l = m.Work.Left + e.left, t = m.Work.Top + e.top, r = m.Work.Right - e.right - 1, b = m.Work.Bottom - e.bottom - 1;
            var pontos = new (int x, int y)[] { (l, t), (r, t), (l, b), (r, b) }; // a ordem dos bits de Shape.Canto
            int falta = 15, cantos = 0;
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h) || IsIconic(h) || Cloaked(h)) return true;
                int ex = GetWindowLong(h, GWL_EXSTYLE);
                var cls = ClassOf(h);
                // a camada de trás do Clima na Tela (não é "sempre por cima") na frente da janela de baixo: a neve está
                // sobre ela, então o canto não é pintado
                bool neve = (ex & WS_EX_TOPMOST) == 0 && cls.StartsWith("Utilo.Clima.", StringComparison.Ordinal);
                if (!neve)
                {
                    if (cls is "Progman" or "WorkerW") return false; // chegou no fundo
                    if ((ex & (WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW)) != 0 || Ignored.Contains(cls)) return true;
                }
                // o retângulo visível, sem as bordas invisíveis de redimensionar
                if (DwmGetWindowAttribute(h, 9 /*EXTENDED_FRAME_BOUNDS*/, out RECT w, Marshal.SizeOf<RECT>()) != 0 && !GetWindowRect(h, out w)) return true;
                for (int i = 0; i < 4; i++)
                {
                    if ((falta & (1 << i)) == 0 || !Inside(w, pontos[i].x, pontos[i].y)) continue;
                    falta &= ~(1 << i);
                    if (!neve) cantos |= 1 << i;
                }
                return falta != 0;
            }, IntPtr.Zero);
            return cantos;
        }

        static bool Inside(RECT r, int x, int y) => x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom;
        static bool Covers(RECT w, RECT m, int slack = 0) =>
            w.Left <= m.Left + slack && w.Top <= m.Top + slack && w.Right >= m.Right - slack && w.Bottom >= m.Bottom - slack;

        /// <summary>Ocupa o monitor inteiro e não é uma janela maximizada comum (com barra de título).</summary>
        static bool FullscreenOn(IntPtr h, RECT r, RECT mon)
        {
            if (!Covers(r, mon)) return false;
            bool plainMax = IsZoomed(h) && (GetWindowLong(h, GWL_STYLE) & WS_CAPTION) == WS_CAPTION;
            return !plainMax;
        }

        /// <summary>A cada meio segundo: a janela ativa mudou de tamanho, de estilo ou de lugar? (o F11 nem sempre avisa)</summary>
        static void PollForeground()
        {
            if (!_running) return;
            var fg = GetForegroundWindow();
            GetWindowRect(fg, out var r);
            string sig = (long)fg + "|" + r + "|" + GetWindowLong(fg, GWL_STYLE);
            if (sig == _fgSig) return;
            _fgSig = sig;
            CheckFullscreen();
        }

        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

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
                        try { if (m.LParam != IntPtr.Zero) area = Marshal.PtrToStringUni(m.LParam); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                        OnSettingChange((int)(long)m.WParam, area);
                        break;
                    case 0x007E: // WM_DISPLAYCHANGE
                        OnDisplayChange();
                        break;
                    case 0x02E0: // WM_DPICHANGED: não deixa o Windows redimensionar; refaz tudo na escala nova
                        Schedule();
                        m.Result = IntPtr.Zero;
                        return;
                    case 0x02B1: // WM_WTSSESSION_CHANGE
                    case 0x0218: // WM_POWERBROADCAST
                        bool mudou = Pausa.Mensagem(m.Msg, m.WParam, m.LParam);
                        TravaMouse.Conferir(); // bloqueou, apagou ou vai dormir: solta já, sem esperar a fila
                        if (mudou) _ui?.BeginInvoke(new Action(PausaMudou));
                        break;
                    default:
                        if (m.Msg == TaskbarCreated && TaskbarCreated != 0) OnExplorerRestart();
                        break;
                }
                base.WndProc(ref m);
            }
        }
    }
}
