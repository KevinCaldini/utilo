using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Utilo.Addons
{
    /// <summary>
    /// Aviso curto que aparece na tela (fora de qualquer janela), no visual do Windows 11: cartão arredondado, ícone
    /// Segoe Fluent colorido, sobe e aparece suave e some sozinho. Segue o tema claro ou escuro.
    /// </summary>
    public sealed class ScreenToast : Window
    {
        readonly TranslateTransform _shift = new(0, 10);
        readonly System.Drawing.Point _at;

        /// <summary>Mostra o aviso centralizado no ponto (em pixels da tela).</summary>
        public static void Show(string text, System.Drawing.Point at, string glyph = "", string glyphColor = "#FCE100")
            => new ScreenToast(text, at, glyph, glyphColor).Show();

        ScreenToast(string text, System.Drawing.Point at, string glyph, string glyphColor)
        {
            _at = at;
            bool light = ThemeKit.Light;
            var fg = new SolidColorBrush(light ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Color.FromRgb(0xF2, 0xF2, 0xF2));
            var icon = (Color)ColorConverter.ConvertFromString(light ? "#9D5D00" : glyphColor);

            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; UseLayoutRounding = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13; Foreground = fg; IsHitTestVisible = false;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000; Opacity = 0;

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock
            {
                Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16,
                Foreground = new SolidColorBrush(icon), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0)
            });
            row.Children.Add(new TextBlock { Text = text, Foreground = fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) });

            Content = new Border
            {
                Margin = new Thickness(16),
                Background = new SolidColorBrush(light ? Color.FromRgb(0xF9, 0xF9, 0xF9) : Color.FromRgb(0x2C, 0x2C, 0x2C)),
                BorderBrush = new SolidColorBrush(light ? Color.FromArgb(0x14, 0, 0, 0) : Color.FromArgb(0x1A, 255, 255, 255)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 16, 11),
                Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = light ? 0.14 : 0.32 },
                RenderTransform = _shift,
                Child = row
            };

            ContentRendered += (_, __) => Place();
        }

        void Place()
        {
            var src = PresentationSource.FromVisual(this);
            var m = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var p = m.Transform(new Point(_at.X, _at.Y));
            Left = Math.Round(p.X - ActualWidth / 2); Top = Math.Round(p.Y - ActualHeight / 2);

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
            _shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });

            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
            t.Tick += (_, __) =>
            {
                t.Stop();
                var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
                a.Completed += (_, ___) => Close();
                BeginAnimation(OpacityProperty, a);
            };
            t.Start();
        }
    }
}
