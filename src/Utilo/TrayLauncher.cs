using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo
{
    /// <summary>
    /// Clique no ícone do Utilo na bandeja: um painel pequeno no centro, logo acima da barra de tarefas, no jeito do menu
    /// da setinha do Windows 11 (acrílico, só os ícones, o nome aparece ao passar o mouse). Sai de dentro da borda da barra:
    /// a parte que ainda está "atrás" da barra fica escondida enquanto ele sobe.
    /// </summary>
    public sealed class TrayLauncher : Window
    {
        const double Cell = 40, Pad = 8, Gap = 12, Cols = 5;
        public static DateTime LastClosed;
        readonly App _app;
        readonly Border _panel;
        IntPtr _h;
        int _x, _y, _w, _ht, _gapPx;
        bool _closing;

        public TrayLauncher(App app)
        {
            _app = app;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; Title = "Utilo"; UseLayoutRounding = true; ShowActivated = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); Foreground = Ui.B("#F2F2F2");
            WindowStartupLocation = WindowStartupLocation.Manual; Left = -10000; Top = -10000;

            var apps = Addon.All.Where(a => a.Installed && a.Opens && !App.Config.Paused.Contains(a.Id)).ToList();
            var grid = new WrapPanel { ItemWidth = Cell, ItemHeight = Cell, Width = Math.Max(1, Math.Min(Cols, apps.Count)) * Cell, Margin = new Thickness(Pad) };
            foreach (var a in apps) grid.Children.Add(Item(a));
            if (apps.Count == 0) { grid.Width = double.NaN; grid.Children.Add(new TextBlock { Text = "Nenhuma extensão para abrir", FontSize = 12, Foreground = Ui.B("#A8A8A8"), Margin = new Thickness(8) }); }

            _panel = new Border { CornerRadius = new CornerRadius(8), Background = Ui.B("#A6262626"), BorderBrush = Ui.B("#2EFFFFFF"), BorderThickness = new Thickness(1), Child = grid };
            Content = _panel;
            SizeToContent = SizeToContent.WidthAndHeight;
            Deactivated += (_, __) => Retract();
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Retract(); };
            SourceInitialized += (_, __) =>
            {
                _h = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(_h).CompositionTarget.BackgroundColor = Colors.Transparent;
                int v = 2; DwmSetWindowAttribute(_h, 33, ref v, 4);
                v = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(_h, 34, ref v, 4);
                Acrylic(_h);
            };
            ContentRendered += (_, __) => Rise();
        }

        /// <summary>Onde ele fica: centro da área de trabalho, 12 px acima da barra.</summary>
        void Measure_()
        {
            double k = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var wa = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            _w = (int)Math.Ceiling(ActualWidth * k); _ht = (int)Math.Ceiling(ActualHeight * k); _gapPx = (int)Math.Round(Gap * k);
            _x = wa.Left + (wa.Width - _w) / 2;
            _y = wa.Bottom - _gapPx - _ht;
        }

        /// <summary>Sobe de dentro da borda da barra: o que está abaixo da borda fica cortado (região da janela).</summary>
        void Rise()
        {
            Measure_();
            Animate(_ht + _gapPx, 0, 260, true, () => { SetWindowRgn(_h, IntPtr.Zero, true); Activate(); });
            Activate();
        }

        public void Retract()
        {
            if (_closing) return;
            _closing = true;
            LastClosed = DateTime.Now;
            Animate(0, _ht + _gapPx, 160, false, () => { try { Close(); } catch { } });
        }

        void Animate(int from, int to, double ms, bool easeOut, Action done)
        {
            var sw = Stopwatch.StartNew();
            EventHandler tick = null;
            tick = (_, __) =>
            {
                double t = Math.Min(1, sw.Elapsed.TotalMilliseconds / ms);
                double e = easeOut ? 1 - Math.Pow(1 - t, 3) : t * t * t;
                int d = (int)Math.Round(from + (to - from) * e);
                // quanto do painel está acima da borda da barra
                int visible = Math.Max(0, Math.Min(_ht, _ht + _gapPx - d));
                var rgn = CreateRectRgn(0, 0, _w, visible);
                SetWindowRgn(_h, rgn, true);
                SetWindowPos(_h, IntPtr.Zero, _x, _y + d, _w, _ht, 0x0010 | 0x0004);
                if (t >= 1) { CompositionTarget.Rendering -= tick; done(); }
            };
            CompositionTarget.Rendering += tick;
        }

        FrameworkElement Item(Addon a)
        {
            var tile = Ui.Tile(a.Glyph, a.Color, 24);
            tile.Effect = null;
            tile.HorizontalAlignment = HorizontalAlignment.Center;
            var bg = new SolidColorBrush(Colors.Transparent);
            var b = new Border { Child = tile, Background = bg, CornerRadius = new CornerRadius(4), Margin = new Thickness(1), Cursor = Cursors.Hand, ToolTip = a.Title };
            b.MouseEnter += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x16, 255, 255, 255), TimeSpan.FromMilliseconds(100)));
            b.MouseLeave += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Colors.Transparent, TimeSpan.FromMilliseconds(180)));
            b.MouseLeftButtonDown += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x0C, 255, 255, 255), TimeSpan.FromMilliseconds(60)));
            b.MouseLeftButtonUp += (_, __) => { Retract(); _app.LaunchAddon(a); };
            return b;
        }

        /// <summary>Acrílico do Windows atrás do painel (continua mesmo sem foco).</summary>
        static void Acrylic(IntPtr h)
        {
            var accent = new AccentPolicy { State = 4, Flags = 2, Gradient = 0x01000000 };
            int size = Marshal.SizeOf(accent);
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WinCompData { Attribute = 19, Data = ptr, Size = size };
                SetWindowCompositionAttribute(h, ref data);
            }
            catch { }
            finally { Marshal.FreeHGlobal(ptr); }
        }

        [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int State, Flags; public uint Gradient; public int Animation; }
        [StructLayout(LayoutKind.Sequential)] struct WinCompData { public int Attribute; public IntPtr Data; public int Size; }
        [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref WinCompData d);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    }
}
