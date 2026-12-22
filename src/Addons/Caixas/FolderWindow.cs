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
    /// A grade de ícones da Área de Trabalho: tamanho de cada vaga e onde ela começa, em pixels da tela.
    /// Lida da própria lista de ícones do Windows, então acompanha o tamanho de ícone e a escala escolhidos.
    /// Imutável: a linha de fundo (Vigia) monta uma nova e a interface troca a que está usando.
    /// </summary>
    /// <param name="L0">Onde fica, dentro da lista, a borda esquerda da 1ª vaga.</param>
    /// <param name="T0">Onde fica, dentro da lista, o topo do 1º ícone.</param>
    public sealed record Grade(int Sx = 76, int Sy = 96, int L0 = 0, int T0 = 0, System.Drawing.Rectangle Lv = default, int WorkBottom = 0, double Dpi = 1)
    {
        /// <summary>Distância (pixels) entre o topo da janela da pasta e o topo do desenho dela.</summary>
        public int TopPad => (int)Math.Round((FolderWindow.Inset + 2) * Dpi);

        /// <summary>Lê a grade de agora (conversa com o Explorer: só na linha de fundo). icones nulo: não deu para ler, vale o alinhamento de antes.</summary>
        internal static Grade Ler(Grade antes, List<DesktopIcons.Item> icones)
        {
            var g = antes;
            try
            {
                try { using var gr = System.Drawing.Graphics.FromHwnd(IntPtr.Zero); g = g with { Dpi = gr.DpiX / 96.0 }; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                var (sx, sy) = DesktopIcons.Spacing();
                var lv = DesktopIcons.Client();
                if (sx >= 24 && sy >= 24) g = g with { Sx = sx, Sy = sy };
                if (lv.Width > 0) g = g with { Lv = lv };
                else if (g.Lv.Width == 0) { var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds; g = g with { Lv = new System.Drawing.Rectangle(b.X, b.Y, b.Width, b.Height) }; }
                g = g with { WorkBottom = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea.Bottom };
                var icons = icones?.Where(i => i.Icon.Width > 4).ToList();
                if (icons?.Count > 0)
                {
                    // o centro do ícone é o centro da vaga; o topo do ícone é a referência da linha
                    int cx = icons.Select(i => (((i.Icon.Left + i.Icon.Width / 2 - g.Lv.X) % g.Sx) + g.Sx) % g.Sx).GroupBy(v => v).OrderByDescending(x => x.Count()).First().Key;
                    int ty = icons.Select(i => (((i.Icon.Top - g.Lv.Y) % g.Sy) + g.Sy) % g.Sy).GroupBy(v => v).OrderByDescending(x => x.Count()).First().Key;
                    int l0 = cx - g.Sx / 2; if (l0 < -g.Sx / 2) l0 += g.Sx;
                    int t0 = ty; if (t0 > g.Sy / 2) t0 -= g.Sy;
                    g = g with { L0 = l0, T0 = t0 };
                }
                else if (icons != null || antes.WorkBottom == 0) g = g with { L0 = 0, T0 = g.TopPad };
            }
            catch (Exception ex) { Shell.Log("grade: " + ex.Message); }
            return g;
        }

        public int Cols => Math.Max(1, (Lv.Width - Math.Max(0, L0)) / Sx);
        public int Rows => Math.Max(1, (WorkBottom - Lv.Y - Math.Max(0, T0 - TopPad)) / Sy);

        /// <summary>Retângulo (pixels da tela) da janela de uma pasta n×n na coluna c e linha r.</summary>
        public System.Drawing.Rectangle Rect(int c, int r, int n) => new(Lv.X + L0 + c * Sx, Lv.Y + T0 - TopPad + r * Sy, n * Sx, n * Sy);

        /// <summary>A vaga mais perto do canto de cima à esquerda de uma janela de pasta.</summary>
        public (int c, int r) Nearest(double x, double y, int n = 1) =>
            (Math.Clamp((int)Math.Round((x - Lv.X - L0) / Sx), 0, Math.Max(0, Cols - n)), Math.Clamp((int)Math.Round((y + TopPad - Lv.Y - T0) / Sy), 0, Math.Max(0, Rows - n)));

        /// <summary>Vaga de um ícone da área de trabalho pelo retângulo da imagem dele (pixels da tela).</summary>
        public (int c, int r) OfIcon(System.Drawing.Rectangle icon) =>
            ((int)Math.Floor((icon.Left + icon.Width / 2.0 - Lv.X - L0) / Sx), (int)Math.Round((icon.Top - Lv.Y - T0) / (double)Sy));
    }

    /// <summary>A grade em uso pela interface.</summary>
    static class DeskGrid
    {
        public static Grade Atual = new();
    }

    /// <summary>
    /// Uma pasta na área de trabalho que ocupa vagas de ícone, como qualquer atalho: 1×1, 2×2 ou 3×3.
    /// 1×1 mostra a miniatura dos atalhos e abre a pasta no clique. Maior, os atalhos ficam clicáveis direto e a última
    /// vaga mostra os que sobraram (até 4, pequenos); clicar nela abre a pasta ao lado, no espaço que couber.
    /// Arrastar a pasta leva ela para outra vaga; arrastar arquivos para cima guarda; botão direito: tamanho, cor, nome.
    /// </summary>
    public sealed class FolderWindow : Window
    {
        public const double Inset = 4;
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        static readonly Color Accent = Color.FromRgb(0x4C, 0xC2, 0xFF);
        public static readonly (string hex, string name)[] Palette =
        {
            ("#2B2B2B", "Grafite"), ("#FFFFFF", "Vidro"), ("#60A5FA", "Azul"), ("#22D3EE", "Ciano"), ("#34D399", "Verde"),
            ("#FACC15", "Amarelo"), ("#FB923C", "Laranja"), ("#F87171", "Vermelho"), ("#F472B6", "Rosa"), ("#A78BFA", "Roxo")
        };

        public Box Box { get; }
        readonly string _desk, _folder;
        readonly Grid _root = new();
        readonly Border _tile, _hover;
        readonly TextBlock _label, _halo;
        readonly FileSystemWatcher _fsw;
        readonly DispatcherTimer _reload = new() { Interval = TimeSpan.FromMilliseconds(250) };
        List<string> _items = new();
        IntPtr _hwnd;
        double _k = 1;
        FolderFlyout _fly;
        // arrastar a pasta
        System.Drawing.Point? _down; System.Drawing.Point _winAtDown; bool _moving; object _downTag;

        public FolderWindow(Box box, string desk)
        {
            Box = box; _desk = desk; _folder = Store.FolderOf(box, desk);
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Title = box.Name;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); Foreground = Brushes.White;
            WindowStartupLocation = WindowStartupLocation.Manual; UseLayoutRounding = true;
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Caixas;component/Theme.xaml") }); } catch { }

            _hover = new Border { Background = new SolidColorBrush(Color.FromArgb(0x12, 255, 255, 255)), Opacity = 0, IsHitTestVisible = false };
            _tile = new Border { BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, SnapsToDevicePixels = true,
                Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 1.5, Direction = 270, Opacity = 0.22 } };
            _label = new TextBlock
            {
                FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Foreground = Brushes.White,
                Effect = new DropShadowEffect { BlurRadius = 2, ShadowDepth = 1.2, Direction = 315, Opacity = 1, Color = Colors.Black, RenderingBias = RenderingBias.Quality }
            };
            // a sombra do Windows: um halo escuro e suave atrás das letras, mais a sombra curta embaixo à direita
            _halo = new TextBlock
            {
                FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Foreground = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)),
                Effect = new BlurEffect { Radius = 5, RenderingBias = RenderingBias.Quality }, IsHitTestVisible = false
            };
            _root.Children.Add(_tile);
            _root.Children.Add(_halo);
            _root.Children.Add(_label);
            _root.Background = Brushes.Transparent;
            Content = _root;

            _tile.MouseEnter += (_, __) => _hover.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
            _tile.MouseLeave += (_, __) => _hover.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)));
            _root.PreviewMouseLeftButtonDown += OnDown;
            _root.PreviewMouseMove += OnMove;
            _root.PreviewMouseLeftButtonUp += OnUp;
            _root.MouseRightButtonUp += (_, e) => { e.Handled = true; OptionsMenu(); };

            AllowDrop = true;
            DragEnter += OnDragOver; DragOver += OnDragOver;
            DragLeave += (_, __) => Paint();
            Drop += (_, e) => { DropKit.Drop(e, _folder); e.Handled = true; Paint(); Reload(); };
            SourceInitialized += (_, __) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                Desk.Pin(this);
                _k = VisualTreeHelper.GetDpi(this).DpiScaleX;
                Place(false);
            };
            DpiChanged += (_, e) => { _k = e.NewDpi.DpiScaleX; Place(false); };

            try
            {
                Directory.CreateDirectory(_folder);
                _fsw = new FileSystemWatcher(_folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                FileSystemEventHandler h = (_, __) => Dispatcher.BeginInvoke(new Action(() => { _reload.Stop(); _reload.Start(); }));
                _fsw.Created += h; _fsw.Deleted += h; _fsw.Renamed += (s, e) => h(s, e);
                _fsw.Error += (s, _) => h(s, null); // avisos demais de uma vez: algum se perdeu, então lê a pasta de novo
                _fsw.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Shell.Log("vigiar: " + ex.Message); }
            _reload.Tick += (_, __) => { _reload.Stop(); Reload(); };
            Closed += (_, __) => { _reload.Stop(); try { _fsw?.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } try { _fly?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } };
            _items = Store.Items(Box, _desk);
        }

        int N => Math.Clamp(Box.Size, 1, 3);

        public void Appear(bool animate)
        {
            Show();
            Reload();
            if (!animate) return;
            var st = new ScaleTransform(0.85, 0.85);
            _root.RenderTransformOrigin = new Point(0.5, 0.5);
            _root.RenderTransform = st;
            st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = EaseOut });
            st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = EaseOut });
            _root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        }

        public void Flash()
        {
            _tile.BorderBrush = new SolidColorBrush(Accent);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            t.Tick += (_, __) => { t.Stop(); Paint(); };
            t.Start();
        }

        public void Rebuild() { Place(true); Reload(); }

        /// <summary>Põe a janela nas vagas da pasta (pixels da tela) e ajusta o tamanho do desenho.</summary>
        public void Place(bool animate)
        {
            if (_hwnd == IntPtr.Zero) return;
            var r = DeskGrid.Atual.Rect(Box.Col, Box.Row, N);
            Width = r.Width / _k; Height = r.Height / _k;
            if (animate && IsVisible) Glide(r.X, r.Y);
            else SetWindowPos(_hwnd, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x0014);
            Layout();
        }

        void Glide(int x, int y)
        {
            GetWindowRect(_hwnd, out var cur);
            int x0 = cur.L, y0 = cur.T;
            var sw = Stopwatch.StartNew();
            EventHandler tick = null;
            tick = (_, __) =>
            {
                double t = Math.Min(1, sw.Elapsed.TotalMilliseconds / 160.0);
                double e = 1 - Math.Pow(1 - t, 3);
                SetWindowPos(_hwnd, IntPtr.Zero, (int)Math.Round(x0 + (x - x0) * e), (int)Math.Round(y0 + (y - y0) * e), 0, 0, 0x0015);
                if (t >= 1) CompositionTarget.Rendering -= tick;
            };
            CompositionTarget.Rendering += tick;
        }

        double Side, LabelTop;

        /// <summary>Tamanho do quadrado e do nome dentro das vagas, como um ícone da área de trabalho.</summary>
        void Layout()
        {
            double w = Width - Inset * 2, h = Height - Inset * 2;
            double labelH = N == 1 ? 32 : 18;
            Side = Math.Max(24, Math.Min(w, h - labelH - 4));
            if (N == 1) Side = Math.Min(Side, 52);
            _tile.Width = _tile.Height = Side;
            _tile.Margin = new Thickness(0, Inset + (N == 1 ? 2 : 0), 0, 0);
            _tile.CornerRadius = new CornerRadius(Math.Min(Side * 0.22, 20));
            _hover.CornerRadius = _tile.CornerRadius;
            LabelTop = Inset + (N == 1 ? 2 : 0) + Side + 3;
            _label.Margin = _halo.Margin = new Thickness(2, LabelTop, 2, 0);
            _label.MaxWidth = _halo.MaxWidth = Width - 4;
            _label.MaxHeight = _halo.MaxHeight = N == 1 ? 32 : 17;
            Paint();
        }

        /// <summary>Cor da pasta: o vidro tingido com a cor escolhida, bem transparente.</summary>
        void Paint()
        {
            var c = Parse(Box.Color);
            double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
            byte a = lum > 0.8 ? (byte)0x2A : lum < 0.25 ? (byte)0x70 : (byte)0x5C;
            _tile.Background = new LinearGradientBrush(Color.FromArgb((byte)Math.Min(255, a + 0x10), c.R, c.G, c.B), Color.FromArgb(a, c.R, c.G, c.B), 90);
            _tile.BorderBrush = new LinearGradientBrush(Color.FromArgb(0x48, 255, 255, 255), Color.FromArgb(0x16, 255, 255, 255), 90);
            _label.Text = _halo.Text = Box.Name;
            _label.Visibility = _halo.Visibility = Box.HideName ? Visibility.Hidden : Visibility.Visible;
            Title = Box.Name;
        }

        void Reload()
        {
            _items = Store.Items(Box, _desk);
            Paint();
            var g = new Grid { Margin = new Thickness(Math.Max(3, Side * (N == 1 ? 0.14 : 0.07))) };
            int n = N;
            int cells = n == 1 ? 0 : n * n;
            var content = new Grid();
            if (_hover.Parent is Panel old) old.Children.Remove(_hover);
            content.Children.Add(_hover);
            if (_items.Count == 0)
            {
                content.Children.Add(new TextBlock { Text = "", FontFamily = IconFont, FontSize = Side * 0.4, Foreground = new SolidColorBrush(Color.FromArgb(0xC0, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            }
            else if (n == 1)
            {
                content.Children.Add(Mini(_items, 0, g.Margin.Left, Side - g.Margin.Left * 2, 4));
            }
            else
            {
                for (int i = 0; i < n; i++) { g.RowDefinitions.Add(new RowDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition()); }
                bool more = _items.Count > cells;
                int direct = more ? cells - 1 : Math.Min(cells, _items.Count);
                double cell = (Side - g.Margin.Left * 2) / n;
                for (int i = 0; i < direct; i++)
                {
                    var el = Direct(_items[i], cell);
                    Grid.SetRow(el, i / n); Grid.SetColumn(el, i % n);
                    g.Children.Add(el);
                }
                if (more)
                {
                    var m = Mini(_items, cells - 1, 0, cell - 6, 4);
                    m.Margin = new Thickness(3);
                    Grid.SetRow(m, n - 1); Grid.SetColumn(m, n - 1);
                    g.Children.Add(m);
                }
                content.Children.Add(g);
            }
            _tile.Child = content;
            _fly?.Reload(_items);
        }

        /// <summary>Atalho clicável direto na pasta grande.</summary>
        FrameworkElement Direct(string path, double cell)
        {
            var img = new Image { Source = ShellImage.Get(path, (int)Math.Ceiling(cell * _k)), Stretch = Stretch.Uniform, Width = cell * 0.66, Height = cell * 0.66, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var b = new Border { Child = img, Background = Brushes.Transparent, CornerRadius = new CornerRadius(cell * 0.2), Margin = new Thickness(2), Tag = path, ToolTip = Store.Display(path), Cursor = Cursors.Hand };
            Realce(b);
            b.MouseRightButtonUp += (_, e) => { e.Handled = true; ItemMenu(b, path); };
            return b;
        }

        /// <summary>Miniatura 2×2 dos atalhos a partir de "from" (até "max").</summary>
        FrameworkElement Mini(List<string> items, int from, double pad, double size, int max)
        {
            var g = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Tag = "mais" };
            g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition());
            double cell = size / 2;
            int shown = Math.Min(max, items.Count - from);
            for (int i = 0; i < shown; i++)
            {
                var img = new Image { Source = ShellImage.Get(items[from + i], (int)Math.Ceiling(cell * _k * 1.5)), Stretch = Stretch.Uniform, Margin = new Thickness(Math.Max(1, cell * 0.1)) };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                Grid.SetRow(img, i / 2); Grid.SetColumn(img, i % 2);
                g.Children.Add(img);
            }
            if (from > 0)
            {
                // o 4º quadro (o resto dos itens) tem a mesma superfície limpa dos outros três: sem caixa cinza por baixo,
                // só o mesmo realce suave sob o mouse
                var b = new Border { Child = g, Background = Brushes.Transparent, CornerRadius = new CornerRadius(size * 0.22), Tag = "mais", Cursor = Cursors.Hand, ToolTip = "Abrir a pasta" };
                Realce(b);
                return b;
            }
            return g;
        }

        static readonly SolidColorBrush RealceCor = Congelado(Color.FromArgb(0x24, 255, 255, 255));
        static readonly SolidColorBrush Nada = Congelado(Color.FromArgb(0, 255, 255, 255));
        static SolidColorBrush Congelado(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        static void Realce(Border b)
        {
            b.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(b, RealceCor);
            b.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(b, Nada);
        }

        // ---------------- clique, arrastar e soltar ----------------

        static object TagOf(object src)
        {
            for (var d = src as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d is FrameworkElement fe && fe.Tag != null) return fe.Tag;
            return null;
        }

        void OnDown(object s, MouseButtonEventArgs e)
        {
            for (var d = e.OriginalSource as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d is TextBox) return;
            if (e.ClickCount == 2 && IsLabel(e.OriginalSource)) { e.Handled = true; _down = null; Rename(); return; }
            GetCursorPos(out var p);
            GetWindowRect(_hwnd, out var r);
            _down = new System.Drawing.Point(p.X, p.Y); _winAtDown = new System.Drawing.Point(r.L, r.T); _moving = false;
            _downTag = TagOf(e.OriginalSource);
            _root.CaptureMouse();
            e.Handled = true;
        }

        bool IsLabel(object src)
        {
            for (var d = src as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d == _label) return true;
            return false;
        }

        void OnMove(object s, MouseEventArgs e)
        {
            if (_down == null || e.LeftButton != MouseButtonState.Pressed) return;
            GetCursorPos(out var p);
            int dx = p.X - _down.Value.X, dy = p.Y - _down.Value.Y;
            if (!_moving && Math.Abs(dx) < 6 && Math.Abs(dy) < 6) return;
            if (!_moving)
            {
                // arrastar um atalho da pasta grande: tira para onde soltar
                if (_downTag is string path && path != "mais" && File.Exists(path) | Directory.Exists(path))
                {
                    _down = null; _root.ReleaseMouseCapture();
                    try { DragDrop.DoDragDrop(this, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Move | DragDropEffects.Copy | DragDropEffects.Link); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    Reload();
                    return;
                }
                _moving = true;
                CloseFlyout();
                _root.Opacity = 0.85;
            }
            SetWindowPos(_hwnd, IntPtr.Zero, _winAtDown.X + dx, _winAtDown.Y + dy, 0, 0, 0x0015);
        }

        void OnUp(object s, MouseButtonEventArgs e)
        {
            if (_down == null) return;
            _down = null;
            _root.ReleaseMouseCapture();
            if (_moving)
            {
                _moving = false;
                _root.Opacity = 1;
                GetWindowRect(_hwnd, out var r);
                var (c, row) = DeskGrid.Atual.Nearest(r.L, r.T, N);
                (c, row) = Entry.FreeSpot(Box, c, row, N);
                Box.Col = c; Box.Row = row;
                Entry.Changed(Box);
                Place(true);
                Entry.Evict();
                return;
            }
            if (_downTag is string path && path != "mais") { Open(path); return; }
            ToggleFlyout();
        }

        void OnDragOver(object s, DragEventArgs e)
        {
            e.Handled = true;
            e.Effects = DropKit.Effect(e, _folder);
            _tile.BorderBrush = e.Effects == DragDropEffects.None ? _tile.BorderBrush : new SolidColorBrush(Accent);
        }

        public static void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { Shell.Log("abrir: " + ex.Message); }
        }

        // ---------------- a pasta aberta (menu ao lado) ----------------

        void ToggleFlyout()
        {
            if (_fly != null) { CloseFlyout(); return; }
            if ((DateTime.Now - FolderFlyout.LastClosed).TotalMilliseconds < 250 && FolderFlyout.LastBox == Box) return;
            GetWindowRect(_hwnd, out var r);
            // a área do quadrado (sem o nome), em pixels da tela
            var tile = new Rect(r.L + (Width - Side) / 2 * _k, r.T + _tile.Margin.Top * _k, Side * _k, Side * _k);
            _fly = new FolderFlyout(this, Box, _folder, _desk, _items, tile);
            _fly.Closed += (_, __) => _fly = null;
            _fly.Show();
        }

        public void CloseFlyout() { var f = _fly; _fly = null; f?.Retract(); }

        // ---------------- menus ----------------

        void ItemMenu(FrameworkElement anchor, string path)
        {
            Menus.Show(anchor, FontFamily, new()
            {
                ("", "Abrir", () => Open(path)),
                ("", "Mostrar no Explorador", () => Process.Start("explorer.exe", "/select,\"" + path + "\"")),
                ("", "Tirar da pasta", () => { Files.MoveInto(path, _desk); Reload(); }),
                ("", "Excluir", () => { Files.Recycle(path); Reload(); })
            });
        }

        /// <summary>Botão direito na pasta: tamanho, cor, nome e excluir, no padrão do menu do Windows 11.</summary>
        void OptionsMenu()
        {
            var pop = new Popup { PlacementTarget = _tile, Placement = PlacementMode.MousePoint, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
            var list = new StackPanel { Margin = new Thickness(4), MinWidth = 236 };
            list.Children.Add(new TextBlock { Text = "Tamanho", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)), Margin = new Thickness(10, 6, 0, 6) });
            var sizes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 6) };
            foreach (var sz in new[] { 1, 2, 3 })
            {
                bool on = sz == N;
                var chip = new Border
                {
                    Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 0), CornerRadius = new CornerRadius(4), Cursor = Cursors.Hand,
                    Background = new SolidColorBrush(on ? Color.FromArgb(0x30, Accent.R, Accent.G, Accent.B) : Color.FromArgb(0x10, 255, 255, 255)),
                    BorderBrush = new SolidColorBrush(on ? Color.FromArgb(0x90, Accent.R, Accent.G, Accent.B) : Color.FromArgb(0x18, 255, 255, 255)), BorderThickness = new Thickness(1),
                    Child = new TextBlock { Text = sz + " × " + sz, FontSize = 13, Foreground = Brushes.White }
                };
                int v = sz;
                chip.MouseLeftButtonUp += (_, __) => { pop.IsOpen = false; Resize(v); };
                sizes.Children.Add(chip);
            }
            list.Children.Add(sizes);
            list.Children.Add(Sep());
            list.Children.Add(new TextBlock { Text = "Cor", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)), Margin = new Thickness(10, 4, 0, 6) });
            var colors = new WrapPanel { Margin = new Thickness(10, 0, 6, 6), MaxWidth = 230 };
            foreach (var (hex, name) in Palette)
            {
                var c = Parse(hex);
                var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(c), Margin = new Thickness(0, 0, 6, 6), Cursor = Cursors.Hand, ToolTip = name,
                    BorderThickness = new Thickness(2), BorderBrush = string.Equals(hex, Box.Color, StringComparison.OrdinalIgnoreCase) ? new SolidColorBrush(Accent) : new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)) };
                var h = hex;
                dot.MouseLeftButtonUp += (_, __) =>
                {
                    Box.Color = h; Entry.Changed(Box); Paint();
                    foreach (Border o in colors.Children) o.BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255));
                    dot.BorderBrush = new SolidColorBrush(Accent);
                };
                colors.Children.Add(dot);
            }
            list.Children.Add(colors);
            list.Children.Add(Sep());
            list.Children.Add(MenuRow("", "Renomear", () => { pop.IsOpen = false; Box.HideName = false; Paint(); Rename(); }));
            list.Children.Add(MenuRow(Box.HideName ? "" : "", Box.HideName ? "Mostrar o nome" : "Esconder o nome", () => { pop.IsOpen = false; Box.HideName = !Box.HideName; Entry.Changed(Box); Paint(); }));
            list.Children.Add(MenuRow("", "Abrir no Explorador", () => { pop.IsOpen = false; try { Process.Start("explorer.exe", "\"" + _folder + "\""); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }));
            var del = MenuRow("", "Excluir pasta", null);
            var delText = (TextBlock)((StackPanel)del.Child).Children[1];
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

        public void Resize(int n)
        {
            CloseFlyout();
            var (c, r) = Entry.FreeSpot(Box, Math.Min(Box.Col, DeskGrid.Atual.Cols - n), Math.Min(Box.Row, DeskGrid.Atual.Rows - n), n);
            Box.Size = n; Box.Col = c; Box.Row = r;
            Entry.Changed(Box);
            Place(false);
            Reload();
            Entry.Evict();
        }

        static Border Sep() => new() { Height = 1, Margin = new Thickness(4), Background = new SolidColorBrush(Color.FromArgb(0x18, 255, 255, 255)) };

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

        /// <summary>Renomear direto no nome, embaixo da pasta.</summary>
        void Rename()
        {
            var tb = new TextBox { Text = Box.Name, MaxLength = 40, FontSize = 12, Width = Math.Max(90, Width - 4), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, LabelTop - 3, 0, 0) };
            tb.SetResourceReference(StyleProperty, "FieldBox");
            _label.Visibility = _halo.Visibility = Visibility.Hidden;
            _root.Children.Add(tb);
            bool done = false;
            void Commit(bool keep)
            {
                if (done) return; done = true;
                var t = tb.Text.Trim();
                if (keep && t.Length > 0) { Box.Name = t; Entry.Changed(Box); }
                _root.Children.Remove(tb);
                Paint();
            }
            tb.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(true); else if (e.Key == Key.Escape) Commit(false); };
            tb.LostKeyboardFocus += (_, __) => Commit(true);
            Activate();
            tb.Focus(); tb.SelectAll();
        }

        public static Color Parse(string hex) { try { return (Color)ColorConverter.ConvertFromString(hex); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return Color.FromRgb(0x2B, 0x2B, 0x2B); } }

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    }

    /// <summary>
    /// A pasta aberta: um painel ao lado da pasta com todos os atalhos. Do meio da tela para a esquerda abre à direita,
    /// do meio para a direita abre à esquerda; sem espaço dos lados, abre embaixo ou, se não couber, em cima.
    /// Passando de 4 linhas, rola (rolagem suave). Clicar fora fecha.
    /// </summary>
    public sealed class FolderFlyout : Window
    {
        const double SlotW = 84, SlotH = 92, Pad = 10, HeadH = 40, MaxRows = 4, MaxCols = 4;
        public static DateTime LastClosed; public static Box LastBox;
        readonly FolderWindow _owner;
        readonly Box _box;
        readonly string _folder, _desk;
        readonly Rect _anchor; // pixels da tela
        readonly WrapPanel _grid = new() { ItemWidth = SlotW, ItemHeight = SlotH };
        readonly ScrollViewer _sv;
        readonly Border _panel;
        readonly TranslateTransform _slide = new();
        readonly TextBlock _count = new() { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        List<string> _items;
        bool _closing, _dragging;
        Point? _dragStart; string _dragPath;
        int _dirX, _dirY;
        Color _tint;

        public FolderFlyout(FolderWindow owner, Box box, string folder, string desk, List<string> items, Rect anchorPx)
        {
            _owner = owner; _box = box; _folder = folder; _desk = desk; _items = items; _anchor = anchorPx;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; Title = box.Name; FontFamily = owner.FontFamily; Foreground = Brushes.White; UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Caixas;component/Theme.xaml") }); } catch { }

            var head = new DockPanel { Height = HeadH, Margin = new Thickness(Pad + 4, 0, Pad, 0) };
            var glyph = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
            var c = FolderWindow.Parse(box.Color);
            double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
            glyph.Foreground = lum < 0.25 ? new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x3D)) : new SolidColorBrush(c);
            head.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { glyph, new TextBlock { Text = box.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }, _count } });
            _sv = new ScrollViewer { Content = _grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            _sv.SetResourceReference(StyleProperty, "OverlayScroll");
            var body = new DockPanel();
            DockPanel.SetDock(head, Dock.Top);
            body.Children.Add(head);
            body.Children.Add(new Border { Child = _sv, Margin = new Thickness(Pad - 4, 0, Pad - 4, Pad) });
            // mica do Windows: vidro desfocado com o cinza #2E2E2E, puxando de leve para a cor da pasta (como no Lumo)
            double mix = lum > 0.8 ? 0.06 : lum < 0.25 ? 0.0 : 0.16;
            byte M(byte a, byte b) => (byte)Math.Round(a + (b - a) * mix);
            _tint = Color.FromRgb(M(0x2E, c.R), M(0x2E, c.G), M(0x2E, c.B));
            _panel = new Border
            {
                CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(0xC4, _tint.R, _tint.G, _tint.B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x2C, 255, 255, 255)),
                BorderThickness = new Thickness(1), Child = body, RenderTransform = _slide, Opacity = 0
            };
            Content = _panel;
            Opacity = 0; // só aparece depois de posicionado (sem piscar no lugar errado)
            SmoothWheel.Attach(this);
            AllowDrop = true;
            DragOver += (_, e) => { e.Effects = DropKit.Effect(e, _folder); e.Handled = true; };
            Drop += (_, e) => { DropKit.Drop(e, _folder); e.Handled = true; };
            Deactivated += (_, __) => { if (!_dragging) Retract(); };
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Retract(); };
            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
                int v = 2; DwmSetWindowAttribute(h, 33, ref v, 4); // cantos arredondados do Windows 11
                v = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(h, 34, ref v, 4);
                Glass(h);
                Position();
            };
            Fill();
        }

        public void Reload(List<string> items) { _items = items; Fill(); Position(); }

        void Fill()
        {
            _grid.Children.Clear();
            _count.Text = _items.Count == 0 ? "" : _items.Count.ToString();
            int cols = (int)Math.Clamp(_items.Count, 1, MaxCols);
            int rows = (int)Math.Max(1, Math.Ceiling(_items.Count / (double)cols));
            _grid.Width = cols * SlotW;
            _sv.Width = cols * SlotW + (rows > MaxRows ? 8 : 0);
            _sv.Height = Math.Min(rows, MaxRows) * SlotH - (rows > MaxRows ? SlotH * 0.35 : 0); // a linha cortada mostra que rola
            if (_items.Count == 0)
                _grid.Children.Add(new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 22, Foreground = new SolidColorBrush(Color.FromArgb(0x60, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            foreach (var p in _items) _grid.Children.Add(Slot(p));
        }

        /// <summary>Escolhe o lado: pelo meio da tela, depois o que couber; sem espaço dos lados, embaixo ou em cima.</summary>
        void Position()
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            double k = VisualTreeHelper.GetDpi(this).DpiScaleX;
            _panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = (_panel.DesiredSize.Width) * k, ht = (_panel.DesiredSize.Height) * k, m = 0, gap = 8 * k;
            var scr = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)_anchor.X, (int)_anchor.Y)).WorkingArea;
            bool preferRight = _anchor.X + _anchor.Width / 2 < scr.Left + scr.Width / 2.0;
            bool rightFits = _anchor.Right + gap + w - m <= scr.Right, leftFits = _anchor.Left - gap - w + m >= scr.Left;
            double x, y;
            if ((preferRight && rightFits) || (!leftFits && rightFits)) { x = _anchor.Right + gap - m; _dirX = 1; _dirY = 0; }
            else if (leftFits) { x = _anchor.Left - gap - w + m; _dirX = -1; _dirY = 0; }
            else
            {
                _dirX = 0;
                x = Math.Clamp(_anchor.Left - m, scr.Left - m, scr.Right - w + m);
                bool below = _anchor.Bottom + gap + ht - m <= scr.Bottom;
                _dirY = below ? 1 : -1;
            }
            if (_dirY == 0) y = Math.Clamp(_anchor.Top - m, scr.Top - m, scr.Bottom - ht + m);
            else y = _dirY > 0 ? _anchor.Bottom + gap - m : Math.Max(scr.Top - m, _anchor.Top - gap - ht + m);
            Width = _panel.DesiredSize.Width; Height = _panel.DesiredSize.Height;
            FolderWindow.SetWindowPos(h, IntPtr.Zero, (int)x, (int)y, (int)Math.Ceiling(w), (int)Math.Ceiling(ht), 0x0014);
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            // sai de perto da pasta, como os painéis do Windows 11
            var dur = TimeSpan.FromMilliseconds(220);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-14 * _dirX, 0, dur) { EasingFunction = ease });
            _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-14 * _dirY, 0, dur) { EasingFunction = ease });
            _panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            Opacity = 1;
            Activate();
        }

        /// <summary>Desfoque atrás do painel que continua mesmo sem foco (o mesmo do Lumo).</summary>
        static void Glass(IntPtr h)
        {
            var accent = new AccentPolicy { State = 4 /*ACRYLICBLURBEHIND*/, Flags = 2, Gradient = 0x01000000 };
            int size = Marshal.SizeOf(accent);
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WinCompData { Attribute = 19, Data = ptr, Size = size };
                SetWindowCompositionAttribute(h, ref data);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            finally { Marshal.FreeHGlobal(ptr); }
        }

        [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int State, Flags; public uint Gradient; public int Animation; }
        [StructLayout(LayoutKind.Sequential)] struct WinCompData { public int Attribute; public IntPtr Data; public int Size; }
        [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref WinCompData d);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

        public void Retract()
        {
            if (_closing) return;
            _closing = true;
            LastClosed = DateTime.Now; LastBox = _box;
            var dur = TimeSpan.FromMilliseconds(140);
            _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-10 * _dirX, dur));
            _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-10 * _dirY, dur));
            var fade = new DoubleAnimation(0, dur);
            fade.Completed += (_, __) => { try { Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } };
            _panel.BeginAnimation(OpacityProperty, fade);
        }

        FrameworkElement Slot(string path)
        {
            var img = new Image { Width = 40, Height = 40, Stretch = Stretch.Uniform, Margin = new Thickness(0, 10, 0, 6) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            img.Source = ShellImage.Get(path, 64);
            var name = Store.Display(path);
            var text = new TextBlock { Text = name, FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 32, Margin = new Thickness(4, 0, 4, 0) };
            var bg = new SolidColorBrush(Colors.Transparent);
            var b = new Border { Child = new StackPanel { Children = { img, text } }, CornerRadius = new CornerRadius(6), Background = bg, Margin = new Thickness(2), ToolTip = name, Cursor = Cursors.Hand };
            b.MouseEnter += (_, __) => bg.Color = Color.FromArgb(0x16, 255, 255, 255);
            b.MouseLeave += (_, __) => bg.Color = Colors.Transparent;
            b.MouseLeftButtonDown += (_, e) => { _dragStart = e.GetPosition(this); _dragPath = path; bg.Color = Color.FromArgb(0x30, 0x4C, 0xC2, 0xFF); };
            b.MouseMove += (_, e) =>
            {
                if (_dragStart == null || e.LeftButton != MouseButtonState.Pressed || _dragPath != path) return;
                var d = e.GetPosition(this) - _dragStart.Value;
                if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6) return;
                _dragStart = null; _dragging = true;
                try { DragDrop.DoDragDrop(b, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Move | DragDropEffects.Copy | DragDropEffects.Link); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                _dragging = false;
                bg.Color = Colors.Transparent;
                if (!IsActive) Retract();
            };
            b.MouseLeftButtonUp += (_, __) =>
            {
                if (_dragStart == null || _dragPath != path) return;
                _dragStart = null;
                FolderWindow.Open(path);
                Retract();
            };
            b.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                Menus.Show(b, FontFamily, new()
                {
                    ("", "Abrir", () => { FolderWindow.Open(path); Retract(); }),
                    ("", "Mostrar no Explorador", () => { Process.Start("explorer.exe", "/select,\"" + path + "\""); Retract(); }),
                    ("", "Tirar da pasta", () => Files.MoveInto(path, _desk)),
                    ("", "Excluir", () => Files.Recycle(path))
                });
            };
            return b;
        }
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
