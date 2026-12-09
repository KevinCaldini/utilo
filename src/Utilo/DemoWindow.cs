using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Utilo
{
    /// <summary>
    /// Janela que abre ao clicar num card: grande e no centro da tela (como a prévia do Espiar), com o vídeo curto em loop
    /// mostrando a função, o nome no cabeçalho e para que serve no rodapé. Não rouba o foco do painel (fecha junto com ele).
    /// </summary>
    public sealed class DemoWindow : Window
    {
        const double Pad = 24; // espaço da sombra
        readonly Border _card;
        readonly ScaleTransform _pop = new(1, 1);
        readonly MediaElement _video;
        readonly TextBlock _title, _desc;
        readonly Path _glyph;
        readonly Border _videoBox;
        string _id;

        public DemoWindow()
        {
            Title = "Utilo";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 12;
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));

            _video = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Stop, IsMuted = true, Stretch = Stretch.UniformToFill };
            _video.MediaEnded += (s, e) => { _video.Position = TimeSpan.Zero; _video.Play(); };
            _video.MediaFailed += (s, e) => { Log.Write("vídeo " + _id + ": " + e.ErrorException?.Message); _videoBox.Visibility = Visibility.Collapsed; };
            var vg = new Grid();
            vg.Children.Add(_video);
            _videoBox = new Border
            {
                CornerRadius = new CornerRadius(6), Margin = new Thickness(12, 0, 12, 0), ClipToBounds = true,
                Background = new SolidColorBrush(Color.FromRgb(0x10, 0x2A, 0x4C)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x17, 255, 255, 255)), BorderThickness = new Thickness(1),
                Child = vg
            };
            _videoBox.SizeChanged += (s, e) =>
                vg.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, _videoBox.ActualWidth - 2), Math.Max(0, _videoBox.ActualHeight - 2)), 5, 5);

            // cabeçalho: ícone, nome e fechar
            _glyph = new Path { Width = 18, Height = 18, Stretch = Stretch.Uniform, StrokeThickness = 1.4, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center };
            _title = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 1) };
            var close = new Button { Width = 32, Height = 28, Focusable = false, Cursor = Cursors.Hand, ToolTip = "Fechar", VerticalAlignment = VerticalAlignment.Center, Template = CloseTemplate() };
            close.Click += (s, e) => HideNow();
            var head = new Grid { Height = 48, Margin = new Thickness(18, 0, 10, 0) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(_glyph);
            Grid.SetColumn(_title, 1); head.Children.Add(_title);
            Grid.SetColumn(close, 2); head.Children.Add(close);

            // rodapé: para que serve
            _desc = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)), FontSize = 13.5, LineHeight = 20, Margin = new Thickness(20, 14, 20, 18) };

            var root = new StackPanel();
            root.Children.Add(head);
            root.Children.Add(_videoBox);
            root.Children.Add(_desc);
            _card = new Border
            {
                Margin = new Thickness(Pad),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(0xF7, 0x29, 0x29, 0x2B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 8, Direction = 270, Opacity = 0.5, Color = Colors.Black },
                Child = root,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _pop
            };
            Content = _card;

            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                // não rouba o foco do painel do Utilo
                Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW | 0x08000000 /*NOACTIVATE*/);
            };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) HideNow(); };
        }

        public bool IsOpen => IsVisible;

        /// <summary>Mostra a função no centro do monitor do painel (rect do painel em pixels de tela).</summary>
        public void ShowFor(string id, string title, string description, Geometry glyph, Brush color, int px, int py, int pw, int ph)
        {
            if (_closing)
            {
                _closing = false;
                BeginAnimation(OpacityProperty, null); Opacity = 1;
                _pop.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _pop.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            }
            _id = id;
            _title.Text = title;
            _desc.Text = description;
            _glyph.Data = glyph;
            _glyph.Stroke = color;

            var scr = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(px, py, Math.Max(pw, 1), Math.Max(ph, 1))).WorkingArea;
            bool wasOpen = IsVisible;
            if (!wasOpen) { Opacity = 0; Left = scr.Left; Top = scr.Top; Show(); }
            double sc = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            // vídeo grande: 62% da largura da tela, até 960, sem passar de 62% da altura
            double vw = Math.Min(960, scr.Width / sc * 0.62);
            double vh = vw * 9 / 16;
            double maxVh = scr.Height / sc * 0.62;
            if (vh > maxVh) { vh = maxVh; vw = vh * 16 / 9; }
            _videoBox.Width = vw; _videoBox.Height = vh;
            _desc.MaxWidth = vw - 16;

            var file = System.IO.Path.Combine(AppContext.BaseDirectory, "videos", id + ".mp4");
            if (File.Exists(file))
            {
                _videoBox.Visibility = Visibility.Visible;
                _video.Source = new Uri(file);
                _video.Position = TimeSpan.Zero;
                _video.Play();
            }
            else { _video.Stop(); _video.Source = null; _videoBox.Visibility = Visibility.Collapsed; }

            UpdateLayout();
            Left = (scr.Left + (scr.Width - ActualWidth * sc) / 2) / sc;
            Top = (scr.Top + (scr.Height - ActualHeight * sc) / 2) / sc;
            if (!wasOpen) Pop();
        }

        // aparece crescendo um pouquinho e acendendo, como as janelas do Windows 11
        void Pop()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var d = TimeSpan.FromMilliseconds(200);
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            _pop.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, d) { EasingFunction = ease });
            _pop.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, d) { EasingFunction = ease });
        }

        bool _closing;

        public void HideNow()
        {
            if (!IsVisible || _closing) return;
            _closing = true;
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            var d = TimeSpan.FromMilliseconds(120);
            var a = new DoubleAnimation(Opacity, 0, d) { EasingFunction = ease };
            a.Completed += (s, e) =>
            {
                _closing = false;
                _video.Stop();
                BeginAnimation(OpacityProperty, null);
                _pop.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _pop.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                Hide();
            };
            _pop.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0.96, d) { EasingFunction = ease });
            _pop.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 0.96, d) { EasingFunction = ease });
            BeginAnimation(OpacityProperty, a);
        }

        static ControlTemplate CloseTemplate()
        {
            var t = new ControlTemplate(typeof(Button));
            var bg = new FrameworkElementFactory(typeof(Border), "Bg");
            bg.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            bg.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            var p = new FrameworkElementFactory(typeof(Path));
            p.SetValue(Path.DataProperty, Geometry.Parse("M1,1 L9,9 M9,1 L1,9"));
            p.SetValue(Path.StrokeProperty, new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)));
            p.SetValue(Path.StrokeThicknessProperty, 1.3);
            p.SetValue(Path.StrokeStartLineCapProperty, PenLineCap.Round);
            p.SetValue(Path.StrokeEndLineCapProperty, PenLineCap.Round);
            p.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            p.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            bg.AppendChild(p);
            t.VisualTree = bg;
            var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)), "Bg"));
            t.Triggers.Add(hover);
            return t;
        }
    }
}
