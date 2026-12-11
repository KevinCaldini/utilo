using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using D = System.Drawing;

namespace Utilo.Addons.Camadas
{
    /// <summary>
    /// Animação da troca de camada, só nos ícones. O papel de parede e o resto da tela ficam parados.
    /// Fotografa a área de trabalho com os ícones (A) e sem eles (B, a lista do Explorer escondida por um instante),
    /// troca a pasta, devolve as posições dos ícones e fotografa de novo (C). A diferença entre A e B vira a camada
    /// dos ícones antigos, a de C e B a dos novos, com fundo transparente. A cobertura (fora das capturas) mostra B
    /// parado e anima só as duas camadas de ícones: profundidade, vertical ou horizontal (avançar sai para a esquerda).
    /// </summary>
    public static class Transition
    {
        static bool _running;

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
                var a = Grab(area);
                var bg = new Image { Source = a, Stretch = Stretch.Fill };
                var oldImg = new Image { Stretch = Stretch.Fill };
                var newImg = new Image { Stretch = Stretch.Fill, Opacity = 0 };
                var grid = new Grid { ClipToBounds = true };
                grid.Children.Add(bg);
                grid.Children.Add(newImg);
                grid.Children.Add(oldImg);
                w = new Window
                {
                    WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, ShowActivated = false,
                    Background = Brushes.Black, Content = grid, Left = -32000, Top = -32000, Width = 10, Height = 10, Title = "Camadas"
                };
                w.Show();
                var h = new WindowInteropHelper(w).Handle;
                SetWindowDisplayAffinity(h, 0x11);
                SetWindowPos(h, new IntPtr(-1), area.Left, area.Top, area.Width, area.Height, 0x0010 | 0x0040);
                var win = w;
                DesktopIcons.Show(false);
                After(110, () =>
                {
                    try
                    {
                        var b = Grab(area);
                        bg.Source = b;
                        oldImg.Source = Icons(a, b);
                        apply();
                        settle(() => After(60, () =>
                        {
                            try
                            {
                                DesktopIcons.Show(true);
                                After(220, () =>
                                {
                                    try
                                    {
                                        newImg.Source = Icons(Grab(area), b);
                                        Animate(grid, oldImg, newImg, mode, forward, () => { try { win.Close(); } catch { } _running = false; });
                                    }
                                    catch (Exception ex) { Fail("animar", ex); }
                                });
                            }
                            catch (Exception ex) { Fail("mostrar", ex); }
                        }));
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

        /// <summary>
        /// Separa o que está por cima do fundo: onde a foto com ícones é igual à sem ícones fica transparente;
        /// onde difere, a cor volta pré-multiplicada (com = alfa·ícone + (1−alfa)·fundo), sem halo.
        /// </summary>
        static BitmapSource Icons(BitmapSource with, BitmapSource without)
        {
            int w = with.PixelWidth, h = with.PixelHeight, stride = w * 4;
            var p = new byte[stride * h]; var q = new byte[stride * h];
            new FormatConvertedBitmap(with, PixelFormats.Bgra32, null, 0).CopyPixels(p, stride, 0);
            new FormatConvertedBitmap(without, PixelFormats.Bgra32, null, 0).CopyPixels(q, stride, 0);
            var o = new byte[p.Length];
            for (int i = 0; i < p.Length; i += 4)
            {
                int d = Math.Max(Math.Abs(p[i] - q[i]), Math.Max(Math.Abs(p[i + 1] - q[i + 1]), Math.Abs(p[i + 2] - q[i + 2])));
                if (d <= 6) continue;
                double al = d >= 48 ? 1 : (d - 6) / 42.0;
                double inv = 1 - al;
                int lim = (int)(al * 255);
                o[i] = (byte)Math.Clamp((int)(p[i] - inv * q[i]), 0, lim);
                o[i + 1] = (byte)Math.Clamp((int)(p[i + 1] - inv * q[i + 1]), 0, lim);
                o[i + 2] = (byte)Math.Clamp((int)(p[i + 2] - inv * q[i + 2]), 0, lim);
                o[i + 3] = (byte)lim;
            }
            var r = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, o, stride);
            r.Freeze();
            return r;
        }

        static void Animate(Grid host, Image oldImg, Image newImg, string mode, bool forward, Action done)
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

        static BitmapSource Grab(D.Rectangle b)
        {
            using var bmp = new D.Bitmap(b.Width, b.Height, D.Imaging.PixelFormat.Format32bppArgb);
            using (var g = D.Graphics.FromImage(bmp)) g.CopyFromScreen(b.Left, b.Top, 0, 0, bmp.Size, D.CopyPixelOperation.SourceCopy);
            var h = bmp.GetHbitmap();
            try
            {
                var s = Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                s.Freeze();
                return s;
            }
            finally { DeleteObject(h); }
        }

        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    }
}
