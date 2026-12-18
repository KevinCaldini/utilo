using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons.PastasBarra
{
    /// <summary>Opções das pastas no painel do Utilo: as pastas e os apps de cada uma, o estilo e os botões da barra.</summary>
    sealed class FolderView : UserControl
    {
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly string[] Swatches = { "#5B6CF0", "#4CC2FF", "#2EC4B6", "#5ED47A", "#FCD34D", "#FF8A4C", "#FF6B8B", "#A78BFA" };

        readonly PanelWindow _panel;
        readonly StackPanel _page = new() { Margin = new Thickness(12, 0, 12, 24) };
        readonly ScrollViewer _scroll;
        readonly Button _back;
        readonly FrameworkElement _headIcon;
        Action _backAct;
        string _picking;          // pasta com a lista de apps aberta
        string _search = "";
        List<AppRef> _catalog;

        public FolderView(PanelWindow panel)
        {
            _panel = panel;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.PastasBarra;component/Theme.xaml") });
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.PastasBarra;component/Styles.xaml") });
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());

            var head = new Grid { Margin = new Thickness(18, 14, 14, 10), MinHeight = 28 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            _headIcon = new TextBlock { Text = "\uE8B7", FontFamily = IconFont, FontSize = 17, Foreground = Hex("#FCD34D"), VerticalAlignment = VerticalAlignment.Center };
            _headIcon.Name = "HeadIcon";
            head.Children.Add(_headIcon);
            _back = new Button { Width = 28, Height = 28, Margin = new Thickness(-6, -4, -4, -4), ToolTip = "Voltar", Visibility = Visibility.Collapsed, Content = Glyph("\uE72B", 12) };
            _back.SetResourceReference(StyleProperty, "IconButton");
            _back.Click += (_, __) => GoBack();
            head.Children.Add(_back);
            var title = new TextBlock { Text = "Pastas na barra", Margin = new Thickness(12, 0, 8, 1) };
            title.SetResourceReference(StyleProperty, "PageTitle");
            Grid.SetColumn(title, 1);
            head.Children.Add(title);
            root.Children.Add(head);

            _scroll = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            _scroll.SetResourceReference(StyleProperty, "OverlayScroll");
            Grid.SetRow(_scroll, 1);
            root.Children.Add(_scroll);
            Content = root;
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && !(e.OriginalSource is TextBox)) { e.Handled = true; GoBack(); } };
            Entry.StatusChanged += () => Dispatcher.BeginInvoke(new Action(Fill));
        }

        public void Prepare(Action back, string folder)
        {
            _backAct = back;
            _back.Visibility = back != null ? Visibility.Visible : Visibility.Collapsed;
            _headIcon.Visibility = back != null ? Visibility.Collapsed : Visibility.Visible;
            if (folder == "") { var f = new Folder { Name = "Pasta " + (Settings.Current.Folders.Count + 1) }; Settings.Current.Folders.Add(f); Settings.Touch(); folder = f.Id; }
            _picking = folder;
            _search = "";
            _catalog = null;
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

            // proteção: a extensão foi desligada ou a barra não foi reconhecida
            if (Entry.Status != null)
            {
                var msg = new StackPanel();
                var line = new DockPanel();
                var ic = Glyph("\uE7BA", 16); ic.Foreground = Hex("#FCD34D"); ic.Margin = new Thickness(0, 0, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(ic, Dock.Left);
                line.Children.Add(ic);
                line.Children.Add(new TextBlock { Text = Entry.Status, TextWrapping = TextWrapping.Wrap, FontSize = 13 });
                msg.Children.Add(line);
                if (c.Tripped)
                {
                    var again = Pill("Ligar de novo", "\uE72C", "AccentPill");
                    again.HorizontalAlignment = HorizontalAlignment.Left; again.Margin = new Thickness(28, 10, 0, 0);
                    again.Click += (_, __) => Entry.Rearm();
                    msg.Children.Add(again);
                }
                _page.Children.Add(Card(msg));
            }

            _page.Children.Add(Section("Pastas", first: true));
            foreach (var f in c.Folders) _page.Children.Add(FolderCard(f));
            var add = Pill("Nova pasta", "\uE8F4", "Pill");
            add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(0, 2, 0, 0);
            add.Click += (_, __) =>
            {
                var f = new Folder { Name = "Pasta " + (c.Folders.Count + 1) };
                c.Folders.Add(f); _picking = f.Id; Settings.Touch(); Fill();
            };
            _page.Children.Add(add);

            _page.Children.Add(Section("Estilo"));
            var styles = new StackPanel();
            styles.Children.Add(Option("nativo", "Nativo do sistema", Swatch(new LinearGradientBrush(Color.FromRgb(0x3A, 0x42, 0x50), Color.FromRgb(0xE6, 0xE8, 0xEC), 45))));
            styles.Children.Add(Option("escuro", "Escuro", Swatch(Hex("#181A1F"))));
            styles.Children.Add(Option("claro", "Claro", Swatch(Hex("#F3F5F8"))));
            styles.Children.Add(Option("cor", "Cor personalizada", Swatch(Hex(c.Color)), last: true));
            var styleCard = Card(styles); styleCard.Padding = new Thickness(4);
            _page.Children.Add(styleCard);
            if (c.Style == "cor") _page.Children.Add(ColorCard());

            _page.Children.Add(Section("Janelas"));
            var hide = new Grid();
            hide.ColumnDefinitions.Add(new ColumnDefinition()); hide.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hide.Children.Add(new TextBlock { Text = "Tirar da barra os botões das janelas que estão em pastas", TextWrapping = TextWrapping.Wrap, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
            var sw = new CheckBox { IsChecked = c.HideButtons, VerticalAlignment = VerticalAlignment.Center };
            sw.SetResourceReference(StyleProperty, "Switch");
            sw.Checked += (_, __) => { c.HideButtons = true; Settings.Touch(); };
            sw.Unchecked += (_, __) => { c.HideButtons = false; Settings.Touch(); };
            Grid.SetColumn(sw, 1); hide.Children.Add(sw);
            _page.Children.Add(Card(hide));
        }

        FrameworkElement FolderCard(Folder f)
        {
            var c = Settings.Current;
            var body = new StackPanel();
            var top = new DockPanel();
            var del = new Button { Width = 28, Height = 28, ToolTip = "Excluir pasta", Content = Glyph("\uE74D", 13), Margin = new Thickness(8, 0, -6, 0) };
            del.SetResourceReference(StyleProperty, "IconButton");
            del.Click += (_, __) => { c.Folders.Remove(f); Settings.Touch(); Fill(); };
            DockPanel.SetDock(del, Dock.Right);
            top.Children.Add(del);
            var name = new TextBox { Text = f.Name, FontSize = 13, Padding = new Thickness(8, 5, 8, 6) };
            name.SetResourceReference(StyleProperty, "FieldBox");
            name.TextChanged += (_, __) => { f.Name = name.Text; Settings.Touch(); };
            top.Children.Add(name);
            body.Children.Add(top);

            var apps = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var a in f.Apps.ToList())
            {
                var chip = new Border { CornerRadius = new CornerRadius(4), Background = Hex("#0FFFFFFF"), BorderBrush = Hex("#17FFFFFF"), BorderThickness = new Thickness(1), Padding = new Thickness(6, 3, 2, 3), Margin = new Thickness(0, 0, 6, 6) };
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new Image { Width = 16, Height = 16, Source = ShellImage.Get(a.Path, 16), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new TextBlock { Text = a.Name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis });
                var x = new Button { Width = 22, Height = 22, ToolTip = "Tirar da pasta", Content = Glyph("\uE711", 9), Margin = new Thickness(4, 0, 0, 0) };
                x.SetResourceReference(StyleProperty, "IconButton");
                var app = a;
                x.Click += (_, __) => { f.Apps.Remove(app); Settings.Touch(); Fill(); };
                row.Children.Add(x);
                chip.Child = row;
                apps.Children.Add(chip);
            }
            var addApp = Pill(_picking == f.Id ? "Fechar lista" : "Adicionar app", _picking == f.Id ? "\uE70E" : "\uE710", "Pill");
            addApp.Margin = new Thickness(0, 0, 0, 6);
            addApp.Click += (_, __) => { _picking = _picking == f.Id ? null : f.Id; _search = ""; Fill(); };
            apps.Children.Add(addApp);
            body.Children.Add(apps);
            if (_picking == f.Id) body.Children.Add(Picker(f));
            return Card(body);
        }

        /// <summary>Lista para escolher apps: os abertos agora primeiro, depois os do menu Iniciar.</summary>
        FrameworkElement Picker(Folder f)
        {
            _catalog ??= Catalog();
            var box = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            var search = new TextBox { Text = _search, FontSize = 13 };
            search.SetResourceReference(StyleProperty, "SearchBox");
            var holder = new Grid();
            holder.Children.Add(search);
            holder.Children.Add(new TextBlock { Text = "\uE721", FontFamily = IconFont, FontSize = 12, Opacity = 0.7, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
            box.Children.Add(holder);
            var list = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            void Refill()
            {
                list.Children.Clear();
                var q = _search.Trim();
                var items = _catalog.Where(a => !f.Apps.Any(x => string.Equals(x.Path, a.Path, StringComparison.OrdinalIgnoreCase)))
                                    .Where(a => q.Length == 0 || a.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)).Take(60);
                foreach (var a in items)
                {
                    var app = a;
                    var row = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 6, 8, 6), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                    row.MouseEnter += (_, __) => row.Background = Hex("#14FFFFFF");
                    row.MouseLeave += (_, __) => row.Background = Brushes.Transparent;
                    var sp = new StackPanel { Orientation = Orientation.Horizontal };
                    sp.Children.Add(new Image { Width = 20, Height = 20, Source = ShellImage.Get(a.Path, 20), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
                    sp.Children.Add(new TextBlock { Text = a.Name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
                    row.Child = sp;
                    row.MouseLeftButtonUp += (_, __) => { f.Apps.Add(new AppRef { Path = app.Path, Name = app.Name }); Settings.Touch(); Fill(); };
                    list.Children.Add(row);
                }
                if (list.Children.Count == 0) list.Children.Add(new TextBlock { Text = "Nenhum app encontrado", Opacity = 0.6, Margin = new Thickness(4, 6, 0, 6), FontSize = 12.5 });
            }
            search.TextChanged += (_, __) => { _search = search.Text; Refill(); };
            Refill();
            box.Children.Add(list);
            Dispatcher.BeginInvoke(new Action(() => { search.Focus(); search.CaretIndex = search.Text.Length; }), System.Windows.Threading.DispatcherPriority.Input);
            return box;
        }

        static List<AppRef> Catalog()
        {
            var list = new List<AppRef>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // abertos agora (pelo programa de cada janela)
            foreach (var w in OpenWindows.Open())
            {
                if (!seen.Add(w.Exe)) continue;
                string name = null;
                try { name = System.Diagnostics.FileVersionInfo.GetVersionInfo(w.Exe).FileDescription; } catch { }
                if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(w.Exe);
                list.Add(new AppRef { Path = w.Exe, Name = name });
            }
            // menu Iniciar (do usuário e de todos)
            var links = new List<AppRef>();
            foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) })
            {
                try
                {
                    foreach (var lnk in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                    {
                        var name = Path.GetFileNameWithoutExtension(lnk);
                        if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) || name.Contains("desinstalar", StringComparison.OrdinalIgnoreCase)) continue;
                        var target = OpenWindows.Target(lnk);
                        if (target != null && !seen.Add(target)) continue;
                        if (target == null && !seen.Add(lnk)) continue;
                        links.Add(new AppRef { Path = lnk, Name = name });
                    }
                }
                catch { }
            }
            list.AddRange(links.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase));
            return list;
        }

        FrameworkElement ColorCard()
        {
            var c = Settings.Current;
            var body = new StackPanel();
            var row = new WrapPanel();
            foreach (var hex in Swatches)
            {
                var h = hex;
                bool on = string.Equals(c.Color, h, StringComparison.OrdinalIgnoreCase);
                var b = new Border
                {
                    Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Hex(h), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand,
                    BorderBrush = on ? Hex("#FFFFFF") : Hex("#30FFFFFF"), BorderThickness = new Thickness(on ? 2 : 1),
                };
                b.MouseLeftButtonUp += (_, __) => { c.Color = h; Settings.Touch(); Fill(); };
                row.Children.Add(b);
            }
            body.Children.Add(row);
            var head = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            head.Children.Add(new TextBlock { Text = "Opacidade", FontSize = 13 });
            var val = new TextBlock { Text = c.Opacity + "%", FontSize = 12.5, Opacity = 0.8, HorizontalAlignment = HorizontalAlignment.Right };
            head.Children.Add(val);
            body.Children.Add(head);
            var slider = new Slider { Minimum = 20, Maximum = 100, Value = c.Opacity, IsSnapToTickEnabled = true, TickFrequency = 5, Margin = new Thickness(0, 6, 0, 0), Focusable = false, IsMoveToPointEnabled = true };
            slider.ValueChanged += (_, e) => { c.Opacity = (int)e.NewValue; val.Text = c.Opacity + "%"; Settings.Touch(); };
            body.Children.Add(slider);
            return Card(body);
        }

        FrameworkElement Option(string id, string text, FrameworkElement swatch, bool last = false)
        {
            var c = Settings.Current;
            var rb = new RadioButton { GroupName = "estiloPastas", IsChecked = c.Style == id, Margin = new Thickness(0, 0, 0, last ? 0 : 2) };
            rb.SetResourceReference(StyleProperty, "OptionRow");
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            swatch.Margin = new Thickness(0, 0, 12, 0);
            sp.Children.Add(swatch);
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            rb.Content = sp;
            rb.Checked += (_, __) => { if (c.Style == id) return; c.Style = id; Settings.Touch(); Fill(); };
            return rb;
        }

        static FrameworkElement Swatch(Brush b) => new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Background = b, BorderBrush = Hex("#40FFFFFF"), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };

        static Border Card(UIElement child)
        {
            var b = new Border { Child = child };
            b.SetResourceReference(StyleProperty, "Card");
            return b;
        }

        static TextBlock Section(string text, bool first = false)
        {
            var t = new TextBlock { Text = text, Margin = first ? new Thickness(6, 0, 0, 6) : new Thickness(6, 8, 0, 6) };
            t.SetResourceReference(StyleProperty, "Section");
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

        static TextBlock Glyph(string g, double size) => new() { Text = g, FontFamily = IconFont, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        static SolidColorBrush Hex(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }
    }
}
