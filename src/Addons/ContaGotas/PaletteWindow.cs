using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using Path = System.Windows.Shapes.Path;

namespace Utilo.Addons.ContaGotas
{
    /// <summary>
    /// Janela do conta-gotas: capturar (exata ou inteligente), as 9 últimas cores, pastas com subpastas,
    /// tabela de cores e a tela de inspeção com a escala tonal e os formatos para copiar.
    /// Fixar no topo deixa a janela visível por cima dos outros programas.
    /// </summary>
    public sealed class PaletteWindow : Window
    {
        public const string Eyedropper = "M13.6,2.6 a2.1,2.1 0 0 1 3,3 L14.4,7.8 L15.4,8.8 L14,10.2 L9.8,6 L11.2,4.6 L12.2,5.6 Z M10.6,6.8 L4.4,13 L3.6,16.4 L7,15.6 L13.2,9.4";
        const string Target = "M10,3 a7,7 0 1 0 0.01,0 Z M10,6.5 a3.5,3.5 0 1 0 0.01,0 Z M10,9.3 a0.7,0.7 0 1 0 0.01,0 Z";
        static readonly string[] Order = { "home", "folder", "inspect", "config" };

        readonly Grid _host = new() { ClipToBounds = true };
        readonly Button _pin;
        FrameworkElement _view;
        string _page;
        string _folder;          // pasta aberta (null = raiz)
        readonly Stack<(string page, string folder, object arg)> _back = new();
        public event Action<bool> PickRequested;

        public PaletteWindow()
        {
            Title = "Conta-gotas";
            Width = 420; Height = 660; MinWidth = 380; MinHeight = 480;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13;
            Foreground = K.B("#F2F2F2"); Background = K.B("#202020");
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.ContaGotas;component/Theme.xaml") }); } catch { }
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(-1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            Topmost = Store.D.Topmost;
            if (!double.IsNaN(Store.D.Left)) { WindowStartupLocation = WindowStartupLocation.Manual; Left = Store.D.Left; Top = Store.D.Top; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            root.RowDefinitions.Add(new RowDefinition());
            var bar = new DockPanel();
            var caps = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(caps, Dock.Right);
            _pin = Caption(Topmost ? "" : "", Topmost ? "Soltar do topo" : "Fixar no topo", (_, __) => TogglePin());
            caps.Children.Add(_pin);
            caps.Children.Add(Caption("", "Minimizar", (_, __) => WindowState = WindowState.Minimized));
            var close = Caption("", "Fechar", (_, __) => Hide());
            close.Tag = "close";
            caps.Children.Add(close);
            bar.Children.Add(caps);
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(K.Glyph(Eyedropper, K.B("#4CC2FF"), 16));
            brand.Children.Add(new TextBlock { Text = "Conta-gotas", FontSize = 12, Foreground = K.B("#E8E8E8"), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            bar.Children.Add(brand);
            root.Children.Add(bar);
            Grid.SetRow(_host, 1);
            root.Children.Add(_host);
            Content = root;

            SourceInitialized += (_, __) => ApplyBackdrop(new WindowInteropHelper(this).Handle);
            Closing += (_, e) => { e.Cancel = true; Hide(); };
            LocationChanged += (_, __) => { if (WindowState == WindowState.Normal && IsVisible) { Store.D.Left = Left; Store.D.Top = Top; } };
            IsVisibleChanged += (_, __) => { if (!IsVisible) Store.Save(false); };
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && !(Keyboard.FocusedElement is TextBox)) { if (_back.Count > 0) GoBack(); else Hide(); e.Handled = true; }
                else if (e.Key == Key.Back && !(Keyboard.FocusedElement is TextBox) && _back.Count > 0) { GoBack(); e.Handled = true; }
            };
            Store.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (IsVisible && _page is "home" or "folder") Rebuild(); }));
            SmoothWheel.Attach(this);
            Go("home", null, null, false);
        }

        Button Caption(string glyph, string tip, RoutedEventHandler click)
        {
            var b = new Button { Width = 46, Focusable = false, Content = K.Icon(glyph, 10, "#E0E0E0"), ToolTip = tip, Template = K.CaptionTemplate() };
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.Click += click;
            return b;
        }

