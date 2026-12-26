using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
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
    /// Janela do conta-gotas. À esquerda, uma coluna fina: o conta-gotas no alto (tela principal) e as pastas salvas.
    /// A tela principal mostra a cor atual com a escala tonal, os formatos para copiar (Color, .NET e CSS) e as 9 recentes;
    /// embaixo fica o menu: capturar (exata ou inteligente), salvar e copiar. Cada pasta mostra subpastas e a grade de cores.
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

        readonly StackPanel _rail = new();
        Rgb? _current;

        public PaletteWindow()
        {
            Title = "Conta-gotas";
            // alto o bastante para as cores recentes aparecerem sem rolar (limitado à altura da tela)
            double room = SystemParameters.WorkArea.Height - 16;
            Width = 440; MinWidth = 400; MinHeight = Math.Min(680, room); Height = Math.Min(760, room);
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13;
            Foreground = K.B("#F2F2F2"); Background = K.B("#202020");
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.ContaGotas;component/Theme.xaml") }); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(-1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            Topmost = Store.D.Topmost;
            if (!double.IsNaN(Store.D.Left)) { WindowStartupLocation = WindowStartupLocation.Manual; Left = Store.D.Left; Top = Store.D.Top; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;

            // coluna da esquerda: o conta-gotas no alto (tela principal) e as pastas salvas embaixo dele
            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            root.ColumnDefinitions.Add(new ColumnDefinition());
            var railScroll = new ScrollViewer { Content = _rail, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            var railBox = new Border { Background = K.B("#0AFFFFFF"), Borda = Bordas.Divisor, BorderThickness = new Thickness(0, 0, 1, 0), Child = railScroll };
            root.Children.Add(railBox);

            var main = new Grid();
            Grid.SetColumn(main, 1);
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            main.RowDefinitions.Add(new RowDefinition());
            var caps = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            caps.Children.Add(Caption("\uE713", "Opções", (_, __) => Opcoes()));
            _pin = Caption(Topmost ? "\uE77A" : "\uE718", Topmost ? "Soltar do topo" : "Fixar no topo", (_, __) => TogglePin());
            caps.Children.Add(_pin);
            caps.Children.Add(Caption("\uE921", "Minimizar", (_, __) => WindowState = WindowState.Minimized));
            var close = Caption("\uE8BB", "Fechar", (_, __) => Hide());
            close.Tag = "close";
            caps.Children.Add(close);
            main.Children.Add(caps);
            Grid.SetRow(_host, 1);
            main.Children.Add(_host);
            root.Children.Add(main);
            Content = root;

            SourceInitialized += (_, __) => ApplyBackdrop(new WindowInteropHelper(this).Handle);
            SemSombra.Painel(this, 2);      // fixada no topo, a sombra dela não pode cair na barra de tarefas
            Closing += (_, e) => { if (_released) return; e.Cancel = true; Hide(); };
            LocationChanged += (_, __) => { if (WindowState == WindowState.Normal && IsVisible) { Store.D.Left = Left; Store.D.Top = Top; } };
            IsVisibleChanged += (_, __) => { if (!IsVisible) Store.Save(false); };
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && !(Keyboard.FocusedElement is TextBox)) { if (_back.Count > 0) GoBack(); else Hide(); e.Handled = true; }
                else if (e.Key == Key.Back && !(Keyboard.FocusedElement is TextBox) && _back.Count > 0) { GoBack(); e.Handled = true; }
            };
            Store.Changed += OnColors;
            SmoothWheel.Attach(this);
            if (Store.D.Recents.Count > 0) _current = Rgb.Parse(Store.D.Recents[0].Hex);
            BuildRail();
            Go("home", null, null, false);
        }

        void OnColors() => Dispatcher.BeginInvoke(new Action(() => { BuildRail(); if (IsVisible && _page is "home" or "folder") Rebuild(); }));

        bool _released;

        // eventos estáticos seguram a tela na memória depois que a extensão é desligada
        /// <summary>A extensão vai parar: solta os eventos e deixa a janela fechar de verdade (e não só se esconder).</summary>
        public void Soltar()
        {
            _released = true;
            Store.Changed -= OnColors;
        }

        Button Caption(string glyph, string tip, RoutedEventHandler click)
        {
            var b = new Button { Width = 46, Height = 40, Focusable = false, Content = K.Icon(glyph, glyph == "\uE713" ? 13 : 10, "#E0E0E0"), ToolTip = tip, Template = K.CaptionTemplate() };
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.Click += click;
            return b;
        }

        void TogglePin()
        {
            Topmost = !Topmost;
            Store.D.Topmost = Topmost;
            Store.Save(false);
            _pin.Content = K.Icon(Topmost ? "\uE77A" : "\uE718", 10, Topmost ? "#4CC2FF" : "#E0E0E0");
            _pin.ToolTip = Topmost ? "Soltar do topo" : "Fixar no topo";
        }

        public void BringUp(string page = null)
        {
            if (page != null) { _back.Clear(); Go(page, null, null, false); }
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Show();
            Activate();
            Utilo.Addons.RenderKit.Frente(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        }

        void ApplyBackdrop(IntPtr h)
        {
            SetWindowLong(h, -16, GetWindowLong(h, -16) & ~0x00080000);
            try
            {
                int dark = Utilo.Addons.ThemeKit.Light ? 0 : 1; DwmSetWindowAttribute(h, 20, ref dark, 4);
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
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Background = K.B("#202020");
        }

        // ---------------- coluna da esquerda ----------------

        /// <summary>Posição de cada tela na coluna, para saber para que lado deslizar.</summary>
        int RailIndex(string page, string folder)
        {
            if (page == "home" || page == null) return 0;
            if (page == "config") return 10000;
            var top = Store.Path_(folder).FirstOrDefault();
            var roots = Store.Subfolders(null).ToList();
            int i = top == null ? -1 : roots.FindIndex(f => f.Id == top.Id);
            return i < 0 ? 0 : i + 1;
        }

        readonly List<(Border btn, Folder f)> _targets = new();

        void BuildRail()
        {
            _rail.Children.Clear();
            _targets.Clear();
            // ícone da extensão (o Utilo troca pelo colorido da Loja)
            var dropIcon = new Grid { Name = "HeadIcon", Width = 30, Height = 30, Children = { K.Glyph(Eyedropper, K.B("#4CC2FF"), 18) } };
            var drop = new Grid { Width = 40, Height = 40, Children = { dropIcon } };
            var home = RailButton(drop, "Conta-gotas", _page is "home" or "inspect" or null);
            home.MouseLeftButtonUp += (_, __) => GoRail("home", null);
            home.Margin = new Thickness(0, 8, 0, 0);
            _rail.Children.Add(home);
            _rail.Children.Add(new TextBlock { Text = "Pastas", FontSize = 10.5, Foreground = K.B("#8A8A8A"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 4) });
            var topNow = _page is "folder" or "inspectsaved" ? Store.Path_(_folder).FirstOrDefault()?.Id : null;
            foreach (var f in Store.Subfolders(null))
            {
                var b = RailButton(FolderBlob(f, 30), f.Name, f.Id == topNow);
                var id = f.Id;
                b.MouseLeftButtonUp += (_, __) => GoRail("folder", id);
                b.MouseRightButtonUp += (_, e) => { e.Handled = true; Menu(b, new() { ("\uE8AC", "Renomear", () => { GoRail("folder", id); RenameFolder(f); }), ("\uE74D", "Apagar pasta", () => { GoRail("folder", id); AskDeleteFolder(f); }) }); };
                _targets.Add((b, f));
                _rail.Children.Add(b);
            }
            var plus = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Borda = Bordas.Destaque, BorderThickness = new Thickness(1), Child = K.Icon("\uE710", 12, "#C8C8C8") };
            var add = RailButton(plus, "Nova pasta", false);
            add.MouseLeftButtonUp += (_, __) => { GoRail("home", null); NewFolder(null); };
            _rail.Children.Add(add);
        }

        void GoRail(string page, string folder)
        {
            if (page == _page && folder == _folder) return;
            bool forward = RailIndex(page, folder) >= RailIndex(_page, _folder);
            _back.Clear();
            Go(page, folder, null, true, forward, false);
        }

        /// <summary>Item redondo da coluna: hover com um anel suave; o selecionado ganha o anel azul.</summary>
        Border RailButton(UIElement content, string tip, bool selected)
        {
            if (content is FrameworkElement fe) { fe.HorizontalAlignment = HorizontalAlignment.Center; fe.VerticalAlignment = VerticalAlignment.Center; }
            var ring = new SolidColorBrush(selected ? K.B("#4CC2FF").Color : Colors.Transparent);
            var b = new Border
            {
                Width = 46, Height = 46, CornerRadius = new CornerRadius(23), BorderBrush = ring, BorderThickness = new Thickness(2), Background = Brushes.Transparent,
                Child = content, ToolTip = tip, Cursor = Cursors.Hand, Margin = new Thickness(0, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Center
            };
            WindowChrome.SetIsHitTestVisibleInChrome(b, true); // o primeiro botão fica na altura da barra de título
            var idle = ring.Color;
            b.MouseEnter += (_, __) => { if (!selected) ring.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x2C, 255, 255, 255), TimeSpan.FromMilliseconds(110))); };
            b.MouseLeave += (_, __) => { if (!selected) ring.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(idle, TimeSpan.FromMilliseconds(200))); };
            b.Tag = ring;
            return b;
        }

        /// <summary>A pasta como uma gota de tinta: um círculo dividido nas cores dela (até 4); vazia, o contorno de pasta.</summary>
        static FrameworkElement FolderBlob(Folder f, double size)
        {
            var cols = Store.ColorsIn(f.Id).Take(4).Select(c => Rgb.Parse(c.Hex)).ToList();
            if (cols.Count == 0)
                return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), BorderBrush = K.B("#40FFC83D"), BorderThickness = new Thickness(1), Child = K.Icon("\uE8B7", 13, "#FFC83D") };
            var canvas = new Canvas { Width = size, Height = size, Clip = new EllipseGeometry(new Point(size / 2, size / 2), size / 2, size / 2) };
            double r = size / 2, step = 360.0 / cols.Count;
            for (int i = 0; i < cols.Count; i++)
            {
                double a0 = (i * step - 90) * Math.PI / 180, a1 = ((i + 1) * step - 90) * Math.PI / 180;
                Geometry g = cols.Count == 1 ? new EllipseGeometry(new Point(r, r), r, r) : new PathGeometry(new[]
                {
                    new PathFigure(new Point(r, r), new PathSegment[]
                    {
                        new LineSegment(new Point(r + r * Math.Cos(a0), r + r * Math.Sin(a0)), false),
                        new ArcSegment(new Point(r + r * Math.Cos(a1), r + r * Math.Sin(a1)), new Size(r, r), 0, step > 180, SweepDirection.Clockwise, false)
                    }, true)
                });
                canvas.Children.Add(new Path { Data = g, Fill = ThemeKit.Fixa(new SolidColorBrush(cols[i].Wpf)) });
            }
            canvas.Children.Add(new Ellipse { Width = size, Height = size, Contorno = Bordas.Destaque, StrokeThickness = 1 });
            return canvas;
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
            // a mesma tela de novo (clique repetido) não entra na pilha de voltar
            if (push && _page != null && animate && !(_page == page && _folder == folder && Equals(_arg, arg))) _back.Push((_page, _folder, _arg));
            _page = page; _folder = folder; _arg = arg;
            var view = page switch
            {
                "inspectsaved" => SavedView((SavedColor)arg),
                "config" => ConfigView(),
                "folder" => FolderView(folder),
                _ => HomeView(),
            };
            Swap(view, animate, forward);
            BuildRail();
        }

        /// <summary>
        /// Engrenagem: abre as Opções; já dentro delas, a mesma engrenagem volta (como a seta). Nunca empilha outra
        /// tela de Opções em cima da atual.
        /// </summary>
        void Opcoes()
        {
            if (_page == "config") { GoBack(); return; }
            Go("config", null, null);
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

        /// <summary>Tela com título (seta de voltar quando dá), conteúdo rolando e, se tiver, a barra fixa embaixo.</summary>
        FrameworkElement Screen(string title, UIElement body, UIElement right = null, bool back = false, UIElement bottom = null)
        {
            var dock = new DockPanel();
            var head = new Grid { Margin = new Thickness(back ? 10 : 18, 0, 12, 10), MinHeight = 32 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (back)
            {
                var b = K.IconButton("\uE72B", "Voltar", (_, __) => GoBack(), 13);
                b.Margin = new Thickness(0, 0, 6, 0);
                head.Children.Add(b);
            }
            var t = new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(t, 1); head.Children.Add(t);
            if (right != null) { Grid.SetColumn(right, 2); head.Children.Add(right); }
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Add(head);
            if (bottom != null)
            {
                var bar = new Border { Borda = Bordas.Divisor, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 10, 16, 12), Child = bottom };
                DockPanel.SetDock(bar, Dock.Bottom);
                dock.Children.Add(bar);
            }
            var sv = new ScrollViewer { Style = (Style)TryFindResource("OverlayScroll"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            sv.Content = new Border { Padding = new Thickness(16, 0, 16, 16), Child = body };
            dock.Children.Add(sv);
            return dock;
        }

        // ---------------- tela principal: a cor atual, as recentes e o menu embaixo ----------------

        FrameworkElement HomeView()
        {
            var sp = new StackPanel();
            var bottom = new Grid();
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bottom.ColumnDefinitions.Add(new ColumnDefinition());
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var pick = K.IconButton("", "Capturar a cor exata do pixel", (_, __) => PickRequested?.Invoke(false), 15);
            pick.Content = K.Glyph(Eyedropper, K.B("#E6E6E6"), 17);
            var smart = K.IconButton("", "Cor inteligente: a que domina a região", (_, __) => PickRequested?.Invoke(true), 15);
            smart.Content = K.Glyph(Target, K.B("#E6E6E6"), 17);
            smart.Margin = new Thickness(4, 0, 0, 0);
            Grid.SetColumn(smart, 1);
            bottom.Children.Add(pick); bottom.Children.Add(smart);
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            Grid.SetColumn(actions, 3);
            bottom.Children.Add(actions);

            if (_current is not Rgb current)
            {
                sp.Children.Add(new Border { Width = 72, Height = 72, CornerRadius = new CornerRadius(36), Borda = Bordas.Destaque, BorderThickness = new Thickness(1), Margin = new Thickness(0, 60, 0, 14), Child = K.Glyph(Eyedropper, K.B("#80FFFFFF"), 30) });
                sp.Children.Add(new TextBlock { Text = "Nenhuma cor ainda", FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center });
                var go = K.Pill("Capturar cor", "accent", (_, __) => PickRequested?.Invoke(false));
                go.HorizontalAlignment = HorizontalAlignment.Center; go.Margin = new Thickness(0, 16, 0, 0);
                sp.Children.Add(go);
                return Screen("Conta-gotas", sp, null, false, bottom);
            }

            var saveHost = new ContentControl { Focusable = false };
            Rgb chosen = current;
            sp.Children.Add(Inspector(current, null, c => chosen = c));

            sp.Children.Add(new TextBlock { Text = "Recentes", FontSize = 12, Foreground = K.B("#A8A8A8"), Margin = new Thickness(2, 18, 0, 8) });
            var row = new WrapPanel();
            foreach (var r in Store.D.Recents.Take(9))
            {
                var c = Rgb.Parse(r.Hex);
                bool on = c.Hex == current.Hex;
                var dot = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = ThemeKit.Fixa(new SolidColorBrush(c.Wpf)), Borda = Bordas.Destaque, BorderThickness = new Thickness(on ? 2 : 1), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand, ToolTip = c.Hex + "  ·  " + ColorMath.Name(c) };
                if (on) dot.BorderBrush = K.B("#F2F2F2");
                dot.MouseLeftButtonUp += (_, __) => { if (_justDragged) return; _current = c; Go("home", null, null, false); };
                ColorSource(dot, () => c, null);
                row.Children.Add(dot);
            }
            sp.Children.Add(row);
            sp.Children.Add(saveHost);
            _newFolderHost = saveHost;

            var save = K.Pill("Salvar", null, (_, __) => ShowSave(saveHost, chosen));
            var copy = K.Pill("Copiar", "accent", null);
            copy.Click += (_, __) => Copy(ColorMath.FormatById(Store.D.DefaultFormat).Make(chosen, ColorMath.Name(chosen)), copy);
            copy.ToolTip = "Copia em " + ColorMath.FormatById(Store.D.DefaultFormat).Label;
            copy.Margin = new Thickness(6, 0, 0, 0);
            actions.Children.Add(save); actions.Children.Add(copy);
            return Screen("Conta-gotas", sp, null, false, bottom);
        }

        /// <summary>
        /// A cor como uma amostra de tinta: o cartão grande com o nome e o hex por cima, as gotas de tom (mais clara à esquerda,
        /// mais escura à direita) e os formatos em quadrinhos, dois por linha; clicar num quadrinho copia.
        /// </summary>
        StackPanel Inspector(Rgb main, SavedColor saved, Action<Rgb> changed)
        {
            var sp = new StackPanel();
            Rgb current = main;
            string tab = "Color";
            var cards = new UniformGrid { Columns = 2, Margin = new Thickness(-3, 0, -3, 0) };

            var name = new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), TextTrimming = TextTrimming.CharacterEllipsis };
            var hex = new TextBlock { FontSize = 13, FontFamily = new FontFamily("Cascadia Mono, Consolas"), Margin = new Thickness(0, 2, 0, 0) };
            var chip = new Border { Height = 132, CornerRadius = new CornerRadius(12), Borda = Bordas.Destaque, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, ToolTip = "Arraste até uma pasta para guardar" };
            chip.Child = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16, 0, 16, 14), Children = { name, hex } };
            void Paint()
            {
                chip.Background = ThemeKit.Fixa(new SolidColorBrush(current.Wpf));
                bool light = 0.299 * current.R + 0.587 * current.G + 0.114 * current.B > 150;
                var fg = light ? K.B("#1A1A1A") : Brushes.White;
                name.Foreground = fg; hex.Foreground = fg; hex.Opacity = 0.8;
                name.Text = saved?.Title ?? ColorMath.Name(current);
                hex.Text = current.Hex + (saved != null ? "  ·  " + saved.Date.ToString("dd/MM/yyyy") : "");
            }
            Paint();
            ColorSource(chip, () => current, saved);
            sp.Children.Add(chip);

            // gotas de tom
            var drops = new UniformGrid { Rows = 1, Columns = 7, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
            var dropEls = new List<Border>();
            for (int i = -3; i <= 3; i++)
            {
                var shade = ColorMath.Shade(main, i);
                var d = new Border { Width = i == 0 ? 30 : 24, Height = i == 0 ? 30 : 24, CornerRadius = new CornerRadius(i == 0 ? 15 : 12), Background = ThemeKit.Fixa(new SolidColorBrush(shade.Wpf)), Borda = Bordas.Destaque, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, ToolTip = shade.Hex, HorizontalAlignment = HorizontalAlignment.Center };
                int step = i;
                d.MouseLeftButtonUp += (_, __) =>
                {
                    if (_justDragged) return;
                    current = ColorMath.Shade(main, step);
                    foreach (var x in dropEls) { x.Borda = Bordas.Destaque; x.BorderThickness = new Thickness(1); }
                    d.BorderBrush = K.B("#F2F2F2"); d.BorderThickness = new Thickness(2);
                    changed?.Invoke(current);
                    Paint(); Fill();
                };
                ColorSource(d, () => shade, null);
                dropEls.Add(d);
                drops.Children.Add(d);
            }
            dropEls[3].BorderBrush = K.B("#F2F2F2"); dropEls[3].BorderThickness = new Thickness(2);
            sp.Children.Add(drops);

            // abas em pílula
            var tabs = new Border { CornerRadius = new CornerRadius(16), Background = K.B("#0DFFFFFF"), Borda = Bordas.Cartao, BorderThickness = new Thickness(1), Padding = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 10) };
            var tabRow = new StackPanel { Orientation = Orientation.Horizontal };
            tabs.Child = tabRow;
            var tabButtons = new List<(string, Border, TextBlock)>();
            foreach (var tname in new[] { "Color", ".NET", "CSS" })
            {
                var txt = new TextBlock { Text = tname, FontSize = 12.5 };
                var btn = new Border { Padding = new Thickness(14, 4, 14, 5), CornerRadius = new CornerRadius(13), Cursor = Cursors.Hand, Child = txt };
                string tn = tname;
                btn.MouseLeftButtonUp += (_, __) => { tab = tn; MarkTabs(); Fill(); };
                tabButtons.Add((tname, btn, txt));
                tabRow.Children.Add(btn);
            }
            void MarkTabs()
            {
                foreach (var (n, btn, txt) in tabButtons)
                {
                    bool on = n == tab;
                    btn.Background = on ? K.B("#4CC2FF") : Brushes.Transparent;
                    txt.Foreground = K.B(on ? "#000000" : "#C8C8C8");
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
                    g.ColumnDefinitions.Add(new ColumnDefinition());
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var st = new StackPanel();
                    st.Children.Add(new TextBlock { Text = f.Label.ToUpperInvariant(), Foreground = K.B("#8F8F8F"), FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis });
                    st.Children.Add(new TextBlock { Text = value, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = value, Margin = new Thickness(0, 3, 0, 0) });
                    g.Children.Add(st);
                    var ic = K.Icon("\uE8C8", 12, "#C8C8C8");
                    ic.Opacity = 0; ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(6, 1, 0, 0);
                    Grid.SetColumn(ic, 1); g.Children.Add(ic);
                    var card = K.Card(g, true, new Thickness(12, 9, 10, 10));
                    card.Margin = new Thickness(3);
                    card.CornerRadius = new CornerRadius(8);
                    card.MouseEnter += (_, __) => ic.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
                    card.MouseLeave += (_, __) => ic.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)));
                    card.MouseLeftButtonUp += (_, __) => Copy(value, card);
                    cards.Children.Add(card);
                }
            }
            Fill();
            return sp;
        }

        // ---------------- arrastar a cor até uma pasta / botão direito ----------------

        bool _justDragged;

        /// <summary>
        /// Deixa a cor ser arrastada (vira um quadradinho da cor preso ao mouse) até uma pasta da coluna,
        /// e abre o menu do botão direito para salvar ou mover sem arrastar.
        /// </summary>
        void ColorSource(FrameworkElement el, Func<Rgb> color, SavedColor saved)
        {
            Point start = default; bool down = false, dragging = false;
            Popup ghost = null; Border target = null;
            el.PreviewMouseLeftButtonDown += (_, e) => { down = true; dragging = false; start = e.GetPosition(this); };
            el.PreviewMouseMove += (_, e) =>
            {
                if (!down || e.LeftButton != MouseButtonState.Pressed) { down = false; return; }
                var p = e.GetPosition(this);
                if (!dragging)
                {
                    if (Math.Abs(p.X - start.X) < 6 && Math.Abs(p.Y - start.Y) < 6) return;
                    dragging = true;
                    el.CaptureMouse();
                    var c = color();
                    ghost = new Popup
                    {
                        AllowsTransparency = true, Placement = PlacementMode.Relative, PlacementTarget = this, IsHitTestVisible = false,
                        Child = new Border
                        {
                            Width = 34, Height = 34, CornerRadius = new CornerRadius(8), Background = ThemeKit.Fixa(new SolidColorBrush(c.Wpf)), Borda = Bordas.Destaque, BorderThickness = new Thickness(1), Margin = new Thickness(3),      // para a inclinação não ser cortada
                            RenderTransform = new RotateTransform(-6, 17, 17)
                        }
                    };
                    ghost.IsOpen = true;
                }
                ghost.HorizontalOffset = p.X - 7; ghost.VerticalOffset = p.Y - 7;
                Border over = null;
                foreach (var (btn, f) in _targets)
                {
                    var q = e.GetPosition(btn);
                    if (q.X >= 0 && q.Y >= 0 && q.X <= btn.ActualWidth && q.Y <= btn.ActualHeight) { over = btn; break; }
                }
                if (over != target)
                {
                    if (target?.Tag is SolidColorBrush r0) r0.Color = target == RailSelected() ? K.B("#4CC2FF").Color : Colors.Transparent;
                    target = over;
                    if (target?.Tag is SolidColorBrush r1) r1.Color = Color.FromArgb(0xC0, 0x4C, 0xC2, 0xFF);
                }
            };
            el.PreviewMouseLeftButtonUp += (_, e) =>
            {
                down = false;
                if (!dragging) return;
                dragging = false;
                el.ReleaseMouseCapture();
                if (ghost != null) ghost.IsOpen = false;
                e.Handled = true;
                _justDragged = true;
                Dispatcher.BeginInvoke(new Action(() => _justDragged = false), System.Windows.Threading.DispatcherPriority.Input);
                var hit = _targets.FirstOrDefault(t => t.btn == target).f;
                target = null;
                if (hit != null) PutIn(color(), saved, hit.Id);
                BuildRail();
            };
            el.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                var items = new List<(string, string, Action)>();
                var c = color();
                items.Add(("\uE8C8", "Copiar " + c.Hex, () => Copy(ColorMath.FormatById(Store.D.DefaultFormat).Make(c, saved?.Title ?? ColorMath.Name(c)), el)));
                items.Add((null, saved == null ? "Salvar na pasta" : "Mover para", null));
                if (saved != null && saved.FolderId != null) items.Add(("\uE8B7", "Avulsa (sem pasta)", () => PutIn(c, saved, null)));
                foreach (var (id, label) in AllFolders())
                    if (saved == null || saved.FolderId != id) { var fid = id; items.Add(("\uE8B7", label, () => PutIn(c, saved, fid))); }
                if (Store.D.Folders.Count == 0) items.Add(("\uE710", "Nova pasta...", () => { GoRail("home", null); NewFolder(null); }));
                if (saved != null) items.Add(("\uE74D", "Excluir", () => { Store.D.Colors.Remove(saved); Store.Save(); if (_page == "inspectsaved") GoBack(); }));
                Menu(el, items);
            };
        }

        Border RailSelected()
        {
            var top = _page is "folder" or "inspectsaved" ? Store.Path_(_folder).FirstOrDefault()?.Id : null;
            return _targets.FirstOrDefault(t => t.f.Id == top).btn;
        }

        /// <summary>Cor nova: salva na pasta. Cor já salva: muda de pasta.</summary>
        void PutIn(Rgb c, SavedColor saved, string folderId)
        {
            if (saved != null) saved.FolderId = folderId;
            else Store.D.Colors.Add(new SavedColor { Hex = c.Hex, FolderId = folderId });
            Store.Save(false);
            BuildRail();
            if (_page is "folder") Rebuild();
            var name = Store.FolderById(folderId)?.Name;
            Toast(name == null ? "Agora avulsa" : (saved != null ? "Movida para " : "Salva em ") + name, _view);
        }

        /// <summary>Menu do botão direito no padrão do Windows 11: cantos arredondados, hover suave; título sem ação vira um rótulo.</summary>
        void Menu(FrameworkElement anchor, List<(string glyph, string text, Action act)> items)
        {
            var list = new StackPanel { Margin = new Thickness(4) };
            var pop = new Popup { PlacementTarget = anchor, Placement = PlacementMode.MousePoint, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
            foreach (var (glyph, text, act) in items)
            {
                if (act == null)
                {
                    list.Children.Add(new TextBlock { Text = text, FontSize = 11.5, Foreground = K.B("#9A9A9A"), Margin = new Thickness(10, 8, 10, 4) });
                    continue;
                }
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Width = 18, VerticalAlignment = VerticalAlignment.Center, Foreground = K.B("#E0E0E0") });
                row.Children.Add(new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(10, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, Foreground = K.B("#F2F2F2"), MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis });
                var b = new Border { Child = row, Padding = new Thickness(10, 7, 24, 7), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                b.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(b, K.B("#14FFFFFF"));
                b.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(b, Brushes.Transparent);
                var a = act;
                b.MouseLeftButtonUp += (_, __) => { pop.IsOpen = false; try { a(); } catch (Exception ex) { Shell.Log("menu: " + ex.Message); } };
                list.Children.Add(b);
            }
            pop.Child = new Border
            {
                Background = K.B("#2C2C2C"), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Borda = Bordas.Janela,
                Child = new ScrollViewer { Content = list, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Style = (Style)TryFindResource("OverlayScroll") },
            };
            ((Border)pop.Child).SetValue(TextElement.FontFamilyProperty, FontFamily);
            // com muitas pastas a lista rola: aí ela é opaca
            list.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (list.DesiredSize.Height > 360) RenderKit.Opaco(pop, 8); else SemSombra.Vestir(pop);
            pop.IsOpen = true;
        }

        /// <summary>Escolher a pasta e o título e guardar a cor.</summary>
        void ShowSave(ContentControl host, Rgb color)
        {
            var box = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            var title = new TextBox { Style = (Style)TryFindResource("FieldBox"), Tag = "Título (opcional)", MaxLength = 60, Margin = new Thickness(0, 0, 0, 8) };
            box.Children.Add(title);
            string chosen = null;
            var list = new StackPanel();
            void AddOpt(string id, string label)
            {
                var rb = new RadioButton { Style = (Style)TryFindResource("OptionRow"), Content = label, GroupName = "onde", IsChecked = id == chosen };
                rb.Checked += (_, __) => chosen = id;
                list.Children.Add(rb);
            }
            AddOpt(null, "Avulsa (sem pasta)");
            foreach (var f in AllFolders()) AddOpt(f.id, f.label);
            var where = new ScrollViewer { Style = (Style)TryFindResource("OverlayScroll"), MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Focusable = false };
            box.Children.Add(K.Card(where, false, new Thickness(4)));
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = K.Pill("Cancelar", null, (_, __) => host.Content = null);
            row.Children.Add(cancel);
            var ok = K.Pill("Salvar", "accent", (_, __) =>
            {
                Store.D.Colors.Add(new SavedColor { Hex = color.Hex, Title = string.IsNullOrWhiteSpace(title.Text) ? null : title.Text.Trim(), FolderId = chosen });
                Store.Save();
                host.Content = null;
                Toast("Salva!", this._view);
            });
            ok.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(ok);
            box.Children.Add(row);
            host.Content = box;
            U_Rise(box);
            Dispatcher.BeginInvoke(new Action(() => { title.Focus(); box.BringIntoView(); }), System.Windows.Threading.DispatcherPriority.Input);
        }

        static void U_Rise(FrameworkElement e)
        {
            var t = new TranslateTransform(0, 10);
            e.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            e.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }

        // ---------------- pasta: subpastas e a grade de cores ----------------

        FrameworkElement FolderView(string folderId)
        {
            var f0 = Store.FolderById(folderId);
            if (f0 == null) return HomeView();
            var sp = new StackPanel();
            var newBox = new ContentControl { Focusable = false };
            sp.Children.Add(newBox);
            _newFolderHost = newBox;
            foreach (var f in Store.Subfolders(folderId)) sp.Children.Add(FolderRow(f));
            var colors = Store.ColorsIn(folderId).ToList();
            if (colors.Count > 0)
            {
                var wrap = new UniformGrid { Columns = 4, Margin = new Thickness(-4, Store.Subfolders(folderId).Any() ? 8 : 0, -4, 0) };
                foreach (var c in colors) wrap.Children.Add(ColorTile(c));
                wrap.SizeChanged += (_, e) => { int cols = Math.Max(3, (int)(e.NewSize.Width / 90)); if (wrap.Columns != cols) wrap.Columns = cols; };
                sp.Children.Add(wrap);
            }
            else if (!Store.Subfolders(folderId).Any())
                sp.Children.Add(new TextBlock { Text = "Pasta vazia. Salve uma cor pelo conta-gotas.", Foreground = K.B("#8A8A8A"), Margin = new Thickness(2, 4, 0, 0), TextWrapping = TextWrapping.Wrap });

            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            tools.Children.Add(K.IconButton("\uE8F4", "Nova subpasta", (_, __) => NewFolder(folderId), 14));
            tools.Children.Add(K.IconButton("\uE8AC", "Renomear", (_, __) => RenameFolder(f0), 14));
            tools.Children.Add(K.IconButton("\uE74D", "Apagar pasta", (_, __) => AskDeleteFolder(f0), 14));
            var path = string.Join(" › ", Store.Path_(folderId).Select(p => p.Name));
            return Screen(path, sp, tools, _back.Count > 0);
        }

        /// <summary>Cor salva: amostra grande, título (ou o nome da cor) e o hex embaixo.</summary>
        FrameworkElement ColorTile(SavedColor sc)
        {
            var c = Rgb.Parse(sc.Hex);
            var sp = new StackPanel();
            sp.Children.Add(new Border { Height = 52, CornerRadius = new CornerRadius(8), Background = ThemeKit.Fixa(new SolidColorBrush(c.Wpf)), Borda = Bordas.Destaque, BorderThickness = new Thickness(1) });
            sp.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(sc.Title) ? ColorMath.Name(c) : sc.Title, FontSize = 12, Margin = new Thickness(2, 6, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = c.Hex, FontSize = 11, Foreground = K.B("#9A9A9A"), Margin = new Thickness(2, 1, 0, 0), FontFamily = new FontFamily("Cascadia Mono, Consolas") });
            var card = K.Card(sp, true, new Thickness(6));
            card.Margin = new Thickness(4);
            card.ToolTip = "Abrir (arraste até outra pasta para mover)";
            card.MouseLeftButtonUp += (_, __) => { if (!_justDragged) Go("inspectsaved", _folder, sc); };
            ColorSource(card, () => c, sc);
            return card;
        }

        FrameworkElement FolderRow(Folder f)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(K.Icon("\uE8B7", 16, "#FFC83D"));
            var t = new TextBlock { Text = f.Name, Margin = new Thickness(12, 0, 8, 1), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(t, 1); g.Children.Add(t);
            var n = new TextBlock { Text = Store.CountDeep(f.Id).ToString(), Foreground = K.B("#9C9C9C"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(n, 2); g.Children.Add(n);
            var card = K.Card(g, true, new Thickness(14, 10, 14, 10));
            card.Margin = new Thickness(0, 0, 0, 4);
            card.MouseLeftButtonUp += (_, __) => Go("folder", f.Id, null);
            return card;
        }

        ContentControl _newFolderHost;

        void NewFolder(string parent)
        {
            AskName(_newFolderHost, "Nome da pasta", "", name =>
            {
                var f = new Folder { Name = name, ParentId = parent };
                Store.D.Folders.Add(f);
                Store.Save(false);
                BuildRail();
                if (parent == null) GoRail("folder", f.Id); else Rebuild();
            });
        }

        void RenameFolder(Folder f)
        {
            if (f == null) return;
            AskName(_newFolderHost, "Nome da pasta", f.Name, name => { f.Name = name; Store.Save(false); BuildRail(); Rebuild(); });
        }

        void AskDeleteFolder(Folder f)
        {
            if (f == null) return;
            int n = Store.CountDeep(f.Id);
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var msg = new TextBlock { Text = n == 0 ? "Apagar a pasta?" : $"Apagar a pasta e {(n == 1 ? "1 cor" : n + " cores")}?", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), TextWrapping = TextWrapping.Wrap };
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            var no = K.Pill("Cancelar", null, (_, __) => _newFolderHost.Content = null);
            var yes = K.Pill("Apagar", "danger", (_, __) => { var parent = f.ParentId; Store.DeleteFolder(f.Id); Store.Save(false); _back.Clear(); Go(parent == null ? "home" : "folder", parent, null, true, false, false); });
            yes.Margin = new Thickness(6, 0, 0, 0);
            btns.Children.Add(no); btns.Children.Add(yes);
            Grid.SetColumn(btns, 1);
            row.Children.Add(msg); row.Children.Add(btns);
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
            host.Content = new Border { Margin = new Thickness(0, 12, 0, 8), Child = g };
            Dispatcher.BeginInvoke(new Action(() => { box.Focus(); box.SelectAll(); }), System.Windows.Threading.DispatcherPriority.Input);
        }

        // ---------------- cor salva ----------------

        /// <summary>Depois de capturar: a cor vira a atual da tela principal.</summary>
        public void Inspect(Rgb c)
        {
            _back.Clear();
            _current = c;
            Go("home", null, null, _page != "home", false, false);
        }

        FrameworkElement SavedView(SavedColor saved)
        {
            var sp = new StackPanel();
            sp.Children.Add(Inspector(Rgb.Parse(saved.Hex), saved, null));
            var host = new ContentControl { Focusable = false };
            sp.Children.Add(host);
            _newFolderHost = host;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(K.Pill("Editar título", null, (_, __) => AskName(host, "Título (opcional)", saved.Title ?? "", t => { saved.Title = t; Store.Save(false); Rebuild(); })));
            var del = K.Pill("Excluir", "danger", (_, __) => { Store.D.Colors.Remove(saved); Store.Save(false); GoBack(); });
            del.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(del);
            return Screen(saved.Title ?? saved.Hex, sp, null, true, row);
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
            if (Aparencia.Tem)
            {
                sp.Children.Add(K.Section("Aparência"));
                sp.Children.Add(K.Card(Aparencia.Linha(), false, new Thickness(14, 6, 10, 6)));
            }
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
            var b = new Border { Background = K.B("#2B2B2B"), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 5, 8, 6), Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 12 } };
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
                Width = size, Height = size, CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(0x22, c.R, c.G, c.B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x2A, c.R, c.G, c.B)), BorderThickness = new Thickness(1),
                Child = Glyph(glyph, color, size * 0.52, 1.5), VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static Border Swatch(Rgb c, double size) => new()
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(8), Background = ThemeKit.Fixa(new SolidColorBrush(c.Wpf)),
            Borda = Bordas.Destaque, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center
        };

        public static TextBlock Section(string text) => new() { Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 16, 0, 8) };

        public static Border Card(UIElement child, bool clickable, Thickness pad)
        {
            var bg = new SolidColorBrush(Color.FromArgb(0x0D, 255, 255, 255));
            var bd = new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255));
            var b = new Border { CornerRadius = new CornerRadius(8), Background = bg, BorderBrush = bd, BorderThickness = new Thickness(1), Padding = pad, Child = child, Margin = new Thickness(0, 0, 0, 6) };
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
