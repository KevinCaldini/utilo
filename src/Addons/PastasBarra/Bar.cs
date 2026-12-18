using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Utilo.Addons.PastasBarra
{
    /// <summary>
    /// As pastas desenhadas no espaço que a barra de tarefas abriu junto dos ícones (logo antes dos apps). A janela fica
    /// por cima do espaço, acima da barra, sem pegar o foco (clicar num app não tira a janela da frente).
    /// As pastas ficam abertas; a setinha no fim fecha e um clique na pasta fechada abre de novo. Apps entram soltando
    /// atalhos na pasta (ou arrastando um ícone da própria barra para cima dela) e saem arrastando para fora da pasta.
    /// Arrastar dentro da pasta troca a ordem, com os vizinhos abrindo espaço na hora.
    /// </summary>
    sealed class Bar : Window
    {
        public const double Slot = 44, Tile = 40, AppSlot = 40, ArrowSlot = 24, Padding = 2;
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly Duration Quick = TimeSpan.FromMilliseconds(167);
        static readonly IEasingFunction Ease = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });

        // o conteúdo fica num "palco" deslocado e recortado no tamanho do espaço: durante a animação a janela não
        // muda de tamanho a cada quadro, só o recorte e o deslocamento (feitos pela placa de vídeo)
        readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Padding, 0, Padding, 0) };
        readonly Grid _stage = new() { HorizontalAlignment = HorizontalAlignment.Left };
        readonly TranslateTransform _stageMove = new();
        readonly RectangleGeometry _stageClip = new(new Rect(0, 0, 0, 0));
        readonly DispatcherTimer _follow, _hoverTimer, _hideTimer;
        readonly Preview _preview = new();
        readonly DragGhost _ghost = new();
        IntPtr _hwnd;
        Look _look;
        List<Win> _open = new();
        IntPtr _foreground;
        FrameworkElement _hoverTile;
        Func<List<Win>> _hoverWins;
        int _offsetX;              // janela em relação à barra (para seguir a barra quando ela se esconde)
        bool _hasGap;
        double _scale = 1, _height;
        RECT _win, _gap;            // janela e espaço, em pixels
        int _expectWidth = -1;     // largura final (pixels) enquanto o espaço anima
        bool _dragging;

        // tracinhos (atualizados sem redesenhar) e pastas (para soltar e realçar)
        readonly List<(Func<List<Win>> wins, Border pill)> _pills = new();
        readonly List<(Folder folder, FrameworkElement el, Border face)> _targets = new();

        /// <summary>Pedido de abrir as opções (de uma pasta, ou todas com nulo).</summary>
        public event Action<string> OptionsRequested;
        public event Action Resized;

        // a janela é em camadas: pixel 100% transparente deixa o clique passar para a barra; este quase invisível segura
        static readonly Brush HitBrush = Frozen(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));
        static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

        public Bar()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; ShowActivated = false; WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true; SnapsToDevicePixels = true; Left = -32000; Top = -32000; Width = 1; Height = 1;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            AllowDrop = true;
            _stage.Children.Add(_row);
            PreviewMouseRightButtonDown += (_, __) => BeforeMenu();
            _stage.RenderTransform = _stageMove;
            _stage.Clip = _stageClip;
            Content = new Grid { ClipToBounds = true, Children = { _stage } };
            SourceInitialized += (_, __) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                long ex = (long)GetWindowLongPtr(_hwnd, -20);
                SetWindowLongPtr(_hwnd, -20, new IntPtr(ex | 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/));
                ExcludeFromPeek(_hwnd);
            };
            _follow = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
            _follow.Tick += (_, __) => Follow();
            _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(380) };
            _hoverTimer.Tick += (_, __) => { _hoverTimer.Stop(); ShowPreview(); };
            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _hideTimer.Tick += (_, __) =>
            {
                if (_preview.MouseInside || IsMouseOver) return;
                _hideTimer.Stop(); _preview.Hide();
            };
            _preview.Changed += RefreshPreview;
        }

        public void Begin() { Show(); _follow.Start(); }

        public void End()
        {
            _follow.Stop(); _hoverTimer.Stop(); _hideTimer.Stop();
            _preview.Hide(); _preview.Close();
            _ghost.Close();
            Close();
        }

        /// <summary>A "espiada" do Windows (mostrar só uma janela) esconde tudo; as pastas e a prévia ficam de fora.</summary>
        public static void ExcludeFromPeek(IntPtr h)
        {
            int on = 1;
            DwmSetWindowAttribute(h, 12 /*DWMWA_EXCLUDED_FROM_PEEK*/, ref on, 4);
        }

        // ---------------- tamanho e lugar ----------------

        /// <summary>Largura (DIPs) que as pastas pedem à barra.</summary>
        public int WantedWidth()
        {
            var c = Settings.Current;
            if (c.Folders.Count == 0) return 0;
            double w = Padding * 2;
            foreach (var f in c.Folders) w += IsOpen(f) ? ExpandedWidth(f) + 4 : Slot;
            return (int)Math.Ceiling(w);
        }

        static bool IsOpen(Folder f) => !f.Collapsed && f.Apps.Count > 0;

        // caixa da pasta aberta: apps + setinha + bordas (1+1) + respiro interno (2+2)
        static double ExpandedWidth(Folder f) => f.Apps.Count * AppSlot + ArrowSlot + 6;

        /// <summary>
        /// Vai pedir um espaço desta largura: a janela já cresce para caber o caminho todo da animação, assim ela não
        /// muda de tamanho a cada quadro (só o recorte do conteúdo muda).
        /// </summary>
        public void Expect(int dip)
        {
            if (_hwnd == IntPtr.Zero || !_hasGap) return;
            int final = (int)Math.Round(dip * _scale);
            int delta = final - (_gap.R - _gap.L);
            _expectWidth = final;
            if (delta <= 0) return; // encolhendo: o espaço final cabe na janela de agora
            var r = new RECT { L = Math.Min(_win.L, _gap.L - delta), T = _gap.T, R = Math.Max(_win.R, _gap.R + delta), B = _gap.B };
            MoveWindow(r);
            Stage();
        }

        /// <summary>A barra disse onde o espaço ficou: o conteúdo vai para lá.</summary>
        public void Place(Bridge.Shared s)
        {
            _hasGap = s.gapWidth > 0 && s.gapHeight > 0;
            if (_hwnd == IntPtr.Zero) return;
            if (!_hasGap) { _expectWidth = -1; SetWindowPos(_hwnd, IntPtr.Zero, -32000, -32000, 1, 1, 0x0010 | 0x0004); _win = default; return; }
            _scale = s.scalePct > 0 ? s.scalePct / 100.0 : 1;
            _gap = new RECT { L = s.gapLeft, T = s.gapTop, R = s.gapLeft + s.gapWidth, B = s.gapTop + s.gapHeight };
            double h = s.gapHeight / _scale;
            if (Math.Abs(h - _height) > 0.1) { _height = h; Height = h; _row.Height = h; }
            bool animating = _expectWidth >= 0 && Math.Abs(s.gapWidth - _expectWidth) > 1;
            if (!animating) _expectWidth = -1;
            bool fits = _win.L <= _gap.L && _win.R >= _gap.R && _win.T == _gap.T && _win.B == _gap.B;
            // fora da animação (ou se o espaço saiu da janela) a janela fica exatamente do tamanho do espaço
            if (!fits || (!animating && !_dragging && (_win.L != _gap.L || _win.R != _gap.R))) MoveWindow(_gap);
            Stage();
        }

        void MoveWindow(RECT r)
        {
            _win = r;
            var bridge = BarBridge();
            if (bridge != IntPtr.Zero && GetWindowRect(bridge, out var br)) _offsetX = r.L - br.L;
            SetWindowPos(_hwnd, new IntPtr(-1), r.L, r.T, r.R - r.L, r.B - r.T, 0x0010 /*NOACTIVATE*/ | 0x0040 /*SHOW*/);
        }

        void Stage()
        {
            _stageMove.X = (_gap.L - _win.L) / _scale;
            _stageClip.Rect = new Rect(0, -4, Math.Max(0, (_gap.R - _gap.L) / _scale), _height + 8);
        }

        /// <summary>Acompanha a barra (esconder automático, tela cheia) e volta para cima dela se ela passou na frente.</summary>
        void Follow()
        {
            try
            {
                if (_hwnd == IntPtr.Zero || !_hasGap) return;
                var bridge = BarBridge();
                if (bridge == IntPtr.Zero || !GetWindowRect(bridge, out var br)) return;
                GetWindowRect(_hwnd, out var me);
                bool hide = FullscreenInFront() || !IsWindowVisible(FindWindow("Shell_TrayWnd", null));
                // esconde e mostra direto na janela (sem ativar nada e sem trocar o estado da janela no WPF)
                if (hide) { if (IsWindowVisible(_hwnd)) ShowWindow(_hwnd, 0 /*HIDE*/); _preview.Hide(); return; }
                if (!IsWindowVisible(_hwnd)) { ShowWindow(_hwnd, 4 /*SHOWNOACTIVATE*/); SetWindowPos(_hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }
                int x = br.L + _offsetX, y = br.T;
                if (me.L != x || me.T != y)
                {
                    SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
                    int dx = x - me.L, dy = y - me.T;
                    _win = new RECT { L = _win.L + dx, T = _win.T + dy, R = _win.R + dx, B = _win.B + dy };
                    _gap = new RECT { L = _gap.L + dx, T = _gap.T + dy, R = _gap.R + dx, B = _gap.B + dy };
                }
                if (TrayAbove()) SetWindowPos(_hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            }
            catch { }
        }

        bool TrayAbove()
        {
            var tray = FindWindow("Shell_TrayWnd", null);
            for (var h = GetWindow(_hwnd, 3 /*GW_HWNDPREV*/); h != IntPtr.Zero; h = GetWindow(h, 3))
                if (h == tray) return true;
            return false;
        }

        static IntPtr BarBridge()
        {
            var tray = FindWindow("Shell_TrayWnd", null);
            return tray == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(tray, IntPtr.Zero, "Windows.UI.Composition.DesktopWindowContentBridge", null);
        }

        /// <summary>
        /// Jogo, vídeo ou apresentação em tela cheia na frente. Janela maximizada não conta (apps sem moldura, como o
        /// Claude, cobrem a tela toda quando maximizados e mesmo assim a barra continua visível).
        /// </summary>
        static bool FullscreenInFront()
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == GetShellWindow() || IsZoomed(fg) || !IsWindowVisible(fg)) return false;
            // menu Iniciar, pesquisa, central de notificações: janelas do sistema do tamanho da tela que não são tela cheia
            if (DwmGetWindowAttribute(fg, 14 /*CLOAKED*/, out int cloaked, 4) == 0 && cloaked != 0) return false;
            var cls = Shell.ClassOf(fg);
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "ApplicationFrameWindow") return false;
            if (!GetWindowRect(fg, out var r)) return false;
            var m = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            if (!(r.L <= m.Left && r.T <= m.Top && r.R >= m.Right && r.B >= m.Bottom)) return false;
            return SHQueryUserNotificationState(out int state) == 0 && state is 2 /*BUSY*/ or 3 /*D3D*/ or 4 /*PRESENTATION*/;
        }

        // ---------------- desenho ----------------

        /// <summary>Monta as pastas de novo (pastas, apps ou estilo mudaram).</summary>
        public void Render(List<Win> open, IntPtr foreground)
        {
            if (_dragging) return;
            _open = open; _foreground = foreground;
            _look = Look.For(Settings.Current);
            _row.Children.Clear();
            _pills.Clear();
            _targets.Clear();
            foreach (var f in Settings.Current.Folders)
                _row.Children.Add(IsOpen(f) ? Expanded(f) : Collapsed(f));
        }

        /// <summary>Só os tracinhos (janela abriu, fechou ou veio para a frente): sem redesenhar nada.</summary>
        public void Update(List<Win> open, IntPtr foreground)
        {
            _open = open; _foreground = foreground;
            foreach (var (wins, pill) in _pills) SetPill(pill, wins(), true);
        }

        List<Win> WinsOf(Folder f) => _open.Where(w => f.Apps.Any(a => OpenWindows.Matches(a, w))).ToList();
        List<Win> WinsOf(AppRef a) => _open.Where(w => OpenWindows.Matches(a, w)).ToList();

        FrameworkElement Collapsed(Folder f)
        {
            var grid = new Grid { Width = 30, Height = 30, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            grid.RowDefinitions.Add(new RowDefinition()); grid.RowDefinitions.Add(new RowDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < Math.Min(4, f.Apps.Count); i++)
            {
                var img = new Image { Width = 13, Height = 13, Source = Icon(f.Apps[i].Path, 16) };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                Grid.SetRow(img, i / 2); Grid.SetColumn(img, i % 2);
                grid.Children.Add(img);
            }
            if (f.Apps.Count == 0)
            {
                // pasta vazia: ícone de pasta (solte atalhos nela)
                var empty = new TextBlock { Text = "\uE8B7", FontFamily = IconFont, FontSize = 16, Foreground = _look.Text, Opacity = 0.8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetRowSpan(empty, 2); Grid.SetColumnSpan(empty, 2);
                grid.Children.Add(empty);
            }
            var tile = new Grid { Width = Tile, Height = Tile };
            var face = new Border { CornerRadius = new CornerRadius(4), Background = _look.Fill, BorderBrush = _look.Border, BorderThickness = new Thickness(1), Child = grid };
            tile.Children.Add(face);
            if (f.Apps.Count > 4)
            {
                // "+N": quantos apps não couberam nos 4 quadradinhos
                tile.Children.Add(new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 1, 1),
                    MinWidth = 14, Height = 12, CornerRadius = new CornerRadius(6), Background = _look.Badge, Padding = new Thickness(3, 0, 3, 0),
                    Child = new TextBlock { Text = "+" + (f.Apps.Count - 4), FontSize = 8.5, FontWeight = FontWeights.SemiBold, Foreground = _look.BadgeText, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -1, 0, 0) },
                });
            }
            var slot = new Grid { Width = Slot, Background = HitBrush, Cursor = Cursors.Hand, ToolTip = f.Name };
            slot.Children.Add(tile);
            slot.Children.Add(Pill(() => WinsOf(f)));
            slot.MouseEnter += (_, __) => { Fade(face, _look.FillHover); Hover(slot, () => WinsOf(f)); };
            slot.MouseLeave += (_, __) => { Fade(face, _look.Fill); Unhover(); };
            slot.MouseLeftButtonUp += (_, __) => { if (f.Apps.Count > 0) SetCollapsed(f, false); };
            slot.MouseRightButtonUp += (_, e) => { e.Handled = true; FolderMenu(f); };
            Press(slot);
            DropTarget(slot, f, face);
            return slot;
        }

        FrameworkElement Expanded(Folder f)
        {
            var row = new Canvas { Width = f.Apps.Count * AppSlot + ArrowSlot, Height = Tile - 2, Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
            var cells = new List<FrameworkElement>();
            foreach (var a in f.Apps)
            {
                var app = a;
                var img = new Image { Width = 24, Height = 24, Source = Icon(app.Path, 32), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                var hover = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var cell = new Grid { Width = AppSlot, Height = Tile - 2, Background = HitBrush, Cursor = Cursors.Hand, ToolTip = app.Name };
                cell.Children.Add(hover); cell.Children.Add(img); cell.Children.Add(Pill(() => WinsOf(app), 1));
                cell.MouseEnter += (_, __) => { if (_dragging) return; Fade(hover, _look.FillHover); Hover(cell, () => WinsOf(app)); };
                cell.MouseLeave += (_, __) => { Fade(hover, Brushes.Transparent); Unhover(); };
                cell.MouseRightButtonUp += (_, e) => { e.Handled = true; AppMenu(f, app); };
                Canvas.SetLeft(cell, cells.Count * AppSlot);
                Press(cell);
                cells.Add(cell);
                row.Children.Add(cell);
            }
            for (int i = 0; i < cells.Count; i++)
            {
                var app = f.Apps[i];
                Reorder(cells[i], i, cells, f, app, Icon(app.Path, 32), () =>
                {
                    _preview.Hide();
                    var now = WinsOf(app);
                    if (now.Count == 0) OpenWindows.Launch(app);
                    else OpenWindows.Activate(now.FirstOrDefault(w => w.Handle == _foreground)?.Handle ?? now[0].Handle);
                });
            }
            // setinha "<": fecha a pasta (ela fica aberta até a pessoa fechar)
            var arrowFace = new Border { Width = 20, Height = 32, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var arrow = new Grid { Width = ArrowSlot, Height = Tile - 2, Background = HitBrush, Cursor = Cursors.Hand };
            arrow.Children.Add(arrowFace);
            arrow.Children.Add(new TextBlock { Text = "\uE76B", FontFamily = IconFont, FontSize = 11, Foreground = _look.Text, Opacity = 0.85, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            arrow.MouseEnter += (_, __) => Fade(arrowFace, _look.FillHover);
            arrow.MouseLeave += (_, __) => Fade(arrowFace, Brushes.Transparent);
            arrow.MouseLeftButtonUp += (_, e) => { e.Handled = true; SetCollapsed(f, true); };
            Canvas.SetLeft(arrow, cells.Count * AppSlot);
            Press(arrow);
            row.Children.Add(arrow);

            var box = new Border
            {
                Width = ExpandedWidth(f), Height = Tile, CornerRadius = new CornerRadius(6), Background = _look.Fill, BorderBrush = _look.Border, BorderThickness = new Thickness(1),
                Child = row, Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            box.MouseRightButtonUp += (_, e) => { if (!e.Handled) { e.Handled = true; FolderMenu(f); } };
            DropTarget(box, f, box);
            return box;
        }

        /// <summary>Tracinho embaixo: cinza com janela aberta, azul e mais comprido quando uma delas está na frente.</summary>
        FrameworkElement Pill(Func<List<Win>> wins, double bottom = 0)
        {
            var pill = new Border
            {
                Height = 3, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(Colors.Transparent),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2 + bottom),
            };
            SetPill(pill, wins(), false);
            _pills.Add((wins, pill));
            return pill;
        }

        /// <summary>Estado do tracinho com a transição do Windows 11 (cresce/encolhe e troca de cor suavemente).</summary>
        void SetPill(Border pill, List<Win> wins, bool animate)
        {
            bool open = wins.Count > 0, active = wins.Any(w => w.Handle == _foreground);
            double width = active ? 16 : 6, opacity = open ? 1 : 0;
            var color = ((active ? _look.Active : _look.Running) as SolidColorBrush)?.Color ?? Colors.Gray;
            var brush = (SolidColorBrush)pill.Background;
            if (!animate)
            {
                pill.Width = width; pill.Opacity = opacity; brush.Color = color;
                return;
            }
            if (Math.Abs(pill.Width - width) > 0.1 && !(pill.Tag is double t && Math.Abs(t - width) < 0.1))
            {
                pill.Tag = width;
                pill.BeginAnimation(WidthProperty, new DoubleAnimation(width, TimeSpan.FromMilliseconds(250)) { EasingFunction = Ease });
            }
            if (Math.Abs(pill.Opacity - opacity) > 0.01) pill.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, Quick) { EasingFunction = Ease });
            if (brush.Color != color) brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(color, TimeSpan.FromMilliseconds(250)) { EasingFunction = Ease });
        }

        /// <summary>Fundo que clareia suavemente ao passar o mouse.</summary>
        static void Fade(Border b, Brush to)
        {
            var c = (to as SolidColorBrush)?.Color ?? Colors.Transparent;
            if (b.Background is not SolidColorBrush cur || cur.IsFrozen) b.Background = cur = new SolidColorBrush((b.Background as SolidColorBrush)?.Color ?? Colors.Transparent);
            cur.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(c, TimeSpan.FromMilliseconds(100)));
        }

        /// <summary>Afundadinho ao clicar, como os ícones da barra.</summary>
        static void Press(FrameworkElement e)
        {
            var s = new ScaleTransform(1, 1);
            e.RenderTransformOrigin = new Point(0.5, 0.5);
            e.RenderTransform = new TransformGroup { Children = { s, new TranslateTransform() } };
            void To(double v) { var a = new DoubleAnimation(v, TimeSpan.FromMilliseconds(90)); s.BeginAnimation(ScaleTransform.ScaleXProperty, a); s.BeginAnimation(ScaleTransform.ScaleYProperty, a); }
            e.PreviewMouseLeftButtonDown += (_, __) => To(0.9);
            e.PreviewMouseLeftButtonUp += (_, __) => To(1);
            e.MouseLeave += (_, __) => { if (!e.IsMouseCaptured) To(1); };
            e.LostMouseCapture += (_, __) => To(1);
        }

        static TranslateTransform Move(FrameworkElement e) => (TranslateTransform)((TransformGroup)e.RenderTransform).Children[1];

        static void Slide(FrameworkElement e, double x)
        {
            var t = Move(e);
            if (e.Tag is double now && Math.Abs(now - x) < 0.1) return;
            e.Tag = x;
            t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, TimeSpan.FromMilliseconds(200)) { EasingFunction = Ease });
        }

        static readonly Dictionary<string, ImageSource> _icons = new(StringComparer.OrdinalIgnoreCase);
        static ImageSource Icon(string path, int px)
        {
            string key = path + "|" + px;
            if (_icons.TryGetValue(key, out var i)) return i;
            ImageSource s = null;
            try { s = ShellImage.Get(path, px); } catch { }
            _icons[key] = s;
            return s;
        }

        public static void ForgetIcons() => _icons.Clear();

        // ---------------- interação ----------------

        void SetCollapsed(Folder f, bool collapsed)
        {
            _preview.Hide(); _hoverTimer.Stop();
            if (f.Collapsed == collapsed) return;
            f.Collapsed = collapsed;
            Settings.Persist();
            Render(_open, _foreground);
            Resized?.Invoke();
        }

        /// <summary>Soltar atalhos (.lnk) ou programas (.exe) na pasta põe eles dentro.</summary>
        void DropTarget(FrameworkElement target, Folder f, Border face)
        {
            _targets.Add((f, target, face));
            target.AllowDrop = true;
            void Over(object _, DragEventArgs e)
            {
                e.Effects = Drops.Effect(e);
                e.Handled = true;
                Highlight(e.Effects != DragDropEffects.None ? f : null);
            }
            target.DragEnter += Over;
            target.DragOver += Over;
            target.DragLeave += (_, __) => Highlight(null);
            target.Drop += (_, e) =>
            {
                e.Handled = true;
                Highlight(null);
                var paths = Drops.Paths(e.Data);
                if (paths.Count == 0) return;
                f.Collapsed = false;
                Drops.Add(f, paths); // grava e redesenha a barra (Settings.Changed)
            };
        }

        Folder _lit;

        /// <summary>Realça a pasta que vai receber o que está sendo arrastado (nulo apaga).</summary>
        public void Highlight(Folder f)
        {
            if (_lit == f) return;
            _lit = f;
            foreach (var (folder, _, face) in _targets)
            {
                bool on = folder == f;
                face.BorderBrush = on ? _look.Active : _look.Border;
                Fade(face, on ? _look.FillHover : _look.Fill);
            }
        }

        /// <summary>A pasta sob este ponto da tela (pixels), ou nula.</summary>
        public Folder FolderAt(int x, int y)
        {
            if (_hwnd == IntPtr.Zero || !IsWindowVisible(_hwnd)) return null;
            foreach (var (folder, el, _) in _targets)
            {
                try
                {
                    var p = el.PointToScreen(new Point(0, 0));
                    var q = el.PointToScreen(new Point(el.ActualWidth, el.ActualHeight));
                    if (x >= p.X && x < q.X && y >= p.Y - 4 && y < q.Y + 4) return folder;
                }
                catch { }
            }
            return null;
        }

        /// <summary>
        /// Clique abre o app. Arrastar troca a ordem na hora (os vizinhos deslizam quando o ícone passa da metade
        /// deles); soltar fora da pasta tira o app dela (as janelas dele voltam para a barra).
        /// </summary>
        void Reorder(FrameworkElement cell, int index, List<FrameworkElement> cells, Folder f, AppRef app, ImageSource icon, Action click)
        {
            Point start = default;
            bool down = false, moved = false;
            int target = index;
            FrameworkElement box() => cell.Parent is FrameworkElement p ? p.Parent as FrameworkElement : null;

            bool Inside(Point screen)
            {
                var b = box();
                if (b == null) return false;
                var p = b.PointToScreen(new Point(0, 0));
                var q = b.PointToScreen(new Point(b.ActualWidth, b.ActualHeight));
                double pad = 12 * _scale;
                return screen.X >= p.X - pad && screen.X <= q.X + pad && screen.Y >= p.Y - pad && screen.Y <= q.Y + pad;
            }

            void Layout(int to)
            {
                target = to;
                for (int j = 0; j < cells.Count; j++)
                {
                    if (j == index) { Slide(cells[j], (to - index) * AppSlot); continue; }
                    double dx = index < j && j <= to ? -AppSlot : to <= j && j < index ? AppSlot : 0;
                    Slide(cells[j], dx);
                }
            }

            void Reset()
            {
                down = false; moved = false; _dragging = false;
                _ghost.Hide();
                cell.Opacity = 1;
                Layout(index);
            }

            cell.MouseLeftButtonDown += (_, e) => { down = true; moved = false; start = e.GetPosition(this); cell.CaptureMouse(); e.Handled = true; };
            cell.MouseMove += (_, e) =>
            {
                if (!down) return;
                var p = e.GetPosition(this);
                if (!moved && Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) < 6) return;
                var screen = PointToScreen(p);
                if (!moved)
                {
                    moved = true; _dragging = true;
                    _preview.Hide(); _hoverTimer.Stop();
                    _ghost.Begin(icon, _look, _scale);
                    cell.Opacity = 0.0; // o lugar dele fica vazio e anda junto
                }
                _ghost.MoveTo((int)screen.X, (int)screen.Y);
                if (Inside(screen))
                {
                    _ghost.Away(false);
                    // a posição de destino troca quando o ícone passa da metade do vizinho
                    var origin = cells[0].TranslatePoint(new Point(-Move(cells[0]).X, 0), this);
                    double rel = (p.X - origin.X) / AppSlot;
                    int to = Math.Max(0, Math.Min(cells.Count - 1, (int)Math.Floor(rel)));
                    if (to != target) Layout(to);
                }
                else
                {
                    _ghost.Away(true);
                    if (target != index) Layout(index);
                }
            };
            cell.MouseLeftButtonUp += (_, e) =>
            {
                if (!down) return;
                e.Handled = true;
                bool wasMoved = moved;
                var screen = PointToScreen(e.GetPosition(this));
                int to = target;
                down = false;
                cell.ReleaseMouseCapture();
                if (!wasMoved) { click(); return; }
                _dragging = false;
                _ghost.Hide();
                if (!Inside(screen))
                {
                    // fora da pasta: sai dela
                    f.Apps.Remove(app);
                    Settings.Touch();
                    Resized?.Invoke();
                    return;
                }
                if (to != index)
                {
                    f.Apps.Remove(app);
                    f.Apps.Insert(Math.Min(to, f.Apps.Count), app);
                    Settings.Touch();
                    return;
                }
                Reset();
            };
            cell.LostMouseCapture += (_, __) => { if (down) Reset(); };
        }

        void Hover(FrameworkElement tile, Func<List<Win>> wins)
        {
            if (_dragging || MenuUp()) return;
            _hoverTile = tile; _hoverWins = wins;
            _hideTimer.Stop();
            if (_preview.IsVisible) ShowPreview();
            else { _hoverTimer.Stop(); _hoverTimer.Start(); }
        }

        void Unhover()
        {
            _hoverTimer.Stop();
            _hideTimer.Stop(); _hideTimer.Start();
        }

        void ShowPreview()
        {
            if (_dragging || MenuUp() || _hoverTile == null || !_hoverTile.IsMouseOver) return;
            var wins = _hoverWins?.Invoke() ?? new();
            if (wins.Count == 0) { _preview.Hide(); return; }
            var p = _hoverTile.PointToScreen(new Point(_hoverTile.ActualWidth / 2, 0));
            GetWindowRect(_hwnd, out var me);
            _preview.ShowFor(wins, _look, (int)p.X, me.T - 8);
        }

        /// <summary>Uma janela foi fechada pela prévia: monta a prévia de novo no mesmo lugar (ou some se acabou).</summary>
        void RefreshPreview()
        {
            if (!_preview.IsVisible || _hoverTile == null) return;
            var wins = (_hoverWins?.Invoke() ?? new()).Where(w => OpenWindows.IsWindow(w.Handle) && OpenWindows.IsVisible(w.Handle)).ToList();
            if (wins.Count == 0) { _preview.Hide(); return; }
            var p = _hoverTile.PointToScreen(new Point(_hoverTile.ActualWidth / 2, 0));
            GetWindowRect(_hwnd, out var me);
            _preview.ShowFor(wins, _look, (int)p.X, me.T - 8);
        }

        // ---------------- menus ----------------

        DateTime _menuAt;

        /// <summary>Menu do botão direito aberto (ou acabou de abrir): nada de prévia por cima dele.</summary>
        bool MenuUp() => DateTime.UtcNow - _menuAt < TimeSpan.FromMilliseconds(500)
            || (Application.Current?.Windows.OfType<TrayMenu>().Any(w => w.IsVisible) ?? false);

        void BeforeMenu()
        {
            _menuAt = DateTime.UtcNow;
            _hoverTimer.Stop(); _hideTimer.Stop();
            _preview.Hide();
        }

        void FolderMenu(Folder f)
        {
            BeforeMenu();
            var wins = WinsOf(f);
            TrayMenu.Show(new[]
            {
                f.Collapsed || f.Apps.Count == 0
                    ? new TrayMenu.Item { Glyph = "\uE8A7", Text = "Abrir pasta", Act = () => SetCollapsed(f, false) }
                    : new TrayMenu.Item { Glyph = "\uE76B", Text = "Fechar pasta", Act = () => SetCollapsed(f, true) },
                new TrayMenu.Item { Glyph = "\uE8BB", Text = "Fechar todas as janelas", Act = () => wins.ForEach(w => OpenWindows.Close(w.Handle)) },
                TrayMenu.Item.Sep(),
                new TrayMenu.Item { Glyph = "\uE790", Text = "Cor e estilo", Act = () => OptionsRequested?.Invoke(f.Id) },
                new TrayMenu.Item { Glyph = "\uE713", Text = "Opções da pasta", Act = () => OptionsRequested?.Invoke(f.Id) },
                TrayMenu.Item.Sep(),
                new TrayMenu.Item { Glyph = "\uE74D", Text = "Excluir pasta", Act = () => { Settings.Current.Folders.Remove(f); Settings.Touch(); Resized?.Invoke(); } },
            });
        }

        void AppMenu(Folder f, AppRef a)
        {
            BeforeMenu();
            var items = new List<TrayMenu.Item> { new() { Glyph = "\uE8A7", Text = WinsOf(a).Count > 0 ? "Nova janela" : "Abrir", Act = () => OpenWindows.Launch(a) } };
            var wins = WinsOf(a);
            if (wins.Count > 0)
                items.Add(new TrayMenu.Item { Glyph = "\uE8BB", Text = wins.Count == 1 ? "Fechar janela" : "Fechar todas as janelas", Act = () => wins.ForEach(w => OpenWindows.Close(w.Handle)) });
            items.Add(TrayMenu.Item.Sep());
            items.Add(new TrayMenu.Item { Glyph = "\uE711", Text = "Tirar da pasta", Act = () => { f.Apps.Remove(a); Settings.Touch(); Resized?.Invoke(); } });
            items.Add(new TrayMenu.Item { Glyph = "\uE713", Text = "Opções da pasta", Act = () => OptionsRequested?.Invoke(f.Id) });
            TrayMenu.Show(items);
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    }

    /// <summary>O ícone que acompanha o mouse ao arrastar um app da pasta (fica por cima de tudo e não pega clique).</summary>
    sealed class DragGhost : Window
    {
        readonly Image _img = new() { Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly Border _face = new() { Width = 36, Height = 36, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
        readonly ScaleTransform _zoom = new(1, 1);
        IntPtr _hwnd;
        bool _away;
        double _scale = 1;

        public DragGhost()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; ShowActivated = false; Width = 44; Height = 44; Left = -32000; Top = -32000;
            _face.Child = _img;
            _face.RenderTransformOrigin = new Point(0.5, 0.5);
            _face.RenderTransform = _zoom;
            Content = new Grid { Children = { _face } };
            IsHitTestVisible = false;
            SourceInitialized += (_, __) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                long ex = (long)GetWindowLongPtr(_hwnd, -20);
                SetWindowLongPtr(_hwnd, -20, new IntPtr(ex | 0x80 | 0x08000000 | 0x20 /*TRANSPARENT*/));
                Bar.ExcludeFromPeek(_hwnd);
            };
        }

        public void Begin(ImageSource icon, Look look, double scale)
        {
            _scale = scale;
            _img.Source = icon;
            _face.Background = look.FillHover; _face.BorderBrush = look.Border;
            _away = false; _face.Opacity = 1;
            _zoom.BeginAnimation(ScaleTransform.ScaleXProperty, null); _zoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _zoom.ScaleX = _zoom.ScaleY = 1;
            if (!IsVisible) Show();
        }

        public void MoveTo(int x, int y)
        {
            if (_hwnd == IntPtr.Zero) return;
            int half = (int)Math.Round(22 * _scale);
            SetWindowPos(_hwnd, new IntPtr(-1), x - half, y - half, 0, 0, 0x0001 | 0x0010 | 0x0040);
        }

        /// <summary>Fora da pasta: o ícone fica menor e apagado (soltar ali tira da pasta).</summary>
        public void Away(bool away)
        {
            if (_away == away) return;
            _away = away;
            var d = TimeSpan.FromMilliseconds(140);
            _face.BeginAnimation(OpacityProperty, new DoubleAnimation(away ? 0.55 : 1, d));
            _zoom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(away ? 0.85 : 1, d));
            _zoom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(away ? 0.85 : 1, d));
        }

        public new void Hide()
        {
            if (!IsVisible) return;
            if (_hwnd != IntPtr.Zero) SetWindowPos(_hwnd, IntPtr.Zero, -32000, -32000, 0, 0, 0x0001 | 0x0010 | 0x0004);
            base.Hide();
        }

        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    }
}
