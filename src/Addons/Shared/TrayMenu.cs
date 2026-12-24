using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons
{
    /// <summary>
    /// Menu do botão direito dos ícones da bandeja no visual do Windows 11 (o mesmo do Lumo): cantos arredondados,
    /// ícone Segoe Fluent ao lado do texto, separador fino e destaque suave ao passar o mouse. Segue o tema:
    /// escuro (#2C2C2C, texto branco) ou claro (#F9F9F9, texto cinza bem escuro, nunca preto puro).
    /// </summary>
    public sealed class TrayMenu : Window
    {
        public sealed class Item
        {
            public string Glyph, Text; public Action Act; public bool Separator;
            public static Item Sep() => new() { Separator = true };
        }

        readonly Border _box;
        readonly System.Windows.Threading.DispatcherTimer _outside;
        readonly TranslateTransform _shift = new();
        bool _closing;
        const double Sobe = 8;      // o espaço embaixo em que o menu entra; sombra não há

        public static void Show(IEnumerable<Item> items)
        {
            var m = new TrayMenu(items);
            m.Show();
        }

        TrayMenu(IEnumerable<Item> items)
        {
            bool light = ThemeKit.Light;
            var bgc = light ? Color.FromRgb(0xF9, 0xF9, 0xF9) : Color.FromRgb(0x2C, 0x2C, 0x2C);
            var fg = new SolidColorBrush(light ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Color.FromRgb(0xF2, 0xF2, 0xF2));
            var hover = new SolidColorBrush(light ? Color.FromArgb(0x0F, 0, 0, 0) : Color.FromArgb(0x14, 255, 255, 255));
            var line = new SolidColorBrush(light ? Color.FromArgb(0x14, 0, 0, 0) : Color.FromArgb(0x1A, 255, 255, 255));

            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight; UseLayoutRounding = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13; Foreground = fg;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000;

            var list = new StackPanel { Margin = new Thickness(4, 3, 4, 3) };
            foreach (var it in items)
            {
                if (it.Separator) { list.Children.Add(new Border { Height = 1, Background = line, Margin = new Thickness(-4, 3, -4, 3) }); continue; }
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.Children.Add(new TextBlock { Text = it.Glyph ?? "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Foreground = fg, VerticalAlignment = VerticalAlignment.Center });
                var t = new TextBlock { Text = it.Text, Foreground = fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) };
                Grid.SetColumn(t, 1); row.Children.Add(t);
                var b = new Border { Child = row, Padding = new Thickness(10, 5, 22, 6), CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, Margin = new Thickness(0, 1, 0, 1) };
                b.MouseEnter += (_, __) => Hover.Fundo(b, hover);
                b.MouseLeave += (_, __) => Hover.Fundo(b, Brushes.Transparent);
                var act = it.Act;
                b.MouseLeftButtonUp += (_, __) => { Dismiss(); try { act?.Invoke(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } };
                list.Children.Add(b);
            }
            _box = new Border
            {
                Background = new SolidColorBrush(bgc), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(light ? Color.FromArgb(0x1F, 0, 0, 0) : Color.FromArgb(0x24, 255, 255, 255)),
                Child = list, Margin = new Thickness(0, 0, 0, Sobe), MinWidth = 150, RenderTransform = _shift, Opacity = 0
            };
            Content = _box;

            // Fecha ao clicar fora ou quando outro programa vem para a frente. A janelinha dos ícones ocultos e a barra
            // de tarefas tomam o foco sozinhas quando o mouse passa por elas: nisso o menu continua aberto.
            Deactivated += (_, __) => { if (!IsShell(GetForegroundWindow())) Dismiss(); else Dispatcher.BeginInvoke(new Action(() => { if (!_closing) Activate(); })); };
            _outside = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            _outside.Tick += (_, __) =>
            {
                bool down = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;
                if (!down || _closing) return;
                GetCursorPos(out var p);
                if (!GetWindowRect(new WindowInteropHelper(this).Handle, out var r) || p.X < r.L || p.X > r.R || p.Y < r.T || p.Y > r.B) Dismiss();
            };
            Closed += (_, __) => _outside.Stop();
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Dismiss(); };
            SourceInitialized += (_, __) => SemSombra.Menu(new WindowInteropHelper(this).Handle);
            ContentRendered += (_, __) => Place();
        }

        // abre acima do cursor (como os menus da bandeja do Windows), sem sair da tela
        void Place()
        {
            GetCursorPos(out var p);
            var src = PresentationSource.FromVisual(this);
            double k = src?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            var wa = SystemParameters.WorkArea;
            double x = p.X / k, y = p.Y / k - ActualHeight + Sobe;
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - ActualWidth - Sobe));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - ActualHeight + Sobe));
            Left = Math.Round(x * k) / k; Top = Math.Round(y * k) / k;
            Activate();
            SetForegroundWindow(new WindowInteropHelper(this).Handle);
            Dispatcher.BeginInvoke(new Action(() => _outside.Start()), System.Windows.Threading.DispatcherPriority.Input); // o clique que abriu não conta
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _box.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            _shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(Sobe, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        }

        void Dismiss()
        {
            if (_closing) return;
            _closing = true;
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(90));
            a.Completed += (_, __) => { try { Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } };
            _box.BeginAnimation(OpacityProperty, a);
        }

        static bool IsShell(IntPtr h)
        {
            if (h == IntPtr.Zero) return true;
            var sb = new System.Text.StringBuilder(128);
            GetClassName(h, sb, sb.Capacity);
            var c = sb.ToString();
            return c is "Shell_TrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow";
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    }
}
