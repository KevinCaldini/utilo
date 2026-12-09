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
    /// Janelinha que aparece ao lado do Utilo ao clicar num card: um vídeo curto em loop mostrando a função, com o nome e para que serve.
    /// Não rouba o foco do painel (fecha junto com ele).
    /// </summary>
    public sealed class DemoWindow : Window
    {
        readonly Border _surface;
        readonly MediaElement _video;
        readonly TextBlock _title, _desc;
        readonly Path _glyph;
        readonly Border _videoBox;
        string _id;

        public DemoWindow()
        {
            Title = "Utilo";
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Width = 440;
            SizeToContent = SizeToContent.Height;
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 12;
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(-1), UseAeroCaptionButtons = false });

            _video = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Stop, IsMuted = true, Stretch = Stretch.UniformToFill };
            _video.MediaEnded += (s, e) => { _video.Position = TimeSpan.Zero; _video.Play(); };
            _video.MediaFailed += (s, e) => { Log.Write("vídeo " + _id + ": " + e.ErrorException?.Message); _videoBox.Visibility = Visibility.Collapsed; };
            _videoBox = new Border
            {
                Height = 232, CornerRadius = new CornerRadius(6), Margin = new Thickness(10, 10, 10, 0), ClipToBounds = true,
                Background = new SolidColorBrush(Color.FromRgb(0x10, 0x2A, 0x4C)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x17, 255, 255, 255)), BorderThickness = new Thickness(1)
            };
            var vg = new Grid();
            vg.Children.Add(_video);
            _videoBox.Child = vg;
            _videoBox.SizeChanged += (s, e) =>
                vg.Clip = new RectangleGeometry(new Rect(0, 0, _videoBox.ActualWidth - 2, _videoBox.ActualHeight - 2), 5, 5);

            _glyph = new Path { Width = 18, Height = 18, Stretch = Stretch.Uniform, StrokeThickness = 1.4, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) };
            _title = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _desc = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)), FontSize = 12, Margin = new Thickness(0, 4, 0, 0), LineHeight = 17 };
            var close = new Button { Width = 28, Height = 28, Focusable = false, Cursor = Cursors.Hand, ToolTip = "Fechar", VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, -6, -6, 0), Template = CloseTemplate() };
            close.Click += (s, e) => HideNow();

            var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
            text.Children.Add(_title);
            text.Children.Add(_desc);
            var info = new Grid { Margin = new Thickness(18, 14, 14, 16) };
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            info.ColumnDefinitions.Add(new ColumnDefinition());
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            info.Children.Add(_glyph);
            Grid.SetColumn(text, 1); info.Children.Add(text);
            Grid.SetColumn(close, 2); info.Children.Add(close);

            var root = new StackPanel();
            root.Children.Add(_videoBox);
            root.Children.Add(info);
            _surface = new Border { Child = root, RenderTransform = new TranslateTransform() };
            Content = _surface;

            SourceInitialized += (s, e) => ApplyBackdrop(new WindowInteropHelper(this).Handle);
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) HideNow(); };
        }

        public bool IsOpen => IsVisible;

        /// <summary>Mostra a função ao lado do painel (rect do painel em pixels de tela).</summary>
        public void ShowFor(string id, string title, string description, Geometry glyph, Brush color, int px, int py, int pw, int ph)
        {
            _id = id;
            _title.Text = title;
            _desc.Text = description;
            _glyph.Data = glyph;
            _glyph.Stroke = color;
            var file = System.IO.Path.Combine(AppContext.BaseDirectory, "videos", id + ".mp4");
            if (File.Exists(file))
            {
                _videoBox.Visibility = Visibility.Visible;
                _video.Source = new Uri(file);
                _video.Position = TimeSpan.Zero;
                _video.Play();
            }
            else { _video.Stop(); _video.Source = null; _videoBox.Visibility = Visibility.Collapsed; }

            bool wasOpen = IsVisible;
            if (!wasOpen) { Opacity = 0; Left = -32000; Top = -32000; Show(); }
            UpdateLayout();
            Place(px, py, pw, ph);
            if (!wasOpen) Pop();
        }

        void Place(int px, int py, int pw, int ph)
        {
            double sc = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            var scr = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(px, py, Math.Max(pw, 1), Math.Max(ph, 1))).WorkingArea;
            int w = (int)Math.Round(ActualWidth * sc), h = (int)Math.Round(ActualHeight * sc), gap = (int)Math.Round(12 * sc);
            int x = px - w - gap;
            if (x < scr.Left) x = px + pw + gap;
            if (x + w > scr.Right) x = Math.Max(scr.Left, scr.Right - w);
            int y = py + ph - h; // alinha com o pé do painel
            y = Math.Max(scr.Top + gap, Math.Min(y, scr.Bottom - h - gap));
            Left = x / sc;
            Top = y / sc;
        }

        // sobe um pouquinho e aparece, como os painéis do Windows 11
        void Pop()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            ((TranslateTransform)_surface.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        }

        public void HideNow()
        {
            if (!IsVisible) return;
            _video.Stop();
            BeginAnimation(OpacityProperty, null);
            Hide();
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

        void ApplyBackdrop(IntPtr h)
        {
            bool ok = false;
            try
            {
                int dark = 1; DwmSetWindowAttribute(h, 20, ref dark, 4);
                int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4);
                if (Environment.OSVersion.Version.Build >= 22621)
                {
                    var src = HwndSource.FromHwnd(h);
                    if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                    var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                    DwmExtendFrameIntoClientArea(h, ref m);
                    int type = 3;
                    ok = DwmSetWindowAttribute(h, 38, ref type, 4) == 0;
                }
            }
            catch (Exception ex) { Log.Write("backdrop vídeo: " + ex.Message); }
            int style = Native.GetWindowLong(h, -16);
            Native.SetWindowLong(h, -16, style & ~(0x00080000 | 0x00020000 | 0x00010000));
            // não rouba o foco do painel do Utilo
            Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW | 0x08000000 /*NOACTIVATE*/);
            _surface.Background = ok ? new SolidColorBrush(Color.FromArgb(0xD6, 0x24, 0x24, 0x24)) : new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
        }

        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int Left, Right, Top, Bottom; }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
    }
}
