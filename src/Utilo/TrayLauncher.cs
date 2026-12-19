using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Utilo
{
    /// <summary>
    /// Clique no ícone do Utilo na bandeja: painel no centro, logo acima da barra de tarefas, com o fundo do menu da
    /// setinha do Windows 11 (acrílico: o que está atrás, bem desfocado, sob um cinza translúcido) e só os ícones.
    /// O acrílico é feito aqui (foto do fundo desfocada, como nas pastas do Lumo), então não fica preto na animação.
    /// A janela vai até a borda da barra e corta o resto: o painel sobe de dentro da barra.
    /// </summary>
    public sealed class TrayLauncher : Window
    {
        const double Cell = 60, Tile = 40, Pad = 10, Gap = 12;
        const int MaxPerRow = 7;

        /// <summary>
        /// Automático: até 7 por linha; passou de 7, ganha mais linhas de 7, crescendo para cima (a primeira linha
        /// fica embaixo, junto da barra), sem limite de linhas. Largura máxima: linhas tão largas quanto a tela deixar.
        /// </summary>
        public static (int cols, int rows) Layout(int n, bool wide, double screenWidth)
        {
            if (n <= 0) return (1, 1);
            int cap = wide ? Math.Max(1, (int)((screenWidth - 48 - Pad * 2) / Cell)) : MaxPerRow;
            int cols = Math.Min(n, cap);
            int rows = (int)Math.Ceiling(n / (double)cols);
            return (cols, rows);
        }
        static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        public static DateTime LastClosed;
        readonly App _app;
        readonly Border _panel;
        readonly Image _backdrop = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
        readonly TranslateTransform _slide = new(), _counter = new();
        readonly double _w, _h;
        bool _closing;

        public TrayLauncher(App app)
        {
            _app = app;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; Title = "Utilo"; UseLayoutRounding = true; ShowActivated = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); Foreground = Ui.B("#F2F2F2");

            var apps = Addon.All.Where(a => a.Installed && a.Opens && !App.Config.Paused.Contains(a.Id)).ToList();
            var (cols, rows) = Layout(apps.Count, App.Config.TrayWide, SystemParameters.WorkArea.Width);
            // muitas linhas: no máximo 80% da altura da tela, o resto rola (começando embaixo, na primeira linha)
            int visRows = Math.Max(1, Math.Min(rows, (int)(SystemParameters.WorkArea.Height * 0.8 / Cell)));
            _w = cols * Cell + Pad * 2; _h = visRows * Cell + Pad * 2;
            // linhas de baixo para cima: itens 1 a 7 na linha de baixo, 8 a 14 logo acima, e assim por diante
            var stack = new StackPanel { Width = cols * Cell };
            for (int r = rows - 1; r >= 0; r--)
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, Height = Cell, HorizontalAlignment = HorizontalAlignment.Center };
                for (int i = r * cols; i < Math.Min(apps.Count, (r + 1) * cols); i++)
                {
                    var it = Item(apps[i]);
                    it.Width = Cell - 4; it.Height = Cell - 4;
                    line.Children.Add(it);
                }
                stack.Children.Add(line);
            }
            FrameworkElement grid = stack;
            if (rows > visRows)
            {
                var sv = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Height = visRows * Cell, Focusable = false };
                sv.Loaded += (_, __) => sv.ScrollToBottom();
                grid = sv;
                Utilo.Addons.SmoothWheel.Attach(this);
            }
            grid.Margin = new Thickness(Pad);
            grid.VerticalAlignment = VerticalAlignment.Top;
            if (apps.Count == 0) { _w = 240; grid = new TextBlock { Text = "Nenhuma extensão para abrir", FontSize = 12, Foreground = Ui.B("#A8A8A8"), Margin = new Thickness(8 + Pad, 18 + Pad, 8, 0) }; }

            // acrílico: fundo desfocado (fixo na tela enquanto o painel sobe) + cinza translúcido + borda bem sutil
            _backdrop.RenderTransform = _counter;
            _backdrop.Width = _w; _backdrop.Height = _h + Gap;
            _backdrop.VerticalAlignment = VerticalAlignment.Top;
            var tint = new Border { Background = Ui.B("#D62A2A2A") };
            var sheen = new Border { Background = new LinearGradientBrush(Color.FromArgb(0x0C, 255, 255, 255), Color.FromArgb(0x00, 255, 255, 255), 90) };
            var outline = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = new LinearGradientBrush(Color.FromArgb(0x22, 255, 255, 255), Color.FromArgb(0x10, 255, 255, 255), 90), IsHitTestVisible = false };
            var body = new Grid { Width = _w, Height = _h, Children = { _backdrop, tint, sheen, grid, outline } };
            body.Clip = new RectangleGeometry(new Rect(0, 0, _w, _h), 8, 8);
            _panel = new Border { Child = body, Width = _w, Height = _h, VerticalAlignment = VerticalAlignment.Top, RenderTransform = _slide };
            Content = new Grid { ClipToBounds = true, Width = _w, Height = _h + Gap, Children = { _panel } };
            Width = _w; Height = _h + Gap;
            WindowStartupLocation = WindowStartupLocation.Manual;
            var wa = SystemParameters.WorkArea;
            // Posição alinhada ao pixel físico da tela, senão o WPF reamostra tudo e os ícones ficam borrados.
            double k = 1;
            using (var gfx = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) k = gfx.DpiX / 96.0;
            Left = Math.Round((wa.Left + (wa.Width - _w) / 2) * k) / k;
            Top = Math.Round((wa.Bottom - _h - Gap) * k) / k;
            _slide.Y = _h + Gap; _counter.Y = -(_h + Gap);
            Capture();

            Deactivated += (_, __) => Retract();
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Retract(); };
            ContentRendered += (_, __) => Rise();
        }

        /// <summary>Fotografa onde o painel vai aparecer e desfoca bem (antes de a janela existir).</summary>
        void Capture()
        {
            try
            {
                double k;
                using (var g0 = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) k = g0.DpiX / 96.0;
                int x = (int)Math.Round(Left * k), y = (int)Math.Round(Top * k), w = (int)Math.Ceiling(_w * k), h = (int)Math.Ceiling((_h + Gap) * k);
                using var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(w, h));
                var hbm = bmp.GetHbitmap();
                BitmapSource src;
                try { src = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
                finally { DeleteObject(hbm); }
                const double s = 0.1;
                var small = new TransformedBitmap(src, new ScaleTransform(s, s));
                int sw = small.PixelWidth, sh = small.PixelHeight, pad = 8;
                var dv = new DrawingVisual { Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 7, KernelType = System.Windows.Media.Effects.KernelType.Gaussian } };
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawImage(small, new Rect(-pad, -pad, sw + pad * 2, sh + pad * 2)); // bordas repetidas: o desfoque não escurece os cantos
                    dc.DrawImage(small, new Rect(0, 0, sw, sh));
                }
                var rtb = new RenderTargetBitmap(sw, sh, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();
                _backdrop.Source = rtb;
            }
            catch (Exception ex) { Log.Write("painel: fundo: " + ex.Message); }
        }

        void Rise()
        {
            var dur = TimeSpan.FromMilliseconds(260);
            _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(_h + Gap, 0, dur) { EasingFunction = EaseOut });
            _counter.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-(_h + Gap), 0, dur) { EasingFunction = EaseOut });
            Activate();
        }

        public void Retract()
        {
            if (_closing) return;
            _closing = true;
            LastClosed = DateTime.Now;
            var dur = TimeSpan.FromMilliseconds(170);
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            var down = new DoubleAnimation(_h + Gap, dur) { EasingFunction = ease };
            down.Completed += (_, __) => { try { Close(); } catch { } };
            _counter.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-(_h + Gap), dur) { EasingFunction = ease });
            _slide.BeginAnimation(TranslateTransform.YProperty, down);
        }

        FrameworkElement Item(Addon a)
        {
            var tile = Ui.AppIcon(a, 34);
            tile.HorizontalAlignment = HorizontalAlignment.Center;
            var bg = new SolidColorBrush(Colors.Transparent);
            var b = new Border { Child = tile, Background = bg, CornerRadius = new CornerRadius(6), Margin = new Thickness(2), Cursor = Cursors.Hand, ToolTip = a.Title };
            b.MouseEnter += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x14, 255, 255, 255), TimeSpan.FromMilliseconds(100)));
            b.MouseLeave += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Colors.Transparent, TimeSpan.FromMilliseconds(180)));
            b.MouseLeftButtonDown += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x0A, 255, 255, 255), TimeSpan.FromMilliseconds(60)));
            b.MouseLeftButtonUp += (_, __) => { Retract(); _app.LaunchAddon(a); };
            return b;
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    }
}