        void TogglePin()
        {
            Topmost = !Topmost;
            Store.D.Topmost = Topmost;
            Store.Save(false);
            _pin.Content = K.Icon(Topmost ? "" : "", 10, Topmost ? "#4CC2FF" : "#E0E0E0");
            _pin.ToolTip = Topmost ? "Soltar do topo" : "Fixar no topo";
        }

        public void BringUp(string page = null)
        {
            if (page != null) { _back.Clear(); Go(page, null, null, false); }
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Show();
            Activate();
            if (!Topmost) { Topmost = true; Topmost = false; }
        }

        void ApplyBackdrop(IntPtr h)
        {
            SetWindowLong(h, -16, GetWindowLong(h, -16) & ~0x00080000);
            try
            {
                int dark = 1; DwmSetWindowAttribute(h, 20, ref dark, 4);
                int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4);
                if (Environment.OSVersion.Version.Build >= 22621)
                {
                    var src = HwndSource.FromHwnd(h);
                    if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                    var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
                    DwmExtendFrameIntoClientArea(h, ref m);
                    int type = 2;
                    if (DwmSetWindowAttribute(h, 38, ref type, 4) == 0) { Background = Brushes.Transparent; return; }
                }
            }
            catch { }
            Background = K.B("#202020");
        }

        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

        // ---------------- navegação (desliza como na Arca) ----------------

        object _arg;

        void Go(string page, string folder, object arg, bool animate = true, bool forward = true, bool push = true)
        {
            if (push && _page != null && animate) _back.Push((_page, _folder, _arg));
            _page = page; _folder = folder; _arg = arg;
            var view = page switch
            {
                "inspect" => InspectView((Rgb)arg, null),
                "inspectsaved" => InspectView(Rgb.Parse(((SavedColor)arg).Hex), (SavedColor)arg),
                "config" => ConfigView(),
                _ => ListView(folder),
            };
            Swap(view, animate, forward);
        }

        void GoBack()
        {
            if (_back.Count == 0) { Go("home", null, null, true, false, false); return; }
            var (p, f, a) = _back.Pop();
            if (p == "inspectsaved" && a is SavedColor sc && !Store.D.Colors.Contains(sc)) { GoBack(); return; }
            Go(p, f, a, true, false, false);
        }

        void Rebuild()
        {
            var sv = K.FindScroll(_view);
            double off = sv?.VerticalOffset ?? 0;
            Go(_page, _folder, _arg, false, true, false);
            var nsv = K.FindScroll(_view);
            if (nsv != null) { nsv.UpdateLayout(); nsv.ScrollToVerticalOffset(off); }
        }

        void Swap(FrameworkElement view, bool animate, bool forward)
        {
            var old = _view;
            _view = view;
            _host.Children.Add(view);
            if (!animate || old == null) { if (old != null) _host.Children.Remove(old); return; }
            double dx = 48 * (forward ? 1 : -1);
            var ot = new TranslateTransform();
            old.RenderTransform = ot; old.IsHitTestVisible = false;
            var outA = new DoubleAnimation(0, -dx, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            outA.Completed += (_, __) => _host.Children.Remove(old);
            ot.BeginAnimation(TranslateTransform.XProperty, outA);
            old.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(130)));
            var nt = new TranslateTransform(dx, 0);
            view.RenderTransform = nt; view.Opacity = 0;
            nt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dx, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, BeginTime = TimeSpan.FromMilliseconds(50) });
            view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190)) { BeginTime = TimeSpan.FromMilliseconds(50) });
        }

        /// <summary>Tela com cabeçalho (seta de voltar quando dá) e conteúdo rolando.</summary>
        FrameworkElement Screen(string title, UIElement body, UIElement right = null, bool back = false)
        {
            var dock = new DockPanel();
            var head = new Grid { Margin = new Thickness(back ? 10 : 18, 4, 12, 10), MinHeight = 32 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (back)
            {
                var b = K.IconButton("", "Voltar", (_, __) => GoBack(), 13);
                b.Margin = new Thickness(0, 0, 6, 0);
                head.Children.Add(b);
            }
            var t = new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(t, 1); head.Children.Add(t);
            if (right != null) { Grid.SetColumn(right, 2); head.Children.Add(right); }
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Add(head);
            var sv = new ScrollViewer { Style = (Style)TryFindResource("OverlayScroll"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            sv.Content = new Border { Padding = new Thickness(14, 0, 14, 16), Child = body };
            dock.Children.Add(sv);
            return dock;
        }

        // ---------------- início e pastas ----------------

        FrameworkElement ListView(string folderId)
        {
            var sp = new StackPanel();
            bool root = folderId == null;
            if (root)
            {
                // capturar: exata ou inteligente
                var pick = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                pick.ColumnDefinitions.Add(new ColumnDefinition());
                pick.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                pick.ColumnDefinitions.Add(new ColumnDefinition());
                var exact = PickCard(Eyedropper, "Cor exata", "O pixel debaixo do cursor", false);
                var smart = PickCard(Target, "Cor inteligente", "A cor que domina a região", true);
                Grid.SetColumn(smart, 2);
                pick.Children.Add(exact); pick.Children.Add(smart);
                sp.Children.Add(pick);

                sp.Children.Add(K.Section("Recentes"));
                var grid = new UniformGrid { Columns = 9, Rows = 1, HorizontalAlignment = HorizontalAlignment.Stretch };
                for (int i = 0; i < 9; i++)
                {
                    if (i < Store.D.Recents.Count)
                    {
                        var r = Store.D.Recents[i];
                        var c = Rgb.Parse(r.Hex);
                        var sw = K.Swatch(c, 30);
                        sw.Margin = new Thickness(2);
                        sw.Cursor = Cursors.Hand;
                        sw.ToolTip = c.Hex + "  ·  " + ColorMath.Name(c);
                        sw.MouseLeftButtonUp += (_, __) => Go("inspect", _folder, c);
                        grid.Children.Add(sw);
                    }
                    else grid.Children.Add(new Border { Height = 30, Margin = new Thickness(2), CornerRadius = new CornerRadius(6), BorderBrush = K.B("#14FFFFFF"), BorderThickness = new Thickness(1) });
                }
                sp.Children.Add(grid);
            }

            var headRow = new Grid { Margin = new Thickness(2, 18, 0, 8) };
            headRow.ColumnDefinitions.Add(new ColumnDefinition());
            headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headRow.Children.Add(new TextBlock { Text = root ? "Pastas" : "Dentro desta pasta", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var add = K.IconButton("", "Nova pasta", (_, __) => NewFolder(folderId), 14);
            Grid.SetColumn(add, 1); headRow.Children.Add(add);
            sp.Children.Add(headRow);
            var newBox = new ContentControl { Focusable = false };
            sp.Children.Add(newBox);
            _newFolderHost = newBox;

            var subs = Store.Subfolders(folderId).ToList();
            foreach (var f in subs) sp.Children.Add(FolderRow(f));
            var colors = Store.ColorsIn(folderId).ToList();
            if (colors.Count > 0)
            {
                if (subs.Count > 0 || root) sp.Children.Add(new Border { Height = 6 });
                sp.Children.Add(TableHeader());
                foreach (var c in colors) sp.Children.Add(ColorRow(c));
            }
            if (subs.Count == 0 && colors.Count == 0)
            {
                var t = new TextBlock { Text = root ? "Nenhuma cor salva" : "Pasta vazia", Foreground = K.B("#8A8A8A"), Margin = new Thickness(4, 4, 0, 0) };
                sp.Children.Add(t);
            }

            if (root)
            {
                var gear = K.IconButton("", "Opções", (_, __) => Go("config", null, null), 14);
                return Screen("Cores", sp, gear);
            }
            var f0 = Store.FolderById(folderId);
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            tools.Children.Add(K.IconButton("", "Renomear", (_, __) => RenameFolder(f0), 14));
            tools.Children.Add(K.IconButton("", "Apagar pasta", (_, __) => AskDeleteFolder(f0), 14));
            var path = string.Join(" › ", Store.Path_(folderId).Select(p => p.Name));
            return Screen(path, sp, tools, true);
        }

        FrameworkElement PickCard(string glyph, string title, string sub, bool smart)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(K.Tile(glyph, K.B(smart ? "#B59CFF" : "#4CC2FF"), 34));
            var t = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            t.Children.Add(new TextBlock { Text = sub, FontSize = 11.5, Foreground = K.B("#A8A8A8"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
            Grid.SetColumn(t, 1); g.Children.Add(t);
            var card = K.Card(g, true, new Thickness(10));
            card.MouseLeftButtonUp += (_, __) => PickRequested?.Invoke(smart);
            return card;
        }

        FrameworkElement FolderRow(Folder f)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(K.Icon("", 16, "#FFC83D"));
            var t = new TextBlock { Text = f.Name, Margin = new Thickness(12, 0, 8, 1), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(t, 1); g.Children.Add(t);
            // prévia: até 5 cores da pasta
            var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            foreach (var c in Store.ColorsIn(f.Id).Take(5)) { var d = K.Swatch(Rgb.Parse(c.Hex), 12); d.CornerRadius = new CornerRadius(3); d.Margin = new Thickness(2, 0, 0, 0); dots.Children.Add(d); }
            Grid.SetColumn(dots, 2); g.Children.Add(dots);
            var n = new TextBlock { Text = Store.CountDeep(f.Id).ToString(), Foreground = K.B("#9C9C9C"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(n, 3); g.Children.Add(n);
            var card = K.Card(g, true, new Thickness(14, 10, 14, 10));
            card.MouseLeftButtonUp += (_, __) => Go("folder", f.Id, null);
            return card;
        }

        static ColumnDefinition[] Cols() => new[]
        {
            new ColumnDefinition { Width = new GridLength(40) }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) }, new ColumnDefinition { Width = new GridLength(78) },
        };

        FrameworkElement TableHeader()
        {
            var g = new Grid { Margin = new Thickness(13, 0, 13, 4) };
            foreach (var c in Cols()) g.ColumnDefinitions.Add(c);
            string[] h = { "", "Título", "Nome", "Data" };
            for (int i = 1; i < 4; i++)
            {
                var t = new TextBlock { Text = h[i], FontSize = 11.5, Foreground = K.B("#9C9C9C") };
                Grid.SetColumn(t, i); g.Children.Add(t);
            }
            return g;
        }

        FrameworkElement ColorRow(SavedColor sc)
        {
            var c = Rgb.Parse(sc.Hex);
            var g = new Grid();
            foreach (var col in Cols()) g.ColumnDefinitions.Add(col);
            var sw = K.Swatch(c, 28);
            sw.HorizontalAlignment = HorizontalAlignment.Left;
            sw.Cursor = Cursors.Hand;
            sw.ToolTip = "Copiar " + ColorMath.FormatById(Store.D.DefaultFormat).Label;
            sw.MouseLeftButtonUp += (_, e) => { e.Handled = true; Copy(ColorMath.FormatById(Store.D.DefaultFormat).Make(c, sc.Title ?? ColorMath.Name(c)), sw); };
            g.Children.Add(sw);
            var title = new TextBlock { Text = string.IsNullOrWhiteSpace(sc.Title) ? "–" : sc.Title, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0), Foreground = K.B(string.IsNullOrWhiteSpace(sc.Title) ? "#7A7A7A" : "#F2F2F2") };
            Grid.SetColumn(title, 1); g.Children.Add(title);
            var name = new TextBlock { Text = ColorMath.Name(c), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = K.B("#C8C8C8"), Margin = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(name, 2); g.Children.Add(name);
            var date = new TextBlock { Text = sc.Date.ToString("dd/MM/yyyy"), VerticalAlignment = VerticalAlignment.Center, Foreground = K.B("#A8A8A8"), FontSize = 12 };
            Grid.SetColumn(date, 3); g.Children.Add(date);
            var card = K.Card(g, true, new Thickness(12, 7, 12, 7));
            card.Margin = new Thickness(0, 0, 0, 4);
            card.MouseLeftButtonUp += (_, __) => Go("inspectsaved", _folder, sc);
            return card;
        }

        ContentControl _newFolderHost;

        void NewFolder(string parent)
        {
            AskName(_newFolderHost, "Nome da pasta", "", name =>
            {
                Store.D.Folders.Add(new Folder { Name = name, ParentId = parent });
                Store.Save();
            });
        }

        void RenameFolder(Folder f)
        {
            if (f == null) return;
            AskName(_newFolderHost, "Nome da pasta", f.Name, name => { f.Name = name; Store.Save(); Rebuild(); });
        }

        void AskDeleteFolder(Folder f)
        {
            if (f == null) return;
            int n = Store.CountDeep(f.Id);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var msg = new TextBlock { Text = n == 0 ? "Apagar a pasta?" : $"Apagar a pasta e {(n == 1 ? "1 cor" : n + " cores")}?", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), TextWrapping = TextWrapping.Wrap };
            var yes = K.Pill("Apagar", "danger", (_, __) => { var parent = f.ParentId; Store.DeleteFolder(f.Id); Store.Save(false); _back.Clear(); Go(parent == null ? "home" : "folder", parent, null, true, false, false); });
            var no = K.Pill("Cancelar", null, (_, __) => _newFolderHost.Content = null);
            no.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(msg); row.Children.Add(yes); row.Children.Add(no);
            _newFolderHost.Content = K.Card(row, false, new Thickness(12, 9, 12, 9));
        }

        void AskName(ContentControl host, string placeholder, string value, Action<string> ok)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var box = new TextBox { Style = (Style)TryFindResource("FieldBox"), Tag = placeholder, Text = value, MaxLength = 60 };
            g.Children.Add(box);
            void Commit()
            {
                var n = box.Text.Trim();
                host.Content = null;
                if (n.Length > 0) ok(n);
            }
            var save = K.Pill("Salvar", "accent", (_, __) => Commit());
            save.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(save, 1); g.Children.Add(save);
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); else if (e.Key == Key.Escape) { host.Content = null; e.Handled = true; } };
            host.Content = new Border { Margin = new Thickness(0, 0, 0, 8), Child = g };
            Dispatcher.BeginInvoke(new Action(() => { box.Focus(); box.SelectAll(); }), System.Windows.Threading.DispatcherPriority.Input);
        }

        // ---------------- inspeção ----------------

        public void Inspect(Rgb c)
        {
            _back.Clear();
            _page = "home"; _folder = null;
            Go("inspect", null, c);
        }

        FrameworkElement InspectView(Rgb main, SavedColor saved)
        {
            var sp = new StackPanel();
            string name = ColorMath.Name(main);
            Rgb current = main;
            var cards = new StackPanel();
            string tab = "Color";

            // barra de degradê: 2 mais claros, a cor no meio (bloco duplo, já selecionada) e 2 mais escuros
            var bar = new Grid { Height = 56 };
            int[] steps = { -2, -1, 0, 1, 2 };
            var blocks = new List<Border>();
            for (int i = 0; i < steps.Length; i++)
            {
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(steps[i] == 0 ? 2 : 1, GridUnitType.Star) });
                var shade = ColorMath.Shade(main, steps[i]);
                var b = new Border
                {
                    Background = new SolidColorBrush(shade.Wpf), Cursor = Cursors.Hand, ToolTip = shade.Hex,
                    CornerRadius = new CornerRadius(i == 0 ? 8 : 0, i == steps.Length - 1 ? 8 : 0, i == steps.Length - 1 ? 8 : 0, i == 0 ? 8 : 0),
                    BorderThickness = new Thickness(0), BorderBrush = Brushes.White
                };
                Grid.SetColumn(b, i);
                int idx = i;
                b.MouseLeftButtonUp += (_, __) =>
                {
                    current = ColorMath.Shade(main, steps[idx]);
                    for (int k = 0; k < blocks.Count; k++) Select(blocks[k], k == idx);
                    Fill();
                };
                blocks.Add(b);
                bar.Children.Add(b);
            }
            void Select(Border b, bool on)
            {
                b.BorderThickness = new Thickness(on ? 2 : 0);
                var lum = ((SolidColorBrush)b.Background).Color;
                b.BorderBrush = 0.299 * lum.R + 0.587 * lum.G + 0.114 * lum.B > 170 ? K.B("#202020") : Brushes.White;
            }
            Select(blocks[2], true);
            var barBox = new Border { CornerRadius = new CornerRadius(8), BorderBrush = K.B("#20FFFFFF"), BorderThickness = new Thickness(1), Child = bar, Margin = new Thickness(0, 2, 0, 0) };
            sp.Children.Add(barBox);

            var meta = new TextBlock { Foreground = K.B("#A8A8A8"), FontSize = 12, Margin = new Thickness(2, 8, 0, 0) };
            meta.Text = name + (saved != null ? "  ·  " + saved.Date.ToString("dd/MM/yyyy") : "");
            sp.Children.Add(meta);

            // abas no estilo da barra de tarefas: só o texto e a linha embaixo
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 10) };
            var tabButtons = new List<(string, Border, TextBlock)>();
            foreach (var tname in new[] { "Color", ".NET", "CSS" })
            {
                var txt = new TextBlock { Text = tname, FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
                var line = new Border { Height = 3, Width = 16, CornerRadius = new CornerRadius(1.5), Background = K.B("#4CC2FF"), HorizontalAlignment = HorizontalAlignment.Center };
                var st = new StackPanel { Children = { txt, line } };
                var btn = new Border { Padding = new Thickness(14, 6, 14, 2), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = st, CornerRadius = new CornerRadius(4) };
                K.Hover(btn);
                string tn = tname;
                btn.MouseLeftButtonUp += (_, __) => { tab = tn; MarkTabs(); Fill(); };
                tabButtons.Add((tname, line, txt));
                tabs.Children.Add(btn);
            }
            void MarkTabs()
            {
                foreach (var (n, line, txt) in tabButtons)
                {
                    bool on = n == tab;
                    line.Background = K.B(on ? "#4CC2FF" : "#00FFFFFF");
                    line.BeginAnimation(WidthProperty, new DoubleAnimation(on ? 16 : 6, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                    txt.Foreground = K.B(on ? "#FFFFFF" : "#A8A8A8");
                }
            }
            MarkTabs();
            sp.Children.Add(tabs);
            sp.Children.Add(cards);

            void Fill()
            {
                cards.Children.Clear();
                var label = saved?.Title ?? ColorMath.Name(current);
                foreach (var f in ColorMath.Formats.Where(f => f.Tab == tab))
                {
                    var value = f.Make(current, label);
                    var g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
                    g.ColumnDefinitions.Add(new ColumnDefinition());
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.Children.Add(new TextBlock { Text = f.Label, Foreground = K.B("#A8A8A8"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                    var v = new TextBlock { Text = value, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = value, Margin = new Thickness(0, 0, 8, 0) };
                    Grid.SetColumn(v, 1); g.Children.Add(v);
                    var copy = K.IconButton("", "Copiar", null, 13);
                    copy.Click += (_, __) => Copy(value, copy);
                    Grid.SetColumn(copy, 2); g.Children.Add(copy);
                    var card = K.Card(g, false, new Thickness(12, 4, 6, 4));
                    card.Margin = new Thickness(0, 0, 0, 4);
                    cards.Children.Add(card);
                }
            }
            Fill();

            // salvar / título / excluir
            var actions = new ContentControl { Focusable = false, Margin = new Thickness(0, 12, 0, 0) };
            sp.Children.Add(actions);
            void ShowActions()
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                if (saved == null)
                    row.Children.Add(K.Pill("Salvar cor", "accent", (_, __) => ShowSave()));
                else
                {
                    row.Children.Add(K.Pill("Editar título", null, (_, __) => AskName(actions, "Título (opcional)", saved.Title ?? "", t => { saved.Title = t; Store.Save(false); Rebuild(); })));
                    var del = K.Pill("Excluir", "danger", (_, __) => { Store.D.Colors.Remove(saved); Store.Save(false); GoBack(); });
                    del.Margin = new Thickness(6, 0, 0, 0);
                    row.Children.Add(del);
                }
                actions.Content = row;
            }
            void ShowSave()
            {
                var box = new StackPanel();
                var title = new TextBox { Style = (Style)TryFindResource("FieldBox"), Tag = "Título (opcional)", MaxLength = 60, Margin = new Thickness(0, 0, 0, 8) };
                box.Children.Add(title);
                // onde guardar: avulsa ou em uma pasta (subpastas com o caminho)
                string chosen = _folder;
                var list = new StackPanel();
                void AddOpt(string id, string label)
                {
                    var rb = new RadioButton { Style = (Style)TryFindResource("OptionRow"), Content = label, GroupName = "onde", IsChecked = id == chosen };
                    rb.Checked += (_, __) => chosen = id;
                    list.Children.Add(rb);
                }
                AddOpt(null, "Avulsa (sem pasta)");
                foreach (var f in AllFolders()) AddOpt(f.id, f.label);
                var where = new ScrollViewer { Style = (Style)TryFindResource("OverlayScroll"), MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Focusable = false };
                box.Children.Add(K.Card(where, false, new Thickness(4)));
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(K.Pill("Salvar", "accent", (_, __) =>
                {
                    var sc = new SavedColor { Hex = current.Hex, Title = string.IsNullOrWhiteSpace(title.Text) ? null : title.Text.Trim(), FolderId = chosen };
                    Store.D.Colors.Add(sc);
                    Store.Save(false);
                    _back.Clear();
                    _page = sc.FolderId == null ? "home" : "folder"; _folder = sc.FolderId;
                    Go(_page, _folder, null, true, false, false);
                }));
                var cancel = K.Pill("Cancelar", null, (_, __) => ShowActions());
                cancel.Margin = new Thickness(6, 0, 0, 0);
                row.Children.Add(cancel);
                box.Children.Add(row);
                actions.Content = box;
                Dispatcher.BeginInvoke(new Action(() => title.Focus()), System.Windows.Threading.DispatcherPriority.Input);
            }
            ShowActions();

            return Screen(saved?.Title ?? current.Hex, sp, null, true);
        }

        static IEnumerable<(string id, string label)> AllFolders()
        {
            IEnumerable<(string, string)> Walk(string parent, string prefix)
            {
                foreach (var f in Store.Subfolders(parent))
                {
                    var label = prefix.Length == 0 ? f.Name : prefix + " › " + f.Name;
                    yield return (f.Id, label);
                    foreach (var x in Walk(f.Id, label)) yield return x;
                }
            }
            return Walk(null, "");
        }

        // ---------------- opções ----------------

        FrameworkElement ConfigView()
        {
            var sp = new StackPanel();
            var sample = new Rgb(0x1E, 0x5C, 0x6B);
            foreach (var tab in new[] { "Color", ".NET", "CSS" })
            {
                sp.Children.Add(K.Section(tab == "Color" ? "Formato ao clicar na miniatura · Color" : tab));
                var card = new StackPanel();
                foreach (var f in ColorMath.Formats.Where(x => x.Tab == tab))
                {
                    var g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                    g.ColumnDefinitions.Add(new ColumnDefinition());
                    g.Children.Add(new TextBlock { Text = f.Label });
                    var ex = new TextBlock { Text = f.Make(sample, "Azul Petróleo"), Foreground = K.B("#9C9C9C"), FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) };
                    Grid.SetColumn(ex, 1); g.Children.Add(ex);
                    var rb = new RadioButton { Style = (Style)TryFindResource("OptionRow"), Content = g, GroupName = "fmt", IsChecked = Store.D.DefaultFormat == f.Id };
                    string id = f.Id;
                    rb.Checked += (_, __) => { Store.D.DefaultFormat = id; Store.Save(false); };
                    card.Children.Add(rb);
                }
                sp.Children.Add(K.Card(card, false, new Thickness(4)));
            }
            return Screen("Opções", sp, null, true);
        }

        // ---------------- copiar ----------------

        void Copy(string text, FrameworkElement near)
        {
            try { Clipboard.SetDataObject(text, true); } catch (Exception ex) { Shell.Log("copiar: " + ex.Message); return; }
            Toast("Copiado!", near);
        }

        Popup _toast;

        /// <summary>"Copiado!" sobe ao lado do botão e some.</summary>
        void Toast(string text, FrameworkElement near)
        {
            _toast ??= new Popup { AllowsTransparency = true, Placement = PlacementMode.Top, StaysOpen = true, IsHitTestVisible = false };
            var b = new Border { Background = K.B("#2B2B2B"), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 5, 8, 6), Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 12 } };
            var tt = new TranslateTransform(0, 4);
            b.RenderTransform = tt;
            _toast.Child = b;
            _toast.PlacementTarget = near;
            _toast.HorizontalOffset = near.ActualWidth / 2 - 30;
            _toast.VerticalOffset = -4;
            _toast.IsOpen = false; _toast.IsOpen = true;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220)) { BeginTime = TimeSpan.FromMilliseconds(1100) };
            var mine = _toast.Child;
            fade.Completed += (_, __) => { if (_toast.Child == mine) _toast.IsOpen = false; };
            b.BeginAnimation(OpacityProperty, fade);
        }

        public void ShowCopied(string text)
        {
            if (!IsVisible) return;
            Toast("Copiado: " + text, _view);
        }
    }

    /// <summary>Peças de interface do conta-gotas (mesmo padrão da janela do Utilo).</summary>
    static class K
    {
        public static SolidColorBrush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFrom(hex); b.Freeze(); return b; }
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

        public static TextBlock Icon(string glyph, double size, string color) => new()
        {
            Text = glyph, FontFamily = IconFont, FontSize = size, Foreground = B(color), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
        };

        public static FrameworkElement Glyph(string data, Brush color, double size, double stroke = 1.4)
        {
            var p = new Path { Data = Geometry.Parse(data), Stroke = color, StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = 20, Height = 20 };
            return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 20, Height = 20, Children = { p } }, VerticalAlignment = VerticalAlignment.Center };
        }

        public static Border Tile(string glyph, SolidColorBrush color, double size)
        {
            var c = color.Color;
            return new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromArgb(0x22, c.R, c.G, c.B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x48, c.R, c.G, c.B)), BorderThickness = new Thickness(1),
                Child = Glyph(glyph, color, size * 0.52, 1.5), VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static Border Swatch(Rgb c, double size) => new()
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(c.Wpf),
            BorderBrush = B("#30FFFFFF"), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center
        };

        public static TextBlock Section(string text) => new() { Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 16, 0, 8) };

        public static Border Card(UIElement child, bool clickable, Thickness pad)
        {
            var bg = new SolidColorBrush(Color.FromArgb(0x0D, 255, 255, 255));
            var bd = new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255));
            var b = new Border { CornerRadius = new CornerRadius(6), Background = bg, BorderBrush = bd, BorderThickness = new Thickness(1), Padding = pad, Child = child, Margin = new Thickness(0, 0, 0, 6) };
            if (clickable)
            {
                b.Cursor = Cursors.Hand;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                b.MouseEnter += (_, __) => { bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x17, 255, 255, 255), TimeSpan.FromMilliseconds(120)) { EasingFunction = ease }); bd.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x3A, 0x4C, 0xC2, 0xFF), TimeSpan.FromMilliseconds(120)) { EasingFunction = ease }); };
                b.MouseLeave += (_, __) => { bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x0D, 255, 255, 255), TimeSpan.FromMilliseconds(240)) { EasingFunction = ease }); bd.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x16, 255, 255, 255), TimeSpan.FromMilliseconds(240)) { EasingFunction = ease }); };
            }
            return b;
        }

        public static void Hover(Border b)
        {
            var bg = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255));
            b.Background = bg;
            b.MouseEnter += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x10, 255, 255, 255), TimeSpan.FromMilliseconds(120)));
            b.MouseLeave += (_, __) => bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0, 255, 255, 255), TimeSpan.FromMilliseconds(240)));
        }

        public static Button IconButton(string glyph, string tip, RoutedEventHandler click, double size = 14)
        {
            var b = new Button { Content = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = size }, ToolTip = tip, Cursor = Cursors.Hand };
            b.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
            if (click != null) b.Click += click;
            return b;
        }

        /// <summary>kind: null, "accent" ou "danger".</summary>
        public static Button Pill(string text, string kind, RoutedEventHandler click)
        {
            var b = new Button { Content = text, Cursor = Cursors.Hand };
            b.SetResourceReference(FrameworkElement.StyleProperty, kind == "accent" ? "AccentPill" : kind == "danger" ? "DangerPill" : "Pill");
            if (click != null) b.Click += click;
            return b;
        }

        public static ControlTemplate CaptionTemplate()
        {
            var t = new ControlTemplate(typeof(Button));
            var bg = new FrameworkElementFactory(typeof(Border), "Bg");
            bg.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bg.AppendChild(cp);
            t.VisualTree = bg;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)), "Bg"));
            t.Triggers.Add(hover);
            var close = new MultiTrigger();
            close.Conditions.Add(new Condition(UIElement.IsMouseOverProperty, true));
            close.Conditions.Add(new Condition(FrameworkElement.TagProperty, "close"));
            close.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C)), "Bg"));
            t.Triggers.Add(close);
            return t;
        }

        public static ScrollViewer FindScroll(DependencyObject d)
        {
            if (d == null) return null;
            if (d is ScrollViewer sv) return sv;
            if (d is Panel p) foreach (UIElement c in p.Children) { var r = FindScroll(c); if (r != null) return r; }
            if (d is Decorator dec) return FindScroll(dec.Child);
            return null;
        }
    }
}
