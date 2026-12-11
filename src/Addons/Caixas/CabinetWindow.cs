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
    /// Um gaveteiro na área de trabalho: de 1 a 3 gavetas empilhadas, no traço limpo do Windows 11.
    /// Clicar numa gaveta puxa a gaveta e os atalhos dela saem para o lado (em grade ou numa coluna, que rola
    /// passando de 70% da altura da tela); clicar de novo guarda tudo. Arrastar arquivos para uma gaveta guarda nela;
    /// arrastar um atalho para fora tira. O canto de baixo muda largura e altura. Fica preso à área de trabalho.
    /// </summary>
    public sealed class CabinetWindow : Window
    {
        public const double HeadH = 24, Gap = 6, Pad = 7, FeetH = 7;
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };

        public Box Box { get; }
        readonly string _desk;
        readonly Border _frame;
        readonly StackPanel _stack = new();
        readonly TextBlock _title = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xE8)) };
        readonly List<DrawerParts> _drawers = new();
        Border _carcass;
        static readonly Brush FrontEdge = new LinearGradientBrush(Color.FromArgb(0x3A, 255, 255, 255), Color.FromArgb(0x0E, 255, 255, 255), 90);

        sealed class DrawerParts
        {
            public Grid Slot; public Border Front, Handle, Hover; public TranslateTransform Slide; public ScaleTransform Scale;
            public TextBlock Count; public DropShadowEffect Shadow; public GradientStop H1, H2;
        }

        static LinearGradientBrush Steel(byte top, byte bottom) => new(Color.FromRgb(top, top, top), Color.FromRgb(bottom, bottom, bottom), 90);
        readonly FileSystemWatcher _fsw;
        readonly DispatcherTimer _reload = new() { Interval = TimeSpan.FromMilliseconds(250) };
        DrawerOut _out;
        int _open = -1;

        public CabinetWindow(Box box, string desk)
        {
            Box = box; _desk = desk;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; Title = box.Name;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));
            WindowStartupLocation = WindowStartupLocation.Manual; Left = box.Left - 10; Top = box.Top - 10;
            UseLayoutRounding = true;
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Caixas;component/Theme.xaml") }); } catch { }

            // o desenho: tampo (com o nome; arrastar por ele move o gaveteiro), corpo com as gavetas e os pezinhos
            var more = new Button { Content = new TextBlock { Text = "\uE712", FontFamily = IconFont, FontSize = 12 }, ToolTip = "Opções do gaveteiro", Width = 24, Height = 20, Cursor = Cursors.Hand, Opacity = 0, VerticalAlignment = VerticalAlignment.Center };
            more.SetResourceReference(StyleProperty, "IconButton");
            more.Click += (_, __) => CaixasWindow.Open(Box);
            DockPanel.SetDock(more, Dock.Right);
            _title.FontSize = 11; _title.Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8));
            var headRow = new DockPanel { Margin = new Thickness(10, 0, 2, 0), Children = { more, _title } };
            var head = new Border
            {
                Height = HeadH, Margin = new Thickness(-4, 0, -4, 0), CornerRadius = new CornerRadius(6, 6, 2, 2), Cursor = Cursors.SizeAll,
                Background = Steel(0x50, 0x41), BorderBrush = FrontEdge, BorderThickness = new Thickness(1, 1, 1, 0), Child = headRow
            };
            head.MouseLeftButtonDown += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject d && IsInside(d, more)) return;
                CloseDrawer(false);
                try { DragMove(); } catch { }
                Box.Left = Left + 10; Box.Top = Top + 10;
                Entry.Changed(Box);
            };
            head.MouseRightButtonUp += (_, e) => { e.Handled = true; CaixasWindow.Open(Box); };

            _stack.Margin = new Thickness(0);
            _carcass = new Border
            {
                CornerRadius = new CornerRadius(2, 2, 7, 7), Background = Steel(0x37, 0x2B), BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)),
                BorderThickness = new Thickness(1, 0, 1, 1), Padding = new Thickness(Pad), Child = _stack
            };
            var feet = new Grid { Height = FeetH };
            foreach (var al in new[] { HorizontalAlignment.Left, HorizontalAlignment.Right })
                feet.Children.Add(new Border { Width = 22, CornerRadius = new CornerRadius(0, 0, 3, 3), Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1B)), HorizontalAlignment = al, Margin = new Thickness(12, 0, 12, 0) });
            var body = new StackPanel { Children = { head, _carcass, feet } };
            body.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.35, Direction = 270 };

            // canto de baixo: muda largura e altura
            var grip = new Thumb { Width = 14, Height = 14, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.SizeNWSE, Margin = new Thickness(0, 0, 0, FeetH), Opacity = 0.0 };
            grip.Template = GripTemplate();
            grip.DragDelta += (_, e) =>
            {
                Box.Width = Math.Clamp(Box.Width + e.HorizontalChange, 150, 520);
                Box.Height = Math.Clamp(TotalHeight() + e.VerticalChange, MinHeight_(), 720);
                Layout();
            };
            grip.DragCompleted += (_, __) => Entry.Changed(Box);
            var g = new Grid();
            g.Children.Add(body);
            g.Children.Add(grip);
            _frame = new Border { Background = Brushes.Transparent, Child = g, Margin = new Thickness(10, 10, 10, 14) };
            _frame.MouseEnter += (_, __) => { grip.BeginAnimation(OpacityProperty, new DoubleAnimation(0.8, TimeSpan.FromMilliseconds(150))); more.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(150))); };
            _frame.MouseLeave += (_, __) => { grip.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(250))); more.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(250))); };
            Content = _frame;

            AllowDrop = true;
            DragEnter += OnDragOver; DragOver += OnDragOver;
            DragLeave += (_, __) => Mark(-1);
            Drop += OnDrop;
            SourceInitialized += (_, __) => Desk.Pin(this);

            try
            {
                var root = Store.FolderOf(box, desk);
                Directory.CreateDirectory(root);
                _fsw = new FileSystemWatcher(root) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                FileSystemEventHandler h = (_, __) => Dispatcher.BeginInvoke(new Action(() => { _reload.Stop(); _reload.Start(); }));
                _fsw.Created += h; _fsw.Deleted += h; _fsw.Renamed += (s, e) => h(s, e);
                _fsw.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Shell.Log("vigiar: " + ex.Message); }
            _reload.Tick += (_, __) => { _reload.Stop(); Counts(); _out?.Reload(); };
            Closed += (_, __) => { try { _fsw?.Dispose(); } catch { } try { _out?.Close(); } catch { } };
            Rebuild();
        }

        int N => Math.Clamp(Box.Drawers, 1, 3);
        const double Chrome = HeadH + Pad * 2 + 1 + FeetH;
        double MinHeight_() => Chrome + N * 50 + (N - 1) * Gap;
        double DrawerH => Math.Max(50, (TotalHeight() - Chrome - (N - 1) * Gap) / N);
        double TotalHeight() => Box.Height > 0 ? Box.Height : Chrome + N * 66 + (N - 1) * Gap;

        static bool IsInside(DependencyObject d, DependencyObject parent)
        {
            for (; d != null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d == parent) return true;
            return false;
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
            _carcass.BorderBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            t.Tick += (_, __) => { t.Stop(); _carcass.BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)); };
            t.Start();
        }

        /// <summary>Monta as gavetas (nome, quantidade e tamanho vêm das opções).</summary>
        public void Rebuild()
        {
            CloseDrawer(false);
            _title.Text = Box.Name;
            Title = Box.Name;
            _stack.Children.Clear();
            _drawers.Clear();
            for (int i = 0; i < N; i++) _stack.Children.Add(Drawer(i));
            Layout();
            Counts();
        }

        void Layout()
        {
            _stack.Width = Box.Width - Pad * 2 - 2;
            double h = DrawerH;
            for (int i = 0; i < _drawers.Count; i++)
            {
                _drawers[i].Slot.Height = h;
                _drawers[i].Slot.Margin = new Thickness(0, 0, 0, i < _drawers.Count - 1 ? Gap : 0);
            }
        }

        /// <summary>Uma gaveta desenhada: frente de metal com o porta-etiqueta (o nome) e o puxador; atrás dela, o vão com as pastas.</summary>
        Grid Drawer(int i)
        {
            var d = new DrawerParts();
            // o vão da gaveta, com as abas das pastas suspensas (aparece quando a gaveta é puxada)
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 2, 0, 0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var (w, c) in new[] { (20.0, Color.FromRgb(0xC9, 0xA8, 0x62)), (16.0, Color.FromRgb(0x5E, 0x8F, 0xBF)), (22.0, Color.FromRgb(0xD9, 0xC7, 0x8E)), (14.0, Color.FromRgb(0x7F, 0xA8, 0x6A)) })
                tabs.Children.Add(new Border { Width = w, Height = 9, Margin = new Thickness(0, 0, 5, 0), CornerRadius = new CornerRadius(2, 2, 0, 0), Background = new SolidColorBrush(c) });
            var cavity = new Border { CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x14)), Child = tabs, ClipToBounds = true };

            // porta-etiqueta: moldura de metal com o papel e o nome da gaveta
            var label = new TextBlock { Text = Label(i), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x2E, 0x2E, 0x2E)), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var holder = new Border
            {
                Height = 19, MinWidth = 58, Padding = new Thickness(8, 0, 8, 0), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Center,
                Background = new LinearGradientBrush(Color.FromRgb(0xF1, 0xEF, 0xEA), Color.FromRgb(0xE2, 0xDF, 0xD8), 90),
                BorderBrush = new LinearGradientBrush(Color.FromRgb(0xB4, 0xB4, 0xB4), Color.FromRgb(0x78, 0x78, 0x78), 90), BorderThickness = new Thickness(1.5), Child = label
            };
            holder.SetBinding(MaxWidthProperty, new System.Windows.Data.Binding("ActualWidth") { Source = _stack, Converter = new Scale(0.62) });

            // puxador
            d.H1 = new GradientStop(Color.FromRgb(0xC4, 0xC4, 0xC4), 0); d.H2 = new GradientStop(Color.FromRgb(0x78, 0x78, 0x78), 1);
            d.Handle = new Border
            {
                Width = 48, Height = 9, Margin = new Thickness(0, 7, 0, 0), CornerRadius = new CornerRadius(4.5), HorizontalAlignment = HorizontalAlignment.Center,
                Background = new LinearGradientBrush(new GradientStopCollection { d.H1, d.H2 }, 90), BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0)), BorderThickness = new Thickness(0.8),
                Effect = new DropShadowEffect { BlurRadius = 3, ShadowDepth = 1.5, Direction = 270, Opacity = 0.5 }
            };
            d.Count = new TextBlock { FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(0xA6, 0xA6, 0xA6)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 10, 0) };
            var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { holder, d.Handle } };
            var bevel = new Border { Margin = new Thickness(4), CornerRadius = new CornerRadius(3), BorderBrush = new SolidColorBrush(Color.FromArgb(0x48, 0, 0, 0)), BorderThickness = new Thickness(1) };
            d.Hover = new Border { CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)), Opacity = 0, IsHitTestVisible = false };

            d.Slide = new TranslateTransform(); d.Scale = new ScaleTransform(1, 1);
            d.Shadow = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 1.5, Direction = 270, Opacity = 0.35 };
            d.Front = new Border
            {
                CornerRadius = new CornerRadius(4), Background = Steel(0x4A, 0x3A), BorderBrush = FrontEdge, BorderThickness = new Thickness(1),
                Child = new Grid { Children = { bevel, d.Hover, center, d.Count } }, Cursor = Cursors.Hand, Effect = d.Shadow,
                RenderTransformOrigin = new Point(0.5, 0), RenderTransform = new TransformGroup { Children = { d.Scale, d.Slide } }
            };
            d.Slot = new Grid { Children = { cavity, d.Front } };

            d.Front.MouseEnter += (_, __) => { d.Hover.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120))); HandleAccent(d, true); };
            d.Front.MouseLeave += (_, __) => { d.Hover.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220))); if (_open != i) HandleAccent(d, false); };
            d.Front.MouseLeftButtonUp += (_, __) => { if (_open == i) CloseDrawer(true); else OpenDrawer(i); };
            d.Front.MouseRightButtonUp += (_, e) => { e.Handled = true; CaixasWindow.Open(Box); };
            _drawers.Add(d);
            return d.Slot;
        }

        /// <summary>O puxador fica azul de acento com o mouse em cima ou com a gaveta aberta.</summary>
        static void HandleAccent(DrawerParts d, bool on)
        {
            var dur = TimeSpan.FromMilliseconds(on ? 120 : 220);
            d.H1.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(on ? Color.FromRgb(0x8A, 0xDB, 0xFF) : Color.FromRgb(0xC4, 0xC4, 0xC4), dur));
            d.H2.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(on ? Color.FromRgb(0x2B, 0x9C, 0xE0) : Color.FromRgb(0x78, 0x78, 0x78), dur));
        }

        sealed class Scale : System.Windows.Data.IValueConverter
        {
            readonly double _k;
            public Scale(double k) => _k = k;
            public object Convert(object v, Type t, object p, System.Globalization.CultureInfo c) => v is double d && d > 0 ? d * _k : double.PositiveInfinity;
            public object ConvertBack(object v, Type t, object p, System.Globalization.CultureInfo c) => System.Windows.Data.Binding.DoNothing;
        }

        string Label(int i) => Box.Labels != null && i < Box.Labels.Count && !string.IsNullOrWhiteSpace(Box.Labels[i]) ? Box.Labels[i] : "Gaveta " + (i + 1);
        string ModeOf(int i) => Box.Modes != null && i < Box.Modes.Count && !string.IsNullOrEmpty(Box.Modes[i]) ? Box.Modes[i] : Box.Mode;

        void Counts()
        {
            for (int i = 0; i < _drawers.Count; i++)
            {
                int n = Store.Items(Box, _desk, i).Count;
                _drawers[i].Count.Text = n == 0 ? "" : n.ToString();
            }
        }

        // ---------------- abrir e fechar gavetas ----------------

        void OpenDrawer(int i)
        {
            if (_open >= 0) CloseDrawer(true);
            _open = i;
            var d = _drawers[i];
            var el = d.Slot;
            Pull(d, true);
            // a gaveta em coordenadas de tela (DIP)
            var p = el.TransformToAncestor(this).Transform(new Point(0, 0));
            var drawer = new Rect(Left + p.X, Top + p.Y, el.ActualWidth, el.ActualHeight);
            _out = new DrawerOut(this, Store.DrawerFolder(Box, _desk, i), ModeOf(i), drawer, i, _desk, Box);
            _out.Show();
        }

        public void CloseDrawer(bool animate)
        {
            if (_open < 0) return;
            var d = _drawers[_open];
            Pull(d, false, animate);
            if (!d.Front.IsMouseOver) HandleAccent(d, false);
            _open = -1;
            var o = _out; _out = null;
            if (o != null) { if (animate) o.Retract(); else o.Close(); }
        }

        /// <summary>Puxa a gaveta para fora (ela desce um pouco, cresce e mostra o vão com as pastas) ou empurra de volta.</summary>
        void Pull(DrawerParts d, bool open, bool animate = true)
        {
            var dur = TimeSpan.FromMilliseconds(animate ? (open ? 240 : 200) : 0);
            IEasingFunction e = open ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 } : EaseOut;
            Panel.SetZIndex(d.Slot, open ? 2 : 0);
            d.Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(open ? 9 : 0, dur) { EasingFunction = e });
            d.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(open ? 1.05 : 1, dur) { EasingFunction = e });
            d.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(open ? 1.05 : 1, dur) { EasingFunction = e });
            d.Shadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(open ? 14 : 5, dur));
            d.Shadow.BeginAnimation(DropShadowEffect.ShadowDepthProperty, new DoubleAnimation(open ? 5 : 1.5, dur));
            if (open) HandleAccent(d, true);
        }

        // ---------------- soltar arquivos numa gaveta ----------------

        int DrawerAt(DragEventArgs e)
        {
            for (int i = 0; i < _drawers.Count; i++)
            {
                var el = _drawers[i].Slot;
                var q = e.GetPosition(el);
                if (q.X >= -4 && q.Y >= -Gap / 2 && q.X <= el.ActualWidth + 4 && q.Y <= el.ActualHeight + Gap / 2) return i;
            }
            return -1;
        }

        void OnDragOver(object s, DragEventArgs e)
        {
            e.Handled = true;
            int i = DrawerAt(e);
            if (i < 0 || !e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.None; Mark(-1); return; }
            e.Effects = DropKit.Effect(e, Store.DrawerFolder(Box, _desk, i));
            Mark(e.Effects == DragDropEffects.None ? -1 : i);
        }

        void OnDrop(object s, DragEventArgs e)
        {
            int i = DrawerAt(e);
            Mark(-1);
            if (i < 0) return;
            DropKit.Drop(e, Store.DrawerFolder(Box, _desk, i));
            e.Handled = true;
            Counts();
            if (_open == i) _out?.Reload();
        }

        void Mark(int i)
        {
            for (int k = 0; k < _drawers.Count; k++)
                if (k != _open) _drawers[k].Front.BorderBrush = k == i ? new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF)) : FrontEdge;
        }

        static ControlTemplate GripTemplate()
        {
            var t = new ControlTemplate(typeof(Thumb));
            var p = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            p.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M12,4 L4,12 M12,8 L8,12"));
            p.SetValue(System.Windows.Shapes.Shape.StrokeProperty, new SolidColorBrush(Color.FromArgb(0xB0, 255, 255, 255)));
            p.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.2);
            p.SetValue(System.Windows.Shapes.Shape.StrokeStartLineCapProperty, PenLineCap.Round);
            p.SetValue(System.Windows.Shapes.Shape.StrokeEndLineCapProperty, PenLineCap.Round);
            p.SetValue(BackgroundProperty, Brushes.Transparent);
            var bg = new FrameworkElementFactory(typeof(Border));
            bg.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bg.AppendChild(p);
            t.VisualTree = bg;
            return t;
        }
    }

    /// <summary>
    /// Os atalhos de uma gaveta aberta, fora do gaveteiro: um fundo quase invisível e os ícones como os da área de trabalho.
    /// "grade": saem da gaveta para a esquerda formando um quadrado até não caber mais. "coluna": uma coluna ao lado
    /// da gaveta, descendo; passando de 70% da altura da tela, rola com a roda do mouse.
    /// </summary>
    sealed class DrawerOut : Window
    {
        const double SlotW = 88, SlotH = 94, Pad = 8;
        static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        readonly CabinetWindow _cab;
        readonly string _folder, _mode, _desk;
        readonly Rect _drawer;
        readonly Box _box;
        readonly Grid _root = new();
        readonly Border _panel;
        List<FrameworkElement> _slots = new();
        bool _leftSide = true, _closing;
        Point? _dragStart; string _dragPath;

        public DrawerOut(CabinetWindow cab, string folder, string mode, Rect drawer, int index, string desk, Box box)
        {
            _cab = cab; _folder = folder; _mode = mode == "coluna" ? "coluna" : "grade"; _drawer = drawer; _desk = desk; _box = box;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Title = "Gaveta";
            FontFamily = cab.FontFamily; Foreground = Brushes.White; UseLayoutRounding = true;
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Caixas;component/Theme.xaml") }); } catch { }
            WindowStartupLocation = WindowStartupLocation.Manual;
            _panel = new Border { CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromArgb(0x38, 0x10, 0x10, 0x10)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255)), BorderThickness = new Thickness(1) };
            _root.Children.Add(_panel);
            Content = _root;
            AllowDrop = true;
            DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DropKit.Effect(e, _folder) : DragDropEffects.None; e.Handled = true; };
            Drop += (_, e) => { DropKit.Drop(e, _folder); e.Handled = true; Reload(); };
            SourceInitialized += (_, __) => Desk.Pin(this);
            Fill(true);
        }

        public void Reload() { if (!_closing) Fill(false); }

        void Fill(bool animate)
        {
            var items = Store.Items(_box, _desk, _folder);
            var wa = SystemParameters.WorkArea;
            double maxH = Math.Max(SlotH + Pad * 2, wa.Height * 0.7);
            int n = Math.Max(1, items.Count);
            double spaceLeft = _drawer.Left - wa.Left - 18, spaceRight = wa.Right - _drawer.Right - 18;
            _leftSide = spaceLeft >= SlotW + Pad * 2 || spaceLeft >= spaceRight;
            double space = _leftSide ? spaceLeft : spaceRight;
            int cols;
            if (_mode == "coluna") cols = 1;
            else
            {
                int maxCols = Math.Max(1, (int)((space - Pad * 2) / SlotW));
                cols = Math.Min(maxCols, Math.Max(1, (int)Math.Ceiling(Math.Sqrt(n))));
            }
            int rows = (int)Math.Ceiling(n / (double)cols);
            double w = cols * SlotW + Pad * 2 + (_mode == "coluna" ? 0 : 0);
            double h = Math.Min(rows * SlotH + Pad * 2, maxH);
            bool scroll = rows * SlotH + Pad * 2 > maxH;
            if (scroll) w += 8;
            Width = w; Height = h;
            Left = _leftSide ? _drawer.Left - 12 - w : _drawer.Right + 12;
            Top = Math.Max(wa.Top + 6, Math.Min(_drawer.Top - Pad, wa.Bottom - h - 6));

            var grid = new WrapPanel { ItemWidth = SlotW, ItemHeight = SlotH, Width = cols * SlotW, Margin = new Thickness(Pad), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
            _slots = new List<FrameworkElement>();
            if (items.Count == 0)
            {
                var empty = new Border { Width = SlotW - 8, Height = SlotH - 8, CornerRadius = new CornerRadius(8), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), BorderThickness = new Thickness(1.2), Child = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 20, Foreground = new SolidColorBrush(Color.FromArgb(0x70, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                grid.Children.Add(empty);
                _slots.Add(empty);
            }
            foreach (var p in items) { var s = Slot(p); grid.Children.Add(s); _slots.Add(s); }
            UIElement content = grid;
            if (scroll)
            {
                var sv = new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
                sv.SetResourceReference(StyleProperty, "OverlayScroll");
                content = sv;
            }
            if (_root.Children.Count > 1) _root.Children.RemoveAt(1);
            _root.Children.Add(content);
            if (scroll) SmoothWheel.Attach(this);
            if (animate) Animate(true, null);
        }

        /// <summary>Saindo: cada atalho sai de dentro da gaveta até o lugar dele. Voltando: o caminho inverso.</summary>
        void Animate(bool open, Action done)
        {
            var dur = TimeSpan.FromMilliseconds(open ? 320 : 200);
            _panel.BeginAnimation(OpacityProperty, new DoubleAnimation(open ? 0 : 1, open ? 1 : 0, TimeSpan.FromMilliseconds(open ? 200 : 180)));
            int k = 0, total = _slots.Count;
            double maxDelay = 0;
            foreach (var s in _slots)
            {
                // ponto de partida: a borda da gaveta, na altura do meio dela
                double sx = _leftSide ? Width : 0, sy = _drawer.Top + _drawer.Height / 2 - Top;
                var pos = s.TranslatePoint(new Point(SlotW / 2, SlotH / 2), _root);
                double dx = sx - pos.X, dy = sy - pos.Y;
                var tt = new TranslateTransform(); var st = new ScaleTransform(1, 1, SlotW / 2, SlotH / 2);
                s.RenderTransform = new TransformGroup { Children = { st, tt } };
                double delay;
                if (_mode == "coluna")
                {
                    // coluna: descem um depois do outro, de cima para baixo
                    delay = open ? Math.Min(k * 40, 480) : Math.Min((total - 1 - k) * 18, 200);
                    tt.BeginAnimation(TranslateTransform.YProperty, open ? new DoubleAnimation(-24, 0, dur) { EasingFunction = EaseOut, BeginTime = TimeSpan.FromMilliseconds(delay) } : new DoubleAnimation(0, -16, dur) { BeginTime = TimeSpan.FromMilliseconds(delay) });
                    tt.BeginAnimation(TranslateTransform.XProperty, open ? new DoubleAnimation(_leftSide ? 30 : -30, 0, dur) { EasingFunction = EaseOut, BeginTime = TimeSpan.FromMilliseconds(delay) } : new DoubleAnimation(0, _leftSide ? 30 : -30, dur) { BeginTime = TimeSpan.FromMilliseconds(delay) });
                }
                else
                {
                    // grade: os mais perto da gaveta saem primeiro
                    delay = open ? Math.Min(Math.Sqrt(dx * dx + dy * dy) * 0.35, 260) : Math.Min(Math.Sqrt(dx * dx + dy * dy) * 0.12, 120);
                    var e = open ? EaseOut : new CubicEase { EasingMode = EasingMode.EaseIn };
                    tt.BeginAnimation(TranslateTransform.XProperty, open ? new DoubleAnimation(dx, 0, dur) { EasingFunction = e, BeginTime = TimeSpan.FromMilliseconds(delay) } : new DoubleAnimation(0, dx, dur) { EasingFunction = e, BeginTime = TimeSpan.FromMilliseconds(delay) });
                    tt.BeginAnimation(TranslateTransform.YProperty, open ? new DoubleAnimation(dy, 0, dur) { EasingFunction = e, BeginTime = TimeSpan.FromMilliseconds(delay) } : new DoubleAnimation(0, dy, dur) { EasingFunction = e, BeginTime = TimeSpan.FromMilliseconds(delay) });
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, open ? new DoubleAnimation(0.5, 1, dur) { EasingFunction = e, BeginTime = TimeSpan.FromMilliseconds(delay) } : new DoubleAnimation(1, 0.5, dur) { BeginTime = TimeSpan.FromMilliseconds(delay) });
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, open ? new DoubleAnimation(0.5, 1, dur) { EasingFunction = e, BeginTime = TimeSpan.FromMilliseconds(delay) } : new DoubleAnimation(1, 0.5, dur) { BeginTime = TimeSpan.FromMilliseconds(delay) });
                }
                s.Opacity = open ? 0 : 1;
                s.BeginAnimation(OpacityProperty, open ? new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { BeginTime = TimeSpan.FromMilliseconds(delay) } : new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(170)) { BeginTime = TimeSpan.FromMilliseconds(delay) });
                maxDelay = Math.Max(maxDelay, delay);
                k++;
            }
            if (done != null)
            {
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(maxDelay + dur.TotalMilliseconds + 20) };
                t.Tick += (_, __) => { t.Stop(); done(); };
                t.Start();
            }
        }

        /// <summary>Guarda os atalhos de volta na gaveta e fecha.</summary>
        public void Retract()
        {
            if (_closing) return;
            _closing = true;
            UpdateLayout();
            Animate(false, () => { try { Close(); } catch { } });
        }

        FrameworkElement Slot(string path)
        {
            var img = new Image { Width = 44, Height = 44, Stretch = Stretch.Uniform, Margin = new Thickness(0, 8, 0, 5) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            img.Source = ShellImage.Get(path, 64);
            var ext = Path.GetExtension(path);
            var name = ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);
            var text = new TextBlock
            {
                Text = name, FontSize = 11.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 32, Margin = new Thickness(4, 0, 4, 0), Foreground = Brushes.White,
                Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Opacity = 0.9, RenderingBias = RenderingBias.Performance }
            };
            var sp = new StackPanel { Children = { img, text } };
            var bg = new SolidColorBrush(Colors.Transparent);
            var b = new Border { Child = sp, CornerRadius = new CornerRadius(6), Background = bg, Margin = new Thickness(2), ToolTip = name, Cursor = Cursors.Hand };
            b.MouseEnter += (_, __) => bg.Color = Color.FromArgb(0x26, 255, 255, 255);
            b.MouseLeave += (_, __) => bg.Color = Colors.Transparent;
            b.MouseLeftButtonDown += (_, e) => { _dragStart = e.GetPosition(this); _dragPath = path; };
            b.MouseMove += (_, e) =>
            {
                if (_dragStart == null || e.LeftButton != MouseButtonState.Pressed || _dragPath != path) return;
                var d = e.GetPosition(this) - _dragStart.Value;
                if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6) return;
                _dragStart = null;
                try { DragDrop.DoDragDrop(b, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Move | DragDropEffects.Copy | DragDropEffects.Link); } catch { }
                Reload();
            };
            b.MouseLeftButtonUp += (_, __) =>
            {
                if (_dragStart == null || _dragPath != path) return;
                _dragStart = null;
                Open(path);
            };
            b.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                Menus.Show(b, FontFamily, new()
                {
                    ("", "Abrir", () => Open(path)),
                    ("", "Mostrar no Explorador", () => Process.Start("explorer.exe", "/select,\"" + path + "\"")),
                    ("", "Tirar da gaveta", () => { Files.MoveInto(path, _desk); Reload(); }),
                    ("", "Excluir", () => { Files.Recycle(path); Reload(); })
                });
            };
            return b;
        }

        void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { Shell.Log("abrir: " + ex.Message); }
            _cab.CloseDrawer(true);
        }
    }

    /// <summary>Soltar arquivos numa gaveta: mover (mesmo disco) ou copiar (outro disco ou com Ctrl).</summary>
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
