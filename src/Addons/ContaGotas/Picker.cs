using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Utilo.Addons.ContaGotas
{
    /// <summary>
    /// Captura de cor: uma camada invisível sobre todas as telas recebe o clique (o programa de baixo não recebe nada)
    /// e um visor segue o cursor com o zoom em cima e a cor ao vivo embaixo. Clique copia, Tab troca o modo,
    /// a roda do mouse muda o raio da cor inteligente e Esc ou o botão direito cancelam.
    /// </summary>
    public sealed class Picker
    {
        const int GridW = 15, GridH = 11, Zoom = 10;

        readonly Window _catcher, _loupe;
        readonly Image _zoom = new() { Width = GridW * Zoom, Height = GridH * Zoom, Stretch = Stretch.Fill };
        readonly Rectangle _pixelMark = new() { Width = Zoom + 2, Height = Zoom + 2, Stroke = Brushes.White, StrokeThickness = 1.5 };
        readonly Ellipse _radiusMark = new() { Stroke = Brushes.White, StrokeThickness = 1.5 };
        readonly Border _swatch = new() { Width = 30, Height = 30, CornerRadius = new CornerRadius(6), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), BorderThickness = new Thickness(1) };
        readonly TextBlock _hex = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, FontFamily = new FontFamily("Cascadia Mono, Consolas") };
        readonly TextBlock _mode = new() { FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)) };
        bool _smart;
        Rgb _current;
        Action<Rgb?, bool> _done;
        bool _finished;

        public Picker(bool smart)
        {
            _smart = smart;
            _catcher = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Cursor = Cursors.Cross, Left = -32000, Top = -32000, Width = 10, Height = 10,
                Title = "Conta-gotas"
            };
            _catcher.MouseMove += (_, __) => Update();
            _catcher.MouseLeftButtonDown += (_, e) => { e.Handled = true; Finish(true); };
            _catcher.MouseRightButtonDown += (_, e) => { e.Handled = true; Finish(false); };
            _catcher.MouseWheel += (_, e) =>
            {
                if (!_smart) { _smart = true; }
                else Store.D.Radius = Math.Max(1, Math.Min(20, Store.D.Radius + (e.Delta > 0 ? 1 : -1)));
                Update();
            };
            _catcher.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) Finish(false);
                else if (e.Key == Key.Tab || e.Key == Key.Space) { _smart = !_smart; Update(); }
                else if (e.Key == Key.Enter) Finish(true);
                else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down) { Nudge(e.Key); }
                e.Handled = true;
            };
            _catcher.Deactivated += (_, __) => { if (!_finished) Finish(false); };

            // visor: zoom em cima, amostra da cor embaixo
            var zoomGrid = new Grid { Width = GridW * Zoom, Height = GridH * Zoom, ClipToBounds = true };
            RenderOptions.SetBitmapScalingMode(_zoom, BitmapScalingMode.NearestNeighbor);
            zoomGrid.Children.Add(_zoom);
            var marks = new Canvas { Width = GridW * Zoom, Height = GridH * Zoom, IsHitTestVisible = false };
            Canvas.SetLeft(_pixelMark, GridW / 2 * Zoom - 1); Canvas.SetTop(_pixelMark, GridH / 2 * Zoom - 1);
            marks.Children.Add(_pixelMark);
            marks.Children.Add(_radiusMark);
            zoomGrid.Children.Add(marks);
            var zoomBox = new Border { CornerRadius = new CornerRadius(8, 8, 0, 0), ClipToBounds = true, Child = zoomGrid };
            zoomBox.Clip = new RectangleGeometry(new Rect(0, 0, GridW * Zoom, GridH * Zoom), 7, 7);

            var info = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(_hex);
            info.Children.Add(_mode);
            var bottom = new DockPanel { Margin = new Thickness(10, 9, 10, 10) };
            bottom.Children.Add(_swatch);
            bottom.Children.Add(info);
            var body = new StackPanel { Children = { zoomBox, bottom } };
            var card = new Border
            {
                CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), BorderThickness = new Thickness(1), Child = body,
                Margin = new Thickness(12), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.5 }
            };
            _loupe = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
                Background = Brushes.Transparent, SizeToContent = SizeToContent.WidthAndHeight, ShowActivated = false, IsHitTestVisible = false,
                Content = card, Left = -32000, Top = -32000, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), Title = "Conta-gotas"
            };
        }

        /// <summary>done(cor, inteligente): cor nula quando cancelado.</summary>
        public void Start(Action<Rgb?, bool> done)
        {
            _done = done;
            _loupe.Show();
            _catcher.Show();
            var lh = new WindowInteropHelper(_loupe).Handle;
            var ch = new WindowInteropHelper(_catcher).Handle;
            // os dois ficam fora da captura de tela: não entram na cor lida
            SetWindowDisplayAffinity(lh, 0x11);
            SetWindowDisplayAffinity(ch, 0x11);
            SetWindowLong(lh, -20, GetWindowLong(lh, -20) | 0x80 | 0x20 | 0x08000000); // ferramenta, transparente ao clique, sem foco
            var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
            SetWindowPos(ch, new IntPtr(-1), vs.Left, vs.Top, vs.Width, vs.Height, 0x0040);
            _catcher.Activate();
            SetForegroundWindow(ch);
            Update();
        }

        void Nudge(Key k)
        {
            GetCursorPos(out var p);
            SetCursorPos(p.X + (k == Key.Left ? -1 : k == Key.Right ? 1 : 0), p.Y + (k == Key.Up ? -1 : k == Key.Down ? 1 : 0));
            Update();
        }

        void Update()
        {
            if (_finished) return;
            GetCursorPos(out var p);
            int r = Store.D.Radius;
            int w = Math.Max(GridW, 2 * r + 1), h = Math.Max(GridH, 2 * r + 1);
            var px = Grab(p.X - w / 2, p.Y - h / 2, w, h, out int stride, out byte[] data);
            if (px == null) return;
            // zoom: a parte do meio
            int ox = (w - GridW) / 2, oy = (h - GridH) / 2;
            var zoom = new byte[GridW * GridH * 4];
            for (int y = 0; y < GridH; y++) Buffer.BlockCopy(data, (oy + y) * stride + ox * 4, zoom, y * GridW * 4, GridW * 4);
            _zoom.Source = BitmapSource.Create(GridW, GridH, 96, 96, PixelFormats.Bgr32, null, zoom, GridW * 4);

            int cx = w / 2, cy = h / 2;
            if (_smart)
            {
                var list = new List<Rgb>();
                for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++)
                {
                    if (x * x + y * y > r * r + r) continue;
                    int i = (cy + y) * stride + (cx + x) * 4;
                    list.Add(new Rgb(data[i + 2], data[i + 1], data[i]));
                }
                _current = ColorMath.Smart(list);
            }
            else
            {
                int i = cy * stride + cx * 4;
                _current = new Rgb(data[i + 2], data[i + 1], data[i]);
            }
            var sw = new SolidColorBrush(_current.Wpf); sw.Freeze();
            _swatch.Background = sw;
            _hex.Text = _current.Hex;
            _mode.Text = _smart ? $"Cor inteligente · raio {r} px" : "Cor exata do pixel";
            _pixelMark.Visibility = _smart ? Visibility.Collapsed : Visibility.Visible;
            _radiusMark.Visibility = _smart ? Visibility.Visible : Visibility.Collapsed;
            double rd = (r + 0.5) * Zoom;
            _radiusMark.Width = _radiusMark.Height = rd * 2;
            Canvas.SetLeft(_radiusMark, GridW * Zoom / 2.0 - rd);
            Canvas.SetTop(_radiusMark, GridH * Zoom / 2.0 - rd);
            // a cor de destaque da marca troca conforme o fundo para sempre aparecer
            var lum = 0.299 * _current.R + 0.587 * _current.G + 0.114 * _current.B;
            var mark = lum > 150 ? Brushes.Black : Brushes.White;
            _pixelMark.Stroke = mark; _radiusMark.Stroke = mark;
            PlaceLoupe(p);
        }

        void PlaceLoupe(POINT p)
        {
            var h = new WindowInteropHelper(_loupe).Handle;
            if (h == IntPtr.Zero) return;
            var src = PresentationSource.FromVisual(_loupe);
            double sc = src?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            int lw = (int)Math.Round(_loupe.ActualWidth * sc), lh = (int)Math.Round(_loupe.ActualHeight * sc);
            var scr = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).Bounds;
            int off = (int)Math.Round(8 * sc);
            int x = p.X + off, y = p.Y + off;
            if (x + lw > scr.Right) x = p.X - off - lw;
            if (y + lh > scr.Bottom) y = p.Y - off - lh;
            SetWindowPos(h, new IntPtr(-1), x, y, 0, 0, 0x0001 | 0x0010 | 0x0040);
        }

        static object Grab(int x, int y, int w, int h, out int stride, out byte[] data)
        {
            stride = w * 4; data = null;
            try
            {
                using var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(w, h));
                var bd = bmp.LockBits(new System.Drawing.Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                data = new byte[bd.Stride * h];
                Marshal.Copy(bd.Scan0, data, 0, data.Length);
                stride = bd.Stride;
                bmp.UnlockBits(bd);
                return data;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        void Finish(bool ok)
        {
            if (_finished) return;
            if (ok) Update();
            _finished = true;
            try { _catcher.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { _loupe.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Store.Save(false); // raio
            _done?.Invoke(ok ? _current : null, _smart);
        }

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    }
}
