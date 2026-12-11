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
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace Utilo.Addons.Caixas
{
    /// <summary>
    /// Uma pasta na área de trabalho, no visual do Windows 11: título com o ícone de pasta e a grade dos arquivos.
    /// Cabem quantos arquivos quiser; a grade tem no máximo C colunas e L linhas e, passando disso, rola (rolagem suave).
    /// Botão direito no título ou no vazio: colunas, linhas, nome, cor, recolher e excluir. Arrastar arquivos para dentro guarda,
    /// arrastar para fora tira, clique duplo abre. Fica presa à área de trabalho (atrás dos programas).
    /// </summary>
    public sealed class FolderWindow : Window
    {
        const double SlotW = 84, SlotH = 92, Pad = 6, HeadH = 38;
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        static readonly Color Accent = Color.FromRgb(0x4C, 0xC2, 0xFF);
        static readonly Brush Edge = new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255));

        public Box Box { get; }
        readonly string _desk, _folder;
        readonly Border _frame, _bodyClip;
        readonly WrapPanel _grid = new() { ItemWidth = SlotW, ItemHeight = SlotH, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        readonly ScrollViewer _sv;
        readonly TextBlock _title = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _count = new() { FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        readonly TextBlock _glyph = new() { Text = "\uE8D5", FontFamily = IconFont, FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        readonly RotateTransform _chevRot = new(0);
        readonly FileSystemWatcher _fsw;
        readonly DispatcherTimer _reload = new() { Interval = TimeSpan.FromMilliseconds(250) };
        List<string> _items = new();
        Border _selected; string _selectedPath;
        Point? _dragStart; string _dragPath;

        public FolderWindow(Box box, string desk)
        {
            Box = box; _desk = desk; _folder = Store.FolderOf(box, desk);
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; Title = box.Name;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));
            WindowStartupLocation = WindowStartupLocation.Manual; Left = box.Left - 10; Top = box.Top - 10;
            UseLayoutRounding = true;
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Caixas;component/Theme.xaml") }); } catch { }

            // título: ícone de pasta, nome, quantidade; opções e recolher aparecem com o mouse em cima
            var chev = HeadButton("\uE70D", "Recolher", () => Collapse(!Box.Collapsed));
            ((TextBlock)chev.Content).RenderTransform = _chevRot; ((TextBlock)chev.Content).RenderTransformOrigin = new Point(0.5, 0.5);
            var more = HeadButton("\uE712", "Opções da pasta", () => LayoutMenu(null));
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Opacity = 0, Children = { more, chev } };
            DockPanel.SetDock(tools, Dock.Right);
            var head = new DockPanel { Height = HeadH, Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Margin = new Thickness(12, 0, 4, 0) };
            head.Children.Add(tools);
            head.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _glyph, _title, _count } });
            head.MouseLeftButtonDown += (_, e) =>
            {
                if (IsInside(e.OriginalSource as DependencyObject, tools)) return;
                if (e.ClickCount == 2) { Collapse(!Box.Collapsed); return; }
                try { DragMove(); } catch { }
                Box.Left = Left + 10; Box.Top = Top + 10;
                Entry.Changed(Box);
            };
            head.MouseRightButtonUp += (_, e) => { e.Handled = true; LayoutMenu(null); };

            _sv = new ScrollViewer { Content = _grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Padding = new Thickness(0) };
            _sv.SetResourceReference(StyleProperty, "OverlayScroll");
            var body = new Grid { Background = Brushes.Transparent, Margin = new Thickness(Pad, Pad, Pad, Pad) };
            body.Children.Add(_sv);
            body.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == body || e.OriginalSource == _grid) Select(null, null); };
            body.MouseRightButtonUp += (_, e) => { if (!e.Handled) { e.Handled = true; LayoutMenu(null); } };
            var line = new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)), Margin = new Thickness(10, 0, 10, 0) };
            _bodyClip = new Border { ClipToBounds = true, Child = new StackPanel { Children = { line, body } } };

            _frame = new Border
            {
                CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x20, 0x20, 0x20)),
                BorderBrush = Edge, BorderThickness = new Thickness(1), Margin = new Thickness(10, 10, 10, 14),
                Child = new StackPanel { Children = { head, _bodyClip } },
                Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.32 }
            };
            _frame.MouseEnter += (_, __) => tools.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140)));
            _frame.MouseLeave += (_, __) => tools.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(240)));
            Content = _frame;

            AllowDrop = true;
            DragEnter += OnDragOver; DragOver += OnDragOver;
            DragLeave += (_, __) => _frame.BorderBrush = Edge;
            Drop += (_, e) => { _frame.BorderBrush = Edge; DropKit.Drop(e, _folder); e.Handled = true; Reload(); };
            SourceInitialized += (_, __) => Desk.Pin(this);
            SmoothWheel.Attach(this);

            try
            {
                Directory.CreateDirectory(_folder);
                _fsw = new FileSystemWatcher(_folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                FileSystemEventHandler h = (_, __) => Dispatcher.BeginInvoke(new Action(() => { _reload.Stop(); _reload.Start(); }));
                _fsw.Created += h; _fsw.Deleted += h; _fsw.Renamed += (s, e) => h(s, e);
                _fsw.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Shell.Log("vigiar: " + ex.Message); }
            _reload.Tick += (_, __) => { _reload.Stop(); Reload(); };
            Closed += (_, __) => { try { _fsw?.Dispose(); } catch { } };
            Rebuild();
        }

        Button HeadButton(string glyph, string tip, Action click)
        {
            var b = new Button { Content = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 12 }, ToolTip = tip, Width = 28, Height = 26, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
            b.SetResourceReference(StyleProperty, "IconButton");
            b.Click += (_, __) => click();
            return b;
        }

        static bool IsInside(DependencyObject d, DependencyObject parent)
        {
            for (; d != null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d == parent) return true;
            return false;
        }

        int Cols => Math.Clamp(Box.Cols, 1, 12);
        int Rows => Math.Clamp(Box.Rows, 1, 12);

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
            _frame.BorderBrush = new SolidColorBrush(Accent);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            t.Tick += (_, __) => { t.Stop(); _frame.BorderBrush = Edge; };
            t.Start();
        }

        /// <summary>Nome, cor e tamanho vêm das opções.</summary>
        public void Rebuild()
        {
            _title.Text = Box.Name; Title = Box.Name;
            _glyph.Foreground = new SolidColorBrush(Parse(Box.Color));
            _grid.Width = Cols * SlotW;
            Reload();
            Size(false);
        }

        void Reload()
        {
            _items = Store.Items(Box, _desk);
            _count.Text = _items.Count == 0 ? "" : _items.Count.ToString();
            _grid.Children.Clear();
            _selected = null;
            if (_items.Count == 0)
                _grid.Children.Add(new TextBlock { Text = "\uE896", FontFamily = IconFont, FontSize = 22, Foreground = new SolidColorBrush(Color.FromArgb(0x50, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            foreach (var p in _items)
            {
                var s = Slot(p);
                _grid.Children.Add(s);
                if (string.Equals(p, _selectedPath, StringComparison.OrdinalIgnoreCase)) Select(s, p);
            }
            Size(true);
        }

        /// <summary>Altura: as linhas que os arquivos ocupam, até o máximo; passando disso, rola.</summary>
        void Size(bool animate)
        {
            int rows = Math.Clamp((int)Math.Ceiling(Math.Max(1, _items.Count) / (double)Cols), 1, Rows);
            double inner = rows * SlotH;
            _sv.Height = inner;
            _sv.Width = Cols * SlotW + (_items.Count > Cols * Rows ? 6 : 0);
            double h = Box.Collapsed ? 0 : inner + Pad * 2 + 1;
            if (!animate || double.IsNaN(_bodyClip.Height)) { _bodyClip.BeginAnimation(HeightProperty, null); _bodyClip.Height = h; }
            else _bodyClip.BeginAnimation(HeightProperty, new DoubleAnimation(h, TimeSpan.FromMilliseconds(220)) { EasingFunction = EaseOut });
            _chevRot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(Box.Collapsed ? 180 : 0, TimeSpan.FromMilliseconds(animate ? 200 : 0)));
        }

        void Collapse(bool on)
        {
            Box.Collapsed = on;
            Entry.Changed(Box);
            Size(true);
        }

        void OnDragOver(object s, DragEventArgs e)
        {
            e.Handled = true;
            e.Effects = DropKit.Effect(e, _folder);
            _frame.BorderBrush = e.Effects == DragDropEffects.None ? Edge : new SolidColorBrush(Accent);
        }

        // ---------------- arquivos ----------------

        Border Slot(string path)
        {
            var img = new Image { Width = 44, Height = 44, Stretch = Stretch.Uniform, Margin = new Thickness(0, 9, 0, 5) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            img.Source = ShellImage.Get(path, 64);
            var ext = Path.GetExtension(path);
            var name = ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);
            var text = new TextBlock { Text = name, FontSize = 11.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 32, Margin = new Thickness(4, 0, 4, 0) };
            var b = new Border { Child = new StackPanel { Children = { img, text } }, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, Margin = new Thickness(2), ToolTip = name, Cursor = Cursors.Hand };
            b.MouseEnter += (_, __) => { if (b != _selected) b.Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)); };
            b.MouseLeave += (_, __) => { if (b != _selected) b.Background = Brushes.Transparent; };
            b.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2) { _dragStart = null; Open(path); e.Handled = true; return; }
                Select(b, path);
                _dragStart = e.GetPosition(this); _dragPath = path;
                e.Handled = true;
            };
            b.MouseMove += (_, e) =>
            {
                if (_dragStart == null || e.LeftButton != MouseButtonState.Pressed || _dragPath != path) return;
                var d = e.GetPosition(this) - _dragStart.Value;
                if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6) return;
                _dragStart = null;
                try { DragDrop.DoDragDrop(b, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Move | DragDropEffects.Copy | DragDropEffects.Link); } catch { }
                Reload();
            };
            b.MouseLeftButtonUp += (_, __) => _dragStart = null;
            b.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                Select(b, path);
                Menus.Show(b, FontFamily, new()
                {
                    ("\uE8E5", "Abrir", () => Open(path)),
                    ("\uEC50", "Mostrar no Explorador", () => Process.Start("explorer.exe", "/select,\"" + path + "\"")),
                    ("\uE8DE", "Tirar da pasta", () => { Files.MoveInto(path, _desk); Reload(); }),
                    ("\uE74D", "Excluir", () => { Files.Recycle(path); Reload(); })
                });
            };
            return b;
        }

        /// <summary>Só o item selecionado ganha o azul de acento.</summary>
        void Select(Border b, string path)
        {
            if (_selected != null) { _selected.Background = Brushes.Transparent; _selected.BorderBrush = Brushes.Transparent; }
            _selected = b; _selectedPath = path;
            if (b == null) return;
            b.Background = new SolidColorBrush(Color.FromArgb(0x30, Accent.R, Accent.G, Accent.B));
            b.BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, Accent.R, Accent.G, Accent.B));
        }

        static void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { Shell.Log("abrir: " + ex.Message); }
        }

        // ---------------- botão direito: layout e opções ----------------

        static readonly string[] Palette = { "#FFC83D", "#4CC2FF", "#5ED47A", "#FFB04C", "#FF6B6B", "#C792EA", "#5EEAD4", "#FF8CC6" };

        /// <summary>Menu no padrão do Windows 11 com o layout (colunas e linhas, que mudam na hora) e as opções da pasta.</summary>
        void LayoutMenu(UIElement anchor)
        {
            var pop = new Popup { PlacementTarget = anchor ?? _frame, Placement = PlacementMode.MousePoint, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
            var list = new StackPanel { Margin = new Thickness(4), MinWidth = 230 };
            list.Children.Add(StepRow("\uE8C0", "Colunas", () => Box.Cols, v => { Box.Cols = v; Entry.Changed(Box); Rebuild(); }));
            list.Children.Add(StepRow("\uE8BF", "Linhas", () => Box.Rows, v => { Box.Rows = v; Entry.Changed(Box); Size(true); }));
            list.Children.Add(Sep());
            var colors = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 6, 10, 6) };
            foreach (var hex in Palette)
            {
                var c = Parse(hex);
                var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(c), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(2), BorderBrush = string.Equals(hex, Box.Color, StringComparison.OrdinalIgnoreCase) ? Brushes.White : Brushes.Transparent };
                var h = hex;
                dot.MouseLeftButtonUp += (_, __) =>
                {
                    Box.Color = h; Entry.Changed(Box); Rebuild();
                    foreach (Border o in colors.Children) o.BorderBrush = Brushes.Transparent;
                    dot.BorderBrush = Brushes.White;
                };
                colors.Children.Add(dot);
            }
            list.Children.Add(colors);
            list.Children.Add(Sep());
            list.Children.Add(MenuRow("\uE8AC", "Renomear", () => { pop.IsOpen = false; Rename(); }));
            list.Children.Add(MenuRow(Box.Collapsed ? "\uE70D" : "\uE70E", Box.Collapsed ? "Expandir" : "Recolher", () => { pop.IsOpen = false; Collapse(!Box.Collapsed); }));
            list.Children.Add(MenuRow("\uE838", "Abrir no Explorador", () => { pop.IsOpen = false; try { Process.Start("explorer.exe", "\"" + _folder + "\""); } catch { } }));
            TextBlock delText = null;
            var del = MenuRow("\uE74D", "Excluir pasta", null);
            delText = (TextBlock)((StackPanel)del.Child).Children[1];
            bool armed = false;
            del.MouseLeftButtonUp += (_, __) =>
            {
                if (!armed) { armed = true; delText.Text = "Clique de novo para excluir"; delText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0xA4)); return; }
                pop.IsOpen = false; Entry.Delete(Box);
            };
            del.ToolTip = "Os arquivos voltam soltos para a área de trabalho";
            list.Children.Add(del);
            var box = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2C)), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), Child = list, Margin = new Thickness(8),
                Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.45 }
            };
            TextElement.SetFontFamily(box, FontFamily);
            pop.Child = box;
            pop.IsOpen = true;
        }

        static Border Sep() => new() { Height = 1, Margin = new Thickness(4, 4, 4, 4), Background = new SolidColorBrush(Color.FromArgb(0x18, 255, 255, 255)) };

        static Border MenuRow(string glyph, string text, Action act)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 14, Width = 18, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0xE0, 0xE0)) });
            row.Children.Add(new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(10, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White });
            var bg = new SolidColorBrush(Colors.Transparent);
            var b = new Border { Child = row, Padding = new Thickness(10, 7, 24, 7), CornerRadius = new CornerRadius(4), Background = bg, Cursor = Cursors.Hand };
            b.MouseEnter += (_, __) => bg.Color = Color.FromArgb(0x14, 255, 255, 255);
            b.MouseLeave += (_, __) => bg.Color = Colors.Transparent;
            if (act != null) b.MouseLeftButtonUp += (_, __) => { try { act(); } catch (Exception ex) { Shell.Log("menu: " + ex.Message); } };
            return b;
        }

        /// <summary>Linha com − valor + (o menu continua aberto e a pasta muda na hora).</summary>
        static Border StepRow(string glyph, string text, Func<int> get, Action<int> set)
        {
            var val = new TextBlock { Text = get().ToString(), Width = 26, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 13, Foreground = Brushes.White };
            Button Btn(string g, int delta)
            {
                var b = new Button { Content = new TextBlock { Text = g, FontFamily = IconFont, FontSize = 11 }, Width = 28, Height = 26, Cursor = Cursors.Hand };
                b.SetResourceReference(StyleProperty, "IconButton");
                b.Click += (_, __) => { int v = Math.Clamp(get() + delta, 1, 12); set(v); val.Text = v.ToString(); };
                return b;
            }
            var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { Btn("\uE738", -1), val, Btn("\uE710", 1) } };
            var d = new DockPanel();
            DockPanel.SetDock(right, Dock.Right);
            d.Children.Add(right);
            d.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 14, Width = 18, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0xE0, 0xE0)) },
                    new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(10, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White }
                }
            });
            return new Border { Child = d, Padding = new Thickness(10, 3, 4, 3) };
        }

        /// <summary>Renomear direto no título.</summary>
        void Rename()
        {
            var parent = (Panel)_title.Parent;
            int at = parent.Children.IndexOf(_title);
            var tb = new TextBox { Text = Box.Name, MinWidth = 120, MaxLength = 40, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            tb.SetResourceReference(StyleProperty, "FieldBox");
            parent.Children.RemoveAt(at);
            parent.Children.Insert(at, tb);
            bool done = false;
            void Commit(bool keep)
            {
                if (done) return; done = true;
                var t = tb.Text.Trim();
                if (keep && t.Length > 0) { Box.Name = t; Entry.Changed(Box); }
                parent.Children.Remove(tb);
                parent.Children.Insert(at, _title);
                Rebuild();
            }
            tb.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(true); else if (e.Key == Key.Escape) Commit(false); };
            tb.LostKeyboardFocus += (_, __) => Commit(true);
            Activate();
            tb.Focus(); tb.SelectAll();
        }

        static Color Parse(string hex) { try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return Color.FromRgb(0xFF, 0xC8, 0x3D); } }
    }

    /// <summary>Soltar arquivos numa pasta: mover (mesmo disco) ou copiar (outro disco ou com Ctrl).</summary>
    static class DropKit
    {
        public static DragDropEffects Effect(DragEventArgs e, string folder)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return DragDropEffects.None;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files.Length == 0 || files.All(f => Same(Path.GetDirectoryName(f.TrimEnd('\\')), folder))) return DragDropEffects.None;
            bool copy = (e.KeyStates & DragDropKeyStates.ControlKey) != 0 || !SameVolume(files[0], folder);
            return copy ? DragDropEffects.Copy : DragDropEffects.Move;
        }

        public static void Drop(DragEventArgs e, string folder)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            Directory.CreateDirectory(folder);
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            bool copy = (e.KeyStates & DragDropKeyStates.ControlKey) != 0;
            foreach (var f in files)
            {
                if (Same(Path.GetDirectoryName(f.TrimEnd('\\')), folder)) continue;
                try
                {
                    if (copy || !SameVolume(f, folder)) Files.CopyInto(f, folder);
                    else Files.MoveInto(f, folder);
                }
                catch (Exception ex) { Shell.Log("guardar: " + ex.Message); }
            }
            e.Effects = copy ? DragDropEffects.Copy : DragDropEffects.Move;
        }

        static bool Same(string a, string b) => string.Equals(a?.TrimEnd('\\'), b?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        static bool SameVolume(string f, string folder) => string.Equals(Path.GetPathRoot(f), Path.GetPathRoot(folder), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Menu do botão direito no padrão do Windows 11.</summary>
    static class Menus
    {
        public static void Show(FrameworkElement anchor, FontFamily font, List<(string glyph, string text, Action act)> items)
        {
            var list = new StackPanel { Margin = new Thickness(4) };
            var pop = new Popup { PlacementTarget = anchor, Placement = PlacementMode.MousePoint, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
            foreach (var (glyph, text, act) in items)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Width = 18, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0xE0, 0xE0)) });
                row.Children.Add(new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(10, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White });
                var bg = new SolidColorBrush(Colors.Transparent);
                var b = new Border { Child = row, Padding = new Thickness(10, 7, 24, 7), CornerRadius = new CornerRadius(4), Background = bg, Cursor = Cursors.Hand };
                b.MouseEnter += (_, __) => bg.Color = Color.FromArgb(0x14, 255, 255, 255);
                b.MouseLeave += (_, __) => bg.Color = Colors.Transparent;
                var a = act;
                b.MouseLeftButtonUp += (_, __) => { pop.IsOpen = false; try { a(); } catch (Exception ex) { Shell.Log("menu: " + ex.Message); } };
                list.Children.Add(b);
            }
            var box = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2C)), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), Child = list, Margin = new Thickness(8),
                Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.45 }
            };
            TextElement.SetFontFamily(box, font);
            pop.Child = box;
            pop.IsOpen = true;
        }
    }

    /// <summary>Prende a janela à área de trabalho: some do Windows + D e fica atrás dos programas.</summary>
    static class Desk
    {
        public static void Pin(Window w)
        {
            var h = new WindowInteropHelper(w).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80);
            var progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero) SetWindowLongPtr(h, -8, progman);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    }
}
