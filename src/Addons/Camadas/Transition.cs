using System;
using System.Collections.Generic;
using System.Windows.Media.Effects;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.Camadas
{
    /// <summary>
    /// Animação da troca de camada, só nos ícones: o papel de parede (mesmo animado) e o resto da tela seguem ao vivo.
    /// Nada é fotografado. Os ícones da camada atual são redesenhados numa janela transparente por cima, exatamente
    /// onde estão (nome, posição e imagem lidos da lista do Explorer), e a lista de verdade se esconde por um instante.
    /// A pasta troca, as posições guardadas voltam, os ícones novos são redesenhados também, e só as duas camadas de
    /// ícones se mexem: profundidade, vertical ou horizontal (avançar sai para a esquerda, como na Arca).
    /// No fim a lista de verdade aparece de novo e a janela some.
    /// </summary>
    public static class Transition
    {
        static bool _running;
        static readonly Dictionary<string, BitmapSource> Cache = new(StringComparer.OrdinalIgnoreCase);

        public static void Run(Action apply, Action<Action> settle, string mode, bool forward)
        {
            if (_running) { apply(); settle(null); return; }
            _running = true;
            Window w = null;
            void Fail(string where, Exception ex)
            {
                Shell.Log(where + ": " + ex.Message);
                DesktopIcons.Show(true);
                try { w?.Close(); } catch { }
                _running = false;
            }
            try
            {
                var area = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
                var oldItems = DesktopIcons.Snapshot();
                var grid = new Grid { ClipToBounds = true, Background = Brushes.Transparent };
                w = new Window
                {
                    WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, ShowActivated = false,
                    Background = Brushes.Transparent, Content = grid, Left = -32000, Top = -32000, Width = 10, Height = 10, Title = "Camadas"
                };
                w.SourceInitialized += (_, __) => Glass(new WindowInteropHelper((Window)w).Handle);
                w.Show();
                var h = new WindowInteropHelper(w).Handle;
                SetWindowPos(h, new IntPtr(-1), area.Left, area.Top, area.Width, area.Height, 0x0010 | 0x0040);
                w.UpdateLayout();
                double k = VisualTreeHelper.GetDpi(w).DpiScaleX;
                var oldLayer = Layer(oldItems, area, k);
                grid.Children.Add(oldLayer);
                var win = w;
                // o desenho entra primeiro, a lista de verdade sai logo depois: a troca não aparece
                After(40, () =>
                {
                    try
                    {
                        DesktopIcons.Show(false);
                        apply();
                        settle(() =>
                        {
                            try
                            {
                                DesktopIcons.Show(false);
                                var newLayer = Layer(DesktopIcons.Snapshot(), area, k);
                                grid.Children.Insert(0, newLayer);
                                Animate(grid, oldLayer, newLayer, mode, forward, () =>
                                {
                                    DesktopIcons.Show(true);
                                    After(60, () => { try { win.Close(); } catch { } _running = false; });
                                });
                            }
                            catch (Exception ex) { Fail("animar", ex); }
                        });
                    }
                    catch (Exception ex) { Fail("trocar", ex); }
                });
            }
            catch (Exception ex) { Fail("transição", ex); }
        }

        static void After(int ms, Action a)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (_, __) => { t.Stop(); a(); };
            t.Start();
        }

        /// <summary>Os ícones redesenhados: imagem do Explorer no lugar do ícone e o nome branco com sombra, como no Windows.</summary>
        static FrameworkElement Layer(List<DesktopIcons.Item> items, System.Drawing.Rectangle area, double k)
        {
            var paths = DesktopPaths();
            int iconPx = IconPx(k);
            var icons = new Canvas();
            var labels = new Canvas { Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Direction = 315, Opacity = 0.9, Color = Colors.Black, RenderingBias = RenderingBias.Performance } };
            var font = SystemFonts.IconFontFamily;
            double size = SystemFonts.IconFontSize;
            int found = 0;
            foreach (var it in items)
            {
                double side = iconPx / k;
                double lx = (it.Label.X - area.Left) / k, ly = (it.Label.Y - area.Top) / k, lw = it.Label.Width / k;
                // retângulo do ícone; se o Explorer não devolver um válido, o ícone vai centralizado em cima do nome
                double ix, iy, iw, ih;
                if (it.Icon.Width >= 16 && it.Icon.Height >= 16)
                {
                    ix = (it.Icon.X - area.Left) / k; iy = (it.Icon.Y - area.Top) / k; iw = it.Icon.Width / k; ih = it.Icon.Height / k;
                    side = Math.Min(side, Math.Max(iw, ih));
                }
                else { iw = ih = side + 8; ix = lx + lw / 2 - iw / 2; iy = ly - ih - 2; }
                var src = Find(paths, it.Name, iconPx);
                if (src != null)
                {
                    found++;
                    var img = new Image { Source = src, Width = side, Height = side, Stretch = Stretch.Uniform };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    Canvas.SetLeft(img, ix + (iw - side) / 2);
                    Canvas.SetTop(img, iy + (ih - side) / 2);
                    icons.Children.Add(img);
                }
                var tb = new TextBlock
                {
                    Text = it.Name, FontFamily = font, FontSize = size, Foreground = Brushes.White, TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                    Width = Math.Max(20, it.Label.Width / k), MaxHeight = Math.Ceiling(size * 1.34 * 2) + 1
                };
                Canvas.SetLeft(tb, (it.Label.X - area.Left) / k);
                Canvas.SetTop(tb, (it.Label.Y - area.Top) / k + 1);
                labels.Children.Add(tb);
            }
            if (found < items.Count) Shell.Log($"ícones redesenhados: {found} de {items.Count} com imagem");
            return new Grid { Children = { icons, labels } };
        }

        static BitmapSource Find(Dictionary<string, string> paths, string name, int px)
        {
            if (paths.TryGetValue(name, out var path) && Image(path, px) is BitmapSource b) return b;
            return null;
        }

        static BitmapSource Image(string path, int px)
        {
            var key = path + "|" + px;
            if (Cache.TryGetValue(key, out var b)) return b;
            b = ShellImage.Get(path, px);
            if (b == null && System.IO.File.Exists(path))
            {
                // reserva: o ícone associado do arquivo
                try
                {
                    using var ic = System.Drawing.Icon.ExtractAssociatedIcon(path);
                    if (ic != null) { b = Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); }
                }
                catch { }
            }
            if (Cache.Count > 400) Cache.Clear();
            if (b != null) Cache[key] = b;
            return b;
        }

        /// <summary>Tamanho dos ícones da Área de Trabalho (Exibir > ícones pequenos, médios ou grandes), em pixels.</summary>
        static int IconPx(double k)
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Bags\1\Desktop");
                if (key?.GetValue("IconSize") is int v && v >= 16 && v <= 256) return (int)Math.Round(v * k);
            }
            catch { }
            return (int)Math.Round(48 * k);
        }

        /// <summary>Nome que a Área de Trabalho mostra → caminho do item (arquivos, Lixeira e os ícones do sistema).</summary>
        static Dictionary<string, string> DesktopPaths()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // primeiro os arquivos das pastas (nome com e sem extensão), depois o que o Explorer mostra (Lixeira etc.)
            foreach (var dir in new[] { Desktop.Current(), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) })
            {
                try
                {
                    if (string.IsNullOrEmpty(dir) || !System.IO.Directory.Exists(dir)) continue;
                    foreach (var f in System.IO.Directory.EnumerateFileSystemEntries(dir))
                    {
                        var fn = System.IO.Path.GetFileName(f);
                        if (fn.StartsWith(".") || fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        map.TryAdd(fn, f);
                        map.TryAdd(System.IO.Path.GetFileNameWithoutExtension(f), f);
                    }
                }
                catch { }
            }
            try
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                dynamic items = sh.NameSpace(0).Items();
                int n = items.Count;
                for (int i = 0; i < n; i++)
                {
                    dynamic it = items.Item(i);
                    string name = it.Name, path = it.Path;
                    if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(path)) map[name] = path; // o nome que o Explorer mostra vale mais
                }
            }
            catch (Exception ex) { Shell.Log("itens da área de trabalho: " + ex.Message); }
            return map;
        }

        /// <summary>Janela sem moldura e transparente pelo próprio Windows (sem o modo de camadas, que pesa em tela cheia).</summary>
        static void Glass(IntPtr h)
        {
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x08000000 | 0x20); // ferramenta, sem foco, deixa o clique passar
            var src = HwndSource.FromHwnd(h);
            if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
            var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
            DwmExtendFrameIntoClientArea(h, ref m);
            int v = 1; DwmSetWindowAttribute(h, 33, ref v, 4);           // sem cantos arredondados
            int none = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(h, 34, ref none, 4); // sem borda
            int nob = 1; DwmSetWindowAttribute(h, 38, ref nob, 4);       // sem Mica/Acrílico
        }

        static void Animate(Grid host, FrameworkElement oldImg, FrameworkElement newImg, string mode, bool forward, Action done)
        {
            var dur = TimeSpan.FromMilliseconds(mode == "z" ? 300 : 340);
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            double W = host.ActualWidth, H = host.ActualHeight;
            var to = new TransformGroup(); var ts = new ScaleTransform(1, 1, W / 2, H / 2); var tt = new TranslateTransform(); to.Children.Add(ts); to.Children.Add(tt);
            var tn = new TransformGroup(); var ns = new ScaleTransform(1, 1, W / 2, H / 2); var nt = new TranslateTransform(); tn.Children.Add(ns); tn.Children.Add(nt);
            oldImg.RenderTransform = to; newImg.RenderTransform = tn;
            var last = new DoubleAnimation(1, dur) { EasingFunction = ease };
            last.Completed += (_, __) => done();
            DoubleAnimation A(double a, double b) => new(a, b, dur) { EasingFunction = ease };

            if (mode == "v" || mode == "h")
            {
                double d = mode == "v" ? H : W, s = forward ? -1 : 1;
                newImg.Opacity = 1;
                oldImg.BeginAnimation(UIElement.OpacityProperty, A(1, 0.2));
                var dp = mode == "v" ? TranslateTransform.YProperty : TranslateTransform.XProperty;
                tt.BeginAnimation(dp, A(0, s * d));
                nt.BeginAnimation(dp, A(-s * d, 0));
                newImg.BeginAnimation(UIElement.OpacityProperty, last);
            }
            else
            {
                double k = forward ? 1 : -1;
                ts.BeginAnimation(ScaleTransform.ScaleXProperty, A(1, 1 - 0.08 * k));
                ts.BeginAnimation(ScaleTransform.ScaleYProperty, A(1, 1 - 0.08 * k));
                oldImg.BeginAnimation(UIElement.OpacityProperty, A(1, 0));
                ns.BeginAnimation(ScaleTransform.ScaleXProperty, A(1 + 0.08 * k, 1));
                ns.BeginAnimation(ScaleTransform.ScaleYProperty, A(1 + 0.08 * k, 1));
                newImg.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
                var tail = new DoubleAnimation(1, 1, dur);
                tail.Completed += (_, __) => done();
                host.BeginAnimation(UIElement.OpacityProperty, tail);
            }
        }

        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    }
}
