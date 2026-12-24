using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using System.Windows.Shell;
using WF = System.Windows.Forms;

namespace Utilo.Addons.Prateleira
{
    /// <summary>
    /// A janelinha flutuante da prateleira: recebe arquivos, prints, links e textos soltos nela
    /// e deixa arrastar cada um (ou tudo) de volta para qualquer lugar.
    /// </summary>
    public sealed class ShelfWindow : Window
    {
        public event Action MinimizeRequested, CloseRequested, Emptied, Moved;
        /// <summary>Algo foi solto aqui desde a última vez que ela apareceu.</summary>
        public bool DroppedSinceShow;

        readonly Border _surface = new();
        readonly TextBlock _count = new() { FontSize = 11.5, Margin = new Thickness(8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center };
        readonly StackPanel _list = new();
        readonly ScrollViewer _scroll;
        readonly Grid _drop;
        readonly Rectangle _dropFrame;
        readonly TextBlock _dropText = new() { Text = "Solte aqui", FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center };
        readonly Path _dropIcon;
        readonly Grid _footer = new() { Margin = new Thickness(0, 4, 0, 0) };
        readonly TextBlock _dragAllText = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        readonly Button _pin;
        bool _dragOver, _draggingOut, _stale = true;
        // pastas já contadas (a contagem roda em segundo plano)
        readonly Dictionary<string, int> _folders = new(StringComparer.OrdinalIgnoreCase);
        Point _pressAt;
        object _pressItem;
        readonly ResourceDictionary _theme;

        static readonly Brush Dim = Visuals.Gray(0xA8);

        public ShelfWindow()
        {
            _theme = new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Prateleira;component/Theme.xaml") };
            Resources.MergedDictionaries.Add(_theme);
            Title = "Prateleira";
            Icon = Visuals.AppIcon(64);
            TaskbarItemInfo = new TaskbarItemInfo();
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanMinimize;
            Background = Brushes.Transparent;
            Topmost = Entry.Settings?.Pinned ?? false;
            Width = 340;
            SizeToContent = SizeToContent.Height;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            AllowDrop = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 12;
            Foreground = Visuals.Gray(0xF2);
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(-1),
                CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
            });

