using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.PastasBarra
{
    /// <summary>
    /// Miniaturas ao vivo das janelas abertas de uma pasta (as mesmas do Windows: DwmRegisterThumbnail), acima da pasta.
    /// Clique numa miniatura traz a janela. As miniaturas são soltas sempre que a prévia some.
    /// </summary>
    sealed class Preview : Window
    {
        const double SlotW = 208, SlotH = 128, Pad = 8;
        readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(Pad - 4, Pad - 2, Pad - 4, Pad) };
        readonly List<(Border host, IntPtr src, IntPtr thumb)> _items = new();
        IntPtr _hwnd, _peeked, _peekWant;
        readonly System.Windows.Threading.DispatcherTimer _peek;
        public bool MouseInside;

        public Preview()
        {
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 12;
            Left = -32000; Top = -32000;
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            Content = _row;
            // parado em cima de uma miniatura: a janela aparece na tela e as outras somem (como na barra do Windows)
            _peek = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
            _peek.Tick += (_, __) => { _peek.Stop(); Peek(_peekWant); };
            MouseEnter += (_, __) => MouseInside = true;
            MouseLeave += (_, __) => MouseInside = false;
            SourceInitialized += (_, __) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                long ex = (long)GetWindowLongPtr(_hwnd, -20);
                SetWindowLongPtr(_hwnd, -20, new IntPtr(ex | 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/));
                int round = 2; DwmSetWindowAttribute(_hwnd, 33, ref round, 4);
            };
        }

        /// <summary>Mostra as janelas centralizado em <paramref name="centerX"/>, com a base em <paramref name="bottom"/> (pixels).</summary>
        public void ShowFor(IList<Win> wins, Look look, int centerX, int bottom)
        {
            Clear();
            if (wins.Count == 0) { Hide(); return; }
            bool dark = !Look.SystemLight();
            Background = look.PreviewBack;
            BorderBrush = look.PreviewLine; BorderThickness = new Thickness(1);
            var fg = new SolidColorBrush(dark ? Color.FromRgb(0xF2, 0xF2, 0xF2) : Color.FromRgb(0x1A, 0x1A, 0x1A));
            var hover = new SolidColorBrush(dark ? Color.FromArgb(0x14, 255, 255, 255) : Color.FromArgb(0x0F, 0, 0, 0));
            foreach (var w in wins.Take(6))
            {
                var title = new TextBlock { Text = w.Title, Foreground = fg, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 0, 4, 6), VerticalAlignment = VerticalAlignment.Center };
                var head = new DockPanel();
                var icon = new Image { Width = 16, Height = 16, Margin = new Thickness(4, 0, 4, 6), Source = ShellImage.Get(w.Exe, 16) };
                DockPanel.SetDock(icon, Dock.Left);
                head.Children.Add(icon); head.Children.Add(title);
                var host = new Border { Width = SlotW - 16, Height = SlotH - 30, Background = Brushes.Transparent };
                var stack = new StackPanel(); stack.Children.Add(head); stack.Children.Add(host);
                var card = new Border { Width = SlotW, Padding = new Thickness(8, 8, 8, 8), Margin = new Thickness(4, 0, 4, 0), CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Child = stack, Cursor = Cursors.Hand };
                var target = w.Handle;
                card.MouseEnter += (_, __) =>
                {
                    card.Background = hover;
                    _peekWant = target;
                    if (_peeked != IntPtr.Zero) Peek(target); // já está espiando: troca na hora
                    else { _peek.Stop(); _peek.Start(); }
                };
                card.MouseLeave += (_, __) =>
                {
                    card.Background = Brushes.Transparent;
                    if (_peekWant == target) _peekWant = IntPtr.Zero;
                    _peek.Stop();
                    // sai da miniatura: espera um instante (pode estar indo para a do lado)
                    Dispatcher.BeginInvoke(new Action(() => { if (_peekWant == IntPtr.Zero) Peek(IntPtr.Zero); }), System.Windows.Threading.DispatcherPriority.Background);
                };
                card.MouseLeftButtonUp += (_, __) => { Hide(); OpenWindows.Activate(target); };
                _row.Children.Add(card);
                _items.Add((host, w.Handle, IntPtr.Zero));
            }
            if (_hwnd == IntPtr.Zero) { Show(); }
            int dpi = GetDpiForWindow(new WindowInteropHelper(this).EnsureHandle());
            double sc = dpi > 0 ? dpi / 96.0 : 1;
            UpdateLayout();
            double wpx = ActualWidth * sc, hpx = ActualHeight * sc;
            if (wpx < 10) { Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); wpx = DesiredSize.Width * sc; hpx = DesiredSize.Height * sc; }
            int x = (int)Math.Round(centerX - wpx / 2), y = (int)Math.Round(bottom - hpx);
            var wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(centerX, bottom - 1)).Bounds;
            x = Math.Max(wa.Left + 8, Math.Min(x, wa.Right - 8 - (int)wpx));
            SetWindowPos(_hwnd, new IntPtr(-1), x, y, 0, 0, 0x0001 | 0x0010 | 0x0040 /*NOSIZE|NOACTIVATE|SHOWWINDOW*/);
            if (!IsVisible) Show();
            UpdateLayout();
            Register(sc);
            // sobe um pouquinho, como as prévias do Windows
            var t = new TranslateTransform(0, 8);
            _row.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        void Register(double sc)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                var (host, src, _) = _items[i];
                if (DwmRegisterThumbnail(_hwnd, src, out IntPtr th) != 0) continue;
                var p = host.TransformToAncestor(this).Transform(new Point(0, 0));
                double bw = host.Width * sc, bh = host.Height * sc;
                // mantém a proporção da janela dentro do espaço
                if (DwmQueryThumbnailSourceSize(th, out var size) == 0 && size.cx > 0 && size.cy > 0)
                {
                    double k = Math.Min(bw / size.cx, bh / size.cy);
                    double w = size.cx * k, h = size.cy * k;
                    int left = (int)Math.Round(p.X * sc + (bw - w) / 2), top = (int)Math.Round(p.Y * sc + (bh - h) / 2);
                    var props = new DWM_THUMBNAIL_PROPERTIES
                    {
                        dwFlags = 0x1 | 0x4 | 0x8 | 0x10, // RECTDESTINATION | OPACITY | VISIBLE | SOURCECLIENTAREAONLY
                        rcDestination = new RECT { L = left, T = top, R = left + (int)w, B = top + (int)h },
                        opacity = 255, fVisible = true, fSourceClientAreaOnly = false,
                    };
                    DwmUpdateThumbnailProperties(th, ref props);
                }
                _items[i] = (host, src, th);
            }
        }

        /// <summary>Mostra só esta janela na tela (zero volta tudo ao normal).</summary>
        void Peek(IntPtr target)
        {
            try
            {
                if (target == _peeked) return;
                if (target == IntPtr.Zero)
                {
                    DwmpActivateLivePreview(0, _peeked, _hwnd, 1, IntPtr.Zero);
                    _peeked = IntPtr.Zero;
                    return;
                }
                if (!IsVisible || _hwnd == IntPtr.Zero) return;
                DwmpActivateLivePreview(1, target, _hwnd, 1, IntPtr.Zero);
                _peeked = target;
            }
            catch { _peeked = IntPtr.Zero; }
        }

        public void Clear()
        {
            _peek?.Stop();
            _peekWant = IntPtr.Zero;
            Peek(IntPtr.Zero);
            foreach (var it in _items) if (it.thumb != IntPtr.Zero) DwmUnregisterThumbnail(it.thumb);
            _items.Clear();
            _row.Children.Clear();
        }

        public new void Hide()
        {
            Clear();
            MouseInside = false;
            if (IsVisible) base.Hide();
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)]
        struct DWM_THUMBNAIL_PROPERTIES
        {
            public uint dwFlags; public RECT rcDestination; public RECT rcSource; public byte opacity;
            [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
            [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
        }
        // a mesma "espiada" da barra do Windows (função sem nome público do dwmapi)
        [DllImport("dwmapi.dll", EntryPoint = "#113")] static extern int DwmpActivateLivePreview(uint peekOn, IntPtr hPeekWindow, IntPtr hTopmostWindow, uint peekType, IntPtr newForWin10);
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES p);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
    }
}
