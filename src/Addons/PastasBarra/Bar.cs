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
    /// As pastas desenhadas no espaço que a barra de tarefas abriu antes dos ícones. A janela fica exatamente por cima
    /// do espaço, acima da barra, sem pegar o foco (clicar num app não tira a janela da frente).
    /// </summary>
    sealed class Bar : Window
    {
        public const double Slot = 44, Tile = 40, AppSlot = 40, Padding = 2;

        readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Padding, 0, Padding, 0) };
        readonly DispatcherTimer _follow, _hoverTimer, _hideTimer;
        readonly Preview _preview = new();
        IntPtr _hwnd;
        string _expanded;
        Look _look;
        List<Win> _open = new();
        IntPtr _foreground;
        FrameworkElement _hoverTile;
        Func<List<Win>> _hoverWins;
        int _offsetX;              // espaço em relação à janela da barra (para seguir a barra quando ela se esconde)
        bool _hasGap;

        public event Action<string> AddRequested;

        // a janela é em camadas: pixel 100% transparente deixa o clique passar para a barra; este quase invisível segura
        static readonly Brush HitBrush = Frozen(Color.FromArgb(1, 0, 0, 0));
        static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public Bar()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; ShowActivated = false; WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true; SnapsToDevicePixels = true; Left = -32000; Top = -32000; Width = 1; Height = 1;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            Content = new Grid { ClipToBounds = true, Children = { _row } };
            SourceInitialized += (_, __) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                long ex = (long)GetWindowLongPtr(_hwnd, -20);
                SetWindowLongPtr(_hwnd, -20, new IntPtr(ex | 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/));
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
        }

        public void Begin() { Show(); _follow.Start(); }

        public void End()
        {
            _follow.Stop(); _hoverTimer.Stop(); _hideTimer.Stop();
            _preview.Hide(); _preview.Close();
            Close();
        }

        // ---------------- tamanho e lugar ----------------

        /// <summary>Largura (DIPs) que as pastas pedem à barra.</summary>
        public int WantedWidth()
        {
            var c = Settings.Current;
            if (c.Folders.Count == 0) return 0;
            double w = Padding * 2;
            foreach (var f in c.Folders) w += f.Id == _expanded ? ExpandedWidth(f) : Slot;
            return (int)Math.Ceiling(w);
        }

        static double ExpandedWidth(Folder f) => 4 + (f.Apps.Count + 1) * AppSlot + 8;

        /// <summary>A barra disse onde o espaço ficou: a janela vai para lá.</summary>
        public void Place(Bridge.Shared s)
        {
            _hasGap = s.gapWidth > 0 && s.gapHeight > 0;
            if (_hwnd == IntPtr.Zero) return;
            if (!_hasGap) { SetWindowPos(_hwnd, IntPtr.Zero, -32000, -32000, 1, 1, 0x0010 | 0x0004); return; }
            var bridge = BarBridge();
            if (bridge != IntPtr.Zero && GetWindowRect(bridge, out var br)) _offsetX = s.gapLeft - br.L;
            double sc = s.scalePct > 0 ? s.scalePct / 100.0 : 1;
            Height = s.gapHeight / sc;
            _row.Height = s.gapHeight / sc;
            SetWindowPos(_hwnd, new IntPtr(-1), s.gapLeft, s.gapTop, s.gapWidth, s.gapHeight, 0x0010 /*NOACTIVATE*/ | 0x0040 /*SHOW*/);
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
                if (hide) { if (IsVisible) Hide(); _preview.Hide(); return; }
                if (!IsVisible) Show();
                int x = br.L + _offsetX, y = br.T;
                if (me.L != x || me.T != y) SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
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

        static bool FullscreenInFront()
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == GetShellWindow()) return false;
            var cls = Shell.ClassOf(fg);
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
            if (!GetWindowRect(fg, out var r)) return false;
            var m = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            long style = (long)GetWindowLongPtr(fg, -16);
            return r.L <= m.Left && r.T <= m.Top && r.R >= m.Right && r.B >= m.Bottom && (style & 0x00C00000) != 0x00C00000;
        }

        // ---------------- desenho ----------------

        /// <summary>Redesenha as pastas (estilo, pastas, janelas abertas).</summary>
        public void Render(List<Win> open, IntPtr foreground)
        {
            _open = open; _foreground = foreground;
            _look = Look.For(Settings.Current);
            _row.Children.Clear();
            foreach (var f in Settings.Current.Folders)
                _row.Children.Add(f.Id == _expanded ? Expanded(f) : Collapsed(f));
        }

        List<Win> WinsOf(Folder f) => _open.Where(w => f.Apps.Any(a => OpenWindows.Matches(a, w))).ToList();
        List<Win> WinsOf(AppRef a) => _open.Where(w => OpenWindows.Matches(a, w)).ToList();

        FrameworkElement Collapsed(Folder f)
        {
            var wins = WinsOf(f);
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
            slot.Children.Add(Pill(wins));
            slot.MouseEnter += (_, __) => { face.Background = _look.FillHover; Hover(slot, () => WinsOf(f)); };
            slot.MouseLeave += (_, __) => { face.Background = _look.Fill; Unhover(); };
            slot.MouseLeftButtonUp += (_, __) => Toggle(f.Id);
            slot.MouseRightButtonUp += (_, e) => { e.Handled = true; FolderMenu(f); };
            Press(slot);
            return slot;
        }

        FrameworkElement Expanded(Folder f)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
            foreach (var a in f.Apps)
            {
                var app = a;
                var wins = WinsOf(app);
                var img = new Image { Width = 24, Height = 24, Source = Icon(app.Path, 32), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                var hover = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var cell = new Grid { Width = AppSlot, Height = Tile, Background = HitBrush, Cursor = Cursors.Hand, ToolTip = app.Name };
                cell.Children.Add(hover); cell.Children.Add(img); cell.Children.Add(Pill(wins, 1));
                cell.MouseEnter += (_, __) => { hover.Background = _look.FillHover; Hover(cell, () => WinsOf(app)); };
                cell.MouseLeave += (_, __) => { hover.Background = Brushes.Transparent; Unhover(); };
                cell.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    _preview.Hide();
                    var now = WinsOf(app);
                    if (now.Count == 0) OpenWindows.Launch(app);
                    else OpenWindows.Activate(now.FirstOrDefault(w => w.Handle == _foreground)?.Handle ?? now[0].Handle);
                };
                cell.MouseRightButtonUp += (_, e) => { e.Handled = true; AppMenu(f, app); };
                Press(cell);
                row.Children.Add(cell);
            }
            // "+": adicionar app (abre as opções da pasta no Utilo)
            var plus = new Grid { Width = AppSlot, Height = Tile, Background = HitBrush, Cursor = Cursors.Hand, ToolTip = "Adicionar app" };
            var plusFace = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            plus.Children.Add(plusFace);
            plus.Children.Add(new TextBlock { Text = "\uE710", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 13, Foreground = _look.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            plus.MouseEnter += (_, __) => plusFace.Background = _look.FillHover;
            plus.MouseLeave += (_, __) => plusFace.Background = Brushes.Transparent;
            plus.MouseLeftButtonUp += (_, e) => { e.Handled = true; AddRequested?.Invoke(f.Id); };
            row.Children.Add(plus);

            var box = new Border
            {
                Height = Tile, CornerRadius = new CornerRadius(6), Background = _look.Fill, BorderBrush = _look.Border, BorderThickness = new Thickness(1),
                Child = row, Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            box.MouseRightButtonUp += (_, e) => { if (!e.Handled) { e.Handled = true; FolderMenu(f); } };
            // abre deslizando para a direita junto com o espaço da barra
            box.Opacity = 0;
            box.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
            return box;
        }

        /// <summary>Tracinho embaixo: cinza com janela aberta, azul e mais comprido quando uma delas está na frente.</summary>
        FrameworkElement Pill(List<Win> wins, double bottom = 0)
        {
            bool open = wins.Count > 0, active = wins.Any(w => w.Handle == _foreground);
            return new Border
            {
                Width = active ? 16 : 6, Height = 3, CornerRadius = new CornerRadius(1.5),
                Background = active ? _look.Active : _look.Running, Visibility = open ? Visibility.Visible : Visibility.Hidden,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2 + bottom),
            };
        }

        /// <summary>Afundadinho ao clicar, como os ícones da barra.</summary>
        static void Press(FrameworkElement e)
        {
            var s = new ScaleTransform(1, 1);
            e.RenderTransformOrigin = new Point(0.5, 0.5);
            e.RenderTransform = s;
            void To(double v) { var a = new DoubleAnimation(v, TimeSpan.FromMilliseconds(90)); s.BeginAnimation(ScaleTransform.ScaleXProperty, a); s.BeginAnimation(ScaleTransform.ScaleYProperty, a); }
            e.PreviewMouseLeftButtonDown += (_, __) => To(0.9);
            e.PreviewMouseLeftButtonUp += (_, __) => To(1);
            e.MouseLeave += (_, __) => To(1);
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

        public event Action Resized;

        void Toggle(string id)
        {
            _preview.Hide(); _hoverTimer.Stop();
            _expanded = _expanded == id ? null : id;
            Render(_open, _foreground);
            Resized?.Invoke();
        }

        /// <summary>Fecha a pasta aberta (clique fora dela, outra janela na frente).</summary>
        public void Collapse()
        {
            if (_expanded == null) return;
            _expanded = null;
            Render(_open, _foreground);
            Resized?.Invoke();
        }

        void Hover(FrameworkElement tile, Func<List<Win>> wins)
        {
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
            if (_hoverTile == null || !_hoverTile.IsMouseOver) return;
            var wins = _hoverWins?.Invoke() ?? new();
            if (wins.Count == 0) { _preview.Hide(); return; }
            var p = _hoverTile.PointToScreen(new Point(_hoverTile.ActualWidth / 2, 0));
            GetWindowRect(_hwnd, out var me);
            _preview.ShowFor(wins, _look, (int)p.X, me.T - 8);
        }

        void FolderMenu(Folder f)
        {
            _preview.Hide();
            TrayMenu.Show(new[]
            {
                new TrayMenu.Item { Glyph = "\uE710", Text = "Adicionar app", Act = () => AddRequested?.Invoke(f.Id) },
                new TrayMenu.Item { Glyph = "\uE713", Text = "Opções das pastas", Act = () => AddRequested?.Invoke(null) },
            });
        }

        void AppMenu(Folder f, AppRef a)
        {
            _preview.Hide();
            TrayMenu.Show(new[]
            {
                new TrayMenu.Item { Glyph = "\uE8A7", Text = "Abrir", Act = () => OpenWindows.Launch(a) },
                TrayMenu.Item.Sep(),
                new TrayMenu.Item { Glyph = "\uE711", Text = "Tirar da pasta", Act = () => { f.Apps.Remove(a); Settings.Touch(); } },
            });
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
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    }
}
