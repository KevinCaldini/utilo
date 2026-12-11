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
    /// Animação da troca de camada. Fotografa a tela, cobre com a foto (a cobertura fica fora das capturas),
    /// troca a pasta, fotografa de novo por baixo da cobertura e anima uma foto saindo e a outra entrando:
    /// profundidade (afasta e aproxima), vertical ou horizontal (avançar sai para a esquerda, como na Arca).
    /// </summary>
    public static class Transition
    {
        static bool _running;

        public static void Run(Action apply, string mode, bool forward)
        {
            if (_running) { apply(); return; }
            _running = true;
            Window w = null;
            try
            {
                var bounds = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                var before = Grab(bounds);
                var oldImg = new Image { Source = before, Stretch = Stretch.Fill };
                var newImg = new Image { Stretch = Stretch.Fill, Opacity = 0 };
                var grid = new Grid { ClipToBounds = true, Background = Brushes.Black };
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
                SetWindowPos(h, new IntPtr(-1), bounds.Left, bounds.Top, bounds.Width, bounds.Height, 0x0010 | 0x0040);
                var win = w;
                apply();
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(380) };
                t.Tick += (_, __) =>
                {
                    t.Stop();
                    try
                    {
                        newImg.Source = Grab(bounds);
                        Animate(grid, oldImg, newImg, mode, forward, () => { try { win.Close(); } catch { } _running = false; });
                    }
                    catch (Exception ex) { Shell.Log("animar: " + ex.Message); try { win.Close(); } catch { } _running = false; }
                };
                t.Start();
            }
            catch (Exception ex)
            {
                Shell.Log("transição: " + ex.Message);
                try { w?.Close(); } catch { }
                _running = false;
            }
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
