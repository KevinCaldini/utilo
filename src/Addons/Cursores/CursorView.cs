using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo.Addons.Cursores
{
    /// <summary>
    /// Opções dos cursores no painel do Utilo: ligar, os 10 estilos com prévia nas cores atuais, o tema (automático,
    /// claro, escuro ou uma cor), as cores de preenchimento e borda, 5 favoritas e a volta para os cursores do Windows.
    /// </summary>
    sealed class CursorView : UserControl
    {
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly string[] FillSwatches = { "#FFFFFF", "#2C323C", "#4CC2FF", "#5B6CF0", "#A78BFA", "#FF6B8B", "#FF8A4C", "#FCD34D", "#5ED47A", "#2EC4B6" };
        static readonly string[] BorderSwatches = { "#8A929E", "#9AA6B6", "#5F6773", "#2B6F99", "#3B3F8F", "#6B4FB8", "#A33A55", "#A35A2C", "#8C6D12", "#2F7D4A" };
        static readonly string[] Preview = { "Arrow", "Hand", "Wait", "IBeam", "SizeAll", "Crosshair" };

        readonly PanelWindow _panel;
        readonly StackPanel _page = new() { Margin = new Thickness(12, 0, 12, 24) };
        readonly ScrollViewer _scroll;
        readonly Button _back;
        readonly FrameworkElement _headIcon;
        readonly TextBlock _busy;
        Action _backAct;

        public CursorView(PanelWindow panel)
        {
            _panel = panel;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Cursores;component/Theme.xaml") });
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());

            var head = new Grid { Margin = new Thickness(18, 14, 14, 10), MinHeight = 28 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _headIcon = new TextBlock { Text = "\uE7C9", FontFamily = IconFont, FontSize = 17, Foreground = Hex("#4CC2FF"), VerticalAlignment = VerticalAlignment.Center };
            head.Children.Add(_headIcon);
            _back = new Button { Width = 28, Height = 28, Margin = new Thickness(-6, -4, -4, -4), ToolTip = "Voltar", Visibility = Visibility.Collapsed, Content = Glyph("\uE72B", 12) };
            _back.SetResourceReference(StyleProperty, "IconButton");
            _back.Click += (_, __) => GoBack();
            head.Children.Add(_back);
            var title = new TextBlock { Text = "Cursores", Margin = new Thickness(12, 0, 8, 1) };
            title.SetResourceReference(StyleProperty, "PageTitle");
            Grid.SetColumn(title, 1);
            head.Children.Add(title);
            _busy = new TextBlock { Text = "Aplicando…", FontSize = 12, Opacity = 0, VerticalAlignment = VerticalAlignment.Center, Foreground = Hex("#A8A8A8") };
            Grid.SetColumn(_busy, 2);
            head.Children.Add(_busy);
            root.Children.Add(head);

            _scroll = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            _scroll.SetResourceReference(StyleProperty, "OverlayScroll");
            Grid.SetRow(_scroll, 1);
            root.Children.Add(_scroll);
            Content = root;
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && !(e.OriginalSource is TextBox)) { e.Handled = true; GoBack(); } };
            Entry.BusyChanged += OnBusy;
        }

        void OnBusy() => Dispatcher.BeginInvoke(new Action(() =>
            _busy.BeginAnimation(OpacityProperty, new DoubleAnimation(Entry.Busy ? 1 : 0, TimeSpan.FromMilliseconds(150)))));

        // eventos estáticos seguram a tela na memória depois que a extensão é desligada
        public void Soltar() => Entry.BusyChanged -= OnBusy;

        public void Prepare(Action back)
        {
            _backAct = back;
            _back.Visibility = back != null ? Visibility.Visible : Visibility.Collapsed;
            _headIcon.Visibility = back != null ? Visibility.Collapsed : Visibility.Visible;
            Fill();
            _scroll.ScrollToTop();
        }

        public void Refresh() => Fill();

        void GoBack()
        {
            if (_backAct == null) { _panel.HidePanel(); return; }
            _backAct();
            _panel.HideNow();
        }

        void Changed()
        {
            Entry.Changed();
            double y = _scroll.VerticalOffset;
            Fill();
            _scroll.ScrollToVerticalOffset(y);
        }

        void Fill()
        {
            var c = Settings.Current;
            var pal = Entry.CurrentPalette();
            _page.Children.Clear();

            // ligar + prévia grande do estilo escolhido
            var top = new StackPanel();
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition()); line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(new TextBlock { Text = "Usar os cursores do Utilo", FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var sw = new CheckBox { IsChecked = c.Enabled, VerticalAlignment = VerticalAlignment.Center };
            sw.SetResourceReference(StyleProperty, "Switch");
            sw.Checked += (_, __) => Entry.SetEnabled(true);
            sw.Unchecked += (_, __) => Entry.SetEnabled(false);
            Grid.SetColumn(sw, 1); line.Children.Add(sw);
            top.Children.Add(line);
            var stage = new UniformGrid { Columns = Preview.Length };
            foreach (var role in Preview) stage.Children.Add(Shot(role, c.Style, pal, 40, 32, c.Shrink, c.OutlineWidth));
            var preview = Stage(stage, Painter.Effective(c.Style, pal));
            preview.Margin = new Thickness(0, 12, 0, 0); // mesmo respiro entre título e conteúdo dos outros cards
            top.Children.Add(preview);
            _page.Children.Add(Card(top));

            // estilos
            _page.Children.Add(Section("Estilo"));
            var grid = new UniformGrid { Columns = 2, Margin = new Thickness(-3, 0, -3, 3) };
            foreach (var s in Styles.All) grid.Children.Add(StyleTile(s, pal, s.Id == c.Style));
            _page.Children.Add(grid);

            // tamanho
            _page.Children.Add(Section("Tamanho"));
            var sizes = new StackPanel();
            sizes.Children.Add(SizeOption("pequeno", "Pequeno"));
            sizes.Children.Add(SizeOption("medio", "Médio"));
            sizes.Children.Add(SizeOption("grande", "Grande", last: true));
            var sizeCard = Card(sizes); sizeCard.Padding = new Thickness(4);
            _page.Children.Add(sizeCard);

            // contorno escuro em volta (some menos em fundo branco)
            _page.Children.Add(Section("Contorno"));
            var outl = new StackPanel();
            outl.Children.Add(OutlineOption("nenhum", "Sem contorno"));
            outl.Children.Add(OutlineOption("fino", "Fino"));
            outl.Children.Add(OutlineOption("medio", "Médio"));
            outl.Children.Add(OutlineOption("grosso", "Grosso", last: true));
            var outlCard = Card(outl); outlCard.Padding = new Thickness(4);
            _page.Children.Add(outlCard);

            // tema / cor
            _page.Children.Add(Section("Cor"));
            var modes = new StackPanel();
            modes.Children.Add(Option("auto", "Automático (segue o Windows)", Swatch(new LinearGradientBrush(Tint.Parse("#FFFFFF"), Tint.Parse("#2C323C"), 45))));
            modes.Children.Add(Option("claro", "Claro", Swatch(new SolidColorBrush(Palette.Light.Fill))));
            modes.Children.Add(Option("escuro", "Escuro", Swatch(new SolidColorBrush(Palette.Dark.Fill))));
            modes.Children.Add(Option("cor", "Personalizada", Swatch(new SolidColorBrush(Tint.Parse(c.Fill))), last: true));
            var modeCard = Card(modes); modeCard.Padding = new Thickness(4);
            _page.Children.Add(modeCard);
            if (c.Mode == "cor") _page.Children.Add(ColorCard());

            // favoritas: 5 lugares (sempre visíveis: um clique aplica, o lugar vazio guarda a cor de agora)
            _page.Children.Add(Section("Favoritas"));
            _page.Children.Add(Card(Favorites()));

            var reset = Pill("Voltar aos cursores do Windows", "\uE7A7", "Pill");
            reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new Thickness(0, 8, 0, 0);
            reset.Click += (_, __) => { Entry.SetEnabled(false); Fill(); };
            _page.Children.Add(reset);
        }

        /// <summary>Fundo da prévia: a cor do fundo oposta à do cursor (cursor claro em fundo escuro e vice-versa).</summary>
        static Border Stage(UIElement child, Palette pal)
        {
            bool lightCursor = Tint.Luma(pal.Fill) > 0.5;
            return new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 12, 8, 12), Child = child,
                Background = ThemeKit.Fixa(new SolidColorBrush(lightCursor ? Tint.Parse("#202329") : Tint.Parse("#E9ECF1"))),
            };
        }

        static Image Shot(string role, string style, Palette pal, double dip, int px, double shrink = 1, double outline = 0)
        {
            var img = new Image { Width = dip, Height = dip, Source = Painter.Render(role, style, pal, (int)Math.Round(px * 2.0), 0.15, shrink, outline), HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }

        FrameworkElement StyleTile(CursorStyle s, Palette pal, bool on)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var role in new[] { "Arrow", "Hand", "Wait" }) { var i = Shot(role, s.Id, pal, 30, 32, 1, Settings.Current.OutlineWidth); i.Margin = new Thickness(3, 0, 3, 0); row.Children.Add(i); }
            var body = new StackPanel();
            body.Children.Add(Stage(row, Painter.Effective(s.Id, pal)));
            body.Children.Add(new TextBlock { Text = s.Name, FontSize = 12.5, Margin = new Thickness(2, 8, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            var accent = Hex("#4CC2FF");
            var idle = Hex("#17FFFFFF");
            var tile = new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 8, 8, 9), Margin = new Thickness(3), Cursor = Cursors.Hand, Child = body,
                Background = Hex("#0FFFFFFF"), BorderBrush = on ? accent : idle, BorderThickness = new Thickness(on ? 1.5 : 1),
            };
            tile.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(tile, Hex("#17FFFFFF"));
            tile.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(tile, Hex("#0FFFFFFF"));
            tile.MouseLeftButtonUp += (_, __) =>
            {
                if (Settings.Current.Style == s.Id) return;
                Settings.Current.Style = s.Id;
                Changed();
            };
            return tile;
        }

        FrameworkElement ColorCard()
        {
            var c = Settings.Current;
            var body = new StackPanel();
            body.Children.Add(Label("Preenchimento"));
            body.Children.Add(SwatchRow(FillSwatches, c.Fill, h => { c.Fill = h; Changed(); }));
            body.Children.Add(HexBox(c.Fill, h => { c.Fill = h; Changed(); }));
            var b = Label("Borda"); b.Margin = new Thickness(2, 14, 0, 6);
            body.Children.Add(b);
            body.Children.Add(SwatchRow(BorderSwatches, c.Border, h => { c.Border = h; Changed(); }));
            body.Children.Add(HexBox(c.Border, h => { c.Border = h; Changed(); }));
            return Card(body);
        }

        FrameworkElement Favorites()
        {
            var c = Settings.Current;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < 5; i++)
            {
                int slot = i;
                var fav = c.Favorites[slot];
                var grid = new Grid { Width = 40, Height = 40, Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                if (fav == null)
                {
                    // lugar vazio: guarda a cor de agora
                    grid.ToolTip = "Guardar a cor atual";
                    grid.Children.Add(new Ellipse
                    {
                        Width = 30, Height = 30, Stroke = Hex("#40FFFFFF"), StrokeThickness = 1.2, StrokeDashArray = new DoubleCollection { 2.5, 2.5 },
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    });
                    grid.Children.Add(Glyph("\uE710", 11));
                    grid.MouseLeftButtonUp += (_, __) =>
                    {
                        var p = Entry.CurrentPalette();
                        c.Favorites[slot] = new Favorite { Fill = Tint.Hex(p.Fill), Border = Tint.Hex(p.Border) };
                        Changed();
                    };
                }
                else
                {
                    bool on = c.Mode == "cor" && string.Equals(c.Fill, fav.Fill, StringComparison.OrdinalIgnoreCase) && string.Equals(c.Border, fav.Border, StringComparison.OrdinalIgnoreCase);
                    grid.Children.Add(new Ellipse
                    {
                        Width = 30, Height = 30, Fill = Hex(fav.Fill), Stroke = Hex(fav.Border), StrokeThickness = 3,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    });
                    if (on) grid.Children.Add(new Ellipse { Width = 38, Height = 38, Stroke = Hex("#4CC2FF"), StrokeThickness = 1.5 });
                    // x pequeno no canto (aparece ao passar o mouse) tira a favorita
                    var x = new Border
                    {
                        Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = Hex("#3A3F47"), BorderBrush = Hex("#30FFFFFF"), BorderThickness = new Thickness(1),
                        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Opacity = 0, Child = Glyph("\uE711", 7),
                    };
                    x.MouseLeftButtonUp += (_, e) => { e.Handled = true; c.Favorites[slot] = null; Changed(); };
                    grid.Children.Add(x);
                    grid.MouseEnter += (_, __) => x.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
                    grid.MouseLeave += (_, __) => x.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)));
                    grid.MouseLeftButtonUp += (_, __) => { c.Mode = "cor"; c.Fill = fav.Fill; c.Border = fav.Border; Changed(); };
                }
                row.Children.Add(grid);
            }
            return row;
        }

        static FrameworkElement SwatchRow(string[] hexes, string current, Action<string> pick)
        {
            var row = new WrapPanel();
            foreach (var hex in hexes)
            {
                var h = hex;
                bool on = string.Equals(current, h, StringComparison.OrdinalIgnoreCase);
                var b = new Border
                {
                    Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Hex(h), Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand,
                    BorderBrush = on ? Hex("#4CC2FF") : Hex("#30FFFFFF"), BorderThickness = new Thickness(on ? 2 : 1),
                };
                b.MouseLeftButtonUp += (_, __) => pick(h);
                row.Children.Add(b);
            }
            return row;
        }

        /// <summary>Cor exata em #RRGGBB (aplica quando o código fica completo).</summary>
        static FrameworkElement HexBox(string value, Action<string> pick)
        {
            var box = new TextBox { Text = value.ToUpperInvariant(), Width = 110, FontSize = 12.5, Padding = new Thickness(8, 4, 8, 5), HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 7 };
            box.SetResourceReference(StyleProperty, "FieldBox");
            box.TextChanged += (_, __) =>
            {
                var t = box.Text.Trim();
                if (!t.StartsWith("#")) t = "#" + t;
                if (Tint.Valid(t) && !string.Equals(t, value, StringComparison.OrdinalIgnoreCase)) box.Dispatcher.BeginInvoke(new Action(() => pick(t.ToUpperInvariant())));
            };
            return box;
        }

        FrameworkElement SizeOption(string id, string text, bool last = false)
        {
            var c = Settings.Current;
            var rb = new RadioButton { GroupName = "tamanhoCursor", IsChecked = c.Size == id, Margin = new Thickness(0, 0, 0, last ? 0 : 2) };
            rb.SetResourceReference(StyleProperty, "OptionRow");
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            double k = id switch { "pequeno" => 0.76, "grande" => 1.0, _ => 0.88 };
            // a seta no tamanho de cada opção, no lugar do quadradinho de cor
            var shot = Shot("Arrow", c.Style, Painter.Effective(c.Style, Entry.CurrentPalette()), 24, 24, k, c.OutlineWidth);
            var stage = Stage(shot, Painter.Effective(c.Style, Entry.CurrentPalette()));
            stage.Padding = new Thickness(3); stage.CornerRadius = new CornerRadius(8);
            stage.Margin = new Thickness(0, 0, 12, 0);
            sp.Children.Add(stage);
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            rb.Content = sp;
            rb.Checked += (_, __) => { if (c.Size == id) return; c.Size = id; Changed(); };
            return rb;
        }

        FrameworkElement OutlineOption(string id, string text, bool last = false)
        {
            var c = Settings.Current;
            var rb = new RadioButton { GroupName = "contornoCursor", IsChecked = c.Outline == id, Margin = new Thickness(0, 0, 0, last ? 0 : 2) };
            rb.SetResourceReference(StyleProperty, "OptionRow");
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            // a seta com esse contorno, num fundo claro (onde o contorno faz diferença)
            var shot = Shot("Arrow", c.Style, Entry.CurrentPalette(), 24, 24, c.Shrink, Config.OutlineOf(id));
            var stage = new Border { Child = shot, Padding = new Thickness(3), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 12, 0), Background = ThemeKit.Fixa(new SolidColorBrush(Tint.Parse("#F3F4F6"))) };
            sp.Children.Add(stage);
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            rb.Content = sp;
            rb.Checked += (_, __) => { if (c.Outline == id) return; c.Outline = id; Changed(); };
            return rb;
        }

        FrameworkElement Option(string id, string text, FrameworkElement swatch, bool last = false)
        {
            var c = Settings.Current;
            var rb = new RadioButton { GroupName = "modoCursor", IsChecked = c.Mode == id, Margin = new Thickness(0, 0, 0, last ? 0 : 2) };
            rb.SetResourceReference(StyleProperty, "OptionRow");
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            swatch.Margin = new Thickness(0, 0, 12, 0);
            sp.Children.Add(swatch);
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            rb.Content = sp;
            rb.Checked += (_, __) => { if (c.Mode == id) return; c.Mode = id; Changed(); };
            return rb;
        }

        static FrameworkElement Swatch(Brush b) => new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Background = ThemeKit.Fixa(b), BorderBrush = Hex("#40FFFFFF"), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };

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

        static TextBlock Label(string text)
        {
            var t = new TextBlock { Text = text };
            t.SetResourceReference(StyleProperty, "Label");
            return t;
        }

        static Button Pill(string text, string glyph, string style)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) });
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = sp, Cursor = Cursors.Hand };
            b.SetResourceReference(StyleProperty, style);
            return b;
        }

        static TextBlock Glyph(string g, double size) => new() { Text = g, FontFamily = IconFont, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };

        static SolidColorBrush Hex(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }
    }
}
