using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
using Ellipse = System.Windows.Shapes.Ellipse;
using Path = System.IO.Path;
using System.Windows.Threading;

namespace Utilo.Addons.Caixas
{
    /// <summary>
    /// Uma caixa na área de trabalho. Fica presa à área de trabalho (não some no Windows + D e fica atrás dos programas).
    /// Título com gaveta (recolhe e abre com a animação escolhida), grade L×A, rolar ou passar páginas com a roda do mouse.
    /// Arrastar arquivos para dentro guarda; arrastar para fora tira. Clique duplo abre.
    /// </summary>
    public sealed class BoxWindow : Window
    {
        const double SlotW = 84, SlotH = 86, Pad = 8, HeaderH = 34;
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };

        public Box Box { get; }
        readonly string _folder;
        readonly Border _frame, _accent;
        readonly Grid _body = new() { ClipToBounds = true };
        readonly TextBlock _title = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _count = new() { FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        readonly TextBlock _chevron = new() { FontFamily = IconFont, FontSize = 10, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        readonly FileSystemWatcher _fsw;
        readonly DispatcherTimer _reload = new() { Interval = TimeSpan.FromMilliseconds(250) };
        List<string> _items = new();
        int _page;
        Border _selected;
        string _selectedPath;
        Point? _dragStart;
        string _dragPath;
        Panel _pageHost;

        public BoxWindow(Box box, string folder)
        {
            Box = box; _folder = folder;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; Title = box.Name;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));
            WindowStartupLocation = WindowStartupLocation.Manual; Left = box.Left; Top = box.Top;
            UseLayoutRounding = true;
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Caixas;component/Theme.xaml") }); } catch { }

            // título
            var head = new DockPanel { Height = HeaderH, Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
            var drawer = HeadButton(_chevron, null, (_, __) => ToggleDrawer());
            DockPanel.SetDock(drawer, Dock.Left);
            head.Children.Add(drawer);
            var more = HeadButton(new TextBlock { Text = "", FontFamily = IconFont, FontSize = 13 }, "Opções da caixa", (_, __) => CaixasWindow.Open(Box));
            DockPanel.SetDock(more, Dock.Right);
            head.Children.Add(more);
            var names = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 1) };
            names.Children.Add(_title);
            names.Children.Add(_count);
            head.Children.Add(names);
            head.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2) { ToggleDrawer(); return; }
                try { DragMove(); } catch { }
                Box.Left = Left + 10; Box.Top = Top + 10;
                Entry.Changed(Box);
            };

            _accent = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(8, 8, 0, 0), Margin = new Thickness(10, 0, 10, 0) };
            var stack = new DockPanel();
            DockPanel.SetDock(head, Dock.Top);
            stack.Children.Add(head);
            stack.Children.Add(_body);
            var g = new Grid();
            g.Children.Add(stack);
            g.Children.Add(_accent);
            _frame = new Border
            {
                CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(0xD9, 0x1E, 0x1E, 0x1E)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x2E, 255, 255, 255)), BorderThickness = new Thickness(1), Child = g, Margin = new Thickness(10),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.35 }
            };
            Content = _frame;
            Left = box.Left - 10; Top = box.Top - 10;

            AllowDrop = true;
            DragEnter += OnDragOver; DragOver += OnDragOver;
            DragLeave += (_, __) => Highlight(false);
            Drop += OnDrop;
            PreviewMouseWheel += OnWheel;
            KeyDown += OnKey;
            SourceInitialized += (_, __) => PinToDesktop();

            try
            {
                _fsw = new FileSystemWatcher(folder) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                FileSystemEventHandler h = (_, __) => Dispatcher.BeginInvoke(new Action(() => { _reload.Stop(); _reload.Start(); }));
                _fsw.Created += h; _fsw.Deleted += h; _fsw.Renamed += (s, e) => h(s, e);
                _fsw.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Shell.Log("vigiar: " + ex.Message); }
            _reload.Tick += (_, __) => { _reload.Stop(); Load(); };
            Closed += (_, __) => { try { _fsw?.Dispose(); } catch { } };
            Rebuild();
        }

        /// <summary>Some do Windows + D e fica sempre atrás dos programas: a caixa passa a pertencer à área de trabalho.</summary>
        void PinToDesktop()
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80);
            var progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero) SetWindowLongPtr(h, -8, progman);
        }

        public void Appear(bool animate)
        {
            Show();
            if (!animate) return;
            var t = new TranslateTransform(0, 12);
            _frame.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = EaseOut });
            _frame.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        }

        public void Flash()
        {
            _frame.BorderBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            t.Tick += (_, __) => { t.Stop(); Highlight(false); };
            t.Start();
        }

        /// <summary>Aplica nome, cor, tamanho e modo (chamado também quando as opções mudam).</summary>
        public void Rebuild()
        {
            _title.Text = Box.Name;
            Title = Box.Name;
            _accent.Background = new SolidColorBrush(Parse(Box.Color));
            _chevron.Text = Box.Collapsed ? "" : "";
            _body.Width = Box.Cols * SlotW + Pad * 2;
            _body.Height = Box.Collapsed ? 0 : Box.Rows * SlotH + Pad * 2;
            Load();
        }

        void Load()
        {
            try
            {
                _items = Directory.Exists(_folder)
                    ? Directory.EnumerateFileSystemEntries(_folder).Where(p => (File.GetAttributes(p) & FileAttributes.Hidden) == 0)
                        .OrderBy(p => Directory.Exists(p) ? 0 : 1).ThenBy(p => Path.GetFileName(p), StringComparer.CurrentCultureIgnoreCase).ToList()
                    : new List<string>();
            }
            catch { _items = new List<string>(); }
            _count.Text = _items.Count == 0 ? "" : _items.Count.ToString();
            int per = PerPage;
            int pages = Math.Max(1, (int)Math.Ceiling(_items.Count / (double)per));
            if (_page >= pages) _page = pages - 1;
            Fill(null);
        }

        int PerPage => Math.Max(1, Box.Cols * Box.Rows);

        void Fill(bool? forward)
        {
            UIElement content;
            if (_items.Count == 0)
            {
                content = new Border
                {
                    Margin = new Thickness(Pad), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)),
                    Child = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 22, Foreground = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
                _pageHost = null;
            }
            else if (Box.Scroll == "paginas")
            {
                var wrap = Wrap(_items.Skip(_page * PerPage).Take(PerPage));
                var grid = new Grid();
                grid.Children.Add(wrap);
                int pages = (int)Math.Ceiling(_items.Count / (double)PerPage);
                if (pages > 1)
                {
                    var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) };
                    for (int i = 0; i < pages; i++)
                        dots.Children.Add(new Ellipse { Width = i == _page ? 14 : 5, Height = 5, Margin = new Thickness(2, 0, 2, 0), Fill = new SolidColorBrush(i == _page ? Color.FromRgb(0x4C, 0xC2, 0xFF) : Color.FromArgb(0x50, 255, 255, 255)) });
                    grid.Children.Add(dots);
                }
                content = grid;
                _pageHost = wrap;
            }
            else
            {
                var sv = new ScrollViewer { Content = Wrap(_items), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
                sv.SetResourceReference(StyleProperty, "OverlayScroll");
                content = sv;
                _pageHost = null;
            }
            var old = _body.Children.Count > 0 ? (FrameworkElement)_body.Children[0] : null;
            _body.Children.Clear();
            _body.Children.Add(content);
            if (content is ScrollViewer) SmoothWheel.Attach(_body);
            if (forward != null && content is FrameworkElement fe)
            {
                double d = 40 * (forward.Value ? 1 : -1);
                var t = new TranslateTransform(d, 0); fe.RenderTransform = t;
                t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(d, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = EaseOut });
                fe.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
            }
        }

        WrapPanel Wrap(IEnumerable<string> paths)
        {
            var w = new WrapPanel { ItemWidth = SlotW, ItemHeight = SlotH, Margin = new Thickness(Pad), VerticalAlignment = VerticalAlignment.Top };
            foreach (var p in paths) w.Children.Add(Slot(p));
            return w;
        }

        Border Slot(string path)
        {
            var img = new Image { Width = 40, Height = 40, Stretch = Stretch.Uniform, Margin = new Thickness(0, 6, 0, 4) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            Dispatcher.BeginInvoke(new Action(() => img.Source = ShellImage.Get(path, 64)), DispatcherPriority.Background);
            var name = Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path).Equals(".url", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);
            var text = new TextBlock
            {
                Text = name, FontSize = 11.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 32, Margin = new Thickness(4, 0, 4, 0)
            };
            var sp = new StackPanel();
            sp.Children.Add(img);
            sp.Children.Add(text);
            var bg = new SolidColorBrush(Colors.Transparent);
            var b = new Border { Child = sp, CornerRadius = new CornerRadius(6), Background = bg, Margin = new Thickness(2), ToolTip = name, Tag = path, Cursor = Cursors.Hand };
            b.MouseEnter += (_, __) => { if (b != _selected) bg.Color = Color.FromArgb(0x14, 255, 255, 255); };
            b.MouseLeave += (_, __) => { if (b != _selected) bg.Color = Colors.Transparent; };
            b.MouseLeftButtonDown += (_, e) =>
            {
                Select(b);
                if (e.ClickCount == 2) { OpenPath(path); e.Handled = true; return; }
                _dragStart = e.GetPosition(this); _dragPath = path;
            };
            b.MouseMove += (_, e) =>
            {
                if (_dragStart == null || e.LeftButton != MouseButtonState.Pressed || _dragPath != path) return;
                var d = e.GetPosition(this) - _dragStart.Value;
                if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6) return;
                _dragStart = null;
                var data = new DataObject(DataFormats.FileDrop, new[] { path });
                try { DragDrop.DoDragDrop(b, data, DragDropEffects.Move | DragDropEffects.Copy | DragDropEffects.Link); } catch { }
                _reload.Stop(); _reload.Start();
            };
            b.MouseLeftButtonUp += (_, __) => _dragStart = null;
            b.MouseRightButtonUp += (_, e) => { Select(b); Menu(b, path); e.Handled = true; };
            return b;
        }

        void Select(Border b)
        {
            if (_selected != null && _selected != b) ((SolidColorBrush)_selected.Background).Color = Colors.Transparent;
            _selected = b;
            _selectedPath = b?.Tag as string;
            if (b != null) ((SolidColorBrush)b.Background).Color = Color.FromArgb(0x33, 0x4C, 0xC2, 0xFF);
            Activate();
        }

        static void OpenPath(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { Shell.Log("abrir: " + ex.Message); }
        }

        // ---------------- menu do botão direito ----------------
        void Menu(Border anchor, string path)
        {
            var list = new StackPanel { Margin = new Thickness(4) };
            var pop = new Popup { PlacementTarget = anchor, Placement = PlacementMode.MousePoint, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
            void Item(string glyph, string text, Action act, bool danger = false)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 14, Width = 18, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(danger ? Color.FromRgb(0xFF, 0x99, 0xA4) : Color.FromRgb(0xE0, 0xE0, 0xE0)) });
                row.Children.Add(new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(10, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center });
                var bg = new SolidColorBrush(Colors.Transparent);
                var b = new Border { Child = row, Padding = new Thickness(10, 7, 24, 7), CornerRadius = new CornerRadius(4), Background = bg, Cursor = Cursors.Hand };
                b.MouseEnter += (_, __) => bg.Color = Color.FromArgb(0x14, 255, 255, 255);
                b.MouseLeave += (_, __) => bg.Color = Colors.Transparent;
                b.MouseLeftButtonUp += (_, __) => { pop.IsOpen = false; try { act(); } catch (Exception ex) { Shell.Log("menu: " + ex.Message); } };
                list.Children.Add(b);
            }
            Item("", "Abrir", () => OpenPath(path));
            Item("", "Mostrar no Explorador", () => Process.Start("explorer.exe", "/select,\"" + path + "\""));
            Item("", "Tirar da caixa", () => Files.MoveInto(path, Entry.DesktopPath ?? Box.Desktop));
            Item("", "Excluir", () => Files.Recycle(path), true);
            pop.Child = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2C)), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), Child = list, Margin = new Thickness(8),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.45 }
            }.WithFont(FontFamily);
            pop.IsOpen = true;
        }

        // ---------------- gaveta ----------------
        void ToggleDrawer()
        {
            Box.Collapsed = !Box.Collapsed;
            Entry.Changed(Box);
            _chevron.Text = Box.Collapsed ? "" : "";
            double full = Box.Rows * SlotH + Pad * 2;
            var content = _body.Children.Count > 0 ? (FrameworkElement)_body.Children[0] : null;
            if (Box.Collapsed)
            {
                _body.BeginAnimation(HeightProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
                content?.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)));
                return;
            }
            content?.BeginAnimation(OpacityProperty, null);
            if (content != null) content.Opacity = 1;
            switch (Box.Opening)
            {
                case "desdobrar":
                    _body.BeginAnimation(HeightProperty, null); _body.Height = full;
                    if (content != null)
                    {
                        var s = new ScaleTransform(1, 0.55); content.RenderTransformOrigin = new Point(0.5, 0); content.RenderTransform = s;
                        s.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut } });
                        content.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
                    }
                    break;
                case "aparecer":
                    _body.BeginAnimation(HeightProperty, null); _body.Height = full;
                    int i = 0;
                    foreach (var slot in Slots())
                    {
                        var t = new TranslateTransform(0, 10); slot.RenderTransform = t; slot.Opacity = 0;
                        var begin = TimeSpan.FromMilliseconds(18 * i++);
                        t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = EaseOut, BeginTime = begin });
                        slot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { BeginTime = begin });
                    }
                    break;
                default:
                    _body.BeginAnimation(HeightProperty, new DoubleAnimation(0, full, TimeSpan.FromMilliseconds(240)) { EasingFunction = EaseOut });
                    break;
            }
        }

        IEnumerable<FrameworkElement> Slots()
        {
            IEnumerable<FrameworkElement> Walk(DependencyObject o)
            {
                if (o is WrapPanel w) { foreach (FrameworkElement c in w.Children) yield return c; yield break; }
                int n = o is Visual ? VisualTreeHelper.GetChildrenCount(o) : 0;
                if (o is ContentControl cc && cc.Content is DependencyObject d0 && n == 0) foreach (var x in Walk(d0)) yield return x;
                if (o is Panel p && n == 0) foreach (UIElement c in p.Children) foreach (var x in Walk(c)) yield return x;
                for (int i = 0; i < n; i++) foreach (var x in Walk(VisualTreeHelper.GetChild(o, i))) yield return x;
            }
            return Walk(_body).Take(PerPage * 3).ToList();
        }

        // ---------------- roda do mouse: páginas ----------------
        void OnWheel(object s, MouseWheelEventArgs e)
        {
            if (Box.Scroll != "paginas" || Box.Collapsed || _items.Count <= PerPage) return;
            int pages = (int)Math.Ceiling(_items.Count / (double)PerPage);
            int next = Math.Max(0, Math.Min(pages - 1, _page + (e.Delta < 0 ? 1 : -1)));
            e.Handled = true;
            if (next == _page) return;
            bool fwd = next > _page;
            _page = next;
            Fill(fwd);
        }

        void OnKey(object s, KeyEventArgs e)
        {
            if (_selectedPath == null) return;
            if (e.Key == Key.Enter) OpenPath(_selectedPath);
            else if (e.Key == Key.Delete) Files.Recycle(_selectedPath);
            else return;
            e.Handled = true;
        }

        // ---------------- soltar arquivos ----------------
        void OnDragOver(object s, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files.All(f => string.Equals(Path.GetDirectoryName(f.TrimEnd('\\')), _folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
            bool copy = (e.KeyStates & DragDropKeyStates.ControlKey) != 0 || !SameVolume(files[0]);
            e.Effects = copy ? DragDropEffects.Copy : DragDropEffects.Move;
            Highlight(true);
            e.Handled = true;
        }

        void OnDrop(object s, DragEventArgs e)
        {
            Highlight(false);
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            bool copy = (e.KeyStates & DragDropKeyStates.ControlKey) != 0;
            foreach (var f in files)
            {
                if (string.Equals(Path.GetDirectoryName(f.TrimEnd('\\')), _folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    if (copy || !SameVolume(f)) Files.CopyInto(f, _folder);
                    else Files.MoveInto(f, _folder);
                }
                catch (Exception ex) { Shell.Log("guardar: " + ex.Message); }
            }
            e.Effects = copy ? DragDropEffects.Copy : DragDropEffects.Move;
            e.Handled = true;
            if (Box.Collapsed) ToggleDrawer();
            Load();
        }

        bool SameVolume(string f) => string.Equals(Path.GetPathRoot(f), Path.GetPathRoot(_folder), StringComparison.OrdinalIgnoreCase);

        void Highlight(bool on) => _frame.BorderBrush = new SolidColorBrush(on ? Color.FromRgb(0x4C, 0xC2, 0xFF) : Color.FromArgb(0x2E, 255, 255, 255));

        Button HeadButton(UIElement content, string tip, RoutedEventHandler click)
        {
            var b = new Button { Content = content, ToolTip = tip, Width = 30, Height = 28, Cursor = Cursors.Hand, Margin = new Thickness(3, 0, 3, 0) };
            b.SetResourceReference(StyleProperty, "IconButton");
            b.Click += click;
            return b;
        }

        static Color Parse(string hex) { try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return Color.FromRgb(0x4C, 0xC2, 0xFF); } }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    }

    static class FontExt
    {
        public static Border WithFont(this Border b, FontFamily f) { TextElement.SetFontFamily(b, f); TextElement.SetForeground(b, Brushes.White); return b; }
    }
}
