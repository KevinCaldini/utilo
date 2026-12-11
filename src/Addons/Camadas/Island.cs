using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Utilo.Addons.Camadas
{
    /// <summary>
    /// A ilha no alto da tela: topo reto, base arredondada. Recolhida vira um traço fino com a cor da camada atual;
    /// com o mouse em cima abre e mostra as camadas e o +. Some quando um programa está em tela cheia.
    /// </summary>
    public sealed class Island : Window
    {
        public const string WindowsLogo = "M3,3 h6.5 v6.5 h-6.5 Z M10.5,3 h6.5 v6.5 h-6.5 Z M3,10.5 h6.5 v6.5 h-6.5 Z M10.5,10.5 h6.5 v6.5 h-6.5 Z";
        const double CollapsedW = 120, CollapsedH = 6, OpenH = 50;
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        readonly Border _pill, _strip, _hit;
        readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = Center };
        readonly DispatcherTimer _close = new() { Interval = TimeSpan.FromMilliseconds(320) };
        readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(700) };
        bool _open;

        static HorizontalAlignment Center => HorizontalAlignment.Center;

        public Island()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; ShowActivated = false; Title = "Camadas";
            Width = 720; Height = 64;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); Foreground = Brushes.White;

            _strip = new Border { Height = 3, Width = 40, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = Center, Margin = new Thickness(0, 0, 0, 1) };
            var content = new Grid();
            _row.Opacity = 0;
            content.Children.Add(_row);
            content.Children.Add(_strip);
            _pill = new Border
            {
                Width = CollapsedW, Height = CollapsedH, HorizontalAlignment = Center, VerticalAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(0, 0, 14, 14), Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x20, 0x20, 0x20)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), BorderThickness = new Thickness(1, 0, 1, 1),
                Child = content, ClipToBounds = true
            };
            // área invisível um pouco maior que o traço, para ser fácil de alcançar com o mouse
            _hit = new Border { Width = CollapsedW + 80, Height = 12, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), HorizontalAlignment = Center, VerticalAlignment = VerticalAlignment.Top };
            var root = new Grid();
            root.Children.Add(_hit);
            root.Children.Add(_pill);
            Content = root;

            _hit.MouseEnter += (_, __) => Expand(true);
            _pill.MouseEnter += (_, __) => { _close.Stop(); Expand(true); };
            _pill.MouseLeave += (_, __) => { if (!Store.D.AlwaysOpen) _close.Start(); };
            _hit.MouseLeave += (_, __) => { if (!_pill.IsMouseOver && !Store.D.AlwaysOpen) _close.Start(); };
            _close.Tick += (_, __) => { _close.Stop(); if (!_pill.IsMouseOver) Expand(false); };
            _watch.Tick += (_, __) => HideOnFullscreen();
            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x08000000); // ferramenta, sem foco
            };
            Loaded += (_, __) => { Place(); Rebuild(); if (Store.D.AlwaysOpen) Expand(true); _watch.Start(); };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplay;
            Closed += (_, __) => { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplay; _watch.Stop(); };
        }

        void OnDisplay(object s, EventArgs e) => Dispatcher.BeginInvoke(new Action(Place));

        void Place()
        {
            var b = SystemParameters.WorkArea;
            var full = new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
            Left = full.Left + (full.Width - Width) / 2;
            Top = Math.Min(b.Top, full.Top);
        }

        public void Rebuild()
        {
            _row.Children.Clear();
            foreach (var l in Store.D.Layers) _row.Children.Add(LayerButton(l));
            _row.Children.Add(new Border { Width = 1, Height = 18, Background = new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)), Margin = new Thickness(6, 0, 6, 0) });
            var add = Button(new TextBlock { Text = "", FontFamily = IconFont, FontSize = 14, Foreground = new SolidColorBrush(Color.FromRgb(0xD0, 0xD0, 0xD0)) }, "Nova camada", false);
            add.MouseLeftButtonUp += (_, e) => { e.Handled = true; Entry.Window().NewLayer(); };
            _row.Children.Add(add);
            var a = Store.Current;
            _strip.Background = new SolidColorBrush(Parse(a?.Color ?? "#4CC2FF"));
            if (Store.D.AlwaysOpen) Expand(true, force: _open);
            else if (_open && !_pill.IsMouseOver) Expand(false);
            else if (_open) Expand(true, force: true);
        }

        Border LayerButton(Layer l)
        {
            var col = Parse(l.Color);
            UIElement icon = l.IsMain
                ? new Viewbox { Width = 15, Height = 15, Child = new Canvas { Width = 20, Height = 20, Children = { new Path { Data = Geometry.Parse(WindowsLogo), Fill = new SolidColorBrush(col) } } } }
                : new TextBlock { Text = l.Icon ?? Layers.Icons[0], FontFamily = IconFont, FontSize = 16, Foreground = new SolidColorBrush(col) };
            bool active = l.Id == Store.D.Active;
            var b = Button(icon, l.Name, active);
            if (active)
            {
                var g = (Grid)b.Child;
                g.Children.Add(new Border { Height = 3, Width = 14, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(col), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) });
            }
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (l.Id != Store.D.Active) Layers.Switch(l.Id); };
            b.MouseRightButtonUp += (_, e) => { e.Handled = true; Entry.Window().Edit(l); };
            return b;
        }

        static Border Button(UIElement content, string tip, bool selected)
        {
            if (content is FrameworkElement fe) { fe.HorizontalAlignment = Center; fe.VerticalAlignment = VerticalAlignment.Center; }
            var idle = selected ? Color.FromArgb(0x1F, 255, 255, 255) : Colors.Transparent;
            var bg = new SolidColorBrush(idle);
            var b = new Border { Width = 38, Height = 36, CornerRadius = new CornerRadius(6), Background = bg, Child = new Grid { Children = { content } }, ToolTip = tip, Cursor = Cursors.Hand, Margin = new Thickness(1, 0, 1, 0) };
            b.MouseEnter += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x24, 255, 255, 255), TimeSpan.FromMilliseconds(110)));
            b.MouseLeave += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(idle, TimeSpan.FromMilliseconds(220)));
            return b;
        }

        void Expand(bool open, bool force = false)
        {
            if (open == _open && !force) return;
            _open = open;
            var dur = TimeSpan.FromMilliseconds(open ? 220 : 180);
            double w = CollapsedW, h = CollapsedH;
            if (open)
            {
                _row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                w = Math.Max(CollapsedW, _row.DesiredSize.Width + 20);
                h = OpenH;
                if (w + 40 > Width) { Width = w + 40; Place(); }
            }
            _pill.BeginAnimation(WidthProperty, new DoubleAnimation(w, dur) { EasingFunction = Ease });
            _pill.BeginAnimation(HeightProperty, new DoubleAnimation(h, dur) { EasingFunction = Ease });
            _row.BeginAnimation(OpacityProperty, new DoubleAnimation(open ? 1 : 0, TimeSpan.FromMilliseconds(open ? 200 : 90)) { BeginTime = open ? TimeSpan.FromMilliseconds(60) : TimeSpan.Zero });
            _strip.BeginAnimation(OpacityProperty, new DoubleAnimation(open ? 0 : 1, TimeSpan.FromMilliseconds(120)));
        }

        public void SetAlwaysOpen(bool on) { if (on) Expand(true); else if (!_pill.IsMouseOver) Expand(false); }

        /// <summary>Programa em tela cheia (vídeo, jogo, apresentação): a ilha se esconde.</summary>
        void HideOnFullscreen()
        {
            var fg = Shell.GetForegroundWindow();
            bool full = false;
            if (fg != IntPtr.Zero && Shell.ClassOf(fg) is not ("Progman" or "WorkerW" or "Shell_TrayWnd"))
            {
                GetWindowRect(fg, out var r);
                var s = System.Windows.Forms.Screen.FromHandle(fg).Bounds;
                full = r.L <= s.Left && r.T <= s.Top && r.R >= s.Right && r.B >= s.Bottom && System.Windows.Forms.Screen.FromHandle(fg).Primary;
            }
            var v = full ? Visibility.Hidden : Visibility.Visible;
            if (Visibility != v) Visibility = v;
            if (!full) Topmost = true;
        }

        static Color Parse(string hex) { try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return Color.FromRgb(0x4C, 0xC2, 0xFF); } }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    }
}
