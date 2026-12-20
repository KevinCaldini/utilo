using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>Animações de entrada e saída. Cada uma recebe o conteúdo da tela e anima de 0 a 1 (ou de volta).</summary>
    static class Animacoes
    {
        public sealed class Preset
        {
            public string Nome;
            public TimeSpan Entrada, Saida;
            /// <summary>Prepara o conteúdo (transformações) antes de animar.</summary>
            public Action<FrameworkElement> Preparar;
            /// <summary>Anima o conteúdo até "mostrar" (true) ou "esconder" (false); chama done no fim.</summary>
            public Action<Window, FrameworkElement, bool, Action> Animar;
        }

        public static readonly Dictionary<string, Preset> Presets = new()
        {
            ["fade"] = new Preset
            {
                Nome = "Fade suave", Entrada = TimeSpan.FromMilliseconds(400), Saida = TimeSpan.FromMilliseconds(320),
                Preparar = _ => { },
                Animar = (w, c, show, done) => Fade(w, show, show ? 400 : 320, done),
            },
            ["aproximar"] = new Preset
            {
                Nome = "Aproximar", Entrada = TimeSpan.FromMilliseconds(420), Saida = TimeSpan.FromMilliseconds(320),
                Preparar = c => { c.RenderTransformOrigin = new Point(0.5, 0.5); c.RenderTransform = new ScaleTransform(1.06, 1.06); },
                Animar = (w, c, show, done) =>
                {
                    var st = (ScaleTransform)c.RenderTransform;
                    var e = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn };
                    var d = TimeSpan.FromMilliseconds(show ? 420 : 320);
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(show ? 1 : 1.06, d) { EasingFunction = e });
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(show ? 1 : 1.06, d) { EasingFunction = e });
                    Fade(w, show, show ? 420 : 320, done);
                },
            },
        };

        static void Fade(Window w, bool show, double ms, Action done) => Alfa.Animar(w, show, ms, done);
    }

    /// <summary>
    /// Opacidade da janela inteira feita pelo DWM (camada com opacidade fixa, trocada a cada quadro da tela): a
    /// placa de vídeo só mistura a imagem pronta, sem o WPF redesenhar nem copiar a tela cheia a cada quadro.
    /// </summary>
    static class Alfa
    {
        static readonly Dictionary<Window, double> _atual = new();
        static readonly Dictionary<Window, EventHandler> _rodando = new();

        public static void Definir(Window w, double a)
        {
            a = Math.Clamp(a, 0, 1);
            _atual[w] = a;
            var h = new WindowInteropHelper(w).Handle;
            if (h != IntPtr.Zero) NativeM.SetLayeredWindowAttributes(h, 0, (byte)Math.Round(a * 255), 2 /*LWA_ALPHA*/);
        }

        public static void Esquecer(Window w)
        {
            if (_rodando.Remove(w, out var t)) CompositionTarget.Rendering -= t;
            _atual.Remove(w);
        }

        public static void Animar(Window w, bool show, double ms, Action done)
        {
            if (_rodando.Remove(w, out var old)) CompositionTarget.Rendering -= old;
            double from = _atual.TryGetValue(w, out var a) ? a : (show ? 0 : 1), to = show ? 1 : 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            EventHandler tick = null;
            tick = (_, __) =>
            {
                double t = Math.Min(1, clock.Elapsed.TotalMilliseconds / ms);
                double e = show ? 1 - Math.Pow(1 - t, 3) : t * t * t;
                Definir(w, from + (to - from) * e);
                if (t < 1) return;
                CompositionTarget.Rendering -= tick;
                _rodando.Remove(w);
                done?.Invoke();
            };
            _rodando[w] = tick;
            CompositionTarget.Rendering += tick;
        }
    }

    /// <summary>
    /// A Tela de Descanso: uma janela por monitor cobrindo tudo, com o fundo escolhido (a tela de agora, o papel de parede
    /// atual, uma imagem ou um GIF), o vidro fosco quase transparente por cima e os widgets no monitor principal.
    /// Some com qualquer tecla, clique ou movimento de mouse de verdade. Ao sumir, solta tudo (janelas, imagens, GIF).
    /// </summary>
    static class Mesa
    {
        sealed class Tela
        {
            public Window Win;
            public FrameworkElement Content;
            public GifPlayer Gif;
        }

        static readonly List<Tela> _telas = new();
        static readonly List<IMesaWidget> _ativos = new();
        static bool _closing, _preview;
        static Point _mouse0;
        static DateTime _shownAt;
        public static bool Visivel => _telas.Count > 0;
        public static event Action Fechou;

        /// <summary>Mostra (ou esconde, se já estiver na tela). idleSince: para o Timer.</summary>
        public static void Alternar(DateTime? idleSince = null, bool preview = false)
        {
            if (Visivel) { Esconder(); return; }
            Mostrar(idleSince ?? DateTime.Now, preview);
        }

        static bool _abrindo;

        /// <summary>
        /// Prepara o fundo numa linha separada (foto, arquivo, desfoque) e só então cria as janelas, invisíveis;
        /// quando a placa de vídeo já desenhou o primeiro quadro, a entrada começa: sem tranco no início.
        /// </summary>
        public static async void Mostrar(DateTime idleSince, bool preview)
        {
            if (Visivel || _abrindo) return;
            _abrindo = true;
            try
            {
                _closing = false; _preview = preview;
                var c = Settings.Current;
                var preset = Animacoes.Presets.TryGetValue(c.Animacao, out var p) ? p : Animacoes.Presets["fade"];
                Fundos.Pronto fundos;
                try { fundos = await Fundos.Preparar(c); }
                catch (Exception ex) { Shell.Log("fundo: " + ex.Message); fundos = new Fundos.Pronto(); }
                if (Visivel) return;

                foreach (var s in System.Windows.Forms.Screen.AllScreens)
                {
                    try
                    {
                        fundos.PorTela.TryGetValue(Fundos.Id(s), out var img);
                        _telas.Add(Montar(s, img, c, preset, idleSince));
                    }
                    catch (Exception ex) { Shell.Log("mesa (monitor): " + ex.Message); }
                }
                if (_telas.Count == 0) return;
                NativeM.GetCursorPos(out var cp);
                _mouse0 = new Point(cp.X, cp.Y);
                int faltam = _telas.Count;
                bool comecou = false;
                void Comecar()
                {
                    if (comecou || _closing) return;
                    comecou = true;
                    _shownAt = DateTime.UtcNow;
                    foreach (var t in _telas) preset.Animar(t.Win, t.Content, true, null);
                }
                foreach (var t in _telas)
                {
                    preset.Preparar(t.Content);
                    t.Win.ContentRendered += (_, __) => { if (--faltam == 0) t.Win.Dispatcher.BeginInvoke(new Action(Comecar), DispatcherPriority.Render); };
                    t.Win.Show();
                }
                _shownAt = DateTime.UtcNow;
                // garantia: se algum monitor demorar a desenhar, começa assim mesmo
                var guard = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                guard.Tick += (_, __) => { guard.Stop(); Comecar(); };
                guard.Start();
                // a principal recebe o teclado (para sair pelo teclado)
                var main = _telas.FirstOrDefault(t => t.Win.Tag is true) ?? _telas[0];
                main.Win.Activate();
                Shell.Log(preview ? "prévia" : "mostrando");
            }
            finally { _abrindo = false; }
        }

        public static void Esconder()
        {
            if (!Visivel || _closing) return;
            _closing = true;
            var preset = Animacoes.Presets.TryGetValue(Settings.Current.Animacao, out var p) ? p : Animacoes.Presets["fade"];
            int left = _telas.Count;
            foreach (var t in _telas.ToList())
                preset.Animar(t.Win, t.Content, false, () => { if (--left == 0) Soltar(); });
            // garantia: se alguma animação não terminar, solta mesmo assim
            var guard = new DispatcherTimer { Interval = preset.Saida + TimeSpan.FromMilliseconds(400) };
            guard.Tick += (_, __) => { guard.Stop(); Soltar(); };
            guard.Start();
        }

        static void Soltar()
        {
            if (_telas.Count == 0) return;
            foreach (var w in _ativos) { try { w.Parar(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
            _ativos.Clear();
            foreach (var t in _telas)
            {
                try { t.Gif?.Stop(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                try { Alfa.Esquecer(t.Win); t.Win.Content = null; t.Win.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            _telas.Clear();
            _closing = false;
            Fechou?.Invoke();
            // a Moldura de Tela (se ligada) volta para a frente
            try { (AppDomain.CurrentDomain.GetData("Utilo.Moldura.Reafirmar") as Action)?.Invoke(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            // as imagens grandes do fundo foram soltas: a memória volta ao Windows
            var aliviar = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            aliviar.Tick += (_, __) => { aliviar.Stop(); try { (AppDomain.CurrentDomain.GetData("Utilo.Aliviar") as Action)?.Invoke(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } };
            aliviar.Start();
        }

        static Tela Montar(System.Windows.Forms.Screen s, BitmapSource pronto, Config c, Animacoes.Preset preset, DateTime idleSince)
        {
            var b = s.Bounds;
            var win = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = false, Background = Brushes.Black, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, Topmost = true, Title = "Tela de Descanso", WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -32000, Top = -32000, Width = 100, Height = 100, Cursor = Cursors.None, Tag = s.Primary,
            };
            var root = new Grid { ClipToBounds = true };
            var bg = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(bg, BitmapScalingMode.HighQuality);
            GifPlayer gif = null;
            if (pronto != null) bg.Source = pronto;
            else if (c.Fundo == "gif") gif = GifPlayer.Play(c.Gif, bg, Math.Min(1920, b.Width));
            // vidro: desfoque forte e um véu branco quase transparente (as cores do fundo continuam aparecendo)
            if (c.Vidro && gif != null) bg.Effect = new BlurEffect { Radius = 48, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
            if (c.Vidro) { bg.Margin = new Thickness(-60); RenderOptions.SetBitmapScalingMode(bg, BitmapScalingMode.Linear); }
            root.Children.Add(bg);
            if (c.Vidro)
            {
                // vidro: um véu branco bem leve (menos lavado que antes)
                root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)) });
            }
            // calma: um escurecido leve no todo e uma vinheta suave nas bordas (o texto lê melhor em papéis claros)
            root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x1A, 0, 0, 0)) });
            var vin = new RadialGradientBrush { GradientOrigin = new Point(0.5, 0.45), Center = new Point(0.5, 0.45), RadiusX = 0.75, RadiusY = 0.8 };
            vin.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.45));
            vin.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, 0, 0, 0), 0.8));
            vin.GradientStops.Add(new GradientStop(Color.FromArgb(0x5A, 0, 0, 0), 1));
            vin.Freeze();
            root.Children.Add(new Border { Background = vin });
            if (s.Primary) root.Children.Add(Widgets(c, idleSince));

            win.Content = root;
            win.SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(win).Handle;
                // começa invisível (opacidade 0 pelo DWM); o WPF tiraria a camada, então a mensagem é interceptada
                HwndSource.FromHwnd(h)?.AddHook((IntPtr hh, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x007C /*WM_STYLECHANGING*/ && w.ToInt32() == -20)
                    {
                        var ss = Marshal.PtrToStructure<NativeM.STYLESTRUCT>(l);
                        ss.New |= 0x80000 | 0x80; // LAYERED | TOOLWINDOW
                        Marshal.StructureToPtr(ss, l, false);
                        handled = true;
                    }
                    else if (msg == 0x0046 /*WM_WINDOWPOSCHANGING*/)
                    {
                        var wp = Marshal.PtrToStructure<NativeM.WINDOWPOS>(l);
                        wp.x = b.Left; wp.y = b.Top; wp.cx = b.Width; wp.cy = b.Height; wp.flags &= ~0x3u;
                        Marshal.StructureToPtr(wp, l, false);
                    }
                    return IntPtr.Zero;
                });
                long ex = NativeM.GetWindowLongPtr(h, -20).ToInt64();
                NativeM.SetWindowLongPtr(h, -20, new IntPtr(ex | 0x80 /*TOOLWINDOW*/ | 0x80000 /*LAYERED*/));
                Alfa.Definir(win, 0);
                int v = 1; NativeM.DwmSetWindowAttribute(h, 3 /*TRANSITIONS_FORCEDISABLED*/, ref v, 4);
                NativeM.SetWindowPos(h, new IntPtr(-1), b.Left, b.Top, b.Width, b.Height, 0x0040);
            };
            // sair: Esc sempre; no modo "mexer o mouse", qualquer tecla e o mouse andando; no modo "clicar", só o clique
            win.PreviewKeyDown += (_, e) => { e.Handled = true; if (e.Key == Key.Escape || c.Saida == "mouse") Sair(); };
            win.PreviewMouseDown += (_, e) => { e.Handled = true; Sair(); };
            win.MouseMove += (_, __) =>
            {
                if (c.Saida != "mouse") return;
                NativeM.GetCursorPos(out var p);
                if (Math.Abs(p.X - _mouse0.X) > 12 || Math.Abs(p.Y - _mouse0.Y) > 12) Sair();
            };
            win.Deactivated += (_, __) => { if (win.Tag is true && !_closing && (DateTime.UtcNow - _shownAt).TotalMilliseconds > 600 && !_telas.Any(t => t.Win.IsActive)) Sair(); };
            return new Tela { Win = win, Content = root, Gif = gif };
        }

        /// <summary>Entrada e saída rápidas: ignora o que vem nos primeiros instantes (a própria tecla do atalho).</summary>
        static void Sair()
        {
            if ((DateTime.UtcNow - _shownAt).TotalMilliseconds < 450) return;
            Esconder();
        }

        /// <summary>
        /// Os widgets ligados, na ordem: três colunas (esquerda, centro, direita), todas na mesma altura escolhida
        /// (topo, meio ou embaixo). Vários no mesmo lugar ficam um embaixo do outro, com o mesmo espaço.
        /// </summary>
        static FrameworkElement Widgets(Config c, DateTime idleSince)
        {
            var g = new Grid { Margin = new Thickness(72, 64, 72, 72) };
            for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
            var va = c.WidgetsVertical switch { "topo" => VerticalAlignment.Top, "meio" => VerticalAlignment.Center, _ => VerticalAlignment.Bottom };
            var cols = new[]
            {
                new StackPanel { VerticalAlignment = va, HorizontalAlignment = HorizontalAlignment.Left },
                new StackPanel { VerticalAlignment = va, HorizontalAlignment = HorizontalAlignment.Center },
                new StackPanel { VerticalAlignment = va, HorizontalAlignment = HorizontalAlignment.Right },
            };
            for (int i = 0; i < 3; i++) { Grid.SetColumn(cols[i], i); g.Children.Add(cols[i]); }
            foreach (var cfg in c.Widgets.Where(w => w.Ligado).OrderBy(w => w.Ordem))
            {
                var w = WidgetRegistry.Find(cfg.Id);
                if (w == null) continue;
                try
                {
                    var el = w.Criar(idleSince, _preview);
                    if (el == null) continue;
                    int k = cfg.Lado switch { "direita" => 2, "centro" => 1, _ => 0 };
                    var col = cols[k];
                    el.Margin = new Thickness(0, col.Children.Count == 0 ? 0 : 18, 0, 0);
                    el.HorizontalAlignment = k switch { 2 => HorizontalAlignment.Right, 1 => HorizontalAlignment.Center, _ => HorizontalAlignment.Left };
                    col.Children.Add(el);
                    _ativos.Add(w);
                }
                catch (Exception ex) { Shell.Log("widget " + cfg.Id + ": " + ex.Message); }
            }
            return g;
        }

        /// <summary>O papel de parede do Windows agora (null se for cor sólida ou não existir).</summary>
        public static string Papel() => Fundos.PapelDoWindows();
    }

    static class NativeM
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }
        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize, dwTime; }
        [StructLayout(LayoutKind.Sequential)] public struct STYLESTRUCT { public int Old, New; }
        [StructLayout(LayoutKind.Sequential)] public struct MARGINS { public int Left, Right, Top, Bottom; }
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO li);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint action, int param, StringBuilder sb, uint ini);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, int mods, int vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
    }
}
