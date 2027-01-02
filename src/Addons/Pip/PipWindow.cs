using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Utilo.Addons.Pip
{
    /// <summary>
    /// A janelinha flutuante: mostra ao vivo (miniatura do próprio Windows, sem gravar a tela) só a área escolhida
    /// da janela de origem. Mantém a proporção ao redimensionar. Cliques, clique duplo, botão direito e rolagem
    /// são repassados ao programa original no ponto correspondente. Uma barrinha aparece ao passar o mouse.
    /// </summary>
    public sealed class PipWindow : Window
    {
        readonly IntPtr _src;
        Native.RECT _region;            // área escolhida, relativa ao canto da janela de origem (pixels)
        IntPtr _thumb;
        HwndSource _hs;
        Window _bar;
        bool _interactive = true;
        readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(120) };
        DateTime _lastMove, _outside = DateTime.MaxValue;
        Border _toggle;
        public IntPtr Handle { get; private set; }

        double Aspect => Math.Max(0.05, (double)(_region.R - _region.L) / Math.Max(1, _region.B - _region.T));

        public PipWindow(IntPtr src, System.Drawing.Rectangle screen)
        {
            _src = src;
            Native.GetWindowRect(src, out var wr);
            _region = new Native.RECT { L = screen.Left - wr.L, T = screen.Top - wr.T, R = screen.Right - wr.L, B = screen.Bottom - wr.T };

            Title = "PiP";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize; ShowInTaskbar = false; Topmost = true;
            Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -32000; Top = -32000; Width = 200; Height = 120;
            Cursor = Cursors.Arrow;

            SourceInitialized += (_, __) => Init();
            Closed += (_, __) => Cleanup();
            SizeChanged += (_, __) => { UpdateThumb(); PlaceBar(); };
            LocationChanged += (_, __) => PlaceBar();
            MouseDown += OnMouseDown;
            MouseUp += OnMouseUp;
            MouseMove += (_, __) => { if (_interactive && (DateTime.Now - _lastMove).TotalMilliseconds > 25) { _lastMove = DateTime.Now; Forward(0x200, Keys()); } };
            MouseWheel += (_, e) => { if (_interactive) ForwardWheel(e.Delta); };
            KeyDown += (_, e) => { if (e.Key == Key.Escape && !Aparencia.Aberta) Close(); };
            _watch.Tick += (_, __) => Watch();
        }

        /// <summary>Calcula o tamanho inicial e aparece no canto inferior direito, subindo como os painéis do Windows.</summary>
        public void Open()
        {
            Show();
            var dpi = VisualTreeHelper.GetDpi(this);
            var wa = SystemParameters.WorkArea;
            double w = (_region.R - _region.L) / dpi.DpiScaleX, h = (_region.B - _region.T) / dpi.DpiScaleY;
            double k = Math.Min(1, Math.Min(wa.Width * 0.45 / w, wa.Height * 0.45 / h));
            if (w * k < 160) k = 160 / w;
            Width = Math.Round(w * k); Height = Math.Round(h * k);
            Left = wa.Right - Width - 16;
            double top = wa.Bottom - Height - 16;
            Top = top + 24;
            var start = DateTime.Now;
            var anim = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
            anim.Tick += (_, __) =>
            {
                double t = Math.Min(1, (DateTime.Now - start).TotalMilliseconds / 240);
                double e = 1 - Math.Pow(1 - t, 3);
                Top = top + 24 * (1 - e);
                UpdateThumb((byte)(255 * Math.Min(1, t * 1.5)));
                if (t >= 1) anim.Stop();
            };
            anim.Start();
            _watch.Start();
        }

        void Init()
        {
            Handle = new WindowInteropHelper(this).Handle;
            _hs = HwndSource.FromHwnd(Handle);
            _hs.AddHook(Hook);
            int dark = Utilo.Addons.ThemeKit.Light ? 0 : 1; Native.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            int round = 2; Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
            if (Native.DwmRegisterThumbnail(Handle, _src, out _thumb) != 0) { Shell.Log("miniatura falhou"); _thumb = IntPtr.Zero; }
            UpdateThumb(0);
            BuildBar();
        }

        void UpdateThumb(byte opacity = 255)
        {
            if (_thumb == IntPtr.Zero || Handle == IntPtr.Zero) return;
            Native.GetClientRect(Handle, out var c);
            var p = new Native.THUMB
            {
                dwFlags = 0x1 | 0x2 | 0x4 | 0x8 | 0x10,
                rcDestination = c, rcSource = _region, opacity = opacity, fVisible = 1, fSourceClientAreaOnly = 0
            };
            Native.DwmUpdateThumbnailProperties(_thumb, ref p);
        }

        void Cleanup()
        {
            _watch.Stop();
            if (_thumb != IntPtr.Zero) { Native.DwmUnregisterThumbnail(_thumb); _thumb = IntPtr.Zero; }
            try { _bar?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        /// <summary>Origem fechou: some. Origem minimizada: volta para trás das outras janelas (minimizada não atualiza).</summary>
        void Watch()
        {
            if (!Native.IsWindow(_src)) { Close(); return; }
            if (Native.IsIconic(_src))
            {
                Native.ShowWindow(_src, 4);
                Native.SetWindowPos(_src, new IntPtr(1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            }
            // barrinha: aparece com o mouse em cima do PiP
            Native.GetCursorPos(out var cp);
            Native.GetWindowRect(Handle, out var r);
            bool inside = cp.X >= r.L && cp.X < r.R && cp.Y >= r.T && cp.Y < r.B || Aparencia.Aberta;     // a janelinha da engrenagem sai por baixo da barra
            if (inside) { _outside = DateTime.MaxValue; ShowBar(true); }
            else if (_outside == DateTime.MaxValue) _outside = DateTime.Now;
            else if ((DateTime.Now - _outside).TotalMilliseconds > 350) ShowBar(false);
        }

        // ---------------- repassar o mouse ----------------

        void OnMouseDown(object s, MouseButtonEventArgs e)
        {
            if (!_interactive)
            {
                if (e.ChangedButton == MouseButton.Left) { try { DragMove(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
                return;
            }
            CaptureMouse();
            int k = Keys();
            switch (e.ChangedButton)
            {
                case MouseButton.Left: Forward(e.ClickCount == 2 ? 0x203 : 0x201, k | 1); break;
                case MouseButton.Right: Forward(e.ClickCount == 2 ? 0x206 : 0x204, k | 2); break;
                case MouseButton.Middle: Forward(0x207, k | 0x10); break;
            }
            e.Handled = true;
        }

        void OnMouseUp(object s, MouseButtonEventArgs e)
        {
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (!_interactive) return;
            int k = Keys();
            switch (e.ChangedButton)
            {
                case MouseButton.Left: Forward(0x202, k); break;
                case MouseButton.Right: Forward(0x205, k); break;
                case MouseButton.Middle: Forward(0x208, k); break;
            }
            e.Handled = true;
        }

        static int Keys()
        {
            int k = 0;
            if ((Native.GetAsyncKeyState(0x10) & 0x8000) != 0) k |= 4;
            if ((Native.GetAsyncKeyState(0x11) & 0x8000) != 0) k |= 8;
            if ((Native.GetAsyncKeyState(0x01) & 0x8000) != 0) k |= 1;
            if ((Native.GetAsyncKeyState(0x02) & 0x8000) != 0) k |= 2;
            return k;
        }

        /// <summary>Ponto da tela, dentro da janela de origem, que corresponde ao cursor no PiP.</summary>
        bool SourcePoint(out Native.POINT screen)
        {
            screen = default;
            Native.GetCursorPos(out var cp);
            var c = cp;
            Native.ScreenToClient(Handle, ref c);
            Native.GetClientRect(Handle, out var cr);
            if (cr.R <= 0 || cr.B <= 0) return false;
            Native.GetWindowRect(_src, out var wr);
            double fx = (double)c.X / cr.R, fy = (double)c.Y / cr.B;
            screen.X = wr.L + _region.L + (int)Math.Round(fx * (_region.R - _region.L));
            screen.Y = wr.T + _region.T + (int)Math.Round(fy * (_region.B - _region.T));
            return true;
        }

        /// <summary>A janela filha mais funda da origem naquele ponto, e o ponto em coordenadas dela.</summary>
        IntPtr Target(Native.POINT screen, out Native.POINT client)
        {
            IntPtr h = _src;
            for (int i = 0; i < 16; i++)
            {
                var p = screen;
                Native.ScreenToClient(h, ref p);
                var child = Native.ChildWindowFromPointEx(h, p, 0x1 | 0x2 | 0x4);
                if (child == IntPtr.Zero || child == h) break;
                h = child;
            }
            client = screen;
            Native.ScreenToClient(h, ref client);
            return h;
        }

        void Forward(int msg, int keys)
        {
            if (!SourcePoint(out var sp)) return;
            var h = Target(sp, out var cp);
            Native.PostMessage(h, msg, new IntPtr(keys), MakeLParam(cp.X, cp.Y));
        }

        void ForwardWheel(int delta)
        {
            if (!SourcePoint(out var sp)) return;
            var h = Target(sp, out _);
            Native.PostMessage(h, 0x20A, new IntPtr((delta << 16) | (Keys() & 0xFFFF)), MakeLParam(sp.X, sp.Y));
        }

        static IntPtr MakeLParam(int x, int y) => new IntPtr((y << 16) | (x & 0xFFFF));

        // ---------------- proporção ao redimensionar ----------------

        IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0214) // WM_SIZING
            {
                var r = Marshal.PtrToStructure<Native.RECT>(lParam);
                int edge = wParam.ToInt32();
                int w = Math.Max(120, r.R - r.L), h = Math.Max(68, r.B - r.T);
                if (edge is 1 or 2) h = (int)Math.Round(w / Aspect);
                else if (edge is 3 or 6) w = (int)Math.Round(h * Aspect);
                else h = (int)Math.Round(w / Aspect);
                if (edge is 1 or 4 or 7) r.L = r.R - w; else r.R = r.L + w;
                if (edge is 3 or 4 or 5) r.T = r.B - h; else r.B = r.T + h;
                Marshal.StructureToPtr(r, lParam, false);
                handled = true;
                return new IntPtr(1);
            }
            return IntPtr.Zero;
        }

        // ---------------- barrinha ----------------

        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        const string Pointer = "M6,3 L6,15.5 L9.2,12.6 L11.4,17.2 L13.2,16.4 L11,11.8 L15.2,11.6 Z";

        void BuildBar()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var grip = BarButton(new TextBlock { Text = "", FontFamily = IconFont, FontSize = 14 }, "Mover", null);
            grip.Cursor = Cursors.SizeAll;
            grip.MouseLeftButtonDown += (_, e) => { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); e.Handled = true; };
            row.Children.Add(grip);
            row.Children.Add(new Border { Width = 1, Height = 16, Risco = Bordas.Divisor, Margin = new Thickness(4, 0, 4, 0) });
            var pointer = new System.Windows.Shapes.Path { Data = Geometry.Parse(Pointer), Stroke = Brushes.White, StrokeThickness = 1.4, StrokeLineJoin = PenLineJoin.Round, Width = 20, Height = 20 };
            _toggle = BarButton(new Viewbox { Width = 15, Height = 15, Child = new Canvas { Width = 20, Height = 20, Children = { pointer } } }, "Cliques vão para a janela original", () =>
            {
                _interactive = !_interactive;
                PaintToggle();
            });
            PaintToggle();
            row.Children.Add(_toggle);
            row.Children.Add(BarButton(new TextBlock { Text = Simbolo.Abrir, FontFamily = IconFont, FontSize = 14 }, "Ir para a janela original", () =>
            {
                if (Native.IsIconic(_src)) Native.ShowWindow(_src, 9);
                Native.SetForegroundWindow(_src);
            }));
            Border engrenagem = null;
            engrenagem = BarButton(new TextBlock { Text = Simbolo.Engrenagem, FontFamily = IconFont, FontSize = 14 }, "Configurações", () => Aparencia.Abrir(engrenagem));
            row.Children.Add(engrenagem);
            var close = BarButton(new TextBlock { Text = Simbolo.FecharJanela, FontFamily = IconFont, FontSize = 10 }, "Fechar", Close);
            row.Children.Add(close);
            var pill = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B)), CornerRadius = new CornerRadius(8), Padding = new Thickness(4),
                Borda = Bordas.Janela, BorderThickness = new Thickness(1), Child = row,
                Margin = new Thickness(8)
            };
            _bar = new Window
            {
                Owner = this, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false,
                ShowActivated = false, SizeToContent = SizeToContent.WidthAndHeight, Content = pill, Opacity = 0, Topmost = true,
                FontFamily = FontFamily, Foreground = Brushes.White, Left = -32000, Top = -32000
            };
            _bar.Show();
            PlaceBar();
        }

        void PaintToggle()
        {
            if (_toggle == null) return;
            _toggle.Background = new SolidColorBrush(_interactive ? Color.FromArgb(0x33, 0x4C, 0xC2, 0xFF) : Colors.Transparent);
            _toggle.ToolTip = _interactive ? "Cliques vão para a janela original" : "Cliques movem o PiP";
        }

        Border BarButton(UIElement content, string tip, Action click)
        {
            var bg = new SolidColorBrush(Colors.Transparent);
            var b = new Border { Width = 32, Height = 30, CornerRadius = new CornerRadius(8), Background = bg, Child = content, ToolTip = tip, Cursor = Cursors.Hand };
            if (content is FrameworkElement fe) { fe.HorizontalAlignment = HorizontalAlignment.Center; fe.VerticalAlignment = VerticalAlignment.Center; }
            b.MouseEnter += (_, __) => { if (b != _toggle || !_interactive) global::Utilo.Addons.Hover.Fundo(b, new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255))); };
            b.MouseLeave += (_, __) => { if (b == _toggle) PaintToggle(); else global::Utilo.Addons.Hover.Fundo(b, Brushes.Transparent); };
            if (click != null) b.MouseLeftButtonUp += (_, e) => { click(); e.Handled = true; };
            return b;
        }

        void PlaceBar()
        {
            if (_bar == null || !IsVisible) return;
            _bar.UpdateLayout();
            _bar.Left = Left + (ActualWidth - _bar.ActualWidth) / 2;
            _bar.Top = Top;
        }

        bool _barShown;
        void ShowBar(bool show)
        {
            if (_bar == null || show == _barShown) return;
            _barShown = show;
            if (show) PlaceBar();
            _bar.BeginAnimation(OpacityProperty, new DoubleAnimation(show ? 1 : 0, TimeSpan.FromMilliseconds(show ? 150 : 220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            _bar.IsHitTestVisible = show;
        }
    }
}
