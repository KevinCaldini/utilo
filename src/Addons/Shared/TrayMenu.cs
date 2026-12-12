using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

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
        readonly TranslateTransform _shift = new();
        bool _closing;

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
            var hover = light ? Color.FromArgb(0x0F, 0, 0, 0) : Color.FromArgb(0x14, 255, 255, 255);
            var line = new SolidColorBrush(light ? Color.FromArgb(0x14, 0, 0, 0) : Color.FromArgb(0x1A, 255, 255, 255));

            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight; UseLayoutRounding = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 14; Foreground = fg;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000;

            var list = new StackPanel { Margin = new Thickness(4) };
            foreach (var it in items)
            {
                if (it.Separator) { list.Children.Add(new Border { Height = 1, Background = line, Margin = new Thickness(-4, 4, -4, 4) }); continue; }
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.Children.Add(new TextBlock { Text = it.Glyph ?? "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, Foreground = fg, VerticalAlignment = VerticalAlignment.Center });
                var t = new TextBlock { Text = it.Text, Foreground = fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) };
                Grid.SetColumn(t, 1); row.Children.Add(t);
                var bg = new SolidColorBrush(Colors.Transparent);
                var b = new Border { Child = row, Padding = new Thickness(12, 8, 28, 9), CornerRadius = new CornerRadius(4), Background = bg, Margin = new Thickness(0, 1, 0, 1) };
                b.MouseEnter += (_, __) => bg.Color = hover;
                b.MouseLeave += (_, __) => bg.Color = Colors.Transparent;
                var act = it.Act;
                b.MouseLeftButtonUp += (_, __) => { Dismiss(); try { act?.Invoke(); } catch { } };
                list.Children.Add(b);
            }
            _box = new Border
            {
                Background = new SolidColorBrush(bgc), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(light ? Color.FromArgb(0x1F, 0, 0, 0) : Color.FromArgb(0x24, 255, 255, 255)),
                Child = list, Margin = new Thickness(12), MinWidth = 180, RenderTransform = _shift, Opacity = 0,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 4, Direction = 270, Opacity = light ? 0.18 : 0.4 }
            };
            Content = _box;

            Deactivated += (_, __) => Dismiss();
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Dismiss(); };
            ContentRendered += (_, __) => Place();
        }

        // abre acima do cursor (como os menus da bandeja do Windows), sem sair da tela
        void Place()
        {
            GetCursorPos(out var p);
            var src = PresentationSource.FromVisual(this);
            double k = src?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            var wa = SystemParameters.WorkArea;
            double x = p.X / k - 12, y = p.Y / k - ActualHeight + 12;
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - ActualWidth));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - ActualHeight + 12));
            Left = Math.Round(x * k) / k; Top = Math.Round(y * k) / k;
            Activate();
            SetForegroundWindow(new WindowInteropHelper(this).Handle);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _box.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            _shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        }

        void Dismiss()
        {
            if (_closing) return;
            _closing = true;
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(90));
            a.Completed += (_, __) => { try { Close(); } catch { } };
            _box.BeginAnimation(OpacityProperty, a);
        }

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    }
}
