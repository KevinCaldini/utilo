using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Utilo.Addons.Cartao
{
    /// <summary>
    /// A janelinha do cartão: fundo escuro no tom do Windows 11, cantos arredondados, aparece ao lado do mouse sem roubar o foco
    /// do Explorador. Se não couber de um lado da tela, abre do outro (direita/esquerda e embaixo/em cima), no monitor do mouse.
    /// Toda desenhada pelo próprio Utilo (janela transparente): assim ela abre expandindo para baixo e recolhe para cima
    /// de uma vez só, sem o fundo do Windows piscar antes ou ficar para trás.
    /// </summary>
    public sealed class CardWindow : Window
    {
        /// <summary>O cartão acompanha o conteúdo: nem menor que isto...</summary>
        public const double MinWidth_ = 300;
        /// <summary>...nem maior que isto (o que passar disso quebra linha ou ganha "…").</summary>
        public const double MaxWidth_ = 460;
        /// <summary>Espaço em volta do cartão para a sombra (DIP).</summary>
        const double Pad = 18;
        const double OpenMs = 190, CloseMs = 80;

        readonly Border _card;
        readonly Grid _clip;
        readonly ScrollViewer _sv;
        readonly ScaleTransform _grow = new(1, 1);
        bool _hiding;
        double _fullH;
        double _scale = 1;

        public CardWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Width = MaxWidth_ + 2 * Pad;
            Height = 200;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 12;
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Cartao;component/Theme.xaml") }); }
            catch (Exception ex) { Shell.Log("tema: " + ex.Message); }

            _sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, VerticalAlignment = VerticalAlignment.Top };
            _sv.SetResourceReference(StyleProperty, "OverlayScroll");
            // o conteúdo fica sempre do tamanho final; o cartão só mostra o pedaço de cima enquanto expande
            _clip = new Grid { ClipToBounds = true, Children = { _sv } };
            _card = new Border
            {
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(Pad),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(0xF5, 0x2B, 0x2B, 0x2D)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 5, Direction = 270, Opacity = 0.42, Color = Colors.Black, RenderingBias = RenderingBias.Performance },
                Child = _clip,
                RenderTransformOrigin = new Point(0, 0),
                RenderTransform = _grow
            };
            // cantos do conteúdo acompanham os do cartão
            _clip.SizeChanged += (s, e) => _clip.Clip = new RectangleGeometry(new Rect(0, 0, _clip.ActualWidth, _clip.ActualHeight), 7, 7);
            Content = _card;
            SmoothWheel.Attach(this);
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
                // sem o fade do Windows ao esconder: a saída é a nossa
                int off = 1; DwmSetWindowAttribute(h, 3 /*DWMWA_TRANSITIONS_FORCEDISABLED*/, ref off, 4);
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
            bool wasHiding = _hiding;
            _hiding = false;
            _sv.Content = body;
            var sp = new System.Drawing.Point(cursor.X, cursor.Y);
            var screen = System.Windows.Forms.Screen.FromPoint(sp);
            var wa = screen.WorkingArea;
            double sc = PanelWindow.Scale(cursor);

            // largura pelo conteúdo, com um mínimo e um máximo
            body.Width = double.NaN;
            body.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double cw = Math.Ceiling(Math.Max(MinWidth_, Math.Min(MaxWidth_, body.DesiredSize.Width)));
            (body.Tag as Action<double>)?.Invoke(cw);
            body.Width = Math.Max(0, cw - body.Margin.Left - body.Margin.Right); // Width não conta a margem; cw conta
            body.Measure(new Size(cw, double.PositiveInfinity));
            _card.Width = cw + 2;
            double hDip = Math.Ceiling(body.DesiredSize.Height) + 2;
            int margin = (int)Math.Round(8 * sc);
            double maxDip = (wa.Height - 2 * margin) / sc;
            if (hDip > maxDip) hDip = maxDip;
            int w = (int)Math.Round((cw + 2) * sc), h = (int)Math.Round(hDip * sc);
            var (x, y, below) = Place(cursor, item, w, h, sc, wa, margin);

            var hwnd = Handle;
            bool swap = IsVisible && !wasHiding;
            GetWindowRect(hwnd, out var old);

            // a janela tem a sombra em volta: fica Pad maior de cada lado
            int pad = (int)Math.Round(Pad * sc);
            int ww = w + 2 * pad, wh = h + 2 * pad;
            if (!IsVisible)
            {
                // primeiro vai para o monitor certo (a escala muda), depois ganha o tamanho
                SetWindowPos(hwnd, HWND_TOPMOST, x - pad, y - pad, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
            }
            _scale = sc;
            _fullH = hDip;
            _sv.Height = hDip - 2;
            _sv.ScrollToTop();
            Width = ww / sc; Height = wh / sc;

            if (swap)
            {
                // troca de arquivo (como o nome dos apps no Lumo): o conteúdo troca na hora e o cartão desliza até o novo lugar
                // se ainda estiver se abrindo, termina de abrir normalmente
                _card.Height = hDip;
                UpdateLayout();
                SlideTo(old.Left, old.Top, x - pad, y - pad, ww, wh);
                return;
            }
            StopSlide();

            // aparece: nasce do canto de cima à esquerda e se abre inteiro, rápido
            _card.Height = hDip;
            // voltando enquanto recolhia: continua de onde estava; senão começa do zero
            double start = wasHiding ? _grow.ScaleX : 0;
            StopCard();
            _grow.ScaleX = _grow.ScaleY = start;
            Opacity = 1;
            UpdateLayout();
            SetWindowPos(hwnd, HWND_TOPMOST, x - pad, y - pad, ww, wh, SWP_NOACTIVATE);
            if (!IsVisible) Show();
            SetWindowPos(hwnd, HWND_TOPMOST, x - pad, y - pad, ww, wh, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            // começa no próximo quadro, já com a janela na tela: assim a animação aparece inteira, desde o zero
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_hiding || !IsVisible) return;
                Grow(1, OpenMs, new CubicEase { EasingMode = EasingMode.EaseOut }, null);
            }), System.Windows.Threading.DispatcherPriority.Render);
        }

        void Grow(double to, double ms, IEasingFunction ease, EventHandler done)
        {
            var ax = new DoubleAnimation(_grow.ScaleX, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease };
            var ay = new DoubleAnimation(_grow.ScaleY, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease };
            if (done != null) ay.Completed += done;
            _grow.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            _grow.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        /// <summary>O conteúdo mudou de tamanho (o tamanho da pasta chegou, por exemplo): ajusta a largura e a altura sem fechar.</summary>
        public void Refit()
        {
            if (!IsVisible || _hiding || _sv.Content is not FrameworkElement body) return;
            body.Width = double.NaN;
            body.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double cw = Math.Ceiling(Math.Max(MinWidth_, Math.Min(MaxWidth_, body.DesiredSize.Width)));
            (body.Tag as Action<double>)?.Invoke(cw);
            body.Width = Math.Max(0, cw - body.Margin.Left - body.Margin.Right); // Width não conta a margem; cw conta
            body.Measure(new Size(cw, double.PositiveInfinity));
            double hDip = Math.Ceiling(body.DesiredSize.Height) + 2;
            if (!GetWindowRect(Handle, out var r)) return;
            var wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(r.Left + 40, r.Top + 40)).WorkingArea;
            double sc = _scale;
            int pad = (int)Math.Round(Pad * sc), margin = (int)Math.Round(8 * sc);
            double maxDip = (wa.Height - 2 * margin) / sc;
            if (hDip > maxDip) hDip = maxDip;
            _fullH = hDip;
            _card.Width = cw + 2;
            _card.Height = hDip;
            _sv.Height = hDip - 2;
            int ww = (int)Math.Round((cw + 2) * sc) + 2 * pad, wh = (int)Math.Round(hDip * sc) + 2 * pad;
            int x = r.Left, y = r.Top;
            if (x + ww - pad > wa.Right - margin) x = wa.Right - margin - ww + pad;
            if (y + wh - pad > wa.Bottom - margin) y = wa.Bottom - margin - wh + pad;
            Width = ww / sc; Height = wh / sc;
            SetWindowPos(Handle, HWND_TOPMOST, x, y, ww, wh, SWP_NOACTIVATE);
        }

        void StopCard()
        {
            _grow.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _grow.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _grow.ScaleX = _grow.ScaleY = 1;
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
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

        /// <summary>Sai fazendo o mesmo caminho ao contrário: fecha inteiro de volta no canto de cima à esquerda.</summary>
        public void FadeOut()
        {
            if (!IsVisible || _hiding) return;
            _hiding = true;
            StopSlide();
            Grow(0, CloseMs, new CubicEase { EasingMode = EasingMode.EaseIn }, (s, e) => { if (_hiding) { Hide(); _hiding = false; StopCard(); } });
        }

        public void HideNow()
        {
            _hiding = false;
            StopSlide();
            StopCard();
            Hide();
        }

        /// <summary>O mouse está sobre o cartão (sem contar a sombra)?</summary>
        public bool Contains(PanelWindow.POINT p, int pad)
        {
            if (!IsVisible || !GetWindowRect(Handle, out var r)) return false;
            int s = (int)Math.Round(Pad * _scale);
            int bottom = r.Top + s + (int)Math.Round(_fullH * _scale);
            return p.X >= r.Left + s - pad && p.X < r.Right - s + pad && p.Y >= r.Top + s - pad && p.Y < bottom + pad;
        }

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        static readonly IntPtr HWND_TOPMOST = new(-1);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    }
}
