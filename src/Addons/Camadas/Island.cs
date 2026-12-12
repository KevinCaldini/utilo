using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Utilo.Addons.Camadas
{
    /// <summary>
    /// A ilha no alto da tela: flutua 8 px abaixo da borda, toda arredondada, com as camadas.
    /// "Sempre aberta" fica à mostra sempre que a Área de Trabalho aparece (some por cima de outros programas); "Escondida" aparece quando o mouse para na borda de cima por meio segundo
    /// e some quando ele sai. Botão direito: nova camada, editar a camada e as configurações.
    /// Some quando um programa está em tela cheia.
    /// </summary>
    public sealed class Island : Window
    {
        public const string WindowsLogo = "M3,3 h6.5 v6.5 h-6.5 Z M10.5,3 h6.5 v6.5 h-6.5 Z M3,10.5 h6.5 v6.5 h-6.5 Z M10.5,10.5 h6.5 v6.5 h-6.5 Z";
        const double Gap = 8, PillH = 50, DwellMs = 500;
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

        readonly Border _pill;
        readonly TranslateTransform _slide = new();
        readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(250) };
        readonly DispatcherTimer _edge = new() { Interval = TimeSpan.FromMilliseconds(80) };
        Popup _menu;
        bool _shown, _fullscreen, _light, _onDesktop = true;
        double _dwell, _away;

        static bool Hidden => Store.D.IslandMode == "escondida";

        public Island()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; ShowActivated = false; Title = "Camadas";
            Width = 720; Height = Gap + PillH + 24;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

            _pill = new Border
            {
                Height = PillH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, Gap, 0, 0),
                CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Padding = new Thickness(6, 0, 6, 0),
                Child = _row, RenderTransform = _slide,
                Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Direction = 270, Opacity = 0.22 }
            };
            Content = new Grid { Children = { _pill } };
            Paint();

            _pill.MouseRightButtonUp += (_, e) => { e.Handled = true; Menu(null); };
            _watch.Tick += (_, __) =>
            {
                HideOnFullscreen();
                bool desk = Desktop.IsVisible();
                if (desk != _onDesktop) { _onDesktop = desk; ApplyMode(true); }
                if (_light != (MicaWindow.SupportsLight && ThemeKit.Light)) { Paint(); Rebuild(); }
            };
            _edge.Tick += (_, __) => Edge();
            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x08000000); // ferramenta, sem foco
            };
            Loaded += (_, __) => { Place(); Rebuild(); ApplyMode(false); _watch.Start(); _edge.Start(); };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplay;
            Closed += (_, __) => { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplay; _watch.Stop(); _edge.Stop(); };
        }

        void OnDisplay(object s, EventArgs e) => Dispatcher.BeginInvoke(new Action(Place));

        void Paint()
        {
            _light = MicaWindow.SupportsLight && ThemeKit.Light;
            _pill.Background = U.B("#F2202020");
            _pill.BorderBrush = U.B("#26FFFFFF");
            Foreground = U.B("#F2F2F2");
        }

        void Place()
        {
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Top = 0;
        }

        public void Rebuild()
        {
            _row.Children.Clear();
            foreach (var l in Store.D.Layers) _row.Children.Add(LayerButton(l));
            _row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = _row.DesiredSize.Width + 14;
            if (w + 60 > Width) { Width = w + 60; Place(); }
            ApplyMode(false);
        }

        /// <summary>Muda entre sempre aberta e escondida.</summary>
        public void ApplyMode(bool animate)
        {
            // sempre aberta: só com a Área de Trabalho à mostra, nunca por cima de outros programas
            if (!Hidden) Reveal(_onDesktop || _pill.IsMouseOver || _menu?.IsOpen == true, animate);
            else if (!_pill.IsMouseOver && _menu?.IsOpen != true) Reveal(false, animate);
        }

        Border LayerButton(Layer l)
        {
            var col = U.Map(Parse(l.Color));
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
            b.MouseRightButtonUp += (_, e) => { e.Handled = true; Menu(l); };
            return b;
        }

        static Border Button(UIElement content, string tip, bool selected)
        {
            if (content is FrameworkElement fe) { fe.HorizontalAlignment = HorizontalAlignment.Center; fe.VerticalAlignment = VerticalAlignment.Center; }
            var idle = selected ? U.A(0x1F, 255, 255, 255) : Colors.Transparent;
            var bg = new SolidColorBrush(idle);
            var b = new Border { Width = 38, Height = 36, CornerRadius = new CornerRadius(6), Background = bg, Child = new Grid { Children = { content } }, ToolTip = tip, Cursor = Cursors.Hand, Margin = new Thickness(1, 0, 1, 0) };
            b.MouseEnter += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(U.A(0x24, 255, 255, 255), TimeSpan.FromMilliseconds(110)));
            b.MouseLeave += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(idle, TimeSpan.FromMilliseconds(220)));
            return b;
        }

        // ---------------- escondida: aparece com o mouse parado na borda de cima ----------------

        void Edge()
        {
            if (!Hidden || _fullscreen || !IsVisible) { _dwell = 0; return; }
            if (_menu?.IsOpen == true) { _away = 0; return; }
            GetCursorPos(out var p);
            var s = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            double half = (_row.DesiredSize.Width / 2 + 160) * scale;
            bool atEdge = p.Y <= s.Top + 1 && p.X >= s.Left && p.X < s.Right && Math.Abs(p.X - (s.Left + s.Width / 2.0)) <= half;
            if (!_shown)
            {
                _dwell = atEdge ? _dwell + _edge.Interval.TotalMilliseconds : 0;
                if (_dwell >= DwellMs) { _dwell = 0; _away = 0; Reveal(true, true); }
                return;
            }
            bool near = atEdge || _pill.IsMouseOver || p.Y <= s.Top + (Gap + PillH + 6) * scale && Math.Abs(p.X - (s.Left + s.Width / 2.0)) <= half;
            _away = near ? 0 : _away + _edge.Interval.TotalMilliseconds;
            if (_away >= 600) { _away = 0; Reveal(false, true); }
        }

        void Reveal(bool show, bool animate)
        {
            if (show == _shown && _pill.Visibility == (show ? Visibility.Visible : Visibility.Hidden)) return;
            _shown = show;
            var ease = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn };
            var dur = TimeSpan.FromMilliseconds(animate ? (show ? 220 : 160) : 0);
            if (show) _pill.Visibility = Visibility.Visible;
            _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(show ? 0 : -(Gap + PillH + 4), dur) { EasingFunction = ease });
            var fade = new DoubleAnimation(show ? 1 : 0, dur) { EasingFunction = ease };
            if (!show) fade.Completed += (_, __) => { if (!_shown) _pill.Visibility = Visibility.Hidden; };
            _pill.BeginAnimation(OpacityProperty, fade);
        }

        // ---------------- botão direito ----------------

        void Menu(Layer l)
        {
            _menu?.SetCurrentValue(Popup.IsOpenProperty, false);
            var list = new StackPanel { Margin = new Thickness(4) };
            var pop = new Popup { PlacementTarget = _pill, Placement = PlacementMode.MousePoint, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
            void Item(string glyph, string text, Action act)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 14, Width = 18, VerticalAlignment = VerticalAlignment.Center, Foreground = U.B("#E0E0E0") });
                row.Children.Add(new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(10, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, Foreground = U.B("#F2F2F2") });
                var bg = new SolidColorBrush(Colors.Transparent);
                var b = new Border { Child = row, Padding = new Thickness(10, 7, 24, 7), CornerRadius = new CornerRadius(4), Background = bg, Cursor = Cursors.Hand };
                b.MouseEnter += (_, __) => bg.Color = U.A(0x14, 255, 255, 255);
                b.MouseLeave += (_, __) => bg.Color = Colors.Transparent;
                b.MouseLeftButtonUp += (_, __) => { pop.IsOpen = false; try { act(); } catch (Exception ex) { Shell.Log("menu: " + ex.Message); } };
                list.Children.Add(b);
            }
            Item("", "Nova camada", () => Entry.Window().NewLayer());
            if (l != null) Item("", "Editar \"" + l.Name + "\"", () => Entry.Window().Edit(l));
            list.Children.Add(new Border { Height = 1, Background = U.B("#18FFFFFF"), Margin = new Thickness(6, 4, 6, 4) });
            Item("", "Configurações", () => Entry.Window().BringUp());
            pop.Child = new Border
            {
                Background = U.B("#2C2C2C"), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                BorderBrush = U.B("#30FFFFFF"), Child = list, Margin = new Thickness(8),
                Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.35 }
            };
            ((Border)pop.Child).SetValue(TextElement.FontFamilyProperty, FontFamily);
            pop.Closed += (_, __) => { if (_menu == pop) _menu = null; };
            _menu = pop;
            pop.IsOpen = true;
        }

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
            _fullscreen = full;
            var v = full ? Visibility.Hidden : Visibility.Visible;
            if (Visibility != v) Visibility = v;
            if (!full) Topmost = true;
        }

        static Color Parse(string hex) { try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return Color.FromRgb(0x4C, 0xC2, 0xFF); } }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    }
}
