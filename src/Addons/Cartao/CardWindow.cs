using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;

namespace Utilo.Addons.Cartao
{
    /// <summary>
    /// A janelinha do cartão: acrílico escuro do Windows 11, cantos arredondados, aparece ao lado do mouse sem roubar o foco
    /// do Explorador. Se não couber de um lado da tela, abre do outro (direita/esquerda e embaixo/em cima), no monitor do mouse.
    /// </summary>
    public sealed class CardWindow : Window
    {
        public const double CardWidth = 380;
        readonly Border _surface = new();
        readonly ScrollViewer _sv;
        bool _hiding;

        public CardWindow()
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            AllowsTransparency = false;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Width = CardWidth;
            Height = 200;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 12;
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(-1),
                CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
            });
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Cartao;component/Theme.xaml") }); }
            catch (Exception ex) { Shell.Log("tema: " + ex.Message); }
            _sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            _sv.SetResourceReference(StyleProperty, "OverlayScroll");
            _surface.Child = _sv;
            Content = _surface;
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
                ApplyBackdrop(h);
                HwndSource.FromHwnd(h)?.AddHook(WndProc);
            };
        }

        public IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();
        public bool IsShown => IsVisible && !_hiding;

        static IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0021) { handled = true; return (IntPtr)3; } // WM_MOUSEACTIVATE: MA_NOACTIVATE
            return IntPtr.Zero;
        }

        /// <summary>Mostra o cartão perto do mouse. <paramref name="item"/> é o retângulo do item sob o mouse (pixels).</summary>
        public void ShowAt(FrameworkElement body, PanelWindow.POINT cursor, RECT item)
        {
            _hiding = false;
            Backdrop(true);
            _sv.Content = body;
            var sp = new System.Drawing.Point(cursor.X, cursor.Y);
            var screen = System.Windows.Forms.Screen.FromPoint(sp);
            var wa = screen.WorkingArea;
            double sc = PanelWindow.Scale(cursor);

            body.Measure(new Size(CardWidth, double.PositiveInfinity));
            double hDip = Math.Ceiling(body.DesiredSize.Height);
            int margin = (int)Math.Round(8 * sc);
            double maxDip = (wa.Height - 2 * margin) / sc;
            if (hDip > maxDip) hDip = maxDip;
            int w = (int)Math.Round(CardWidth * sc), h = (int)Math.Round(hDip * sc);

            var (x, y, below) = Place(cursor, item, w, h, sc, wa, margin);

            var hwnd = Handle;
            bool swap = IsVisible && _surface.Opacity > 0.05 && GetWindowRect(hwnd, out var from);
            GetWindowRect(hwnd, out var old);
            if (!IsVisible)
            {
                // primeiro vai para o monitor certo (a escala muda), depois ganha o tamanho
                SetWindowPos(hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
                Show();
            }
            double now = PanelWindow.Scale(cursor);
            Width = w / now; Height = h / now;
            UpdateLayout();
            _sv.ScrollToTop();

            if (swap)
            {
                // troca de arquivo (como o nome dos apps no Lumo): o conteúdo troca na hora e o cartão desliza até o novo lugar
                _surface.BeginAnimation(OpacityProperty, null); _surface.Opacity = 1;
                body.RenderTransform = null;
                SlideTo(old.Left, old.Top, x, y, w, h);
                return;
            }
            StopSlide();
            SetWindowPos(hwnd, HWND_TOPMOST, x, y, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);

            // aparece: sobe 4 px e acende, rápido
            var tt = new TranslateTransform(0, below ? 4 : -4);
            body.RenderTransform = tt;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(below ? 4 : -4, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            _surface.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
        }

        int _fx, _fy, _tx, _ty, _tw, _th;
        DateTime _slideStart;
        bool _sliding;

        void SlideTo(int fx, int fy, int tx, int ty, int w, int h)
        {
            _fx = fx; _fy = fy; _tx = tx; _ty = ty; _tw = w; _th = h;
            _slideStart = DateTime.UtcNow;
            SetWindowPos(Handle, HWND_TOPMOST, fx, fy, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            if (!_sliding) { _sliding = true; CompositionTarget.Rendering += OnSlide; }
        }

        void OnSlide(object sender, EventArgs e)
        {
            double t = Math.Min(1, (DateTime.UtcNow - _slideStart).TotalMilliseconds / 90.0);
            double k = 1 - Math.Pow(1 - t, 3);
            int x = (int)Math.Round(_fx + (_tx - _fx) * k), y = (int)Math.Round(_fy + (_ty - _fy) * k);
            SetWindowPos(Handle, HWND_TOPMOST, x, y, _tw, _th, SWP_NOACTIVATE);
            if (t >= 1) StopSlide();
        }

        void StopSlide()
        {
            if (!_sliding) return;
            _sliding = false;
            CompositionTarget.Rendering -= OnSlide;
        }

        /// <summary>
        /// Onde o cartão fica: à direita do mouse e embaixo do item. Se não couber à direita, vai para a esquerda;
        /// se não couber embaixo, vai para cima. Sempre dentro da área útil do monitor onde está o mouse.
        /// </summary>
        public static (int X, int Y, bool Below) Place(PanelWindow.POINT cursor, RECT item, int w, int h, double sc, System.Drawing.Rectangle wa, int margin)
        {
            int off = (int)Math.Round(16 * sc), gap = (int)Math.Round(6 * sc);
            bool hasItem = item.Right > item.Left && item.Bottom > item.Top && item.Bottom - item.Top < 400 * sc;
            int top = hasItem ? item.Top : cursor.Y - (int)(10 * sc);
            int bottom = hasItem ? item.Bottom : cursor.Y + (int)(20 * sc);

            int x = cursor.X + off;
            if (x + w > wa.Right - margin) x = cursor.X - off - w;
            if (x < wa.Left + margin) x = Math.Max(wa.Left + margin, Math.Min(cursor.X + off, wa.Right - margin - w));

            bool below = true;
            int y = bottom + gap;
            if (y + h > wa.Bottom - margin)
            {
                int up = top - gap - h;
                if (up >= wa.Top + margin) { y = up; below = false; }
                else
                {
                    // não cabe nem embaixo nem em cima: encosta no lado com mais espaço
                    below = (wa.Bottom - bottom) >= (top - wa.Top);
                    y = below ? wa.Bottom - margin - h : wa.Top + margin;
                }
            }
            y = Math.Max(wa.Top + margin, Math.Min(y, wa.Bottom - margin - h));
            return (x, y, below);
        }

        public void FadeOut()
        {
            if (!IsVisible || _hiding) return;
            _hiding = true;
            StopSlide();
            // o acrílico e a borda são do Windows e não acompanham a opacidade: saem na hora, e o cartão some inteiro de uma vez
            Backdrop(false);
            var a = new DoubleAnimation(_surface.Opacity, 0, TimeSpan.FromMilliseconds(110)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            a.Completed += (s, e) => { if (_hiding) { Hide(); _hiding = false; } };
            _surface.BeginAnimation(OpacityProperty, a);
        }

        public void HideNow()
        {
            _hiding = false;
            StopSlide();
            _surface.BeginAnimation(OpacityProperty, null);
            Hide();
        }

        public bool Contains(PanelWindow.POINT p, int pad)
        {
            if (!IsVisible || !GetWindowRect(Handle, out var r)) return false;
            return p.X >= r.Left - pad && p.X < r.Right + pad && p.Y >= r.Top - pad && p.Y < r.Bottom + pad;
        }

        IntPtr _hwnd;
        bool _acrylic, _backdropOff;

        /// <summary>Liga/desliga o fundo acrílico e a borda que o Windows desenha.</summary>
        void Backdrop(bool on)
        {
            if (_hwnd == IntPtr.Zero || _backdropOff == !on) return;
            _backdropOff = !on;
            try
            {
                if (_acrylic) { int type = on ? 3 : 1; DwmSetWindowAttribute(_hwnd, 38, ref type, 4); }
                int border = on ? unchecked((int)0xFFFFFFFF) /*padrão*/ : unchecked((int)0xFFFFFFFE) /*nenhuma*/;
                DwmSetWindowAttribute(_hwnd, 34, ref border, 4);
            }
            catch { }
        }

        void ApplyBackdrop(IntPtr h)
        {
            bool ok = false;
            _hwnd = h;
            try
            {
                int dark = 1; DwmSetWindowAttribute(h, 20, ref dark, 4);
                int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4);
                if (Environment.OSVersion.Version.Build >= 22621)
                {
                    var src = HwndSource.FromHwnd(h);
                    if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                    var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                    DwmExtendFrameIntoClientArea(h, ref m);
                    int type = 3; // DWMSBT_TRANSIENTWINDOW (acrílico)
                    ok = DwmSetWindowAttribute(h, 38, ref type, 4) == 0;
                }
            }
            catch (Exception ex) { Shell.Log("backdrop: " + ex.Message); }
            int style = GetWindowLong(h, -16);
            SetWindowLong(h, -16, style & ~(0x00080000 | 0x00020000 | 0x00010000));
            _acrylic = ok;
            _surface.Background = ok ? new SolidColorBrush(Color.FromArgb(0xD6, 0x24, 0x24, 0x24)) : new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
        }

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int Left, Right, Top, Bottom; }
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        static readonly IntPtr HWND_TOPMOST = new(-1);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    }
}
