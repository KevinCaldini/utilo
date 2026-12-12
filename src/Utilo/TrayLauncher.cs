using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Utilo
{
    /// <summary>
    /// Clique no ícone do Utilo na barra de tarefas: um painel simples no centro, logo acima da barra, com as extensões
    /// instaladas que abrem uma tela ou acionam uma função. Sai de dentro da borda da barra, como os painéis do Windows 11.
    /// </summary>
    public sealed class TrayLauncher : Window
    {
        const double Gap = 12, ItemW = 92, ItemH = 88, Cols = 4;
        static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        public static DateTime LastClosed;
        readonly App _app;
        readonly Border _panel;
        readonly TranslateTransform _slide = new();
        bool _closing;

        public TrayLauncher(App app)
        {
            _app = app;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; Title = "Utilo"; UseLayoutRounding = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); Foreground = Ui.B("#F2F2F2");

            var apps = Addon.All.Where(a => a.Installed && a.Opens && !App.Config.Paused.Contains(a.Id)).ToList();
            var grid = new WrapPanel { ItemWidth = ItemW, ItemHeight = ItemH, Width = Math.Max(1, Math.Min(Cols, apps.Count)) * ItemW, Margin = new Thickness(8, 10, 8, 6) };
            foreach (var a in apps) grid.Children.Add(Item(a));
            if (apps.Count == 0)
                grid.Children.Add(new TextBlock { Text = "Nenhuma extensão para abrir", FontSize = 12, Foreground = Ui.B("#A8A8A8"), Margin = new Thickness(8, 20, 8, 20) });
            if (apps.Count == 0) grid.Width = double.NaN;

            // rodapé: abrir o Utilo
            var open = Row("", "Abrir o Utilo", () => { Close(); _app.ShowHub(null); });
            var foot = new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Ui.B("#14FFFFFF"), Background = Ui.B("#0AFFFFFF"), Padding = new Thickness(8, 6, 8, 6), CornerRadius = new CornerRadius(0, 0, 8, 8), Child = open };

            _panel = new Border
            {
                CornerRadius = new CornerRadius(8), Background = Ui.B("#F22C2C2C"), BorderBrush = Ui.B("#30FFFFFF"), BorderThickness = new Thickness(1),
                Child = new StackPanel { Children = { grid, foot } }, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(20, 20, 20, Gap), RenderTransform = _slide,
                Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = 0.35 }
            };
            // a janela vai até a borda da barra e corta o que está abaixo: o painel nasce de dentro da barra
            Content = new Grid { ClipToBounds = true, Children = { _panel } };
            SizeToContent = SizeToContent.WidthAndHeight;
            Deactivated += (_, __) => Retract();
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Retract(); };
            ContentRendered += (_, __) => Rise();
            Loaded += (_, __) => Place();
            _panel.Opacity = 0;
        }

        void Place()
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Left + (wa.Width - ActualWidth) / 2;
            Top = wa.Bottom - ActualHeight;
        }

        void Rise()
        {
            double h = _panel.ActualHeight + Gap;
            _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(h, 0, TimeSpan.FromMilliseconds(280)) { EasingFunction = EaseOut });
            _panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            Activate();
        }

        public void Retract()
        {
            if (_closing) return;
            _closing = true;
            LastClosed = DateTime.Now;
            double h = _panel.ActualHeight + Gap;
            var down = new DoubleAnimation(h, TimeSpan.FromMilliseconds(170)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            down.Completed += (_, __) => { try { Close(); } catch { } };
            _slide.BeginAnimation(TranslateTransform.YProperty, down);
            _panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)) { BeginTime = TimeSpan.FromMilliseconds(40) });
        }

        FrameworkElement Item(Addon a)
        {
            var tile = Ui.Tile(a.Glyph, a.Color, 40);
            tile.HorizontalAlignment = HorizontalAlignment.Center;
            tile.Margin = new Thickness(0, 10, 0, 7);
            var name = new TextBlock { Text = a.Title, FontSize = 11.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 30, Margin = new Thickness(4, 0, 4, 0) };
            var bg = new SolidColorBrush(Colors.Transparent);
            var b = new Border { Child = new StackPanel { Children = { tile, name } }, Background = bg, CornerRadius = new CornerRadius(6), Margin = new Thickness(2), Cursor = Cursors.Hand, ToolTip = a.Title };
            b.MouseEnter += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x14, 255, 255, 255), TimeSpan.FromMilliseconds(110)));
            b.MouseLeave += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Colors.Transparent, TimeSpan.FromMilliseconds(200)));
            b.MouseLeftButtonDown += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x0C, 255, 255, 255), TimeSpan.FromMilliseconds(60)));
            b.MouseLeftButtonUp += (_, __) => { Close(); _app.LaunchAddon(a); };
            return b;
        }

        static Border Row(string glyph, string text, Action act)
        {
            var bg = new SolidColorBrush(Colors.Transparent);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Icon(glyph, 14, "#E0E0E0"), new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(10, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center } } };
            var b = new Border { Child = row, Padding = new Thickness(10, 7, 12, 7), CornerRadius = new CornerRadius(4), Background = bg, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left };
            b.MouseEnter += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x14, 255, 255, 255), TimeSpan.FromMilliseconds(110)));
            b.MouseLeave += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Colors.Transparent, TimeSpan.FromMilliseconds(200)));
            b.MouseLeftButtonUp += (_, __) => act();
            return b;
        }
    }
}
