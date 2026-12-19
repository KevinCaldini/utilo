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

        static void Fade(Window w, bool show, double ms, Action done)
        {
            var a = new DoubleAnimation(show ? 1 : 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn } };
            if (done != null) a.Completed += (_, __) => done();
            w.BeginAnimation(UIElement.OpacityProperty, a);
        }
    }

    /// <summary>
    /// A Mesa Limpa: uma janela por monitor cobrindo tudo, com o fundo escolhido (a tela de agora, o papel de parede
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

        public static void Mostrar(DateTime idleSince, bool preview)
        {
            if (Visivel) return;
            _closing = false; _preview = preview;
            var c = Settings.Current;
            var preset = Animacoes.Presets.TryGetValue(c.Animacao, out var p) ? p : Animacoes.Presets["fade"];
            var screens = System.Windows.Forms.Screen.AllScreens;
            // a tela de agora é fotografada antes de qualquer janela nossa aparecer
            var shots = new Dictionary<System.Windows.Forms.Screen, BitmapSource>();
            if (c.Fundo == "tela" || (c.Fundo == "papel" && Papel() == null) || (c.Fundo == "imagem" && !File.Exists(c.Imagem ?? "")) || (c.Fundo == "gif" && !File.Exists(c.Gif ?? "")))
                foreach (var s in screens) shots[s] = Foto(s.Bounds, c.Vidro);
            BitmapSource still = null;
            if (c.Fundo == "papel") still = Carregar(Papel(), 2560);
            else if (c.Fundo == "imagem") still = Carregar(c.Imagem, 2560);
            if (still != null && c.Vidro) still = Desfocar(still, 0.25, 14);

            foreach (var s in screens)
            {
                try
                {
                    var t = Montar(s, shots.TryGetValue(s, out var sh) ? sh : null, still, c, preset, idleSince);
                    _telas.Add(t);
                }
                catch (Exception ex) { Shell.Log("mesa (monitor): " + ex.Message); }
            }
            if (_telas.Count == 0) return;
            NativeM.GetCursorPos(out var cp);
            _mouse0 = new Point(cp.X, cp.Y);
            _shownAt = DateTime.UtcNow;
            foreach (var t in _telas)
            {
                t.Win.Opacity = 0;
                t.Win.Show();
                preset.Preparar(t.Content);
                preset.Animar(t.Win, t.Content, true, null);
            }
            // a principal recebe o teclado (para sair com qualquer tecla)
            var main = _telas.FirstOrDefault(t => t.Win.Tag is true) ?? _telas[0];
            main.Win.Activate();
            Shell.Log(preview ? "prévia" : "mostrando");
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
            foreach (var w in _ativos) { try { w.Parar(); } catch { } }
            _ativos.Clear();
            foreach (var t in _telas)
            {
                try { t.Gif?.Stop(); } catch { }
                try { t.Win.Content = null; t.Win.Close(); } catch { }
            }
            _telas.Clear();
            _closing = false;
            Fechou?.Invoke();
        }

        static Tela Montar(System.Windows.Forms.Screen s, BitmapSource shot, BitmapSource still, Config c, Animacoes.Preset preset, DateTime idleSince)
        {
            var b = s.Bounds;
            var win = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Black, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, Topmost = true, Title = "Mesa Limpa", WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -32000, Top = -32000, Width = 100, Height = 100, Cursor = Cursors.None, Tag = s.Primary,
            };
            var root = new Grid { ClipToBounds = true };
            var bg = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(bg, BitmapScalingMode.HighQuality);
            GifPlayer gif = null;
            if (shot != null) bg.Source = shot;
            else if (still != null) bg.Source = still;
            else if (c.Fundo == "gif") gif = GifPlayer.Play(c.Gif, bg, Math.Min(1920, b.Width));
            // vidro: desfoque forte e um véu branco quase transparente (as cores do fundo continuam aparecendo)
            if (c.Vidro && gif != null) bg.Effect = new BlurEffect { Radius = 48, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
            if (c.Vidro) { bg.Margin = new Thickness(-60); }
            root.Children.Add(bg);
            if (c.Vidro)
            {
                root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)) });
                root.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x14, 0, 0, 0), 90) });
            }
            if (s.Primary) root.Children.Add(Widgets(c, idleSince));

            win.Content = root;
            win.SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(win).Handle;
                long ex = NativeM.GetWindowLongPtr(h, -20).ToInt64();
                NativeM.SetWindowLongPtr(h, -20, new IntPtr(ex | 0x80 /*TOOLWINDOW*/));
                NativeM.SetWindowPos(h, new IntPtr(-1), b.Left, b.Top, b.Width, b.Height, 0x0040);
                HwndSource.FromHwnd(h)?.AddHook((IntPtr hh, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x0046 /*WM_WINDOWPOSCHANGING*/)
                    {
                        var wp = Marshal.PtrToStructure<NativeM.WINDOWPOS>(l);
                        wp.x = b.Left; wp.y = b.Top; wp.cx = b.Width; wp.cy = b.Height; wp.flags &= ~0x3u;
                        Marshal.StructureToPtr(wp, l, false);
                    }
                    return IntPtr.Zero;
                });
            };
            win.PreviewKeyDown += (_, e) => { e.Handled = true; Sair(); };
            win.PreviewMouseDown += (_, e) => { e.Handled = true; Sair(); };
            win.MouseMove += (_, __) =>
            {
                NativeM.GetCursorPos(out var p);
                if (Math.Abs(p.X - _mouse0.X) > 10 || Math.Abs(p.Y - _mouse0.Y) > 10) Sair();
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

        /// <summary>Os widgets ligados, na ordem, divididos entre o lado esquerdo e o direito.</summary>
        static FrameworkElement Widgets(Config c, DateTime idleSince)
        {
            var g = new Grid { Margin = new Thickness(72, 64, 72, 72) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left };
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(right, 1);
            g.Children.Add(left); g.Children.Add(right);
            foreach (var cfg in c.Widgets.Where(w => w.Ligado).OrderBy(w => w.Ordem))
            {
                var w = WidgetRegistry.Find(cfg.Id);
                if (w == null) continue;
                try
                {
                    var el = w.Criar(idleSince, _preview);
                    if (el == null) continue;
                    el.Margin = new Thickness(0, 0, 0, 18);
                    el.HorizontalAlignment = cfg.Lado == "direita" ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                    (cfg.Lado == "direita" ? right : left).Children.Add(el);
                    _ativos.Add(w);
                }
                catch (Exception ex) { Shell.Log("widget " + cfg.Id + ": " + ex.Message); }
            }
            return g;
        }

        // ---------------- fundos ----------------

        /// <summary>Foto do monitor agora. Com vidro, já sai desfocada e pequena (leve na memória e na placa).</summary>
        static BitmapSource Foto(System.Drawing.Rectangle r, bool blur)
        {
            try
            {
                using var bmp = new System.Drawing.Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size);
                var hb = bmp.GetHbitmap();
                BitmapSource src;
                try { src = Imaging.CreateBitmapSourceFromHBitmap(hb, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
                finally { NativeM.DeleteObject(hb); }
                if (!blur) { src.Freeze(); return src; }
                return Desfocar(src, 0.25, 14);
            }
            catch (Exception ex) { Shell.Log("foto da tela: " + ex.Message); return null; }
        }

        /// <summary>Desfoque feito uma vez, numa cópia reduzida (fica macio ao esticar e não pesa).</summary>
        static BitmapSource Desfocar(BitmapSource src, double k, double radius)
        {
            int w = Math.Max(8, (int)(src.PixelWidth * k)), h = Math.Max(8, (int)(src.PixelHeight * k));
            var img = new Image { Source = src, Width = w, Height = h, Stretch = Stretch.Fill, Effect = new BlurEffect { Radius = radius, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Quality } };
            // borda extra para o desfoque não escurecer os cantos
            var host = new Grid { Width = w, Height = h, ClipToBounds = true };
            img.Margin = new Thickness(-radius * 2); img.Width = w + radius * 4; img.Height = h + radius * 4;
            host.Children.Add(img);
            host.Measure(new Size(w, h)); host.Arrange(new Rect(0, 0, w, h));
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(host);
            rtb.Freeze();
            return rtb;
        }

        static BitmapSource Carregar(string path, int maxW)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.UriSource = new Uri(path);
                bi.CacheOption = BitmapCacheOption.OnLoad; // lê tudo e solta o arquivo
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bi.DecodePixelWidth = maxW;
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch (Exception ex) { Shell.Log("imagem de fundo: " + ex.Message); return null; }
        }

        /// <summary>O papel de parede que está no Windows agora (null se for cor sólida ou não existir).</summary>
        public static string Papel()
        {
            var sb = new StringBuilder(520);
            if (!NativeM.SystemParametersInfo(0x0073 /*SPI_GETDESKWALLPAPER*/, sb.Capacity, sb, 0)) return null;
            var p = sb.ToString();
            return !string.IsNullOrEmpty(p) && File.Exists(p) ? p : null;
        }
    }

    static class NativeM
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }
        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize, dwTime; }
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
