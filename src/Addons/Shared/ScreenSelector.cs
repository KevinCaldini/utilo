using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using D = System.Drawing;

namespace Utilo.Addons
{
    /// <summary>
    /// Seleção da área: congela a tela inteira, escurece e deixa arrastar um retângulo.
    /// Clique sem arrastar pega a janela sob o cursor. Enter pega a tela toda; Esc ou botão direito cancelam.
    /// </summary>
    public sealed class ScreenSelector
    {
        readonly Window _w;
        readonly Canvas _canvas = new();
        readonly Image _shot = new() { Stretch = Stretch.Fill };
        readonly Path _dim = new() { Fill = new SolidColorBrush(Color.FromArgb(0x88, 0, 0, 0)), IsHitTestVisible = false };
        readonly Rectangle _frame = new() { Stroke = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF)), StrokeThickness = 1.5, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        readonly Border _size = new()
        {
            Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B)), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 3, 8, 4),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), BorderThickness = new Thickness(1), IsHitTestVisible = false, Visibility = Visibility.Collapsed
        };
        readonly TextBlock _sizeText = new() { Foreground = Brushes.White, FontSize = 12 };
        BitmapSource _full;
        D.Rectangle _vs;
        Point? _start;
        Rect _sel;
        Action<BitmapSource> _done;
        Action<System.Drawing.Rectangle?> _doneRegion;
        bool _finished;

        public ScreenSelector()
        {
            _size.Child = _sizeText;
            _canvas.Children.Add(_shot);
            _canvas.Children.Add(_dim);
            _canvas.Children.Add(_frame);
            _canvas.Children.Add(_size);
            _w = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, Background = Brushes.Black,
                Cursor = Cursors.Cross, Left = -32000, Top = -32000, Width = 10, Height = 10, Content = _canvas, Title = "Print",
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), UseLayoutRounding = true
            };
            RenderOptions.SetBitmapScalingMode(_shot, BitmapScalingMode.NearestNeighbor);
            _w.SizeChanged += (_, __) => Layout();
            _w.MouseLeftButtonDown += (_, e) => { _start = e.GetPosition(_canvas); _w.CaptureMouse(); e.Handled = true; };
            _w.MouseMove += (_, e) =>
            {
                if (_start == null) return;
                var p = e.GetPosition(_canvas);
                _sel = new Rect(_start.Value, p);
                Layout();
            };
            _w.MouseLeftButtonUp += (_, e) =>
            {
                if (_start == null) return;
                _w.ReleaseMouseCapture();
                var p = e.GetPosition(_canvas);
                var r = new Rect(_start.Value, p);
                _start = null;
                if (r.Width < 4 || r.Height < 4) r = WindowUnder(p);
                Finish(r);
            };
            _w.MouseRightButtonDown += (_, e) => { e.Handled = true; Finish(Rect.Empty); };
            _w.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) Finish(Rect.Empty);
                else if (e.Key == Key.Enter) Finish(new Rect(0, 0, _canvas.ActualWidth, _canvas.ActualHeight));
                e.Handled = true;
            };
            _w.Deactivated += (_, __) => { if (!_finished) Finish(Rect.Empty); };
        }

        /// <summary>Devolve o recorte da tela congelada (nulo se cancelado).</summary>
        public void Start(Action<BitmapSource> done) { _done = done; Begin(); }

        /// <summary>Devolve o retângulo escolhido em pixels da tela (nulo se cancelado).</summary>
        public void StartRegion(Action<System.Drawing.Rectangle?> done) { _doneRegion = done; Begin(); }

        void Begin()
        {
            _vs = System.Windows.Forms.SystemInformation.VirtualScreen;
            using (var bmp = new D.Bitmap(_vs.Width, _vs.Height, D.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = D.Graphics.FromImage(bmp)) g.CopyFromScreen(_vs.Left, _vs.Top, 0, 0, bmp.Size, D.CopyPixelOperation.SourceCopy);
                var h = bmp.GetHbitmap();
                try { _full = Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
                finally { DeleteObject(h); }
                _full.Freeze();
            }
            _shot.Source = _full;
            _w.Show();
            var hw = new WindowInteropHelper(_w).Handle;
            SetWindowDisplayAffinity(hw, 0x11);
            SetWindowPos(hw, new IntPtr(-1), _vs.Left, _vs.Top, _vs.Width, _vs.Height, 0x0040);
            _w.Activate();
            SetForegroundWindow(hw);
            Layout();
        }

        void Layout()
        {
            double W = _canvas.ActualWidth > 0 ? _canvas.ActualWidth : _w.ActualWidth, H = _canvas.ActualHeight > 0 ? _canvas.ActualHeight : _w.ActualHeight;
            _shot.Width = W; _shot.Height = H;
            var all = new RectangleGeometry(new Rect(0, 0, W, H));
            if (_sel.IsEmpty || _sel.Width < 1 || _sel.Height < 1)
            {
                _dim.Data = all;
                _frame.Visibility = _size.Visibility = Visibility.Collapsed;
                return;
            }
            _dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, all, new RectangleGeometry(_sel));
            _frame.Visibility = _size.Visibility = Visibility.Visible;
            _frame.Width = _sel.Width; _frame.Height = _sel.Height;
            Canvas.SetLeft(_frame, _sel.X); Canvas.SetTop(_frame, _sel.Y);
            var px = ToPixels(_sel);
            _sizeText.Text = px.Width + " × " + px.Height;
            _size.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double top = _sel.Y - _size.DesiredSize.Height - 6;
            if (top < 4) top = _sel.Bottom + 6;
            Canvas.SetLeft(_size, Math.Max(4, _sel.X)); Canvas.SetTop(_size, top);
        }

        Int32Rect ToPixels(Rect r)
        {
            double sx = _full.PixelWidth / Math.Max(1, _canvas.ActualWidth), sy = _full.PixelHeight / Math.Max(1, _canvas.ActualHeight);
            int x = (int)Math.Round(r.X * sx), y = (int)Math.Round(r.Y * sy);
            int w = (int)Math.Round(r.Width * sx), h = (int)Math.Round(r.Height * sy);
            x = Math.Max(0, Math.Min(_full.PixelWidth - 1, x)); y = Math.Max(0, Math.Min(_full.PixelHeight - 1, y));
            w = Math.Max(1, Math.Min(_full.PixelWidth - x, w)); h = Math.Max(1, Math.Min(_full.PixelHeight - y, h));
            return new Int32Rect(x, y, w, h);
        }

        /// <summary>Retângulo (em coordenadas da tela congelada) da janela sob o ponto.</summary>
        Rect WindowUnder(Point p)
        {
            double sx = _full.PixelWidth / Math.Max(1, _canvas.ActualWidth), sy = _full.PixelHeight / Math.Max(1, _canvas.ActualHeight);
            var sp = new POINT { X = _vs.Left + (int)(p.X * sx), Y = _vs.Top + (int)(p.Y * sy) };
            var self = new WindowInteropHelper(_w).Handle;
            for (IntPtr h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2))
            {
                if (h == self || !IsWindowVisible(h) || IsIconic(h) || Overlay(h)) continue;
                int cloaked = 0; DwmGetWindowAttribute(h, 14, out cloaked, 4);
                if (cloaked != 0) continue;
                if (DwmGetWindowAttribute(h, 9, out RECT r, Marshal.SizeOf<RECT>()) != 0) GetWindowRect(h, out r);
                if (sp.X < r.L || sp.X >= r.R || sp.Y < r.T || sp.Y >= r.B) continue;
                if (r.R - r.L < 20 || r.B - r.T < 20) continue;
                return new Rect((r.L - _vs.Left) / sx, (r.T - _vs.Top) / sy, (r.R - r.L) / sx, (r.B - r.T) / sy);
            }
            return new Rect(0, 0, _canvas.ActualWidth, _canvas.ActualHeight);
        }

        void Finish(Rect r)
        {
            if (_finished) return;
            _finished = true;
            BitmapSource result = null;
            System.Drawing.Rectangle? region = null;
            if (!r.IsEmpty && r.Width >= 1 && r.Height >= 1)
            {
                r.Intersect(new Rect(0, 0, _canvas.ActualWidth, _canvas.ActualHeight));
                if (!r.IsEmpty)
                {
                    var px = ToPixels(r);
                    region = new System.Drawing.Rectangle(_vs.Left + px.X, _vs.Top + px.Y, px.Width, px.Height);
                    if (_done != null) { var c = new CroppedBitmap(_full, px); c.Freeze(); result = c; }
                }
            }
            try { _w.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _full = null;
            _done?.Invoke(result);
            _doneRegion?.Invoke(region);
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        /// <summary>
        /// Camadas invisíveis por cima de tudo (a da NVIDIA, gravadores de tela, avisos que deixam o clique passar):
        /// não são janelas de verdade e não podem ser escolhidas no lugar do que está embaixo delas.
        /// </summary>
        public static bool Overlay(IntPtr h)
        {
            long ex = GetWindowLongPtr(h, -20).ToInt64();
            if ((ex & 0x20) != 0) return true;                                   // WS_EX_TRANSPARENT: o clique atravessa
            if ((ex & 0x08000000) != 0 && (ex & 0x8) != 0) return true;          // WS_EX_NOACTIVATE + WS_EX_TOPMOST
            if ((ex & 0x80000) != 0 && GetLayeredWindowAttributes(h, out _, out byte a, out uint f) && (f & 2) != 0 && a == 0) return true; // camada 100% transparente
            return false;
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT v, int size);
    }
}