            // ---- cabeçalho: arrasta a janela; fixar, minimizar e fechar ----
            var head = new Grid { Height = 40, Background = Brushes.Transparent, Margin = new Thickness(14, 0, 6, 0) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var headIcon = Visuals.Glyph(Visuals.ShelfGlyph, Visuals.Brush(Visuals.Teal), 16);
            headIcon.Name = "HeadIcon"; // o Utilo troca pelo ícone colorido da extensão
            head.Children.Add(headIcon);
            var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            title.Children.Add(new TextBlock { Text = "Prateleira", FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            _count.Foreground = Visuals.Gray(0x9C);
            title.Children.Add(_count);
            Grid.SetColumn(title, 1);
            head.Children.Add(title);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _pin = HeadButton(Visuals.PinGlyph, 13, "Fixar: não some sozinha e os itens ficam depois de arrastados", (s, e) => TogglePin());
            btns.Children.Add(_pin);
            btns.Children.Add(HeadButton(Visuals.MinGlyph, 11, "Minimizar", (s, e) => MinimizeRequested?.Invoke()));
            btns.Children.Add(HeadButton(Visuals.CloseGlyph, 10, "Fechar", (s, e) => CloseRequested?.Invoke()));
            Grid.SetColumn(btns, 3);
            head.Children.Add(btns);
            head.MouseLeftButtonDown += (s, e) =>
            {
                if (e.OriginalSource is DependencyObject d && PanelWindow.FindParent<Button>(d) != null) return;
                try { DragMove(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                Moved?.Invoke();
            };

            // ---- área de soltar ----
            _drop = new Grid { Height = 150, Margin = new Thickness(0, 0, 0, 6) };
            _dropFrame = new Rectangle { RadiusX = 6, RadiusY = 6, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 } };
            _drop.Children.Add(_dropFrame);
            var dz = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _dropIcon = Visuals.Glyph(Visuals.ShelfGlyph, Dim, 26);
            dz.Children.Add(_dropIcon);
            _dropText.Margin = new Thickness(0, 8, 0, 0);
            dz.Children.Add(_dropText);
            _drop.Children.Add(dz);

            // ---- lista ----
            _scroll = new ScrollViewer { Content = _list, MaxHeight = 430, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            if (_theme["OverlayScroll"] is Style ss) _scroll.Style = ss;

            // ---- rodapé: arrastar tudo e limpar ----
            _footer.ColumnDefinitions.Add(new ColumnDefinition());
            _footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var dragAll = new Border
            {
                Height = 30, CornerRadius = new CornerRadius(4), Background = Visuals.Gray(0xFF, 0x12), BorderBrush = Visuals.Gray(0xFF, 0x1A),
                BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.SizeAll, ToolTip = "Arraste para levar tudo de uma vez"
            };
            var da = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            da.Children.Add(Visuals.Glyph(Visuals.GripGlyph, Visuals.Gray(0xBD), 12, 2.4));
            _dragAllText.Margin = new Thickness(8, 0, 0, 1);
            da.Children.Add(_dragAllText);
            dragAll.Child = da;
            dragAll.MouseEnter += (s, e) => global::Utilo.Addons.Hover.Fundo(dragAll, Visuals.Gray(0xFF, 0x1C));
            dragAll.MouseLeave += (s, e) => global::Utilo.Addons.Hover.Fundo(dragAll, Visuals.Gray(0xFF, 0x12));
            dragAll.PreviewMouseLeftButtonDown += (s, e) => { _pressAt = e.GetPosition(this); _pressItem = "all"; };
            dragAll.PreviewMouseMove += OnRowMouseMove;
            _footer.Children.Add(dragAll);
            var clear = new Button { Content = "Limpar", ToolTip = "Tirar tudo da prateleira" };
            if (_theme["Pill"] is Style ps) clear.Style = ps;
            clear.Click += (s, e) => { Store.Clear(); Emptied?.Invoke(); };
            Grid.SetColumn(clear, 1);
            _footer.Children.Add(clear);

            var body = new StackPanel { Margin = new Thickness(10, 0, 10, 10) };
            body.Children.Add(_drop);
            body.Children.Add(_scroll);
            body.Children.Add(_footer);
            var root = new StackPanel();
            root.Children.Add(head);
            root.Children.Add(body);
            _surface.Child = root;
            Content = _surface;

            SourceInitialized += (s, e) => ApplyBackdrop(new WindowInteropHelper(this).Handle);
            SemSombra.Painel(this, Tokens.Cantos);
            DragEnter += OnDragEnter;
            DragOver += OnDragOver;
            DragLeave += (s, e) => SetDragOver(false);
            Drop += OnDrop;
            SmoothWheel.Attach(this);
            Store.Changed += OnStore;
            // escondida ou minimizada, a lista não é montada; monta quando aparece
            IsVisibleChanged += (_, __) => ShowList();
            StateChanged += (_, __) => ShowList();
            Refresh();
        }

        void OnStore() => Dispatcher.BeginInvoke(new Action(Refresh));

        // eventos estáticos seguram a janela na memória depois que a extensão é desligada
        public void Soltar() => Store.Changed -= OnStore;

        void ShowList()
        {
            if (!IsVisible || WindowState == WindowState.Minimized) { _stale = true; return; }
            if (!_stale) return;
            _stale = false;
            _list.Children.Clear();
            foreach (var it in Store.Items) _list.Children.Add(Row(it));
        }

        public IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

        Button HeadButton(string glyph, double size, string tip, RoutedEventHandler click)
        {
            var b = new Button { Width = 30, Height = 30, ToolTip = tip };
            if (_theme["IconButton"] is Style st) b.Style = st;
            var p = Visuals.Glyph(glyph, null, size, 1.4);
            p.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
            b.Content = p;
            b.Click += click;
            return b;
        }

        void TogglePin()
        {
            Entry.Settings.Pinned = !Entry.Settings.Pinned;
            Entry.Settings.Save();
            UpdatePin();
            // fixada: fica por cima de tudo; solta: é uma janela normal e vai para trás quando outra ganha foco
            Topmost = Entry.Settings.Pinned;
        }

        void UpdatePin() => _pin.Foreground = Entry.Settings.Pinned ? Visuals.Brush(Visuals.Blue) : Visuals.Gray(0xD0);

        // ---------------- lista ----------------

        public void Refresh()
        {
            UpdatePin();
            var items = Store.Items;
            _count.Text = items.Count == 0 ? "" : items.Count == 1 ? "1 item" : items.Count + " itens";
            _stale = true;
            ShowList();
            bool empty = items.Count == 0;
            _scroll.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            _footer.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            _dragAllText.Text = $"Arrastar tudo ({items.Count})";
            UpdateDrop();
            TaskbarItemInfo.Overlay = Visuals.Badge(items.Count);
            TaskbarItemInfo.Description = empty ? "Prateleira" : $"Prateleira · {_count.Text}";
        }

        void UpdateDrop()
        {
            bool empty = Store.Items.Count == 0;
            _drop.Visibility = empty || _dragOver ? Visibility.Visible : Visibility.Collapsed;
            _drop.Height = empty ? 150 : 76;
            var c = _dragOver ? Visuals.Blue : Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF);
            _dropFrame.Stroke = new SolidColorBrush(c);
            _dropFrame.Fill = _dragOver ? Visuals.Brush(Visuals.Blue, 0x1A) : Visuals.Gray(0xFF, 0x08);
            _dropIcon.Stroke = _dragOver ? Visuals.Brush(Visuals.Blue) : Dim;
            _dropIcon.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            _dropText.Foreground = _dragOver ? Visuals.Brush(Color.FromRgb(0xCF, 0xEF, 0xFF)) : Dim;
        }

        static string Count(int n) => n == 1 ? "1 item" : n + " itens";

        (string tag, Color color, string name, string sub) Describe(ShelfItem it)
        {
            switch (it.Kind)
            {
                case ItemKind.Link:
                {
                    string host = "", name = it.Text;
                    if (Uri.TryCreate(it.Text, UriKind.Absolute, out var u))
                    {
                        host = u.Host.StartsWith("www.") ? u.Host[4..] : u.Host;
                        var path = Uri.UnescapeDataString(u.AbsolutePath).Trim('/');
                        name = string.IsNullOrEmpty(path) ? host : path.Split('/').Last().Replace('-', ' ').Replace('_', ' ');
                    }
                    return ("Link", Visuals.Purple, name, host);
                }
                case ItemKind.Text:
                {
                    var one = string.Join(" ", (it.Text ?? "").Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
                    if (one.Length > 70) one = one[..70] + "…";
                    int n = (it.Text ?? "").Length;
                    return ("Texto", Visuals.Amber, "“" + one + "”", n == 1 ? "1 caractere" : n + " caracteres");
                }
                case ItemKind.Image:
                    return ("Print", Visuals.Green, System.IO.Path.GetFileName(it.Paths.FirstOrDefault() ?? "Print"), "Imagem");
                default:
                {
                    var paths = it.Paths;
                    if (paths.Count > 1)
                    {
                        var names = string.Join(", ", paths.Take(3).Select(System.IO.Path.GetFileName));
                        return ("Arquivos", Visuals.Blue, paths.Count + " arquivos", names + (paths.Count > 3 ? "…" : ""));
                    }
                    var p = paths.FirstOrDefault() ?? "";
                    var folder = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(p)?.TrimEnd('\\') ?? "");
                    if (string.IsNullOrEmpty(folder)) folder = System.IO.Path.GetDirectoryName(p) ?? "";
                    if (_folders.TryGetValue(p, out var n)) return ("Pasta", Visuals.Yellow, System.IO.Path.GetFileName(p.TrimEnd('\\')), Count(n));
                    return ("Arquivo", Visuals.Blue, System.IO.Path.GetFileName(p), it.Owned ? "Cópia guardada" : folder);
                }
            }
        }

        static string WhenText(ShelfItem it, out bool warn)
        {
            warn = false;
            var exp = Store.ExpiresAt(it, Entry.Settings.ForgetDays);
            if (exp is DateTime x && x - DateTime.Now < TimeSpan.FromHours(24))
            {
                warn = true;
                return x.Date <= DateTime.Today ? "Some hoje" : "Some amanhã";
            }
            var d = it.Added;
            if (d.Date == DateTime.Today) return d.ToString("HH:mm");
            if (d.Date == DateTime.Today.AddDays(-1)) return "Ontem";
            return d.ToString("dd/MM");
        }

        FrameworkElement Row(ShelfItem it)
        {
            var (tag, color, name, sub) = Describe(it);
            var bd = new Border
            {
                CornerRadius = new CornerRadius(6), Background = Visuals.Gray(0xFF, 0x0F), BorderBrush = Visuals.Gray(0xFF, 0x17),
                BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(10, 7, 8, 7), DataContext = it
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = Visuals.IconFor(it, 30);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(icon);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var title = new TextBlock { Text = name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
            tx.Children.Add(title);
            var subl = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            var kind = new TextBlock { Text = tag, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Visuals.Brush(color) };
            var dot = new Ellipse { Width = 3, Height = 3, Fill = Visuals.Gray(0x7A), Margin = new Thickness(6, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            var detail = new TextBlock { Text = sub, FontSize = 11.5, Foreground = Dim, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 180 };
            dot.Visibility = detail.Visibility = string.IsNullOrEmpty(sub) ? Visibility.Collapsed : Visibility.Visible;
            subl.Children.Add(kind); subl.Children.Add(dot); subl.Children.Add(detail);
            tx.Children.Add(subl);

            // um item só: pode ser uma pasta, e perguntar ao disco (rede, pendrive) não pode travar a tela
            if (it.Kind == ItemKind.Files && it.Paths.Count == 1)
            {
                var path = it.Paths[0];
                Visuals.InBackground(() => Directory.Exists(path) ? Directory.EnumerateFileSystemEntries(path).Take(10000).Count() : -1, n =>
                {
                    if (n < 0) { _folders.Remove(path); return; }
                    _folders[path] = n;
                    kind.Text = "Pasta"; kind.Foreground = Visuals.Brush(Visuals.Yellow);
                    title.Text = System.IO.Path.GetFileName(path.TrimEnd('\\'));
                    detail.Text = Count(n);
                    dot.Visibility = detail.Visibility = Visibility.Visible;
                });
            }
            Grid.SetColumn(tx, 1);
            g.Children.Add(tx);

            var when = new TextBlock { Text = WhenText(it, out bool warn), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
            when.Foreground = warn ? Visuals.Brush(Visuals.Amber) : Visuals.Gray(0x9C);
            Grid.SetColumn(when, 2);
            g.Children.Add(when);

            var acts = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
            if (it.HasFiles) acts.Children.Add(Action_(Visuals.FolderGlyph, 14, "Mostrar na pasta", () => ShowInFolder(it)));
            if (it.Kind == ItemKind.Link) acts.Children.Add(Action_(Visuals.OpenGlyph, 13, "Abrir", () => OpenItem(it)));
            acts.Children.Add(Action_(Visuals.CopyGlyph, 13, "Copiar", () => CopyItem(it)));
            acts.Children.Add(Action_(Visuals.TrashGlyph, 13, "Remover", () => { Store.Remove(it); if (Store.Items.Count == 0) Emptied?.Invoke(); }));
            Grid.SetColumn(acts, 2);
            g.Children.Add(acts);
            bd.Child = g;

            bd.MouseEnter += (s, e) => { global::Utilo.Addons.Hover.Fundo(bd, Visuals.Gray(0xFF, 0x18)); bd.BorderBrush = Visuals.Gray(0xFF, 0x21); acts.Visibility = Visibility.Visible; when.Visibility = Visibility.Collapsed; };
            bd.MouseLeave += (s, e) => { global::Utilo.Addons.Hover.Fundo(bd, Visuals.Gray(0xFF, 0x0F)); bd.BorderBrush = Visuals.Gray(0xFF, 0x17); acts.Visibility = Visibility.Collapsed; when.Visibility = Visibility.Visible; };
            bd.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (e.OriginalSource is DependencyObject d && PanelWindow.FindParent<Button>(d) != null) { _pressItem = null; return; }
                _pressAt = e.GetPosition(this);
                _pressItem = it;
                if (e.ClickCount == 2) { _pressItem = null; OpenItem(it); }
            };
            bd.PreviewMouseMove += OnRowMouseMove;
            bd.ToolTip = it.Kind == ItemKind.Files && it.Paths.Count > 1 ? string.Join("\n", it.Paths.Take(12).Select(System.IO.Path.GetFileName)) + (it.Paths.Count > 12 ? "\n…" : "")
                       : it.Kind == ItemKind.Text && (it.Text ?? "").Length > 70 ? (it.Text.Length > 600 ? it.Text[..600] + "…" : it.Text) : null;
            return bd;
        }

        Button Action_(string glyph, double size, string tip, Action click)
        {
            var b = HeadButton(glyph, size, tip, (s, e) => click());
            b.Width = 28; b.Height = 28;
            return b;
        }

        // ---------------- ações ----------------

        static void ShowInFolder(ShelfItem it)
        {
            var p = it.Paths.FirstOrDefault(x => File.Exists(x) || Directory.Exists(x));
            if (p == null) return;
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{p}\"") { UseShellExecute = true }); }
            catch (Exception ex) { Shell.Log("mostrar na pasta: " + ex.Message); }
        }

        static void OpenItem(ShelfItem it)
        {
            try
            {
                if (it.Kind == ItemKind.Text) { CopyItem(it); return; }
                var target = it.Kind == ItemKind.Link ? it.Text : it.Paths.FirstOrDefault();
                if (!string.IsNullOrEmpty(target)) Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception ex) { Shell.Log("abrir: " + ex.Message); }
        }

        static void CopyItem(ShelfItem it)
        {
            var d = new WF.DataObject();
            if (it.HasFiles)
            {
                var sc = new StringCollection();
                foreach (var p in it.Paths) if (File.Exists(p) || Directory.Exists(p)) sc.Add(p);
                d.SetFileDropList(sc);
                if (it.Kind == ItemKind.Image)
                    try { using var img = System.Drawing.Image.FromFile(it.Paths[0]); d.SetImage(new System.Drawing.Bitmap(img)); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            else d.SetText(it.Text ?? "", WF.TextDataFormat.UnicodeText);
            ClipKit.Set(d);
        }

        // ---------------- arrastar para fora ----------------

        void OnRowMouseMove(object sender, MouseEventArgs e)
        {
            if (_pressItem == null || e.LeftButton != MouseButtonState.Pressed || _draggingOut) return;
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - _pressAt.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y - _pressAt.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            var list = _pressItem is ShelfItem one ? new List<ShelfItem> { one } : Store.Items.ToList();
            _pressItem = null;
            if (list.Count == 0) return;
            DragOut(list);
        }

        void DragOut(List<ShelfItem> items)
        {
            var data = new DataObject();
            var files = new StringCollection();
            foreach (var it in items.Where(i => i.HasFiles))
                foreach (var p in it.Paths) if (File.Exists(p) || Directory.Exists(p)) files.Add(p);
            var texts = items.Where(i => !i.HasFiles).Select(i => i.Text).Where(t => !string.IsNullOrEmpty(t)).ToList();
            var effects = DragDropEffects.Copy;
            if (files.Count > 0) { data.SetFileDropList(files); effects |= DragDropEffects.Move | DragDropEffects.Link; }
            if (texts.Count > 0) data.SetText(string.Join(Environment.NewLine, texts));
            if (files.Count == 0 && items.Count == 1 && items[0].Kind == ItemKind.Link)
            {
                var url = items[0].Text + "\0";
                data.SetData("UniformResourceLocatorW", new MemoryStream(Encoding.Unicode.GetBytes(url)));
                data.SetData("UniformResourceLocator", new MemoryStream(Encoding.Default.GetBytes(url)));
            }
            if (files.Count == 0 && texts.Count == 0) return;
            DragDropEffects r;
            _draggingOut = true;
            try { r = DragDrop.DoDragDrop(this, data, effects); }
            catch (Exception ex) { Shell.Log("arrastar: " + ex.Message); r = DragDropEffects.None; }
            finally { _draggingOut = false; }
            Shell.Log($"arrastou {items.Count} itens para fora: {r}");
            if (r == DragDropEffects.None || Entry.Settings.Pinned) return;
            foreach (var it in items) Store.Remove(it);
            if (Store.Items.Count == 0) Emptied?.Invoke();
        }

        // ---------------- soltar aqui ----------------

        static bool Accepts(IDataObject d)
        {
            try
            {
                return d.GetDataPresent(DataFormats.FileDrop) || d.GetDataPresent(DataFormats.UnicodeText) || d.GetDataPresent(DataFormats.Text)
                    || d.GetDataPresent(DataFormats.Bitmap) || d.GetDataPresent("PNG") || d.GetDataPresent("UniformResourceLocatorW");
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }

        void OnDragEnter(object sender, DragEventArgs e)
        {
            if (_draggingOut) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
            bool ok = Accepts(e.Data);
            e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
            if (ok) SetDragOver(true);
        }

        void OnDragOver(object sender, DragEventArgs e)
        {
            e.Effects = !_draggingOut && Accepts(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        void SetDragOver(bool on)
        {
            if (_dragOver == on) return;
            _dragOver = on;
            UpdateDrop();
        }

        void OnDrop(object sender, DragEventArgs e)
        {
            SetDragOver(false);
            if (_draggingOut) return;
            e.Handled = true;
            e.Effects = DragDropEffects.Copy;
            try { Take(e.Data); }
            catch (Exception ex) { Shell.Log("soltar: " + ex); }
        }

        /// <summary>Guarda o que veio (arrastado ou colado).</summary>
        public void Take(IDataObject d)
        {
            DroppedSinceShow = true;
            if (d.GetDataPresent(DataFormats.FileDrop) && d.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
            {
                AddFiles(paths);
                return;
            }
            string url = null;
            if (d.GetDataPresent("UniformResourceLocatorW") && d.GetData("UniformResourceLocatorW") is MemoryStream ms)
                url = Encoding.Unicode.GetString(ms.ToArray()).TrimEnd('\0').Trim();
            string text = d.GetDataPresent(DataFormats.UnicodeText) ? d.GetData(DataFormats.UnicodeText) as string
                        : d.GetDataPresent(DataFormats.Text) ? d.GetData(DataFormats.Text) as string : null;
            if (url == null && text != null)
            {
                var t = text.Trim();
                if (!t.Contains(' ') && !t.Contains('\n') && Uri.TryCreate(t, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https")) url = t;
            }
            if (!string.IsNullOrEmpty(url)) { Store.Add(new ShelfItem { Kind = ItemKind.Link, Text = url }); return; }
            if (!string.IsNullOrWhiteSpace(text)) { Store.Add(new ShelfItem { Kind = ItemKind.Text, Text = text }); return; }

            BitmapSource bmp = null;
            try
            {
                if (d.GetDataPresent("PNG") && d.GetData("PNG") is MemoryStream png)
                    bmp = BitmapFrame.Create(png, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                else if (d.GetDataPresent(DataFormats.Bitmap)) bmp = d.GetData(DataFormats.Bitmap) as BitmapSource;
            }
            catch (Exception ex) { Shell.Log("imagem: " + ex.Message); }
            if (bmp != null) AddImage(bmp);
        }

        public static void AddImage(BitmapSource bmp)
        {
            var it = new ShelfItem { Kind = ItemKind.Image, Owned = true };
            var path = System.IO.Path.Combine(Store.FilesDir, $"Print {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
            using (var fs = File.Create(path))
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                enc.Save(fs);
            }
            it.Paths.Add(path);
            Store.Add(it);
        }

        static void AddFiles(string[] paths)
        {
            // cada arquivo vira uma linha (o primeiro solto fica no topo)
            if (!Entry.Settings.CopyFiles)
            {
                for (int i = paths.Length - 1; i >= 0; i--)
                    Store.Add(new ShelfItem { Kind = ItemKind.Files, Paths = new List<string> { paths[i] } });
                return;
            }
            // guarda uma cópia: continua na prateleira mesmo se o original for apagado ou movido
            var disp = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            Task.Run(() =>
            {
                var done = new List<ShelfItem>();
                foreach (var p in paths)
                {
                    var it = new ShelfItem { Kind = ItemKind.Files, Owned = true };
                    try
                    {
                        var dir = System.IO.Path.Combine(Store.FilesDir, it.Id);
                        Directory.CreateDirectory(dir);
                        var dst = System.IO.Path.Combine(dir, System.IO.Path.GetFileName(p.TrimEnd('\\')));
                        if (Directory.Exists(p)) CopyDir(p, dst);
                        else File.Copy(p, dst, true);
                        it.Paths = new List<string> { dst };
                    }
                    catch (Exception ex)
                    {
                        Shell.Log("copiar " + p + ": " + ex.Message);
                        it = new ShelfItem { Kind = ItemKind.Files, Paths = new List<string> { p } };
                    }
                    done.Add(it);
                }
                disp.BeginInvoke(new Action(() =>
                {
                    for (int i = done.Count - 1; i >= 0; i--) Store.Add(done[i]);
                }));
            });
        }

        static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src)) File.Copy(f, System.IO.Path.Combine(dst, System.IO.Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(src)) CopyDir(d, System.IO.Path.Combine(dst, System.IO.Path.GetFileName(d)));
        }

        // ---------------- aparecer ----------------

        /// <summary>Aparece com o cursor dentro da área de soltar, sem roubar o foco de quem está arrastando.</summary>
        public void ShowNear(int x, int y)
        {
            ShowActivated = false;
            WindowState = WindowState.Normal;
            if (!IsVisible) { Left = -32000; Top = -32000; Show(); }
            UpdateLayout();
            var pt = new PanelWindow.POINT { X = x, Y = y };
            double sc = PanelWindow.Scale(pt);
            int w = (int)Math.Round(ActualWidth * sc), h = (int)Math.Round(ActualHeight * sc);
            var wa = WF.Screen.FromPoint(new System.Drawing.Point(x, y)).WorkingArea;
            int px = x - (int)(w * 0.35), py = y - (int)(70 * sc);
            px = Math.Max(wa.Left + 8, Math.Min(px, wa.Right - w - 8));
            py = Math.Max(wa.Top + 8, Math.Min(py, wa.Bottom - h - 8));
            PlaceAndPop(px, py);
        }

        /// <summary>Abre no último lugar onde ela estava (ou no canto, perto do relógio) e pega o foco.</summary>
        public void ShowAtHome()
        {
            ShowActivated = true;
            bool wasMin = WindowState == WindowState.Minimized;
            if (wasMin && IsVisible) { WindowState = WindowState.Normal; Activate(); return; }
            WindowState = WindowState.Normal;
            if (!IsVisible) { Left = -32000; Top = -32000; Show(); }
            UpdateLayout();
            var st = Entry.Settings;
            var cur = WF.Cursor.Position;
            var screen = WF.Screen.FromPoint(cur);
            double sc = PanelWindow.Scale(new PanelWindow.POINT { X = cur.X, Y = cur.Y });
            int w = (int)Math.Round(ActualWidth * sc), h = (int)Math.Round(ActualHeight * sc);
            int px, py;
            if (!double.IsNaN(st.Left) && !double.IsNaN(st.Top) && WF.Screen.AllScreens.Any(s => s.WorkingArea.Contains((int)st.Left + 20, (int)st.Top + 20)))
            { px = (int)st.Left; py = (int)st.Top; }
            else { px = screen.WorkingArea.Right - w - 12; py = screen.WorkingArea.Bottom - h - 12; }
            var wa = WF.Screen.FromPoint(new System.Drawing.Point(px + 20, py + 20)).WorkingArea;
            px = Math.Max(wa.Left, Math.Min(px, wa.Right - w));
            py = Math.Max(wa.Top, Math.Min(py, wa.Bottom - h));
            PlaceAndPop(px, py);
            Activate();
        }

        void PlaceAndPop(int px, int py)
        {
            // aparece na frente de tudo; se não estiver fixada, volta a ser uma janela normal (continua na frente até outra ganhar foco)
            Topmost = true;
            SetWindowPos(Handle, new IntPtr(-1) /*TOPMOST*/, px, py, 0, 0, 0x1 | 0x10 /*NOSIZE|NOACTIVATE*/);
            if (!Entry.Settings.Pinned) Topmost = false;
            // aparece crescendo um pouquinho, como os painéis do Windows 11
            var c = (FrameworkElement)Content;
            var st = new ScaleTransform(0.94, 0.94);
            c.RenderTransformOrigin = new Point(0.5, 0.5);
            c.RenderTransform = st;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
            st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
            c.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
            DroppedSinceShow = false;
        }

        /// <summary>Posição atual em pixels da tela (para lembrar onde ela fica).</summary>
        public bool PixelPos(out int x, out int y)
        {
            x = y = 0;
            if (!GetWindowRect(Handle, out var r)) return false;
            x = r.Left; y = r.Top;
            return true;
        }

        public void SetTaskbarMode(bool taskbar)
        {
            ShowInTaskbar = taskbar;
            var h = Handle;
            int ex = GetWindowLong(h, -20);
            ex = taskbar ? (ex & ~0x80) | 0x40000 /*APPWINDOW*/ : (ex | 0x80 /*TOOLWINDOW*/) & ~0x40000;
            SetWindowLong(h, -20, ex);
        }

        // ---------------- fundo acrílico (igual ao do Utilo) ----------------

        void ApplyBackdrop(IntPtr h)
        {
            bool ok = false;
            try
            {
                int dark = Utilo.Addons.ThemeKit.Light ? 0 : 1; DwmSetWindowAttribute(h, 20, ref dark, 4);
                int round = Tokens.Cantos; DwmSetWindowAttribute(h, 33, ref round, 4);   // o grande espalhava uma sombra de ~70 px por cima da barra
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
            catch (Exception ex) { Shell.Log("backdrop: " + ex.Message); }
            int style = GetWindowLong(h, -16);
            // sem menu de sistema nem maximizar: o DWM deixa de desenhar os botões do Windows atrás dos nossos
            // (o minimizar continua, para o botão da barra de tarefas funcionar)
            SetWindowLong(h, -16, style & ~(0x00080000 | 0x00010000));
            _surface.Background = ok ? new SolidColorBrush(Color.FromArgb(0xD6, 0x24, 0x24, 0x24)) : new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int Left, Right, Top, Bottom; }
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    }
}
