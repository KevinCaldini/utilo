using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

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

        /// <summary>Mostra o aviso centralizado no ponto (em pixels da tela). "foraDaGravacao": a pessoa vê, e a captura de tela não.</summary>
        public static void Show(string text, System.Drawing.Point at, string glyph = "", string glyphColor = "#FCE100", bool foraDaGravacao = false)
        {
            var t = new ScreenToast(text, at, glyph, glyphColor);
            // quem grava a tela não quer o próprio aviso no vídeo
            if (foraDaGravacao) t.SourceInitialized += (_, __) => SetWindowDisplayAffinity(new WindowInteropHelper(t).Handle, 0x11);
            t.Show();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);

        ScreenToast(string text, System.Drawing.Point at, string glyph, string glyphColor)
        {
            _at = at;
            bool light = ThemeKit.Light;
            var fg = new SolidColorBrush(light ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Color.FromRgb(0xF2, 0xF2, 0xF2));
            var icon = (Color)ColorConverter.ConvertFromString(light ? "#9D5D00" : glyphColor);

            Resources.MergedDictionaries.Add(Bordas.DoTema(light));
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
                Margin = new Thickness(0, 10, 0, 10),      // o espaço em que ele sobe ao aparecer
                Background = new SolidColorBrush(light ? Color.FromRgb(0xF9, 0xF9, 0xF9) : Color.FromRgb(0x2C, 0x2C, 0x2C)),
                Borda = Bordas.Janela,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 16, 11),
                RenderTransform = _shift,
                Child = row
            };

            SourceInitialized += (_, __) => SemSombra.Menu(new WindowInteropHelper(this).Handle);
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
