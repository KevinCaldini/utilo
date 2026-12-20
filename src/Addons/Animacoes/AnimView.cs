using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Utilo.Addons.Animacoes
{
    /// <summary>Opções das animações: ligar cada gatilho, escolher a animação de cada um e testar na hora.</summary>
    sealed class AnimView : UserControl
    {
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

        readonly PanelWindow _panel;
        readonly StackPanel _page = new() { Margin = new Thickness(12, 0, 12, 24) };
        readonly ScrollViewer _scroll;
        readonly Button _back;
        readonly FrameworkElement _headIcon;
        Action _backAct;

        public AnimView(PanelWindow panel)
        {
            _panel = panel;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Animacoes;component/Theme.xaml") });
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());

            var head = new Grid { Margin = new Thickness(18, 14, 14, 10), MinHeight = 28 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            _headIcon = AppIcon();
            head.Children.Add(_headIcon);
            _back = new Button { Width = 28, Height = 28, Margin = new Thickness(-6, -4, -4, -4), ToolTip = "Voltar", Visibility = Visibility.Collapsed, Content = Glyph("\uE72B", 12, null) };
            _back.SetResourceReference(StyleProperty, "IconButton");
            _back.Click += (_, __) => GoBack();
            head.Children.Add(_back);
            var title = new TextBlock { Text = "Animações", Margin = new Thickness(12, 0, 8, 1) };
            title.SetResourceReference(StyleProperty, "PageTitle");
            Grid.SetColumn(title, 1);
            head.Children.Add(title);
            root.Children.Add(head);

            _scroll = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            _scroll.SetResourceReference(StyleProperty, "OverlayScroll");
            Grid.SetRow(_scroll, 1);
            root.Children.Add(_scroll);
            Content = root;
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; GoBack(); } };
        }

        public void Prepare(Action back)
        {
            _backAct = back;
            _back.Visibility = back != null ? Visibility.Visible : Visibility.Collapsed;
            _headIcon.Visibility = back != null ? Visibility.Collapsed : Visibility.Visible;
            Fill();
            _scroll.ScrollToTop();
        }

        void GoBack()
        {
            if (_backAct == null) { _panel.HidePanel(); return; }
            _backAct();
            _panel.HideNow();
        }

        void Fill()
        {
            var c = Settings.Current;
            _page.Children.Clear();

            _page.Children.Add(Section("Mover para a lixeira"));
            var trash = new StackPanel();
            trash.Children.Add(SwitchRow("Animar ao mover para a lixeira", c.Trash, on => { c.Trash = on; Settings.Touch(); }));
            trash.Children.Add(Options("lixeira", c.TrashPreset, id => { c.TrashPreset = id; Settings.Touch(); },
                ("gravidade", "Lixeira com gravidade", Glyph("\uE74D", 15, "#4CC2FF")),
                ("buraconegro", "Buraco negro", HoleIcon())));
            trash.Children.Add(TestButton(TestTrash));
            _page.Children.Add(Card(trash));

            _page.Children.Add(Section("Captura de tela"));
            var shot = new StackPanel();
            shot.Children.Add(SwitchRow("Animar ao capturar a tela", c.Shot, on => { c.Shot = on; Settings.Touch(); }));
            shot.Children.Add(Options("captura", c.ShotPreset, id => { c.ShotPreset = id; Settings.Touch(); },
                ("iniciar", "Voar até o Iniciar", StartIcon()),
                ("flash", "Flash e encolher", Glyph("\uE722", 15, "#FCD34D"))));
            shot.Children.Add(TestButton(TestShot));
            _page.Children.Add(Card(shot));

            _page.Children.Add(Section("Minimizar e restaurar"));
            var min = new StackPanel();
            min.Children.Add(SwitchRow("Animar ao minimizar e restaurar", c.MinRestore, on => { c.MinRestore = on; Settings.Touch(); MinWatch.Current?.Refresh(); }));
            min.Children.Add(Options("minimizar", c.MinPreset, id => { c.MinPreset = id; Settings.Touch(); },
                (Minimizar.Papel, "Papel amassado", PaperIcon()),
                (Minimizar.Tecido, "Pinça de tecido (só ao minimizar)", PinchIcon()),
                (Minimizar.Genio, "Gênio", GenieIcon())));
            min.Children.Add(TestButton(() => MinWatch.Previa(Settings.Current.MinPreset)));
            _page.Children.Add(Card(min));

            _page.Children.Add(Section("Geral"));
            _page.Children.Add(Card(SwitchRow("Também sobre jogos e tela cheia", c.Fullscreen, on => { c.Fullscreen = on; Settings.Touch(); })));
        }

        static void TestTrash()
        {
            var at = Native.Cursor();
            BitmapSource icon = null;
            try { icon = ShellImage.Get(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), 96); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Efeitos.Trash(at, icon != null ? new List<BitmapSource> { icon } : null, 1, Settings.Current.TrashPreset, test: true);
        }

        static void TestShot()
        {
            var at = Native.Cursor();
            try
            {
                // uma captura de verdade do monitor onde o mouse está
                var m = Native.MonitorAt(at).Full;
                using var bmp = new System.Drawing.Bitmap(m.W, m.H, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(m.L, m.T, 0, 0, new System.Drawing.Size(m.W, m.H));
                Efeitos.Screenshot(at, ShotWatch.Shrink(bmp, 720), Settings.Current.ShotPreset, test: true);
            }
            catch (Exception ex) { Shell.Log("testar captura: " + ex.Message); }
        }

        FrameworkElement SwitchRow(string text, bool on, Action<bool> set)
        {
            var line = new Grid { MinHeight = 32 };
            line.ColumnDefinitions.Add(new ColumnDefinition()); line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var sw = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            sw.SetResourceReference(StyleProperty, "Switch");
            sw.Checked += (_, __) => set(true);
            sw.Unchecked += (_, __) => set(false);
            Grid.SetColumn(sw, 1); line.Children.Add(sw);
            return line;
        }

        FrameworkElement Options(string group, string current, Action<string> pick, params (string id, string text, FrameworkElement icon)[] list)
        {
            var sp = new StackPanel { Margin = new Thickness(-8, 10, -8, 0) };
            for (int i = 0; i < list.Length; i++)
            {
                var (id, text, icon) = list[i];
                var rb = new RadioButton { GroupName = group, IsChecked = current == id, Margin = new Thickness(0, 0, 0, i == list.Length - 1 ? 0 : 2) };
                rb.SetResourceReference(StyleProperty, "OptionRow");
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var holder = new Grid { Width = 20, Height = 20, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                holder.Children.Add(icon);
                row.Children.Add(holder);
                row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
                rb.Content = row;
                rb.Checked += (_, __) => pick(id);
                sp.Children.Add(rb);
            }
            return sp;
        }

        static FrameworkElement TestButton(Action run)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = "\uE768", FontFamily = IconFont, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) });
            sp.Children.Add(new TextBlock { Text = "Testar", VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = sp, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
            b.SetResourceReference(StyleProperty, "Pill");
            b.Click += (_, __) => run();
            return b;
        }

        /// <summary>O mesmo ícone da extensão no Utilo (as duas estrelas do catálogo, na cor dela).</summary>
        static FrameworkElement AppIcon()
        {
            var c = (Color)ColorConverter.ConvertFromString("#A78BFA");
            Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
            var g = new LinearGradientBrush(Mix(c, Colors.White, 0.32), c, 90); g.Freeze();
            var d = new SolidColorBrush(Mix(c, Colors.Black, 0.22)); d.Freeze();
            var canvas = new Canvas { Width = 20, Height = 20 };
            canvas.Children.Add(new Path { Data = Geometry.Parse("M9.5,2 Q10.5,7.8 16.2,9 Q10.5,10.2 9.5,16 Q8.5,10.2 2.8,9 Q8.5,7.8 9.5,2 Z"), Fill = g });
            canvas.Children.Add(new Path { Data = Geometry.Parse("M15.6,12.6 Q16,14.8 18.2,15.3 Q16,15.8 15.6,18 Q15.2,15.8 13,15.3 Q15.2,14.8 15.6,12.6 Z"), Fill = d });
            return new Viewbox { Width = 18, Height = 18, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
        }

        static FrameworkElement HoleIcon()
        {
            var g = new Grid { Width = 20, Height = 20 };
            g.Children.Add(new Ellipse { Width = 18, Height = 18, Fill = Hex("#08080A"), Stroke = Hex("#D6DAE0"), StrokeThickness = 1.6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            g.Children.Add(new Path { Data = Geometry.Parse("M6.2,12.5 A4.6,4.6 0 0 1 8.5,6.4"), Stroke = Hex("#80848C"), StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            return g;
        }

        static FrameworkElement PaperIcon()
        {
            var g = new Grid { Width = 20, Height = 20 };
            g.Children.Add(new Path { Data = Geometry.Parse("M10,2.2 L14.6,3.6 L17.6,7.4 L17.2,12.6 L14.2,16.6 L9.4,17.8 L5,15.8 L2.6,11.4 L3.4,6.4 L6.6,3.2 Z"), Fill = Hex("#F1F5F9"), Stroke = Hex("#94A3B8"), StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round });
            g.Children.Add(new Path { Data = Geometry.Parse("M6.6,3.2 L9,9 L14.6,3.6 M9,9 L2.6,11.4 M9,9 L9.4,17.8 M9,9 L17.2,12.6"), Stroke = Hex("#94A3B8"), StrokeThickness = 0.9, StrokeLineJoin = PenLineJoin.Round });
            return g;
        }

        static FrameworkElement PinchIcon()
        {
            var g = new Grid { Width = 20, Height = 20 };
            g.Children.Add(new Path { Data = Geometry.Parse("M2.5,3.5 Q10,8 17.5,3.5 Q12,10 17.5,16.5 Q10,12 2.5,16.5 Q8,10 2.5,3.5 Z"), Fill = Hex("#5EEAD4"), Opacity = 0.9 });
            g.Children.Add(new Ellipse { Width = 3.4, Height = 3.4, Fill = Hex("#0F766E"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            return g;
        }

        static FrameworkElement GenieIcon()
        {
            var g = new Grid { Width = 20, Height = 20 };
            g.Children.Add(new Path { Data = Geometry.Parse("M2.5,2.5 H17.5 V6.5 C17.5,11 12.2,12 11.4,17.5 H8.6 C7.8,12 2.5,11 2.5,6.5 Z"), Fill = Hex("#A78BFA") });
            g.Children.Add(new Rectangle { Width = 8, Height = 1.6, RadiusX = 0.8, RadiusY = 0.8, Fill = Hex("#A78BFA"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 0.6) });
            return g;
        }

        static FrameworkElement StartIcon()
        {
            var g = new Canvas { Width = 20, Height = 20 };
            foreach (var (x, y) in new[] { (2.5, 2.5), (10.5, 2.5), (2.5, 10.5), (10.5, 10.5) })
            {
                var r = new Rectangle { Width = 7, Height = 7, RadiusX = 1, RadiusY = 1, Fill = Hex("#4CC2FF") };
                Canvas.SetLeft(r, x); Canvas.SetTop(r, y);
                g.Children.Add(r);
            }
            return g;
        }

        static Border Card(UIElement child)
        {
            var b = new Border { Child = child };
            b.SetResourceReference(StyleProperty, "Card");
            return b;
        }

        static TextBlock Section(string text)
        {
            var t = new TextBlock { Text = text, Margin = new Thickness(6, 8, 0, 6) };
            t.SetResourceReference(StyleProperty, "Section");
            return t;
        }

        static TextBlock Glyph(string g, double size, string color)
        {
            var t = new TextBlock { Text = g, FontFamily = IconFont, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            if (color != null) t.Foreground = Hex(color);
            return t;
        }

        static SolidColorBrush Hex(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }
    }
}
