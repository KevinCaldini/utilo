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

namespace Utilo.Addons
{
    /// <summary>
    /// Painel no mesmo padrão do Utilo: fundo acrílico escuro do Windows 11, sem botões de janela,
    /// sobe de dentro da barra de tarefas e desce de volta quando perde o foco.
    /// Aberto pelo card do Utilo, aparece exatamente no lugar dele (mesmo tamanho).
    /// </summary>
    public class PanelWindow : Window
    {
        public const double Gap = 12;
        /// <summary>O vão desta janela até a barra de tarefas e até o alto da tela. Só o Utilo Fotos usa outro.</summary>
        public double Vao { get; set; } = Gap;
        readonly SlideAnimator _slide = new();
        readonly Border _surface = new();
        readonly ContentControl _host = new() { Focusable = false };
        int _tx, _ty;
        bool _closing, _animating;
        DateTime _shownAt;
        DispatcherTimer _guard;
        POINT _anchor;
        int _geracao = RenderKit.Geracao;   // a última troca de área de trabalho que esta janela já viu
        bool _falhou;                       // o primeiro quadro não chegou na última abertura: refaz a superfície na próxima
        Action _cancelarRevelar;

        /// <summary>Enquanto maior que zero, perder o foco não fecha (janelas de escolher arquivo...).</summary>
        public int Hold;
        public bool IsOpen => IsVisible && !_closing;
        public event Action Hidden;

        /// <summary>Sobe no meio da barra de tarefas em vez de no canto do relógio (painéis largos).</summary>
        public bool Centralizado { get; set; }
        /// <summary>Preso pela pessoa (alfinete): perder o foco não fecha.</summary>
        public bool Fixo { get; set; }
        /// <summary>Janela de outro programa que pode ficar na frente sem fechar o painel (ex.: o Explorador, de onde se arrasta um arquivo).</summary>
        public Func<IntPtr, bool> Tolera { get; set; }
        /// <summary>O conteúdo que chega depois da janela (a foto, a página, o material) já está na tela? Até lá ela espera escondida (RenderKit.Revelar).</summary>
        public Func<bool> Pronta { get; set; }
        readonly bool _solta, _mica, _semMoldura; readonly int _cantos;
        readonly Border _risco;

        public PanelWindow() : this(false) { }

        /// <param name="solta">Janela solta, com botão na barra de tarefas (minimiza e restaura): não desce ao perder o foco
        /// e só fica por cima das outras se o Topmost for ligado. Abre com <see cref="ShowSolta"/>.</param>
        /// <param name="mica">Fundo Mica do Windows 11 (o tom do papel de parede, como no Reavo) em vez do acrílico com véu.</param>
        /// <param name="cantos">O arredondamento do Windows, que é também quem escolhe a sombra (0: o do tipo de fundo).</param>
        /// <param name="semMoldura">Sem a moldura do Windows, que com cantos de 8 px traz sempre a sombra pesada: a janela é transparente por pixel, e os
        /// cantos, a borda e o fundo (<see cref="Material"/>) são desenhados aqui. Sombra nenhuma.</param>
        public PanelWindow(bool solta, bool mica = false, int cantos = 0, bool semMoldura = false)
        {
            _solta = solta; _mica = mica && !semMoldura; _semMoldura = semMoldura; _cantos = semMoldura ? 1 /*DWMWCP_DONOTROUND*/ : cantos != 0 ? cantos : mica ? Tokens.CantosGrandes : Tokens.Cantos;
            WindowStyle = semMoldura ? WindowStyle.None : WindowStyle.SingleBorderWindow;
            AllowsTransparency = false;
            Background = Brushes.Transparent;
            ShowInTaskbar = solta;
            Topmost = !solta;
            ResizeMode = ResizeMode.NoResize;
            Width = Tokens.Largura;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 12;
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            if (!semMoldura) WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(-1),
                CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
            });
            _surface.Child = _host;
            if (semMoldura)
            {
                // o risco vai por cima do fundo: posto na própria borda, ele clarearia o que está atrás da janela em vez do fundo dela
                _surface.CornerRadius = new CornerRadius(Raio); _surface.Child = null;
                _risco = new Border { CornerRadius = new CornerRadius(Raio), BorderThickness = new Thickness(1), IsHitTestVisible = false };
                _surface.Child = new Grid { Children = { _host, _risco } };
                SizeChanged += (_, __) => RecortarSemPlaca();
            }
            Content = _surface;
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                if (!solta) SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW);
                if (_semMoldura) SemAMoldura(h); else ApplyBackdrop(h);
                SemSombra.Painel(this, _cantos);
                // placa de vídeo primeiro; processador só sem placa ou depois de uma falha dela (RenderKit)
                RenderKit.AplicarModo(this);
            };
            RenderKit.Marcar(this);
            Deactivated += (s, e) => OnDeactivated();
            SmoothWheel.Attach(this);
        }

        public UIElement Body { get => (UIElement)_host.Content; set => _host.Content = value; }
        public IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

        // ---------------- abrir ----------------

        /// <summary>Aparece exatamente onde estava o painel do Utilo (pixels da tela), trocando de página.</summary>
        public void ShowInPlace(int x, int y, int w, int h)
        {
            _closing = false;
            _anchor = new POINT { X = x + w / 2, Y = y + h / 2 };
            double sc = Scale(_anchor);
            Width = w / sc;
            Height = h / sc;
            bool novo = Abrir();
            UpdateLayout();
            _tx = x; _ty = y;
            SetWindowPos(Handle, InsertAfter(), x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
            void Entrar()
            {
                _shownAt = DateTime.Now;
                PageIn(_host, 1);
                StartGuard();
            }
            if (novo) Revelar(Entrar); else { Tomar(); Entrar(); }
        }

        /// <summary>Sobe da barra de tarefas, no canto do relógio, com a altura pedida (DIPs).</summary>
        public void ShowSliding(double height)
        {
            _closing = false;
            GetCursorPos(out _anchor);
            double sc = Scale(_anchor);
            var wa = WorkArea();
            Height = Math.Max(320, Math.Min(height, wa.Height / sc - 2 * Vao));
            bool novo = Abrir();
            UpdateLayout();
            ComputeTarget();
            // sem a barra na faixa das "sempre por cima" não há como passar por trás dela: a janela aparece já no lugar
            int px = SemSombra.Barra(Handle) == IntPtr.Zero ? 0 : (int)Math.Round(Math.Min(Math.Max(ActualHeight * 0.4, 90), 260) * sc);
            int from = TaskbarOnTop() ? -px : px;
            // escondida, ela é desenhada no lugar final, inteira dentro da tela: o WPF não desenha o que fica para fora do monitor, e a parte de baixo
            // subia vazia, com o fundo só chegando no fim da animação
            SetWindowPos(Handle, InsertAfter(), _tx, _ty, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
            void Subir()
            {
                _shownAt = DateTime.Now;
                _animating = true;
                _slide.Start(Handle, InsertAfter(), _tx, _ty + from, _ty, Tokens.Abrir, true, () =>
                {
                    _animating = false;
                    if (_closing) return;
                    SetWindowPos(Handle, InsertAfter(), _tx, _ty, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
                    // o que mudou enquanto a parte de baixo estava fora do monitor
                    InvalidateRect(Handle, IntPtr.Zero, false);
                });
                StartGuard();
            }
            if (novo) Revelar(Subir, () => SetWindowPos(Handle, InsertAfter(), _tx, _ty + from, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE)); else { Tomar(); Subir(); }
        }

        /// <summary>
        /// Janela solta: aparece em (x, y) (pixels da tela; nulo ou fora dos monitores: no meio da área de trabalho) com a
        /// altura pedida.
        /// </summary>
        public void ShowSolta(double? x, double? y, double height)
        {
            _closing = false;
            if (WindowState == WindowState.Minimized) { WindowState = WindowState.Normal; BringToFront(); return; }
            GetCursorPos(out _anchor);
            Height = height;
            if (x is double px && y is double py)
            {
                // o monitor pode ter saído desde a última vez: precisa sobrar um pedaço do cabeçalho para arrastar
                var alvo = new POINT { X = (int)px + 80, Y = (int)py + 20 };
                var tela = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(alvo.X, alvo.Y)).WorkingArea;
                if (tela.Contains(alvo.X, alvo.Y)) _anchor = alvo; else x = null;
            }
            bool novo = Abrir();
            UpdateLayout();
            double sc = Scale(_anchor);
            var wa = WorkArea();
            int tx = x is double ax ? (int)ax : wa.Left + (int)((wa.Width - ActualWidth * sc) / 2);
            int ty = y is double ay && x != null ? (int)ay : wa.Top + (int)((wa.Height - ActualHeight * sc) / 2);
            SetWindowPos(Handle, Topmost ? InsertAfter() : IntPtr.Zero, tx, ty, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
            // a janela aparece já com a tela inteira desenhada, 10 px mais baixa, e sobe para o lugar. Um esmaecer aqui começava
            // depois do primeiro quadro: a tela piscava (inteira, vazia e inteira de novo)
            var sobe = new TranslateTransform(0, novo ? 10 : 0);
            _host.RenderTransform = sobe;
            void Entrar()
            {
                if (novo) sobe.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
            if (novo) Revelar(Entrar); else { Tomar(); Entrar(); }
        }

        /// <summary>O foco e o lugar na pilha das janelas: na abertura, sempre com ela ainda escondida.</summary>
        void Tomar() { Activate(); BringToFront(); }

        /// <summary>Canto da janela agora, em pixels da tela (nulo: escondida ou minimizada).</summary>
        public (int X, int Y)? Canto => IsVisible && WindowState == WindowState.Normal && GetWindowRect(Handle, out var r) ? (r.Left, r.Top) : null;

        /// <summary>
        /// Abre escondida (cloak) se ainda não estava na tela: o conteúdo volta ao estado inteiro (Preparar) e a janela
        /// só aparece em <see cref="Revelar"/>, com um quadro de verdade desenhado. Devolve se acabou de abrir.
        /// </summary>
        bool Abrir()
        {
            if (IsVisible && _cancelarRevelar == null) { SlideAnimator.Cloak(Handle, false); return false; }
            _cancelarRevelar?.Invoke(); _cancelarRevelar = null;
            Preparar();
            _shownAt = DateTime.Now;
            RenderKit.Esconder(Handle, true);
            // desceu atrás de uma barra fora da faixa das "sempre por cima" e saiu dela junto: volta, ainda escondida
            if (Topmost && (GetWindowLong(Handle, GWL_EXSTYLE) & 0x8) == 0) SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
            if (!IsVisible) { Left = -32000; Top = -32000; Show(); }
            return true;
        }

        /// <summary>Espera o primeiro quadro (refazendo a superfície se a área de trabalho trocou) e só então aparece.</summary>
        /// <param name="antes">O último ajuste de lugar antes de aparecer.</param>
        void Revelar(Action depois, Action antes = null)
        {
            // aberta pela setinha dos ocultos: a janelinha dela sai antes, senão fica por cima desta enquanto ela sobe
            bool ocultos = SlideAnimator.OverflowOpen();
            if (ocultos) Dispensar();
            // isolamento: só esta janela refaz a própria superfície (troca de área de trabalho ou falha dela mesma na
            // última abertura); as outras não são tocadas
            Fundo();
            bool refazer = _geracao != RenderKit.Geracao || _falhou;
            _geracao = RenderKit.Geracao;
            _falhou = false;
            _cancelarRevelar = RenderKit.Revelar(this, Handle, refazer, atrasou =>
            {
                _cancelarRevelar = null;
                _falhou = atrasou;
                if (!IsVisible) return;
                depois();
            }, Pronta == null && !ocultos ? null : () => Pronta?.Invoke() != false && !(ocultos && SlideAnimator.OverflowOpen()), () => { if (!IsVisible) return; Tomar(); antes?.Invoke(); });
        }

        /// <summary>Fecha a janelinha dos ocultos. Isso tira o foco do painel por um instante, e ele não desce por causa disso.</summary>
        void Dispensar()
        {
            Hold++; SlideAnimator.DismissOverflow();
            var volta = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            volta.Tick += (_, __) => { volta.Stop(); Hold--; if (IsVisible && !_closing && !_solta) { Activate(); SetForegroundWindow(Handle); } };
            volta.Start();
        }

        /// <summary>
        /// Antes de reaparecer: tira qualquer resto de animação (página fechada no meio da entrada) e deixa o
        /// conteúdo inteiro, visível e no lugar.
        /// </summary>
        void Preparar()
        {
            _host.BeginAnimation(OpacityProperty, null);
            _host.Opacity = 1;
            if (_host.RenderTransform is TranslateTransform t) { t.BeginAnimation(TranslateTransform.XProperty, null); t.BeginAnimation(TranslateTransform.YProperty, null); t.X = t.Y = 0; }
            _host.Visibility = Visibility.Visible;
            _host.IsHitTestVisible = true;
            if (Body is UIElement b) { b.BeginAnimation(OpacityProperty, null); b.Opacity = 1; b.Visibility = Visibility.Visible; b.IsHitTestVisible = true; }
            _host.Clip = null;
            // um elemento desta janela que ficou com o mouse preso (arrastar interrompido) prenderia todos os cliques
            SoltarMouse();
            _host.InvalidateMeasure();
        }

        void SoltarMouse()
        {
            if (Mouse.Captured is DependencyObject d && Window.GetWindow(d) == this) Mouse.Capture(null);
        }

        // ---------------- fechar ----------------

        /// <summary>Desce de volta para dentro da barra de tarefas.</summary>
        public void HidePanel()
        {
            if (!IsVisible || _closing) return;
            // ainda escondida, esperando o primeiro quadro: some direto (a entrada, chegando depois, prenderia o painel aberto)
            if (_cancelarRevelar != null) { HideNow(); return; }
            _closing = true;
            double sc = Scale(_anchor);
            int px = (int)Math.Round((ActualHeight + Vao) * sc);
            int startY = GetWindowRect(Handle, out var r) ? r.Top : _ty;
            _animating = true;
            _slide.Start(Handle, AtrasDaBarra(), _tx, startY, startY + (TaskbarOnTop() ? -px : px), Tokens.Fechar, false, () =>
            {
                _animating = false;
                if (_closing) HideNow();
            });
        }

        /// <summary>Some na hora (sem animação): para voltar à tela do Utilo ou colar no programa de trás.</summary>
        public void HideNow()
        {
            _cancelarRevelar?.Invoke(); _cancelarRevelar = null;
            SoltarMouse();
            _slide.Stop();
            _animating = false;
            _guard?.Stop();
            SlideAnimator.Cloak(Handle, true);
            Hide();
            _closing = false;
            Hidden?.Invoke();
        }

        void StartGuard()
        {
            if (_guard == null)
            {
                _guard = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                _guard.Tick += (s, e) =>
                {
                    if (!IsVisible) { _guard.Stop(); return; }
                    if (_closing || _animating || Fixo || Hold > 0 || (DateTime.Now - _shownAt).TotalMilliseconds < 700) return;
                    var fg = GetForegroundWindow();
                    if (fg != Handle && !OwnsWindow(fg)) HidePanel();
                };
            }
            _guard.Start();
        }

        // uma janelinha nossa (lista suspensa, escolher arquivo) na frente não conta como perder o foco
        bool OwnsWindow(IntPtr h)
        {
            if (Tolera?.Invoke(h) == true) return true;
            GetWindowThreadProcessId(h, out uint pid);
            return pid == (uint)Environment.ProcessId && GetWindow(h, 4 /*GW_OWNER*/) == Handle;
        }

        void OnDeactivated()
        {
            if (_solta || Fixo || Hold > 0 || _closing) return;
            if ((DateTime.Now - _shownAt).TotalMilliseconds < 350)
            {
                Dispatcher.BeginInvoke(new Action(() => { if (!_closing && IsVisible) { Activate(); SetForegroundWindow(Handle); } }), DispatcherPriority.Input);
                return;
            }
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var fg = GetForegroundWindow();
                if (Fixo || Hold > 0 || _closing || !IsVisible || fg == Handle || OwnsWindow(fg)) return;
                HidePanel();
            }), DispatcherPriority.Background);
        }

        // ---------------- troca de página: entra deslizando um pouco da direita ----------------

        public static void PageIn(UIElement page, int dir)
        {
            if (page == null) return;
            var tt = new TranslateTransform(28 * dir, 0);
            page.RenderTransform = tt;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(28 * dir, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }

        // ---------------- posição ----------------

        /// <summary>
        /// Descendo, sempre atrás da barra, mesmo que o Windows a tenha tirado da faixa das "sempre por cima" (uma gravação de tela, um programa
        /// que ocupa o monitor inteiro). Pedir "por cima de tudo" aqui fazia o painel passar na frente dela.
        /// </summary>
        IntPtr AtrasDaBarra()
        {
            var barra = SemSombra.Barra(Handle, true);
            return barra != IntPtr.Zero ? barra : new IntPtr(1 /*HWND_BOTTOM*/);
        }

        IntPtr InsertAfter()
        {
            // logo abaixo da barra, mas só se ela estiver "sempre por cima": quando o Windows a tira dessa faixa (jogo ou
            // vídeo em tela cheia), ficar abaixo dela tiraria o painel também, e o efeito de clima passaria por cima
            var barra = SemSombra.Barra(Handle);
            return barra != IntPtr.Zero ? barra : new IntPtr(-1);
        }

        System.Drawing.Rectangle WorkArea()
        {
            try { return System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(_anchor.X, _anchor.Y)).WorkingArea; }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return System.Windows.Forms.Screen.PrimaryScreen.WorkingArea; }
        }

        bool TaskbarOnTop()
        {
            try
            {
                var s = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(_anchor.X, _anchor.Y));
                return TaskbarEdge(s) == 'T';
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }

        void ComputeTarget()
        {
            var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(_anchor.X, _anchor.Y));
            var wa = screen.WorkingArea;
            var b = screen.Bounds;
            double sc = Scale(_anchor);
            int w = (int)Math.Round(ActualWidth * sc), hgt = (int)Math.Round(ActualHeight * sc), gap = (int)Math.Round(Vao * sc);
            int x = Centralizado ? wa.Left + (wa.Width - w) / 2 : wa.Right - gap - w;
            char edge = TaskbarEdge(screen);
            int y = edge == 'T' ? wa.Top + gap : wa.Bottom - gap - hgt;
            if (edge == 'L' && !Centralizado) x = wa.Left + gap;
            if (y < wa.Top) y = wa.Top;
            _tx = x; _ty = y;
        }

        /// <summary>
        /// Em que borda do monitor está a barra de tarefas ('T', 'B', 'L' ou 'R'), pela própria janela dela. Não dá para
        /// deduzir pela área de trabalho: outras barras (como a reserva da Moldura de tela) também tiram espaço das bordas.
        /// </summary>
        static char TaskbarEdge(System.Windows.Forms.Screen s)
        {
            var b = s.Bounds;
            foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            {
                IntPtr h = IntPtr.Zero;
                while ((h = FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero)
                {
                    if (!GetWindowRect(h, out var r)) continue;
                    int cx = (r.Left + r.Right) / 2, cy = (r.Top + r.Bottom) / 2;
                    if (cx < b.Left || cx >= b.Right || cy < b.Top || cy >= b.Bottom) continue;
                    if (r.Right - r.Left >= r.Bottom - r.Top) return cy < (b.Top + b.Bottom) / 2 ? 'T' : 'B';
                    return cx < (b.Left + b.Right) / 2 ? 'L' : 'R';
                }
            }
            return 'B';
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);

        public static double Scale(POINT pt)
        {
            try
            {
                var mon = MonitorFromPoint(pt, 2);
                if (GetDpiForMonitor(mon, 0, out uint dx, out _) == 0 && dx > 0) return dx / 96.0;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return 1.0;
        }

        // Traz para a frente de verdade: junta por um instante com quem está na frente para poder passar o foco.
        public void BringToFront()
        {
            var me = Handle;
            RenderKit.Frente(me);
            Activate();
            // ativar põe a janela por cima da barra de tarefas, e aí a sombra dela cairia sobre a barra: volta para baixo
            if (!_solta) SetWindowPos(me, InsertAfter(), 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
        }

        // ---------------- rolagem suave (igual à do Utilo) ----------------

        public static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null && d is not T) d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as T;
        }

        // ---------------- fundo, cantos e sombra ----------------

        void ApplyBackdrop(IntPtr h)
        {
            bool ok = false;
            try
            {
                int dark = Utilo.Addons.ThemeKit.Light ? 0 : 1; DwmSetWindowAttribute(h, 20, ref dark, 4);
                int cantos = _cantos; DwmSetWindowAttribute(h, 33, ref cantos, 4);
                if (Environment.OSVersion.Version.Build >= 22621)
                {
                    var src = HwndSource.FromHwnd(h);
                    if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                    var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                    DwmExtendFrameIntoClientArea(h, ref m);
                    int type = _mica ? Tokens.BackdropMica : Tokens.Backdrop;
                    ok = DwmSetWindowAttribute(h, 38, ref type, 4) == 0;
                }
            }
            catch (Exception ex) { Shell.Log("backdrop: " + ex.Message); }
            // a sombra vem do arredondamento (Tokens.Cantos): o pequeno, dos menus do sistema, some antes de chegar à barra
            // de tarefas; o grande (só na janela com Mica) desenha uma de ~70 px, que passa por trás da barra porque o painel fica
            // abaixo dela. O estilo da janela não muda isso.
            int style = GetWindowLong(h, -16);
            style &= ~(0x00080000 | 0x00020000 | 0x00010000 | 0x00C00000 | 0x00040000);
            // solta: com menu do sistema e minimizar (o clique no botão da barra minimiza e restaura) e sem WS_POPUP, que
            // estoura uma conta do WindowChrome do WPF ao minimizar
            style |= _solta ? 0x00080000 | 0x00020000 : unchecked((int)0x80000000);
            if (_mica)
            {
                // o Windows só pinta o Mica de verdade em janela com WS_CAPTION (sem ele fica um cinza chapado #202020). A
                // barra de título não existe: o WindowChrome estica o conteúdo até a borda, e sem o menu do sistema o
                // Windows não desenha os botões dele por baixo do conteúdo
                style = (style | 0x00C00000) & ~0x00080000;
                HwndSource.FromHwnd(h)?.AddHook(SempreAtiva);
                // com WS_CAPTION e a moldura esticada, o Windows também escreve o título da janela (preto) e o ícone no canto de
                // cima, por trás do nosso cabeçalho translúcido
                var opcoes = new WTA_OPTIONS { Flags = 0x3 /*WTNCA_NODRAWCAPTION | WTNCA_NODRAWICON*/, Mask = 0x3 };
                SetWindowThemeAttribute(h, 1 /*WTA_NONCLIENT*/, ref opcoes, Marshal.SizeOf<WTA_OPTIONS>());
            }
            SetWindowLong(h, -16, style);
            SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
            _acrilico = ok;
            Fundo();
        }

        // ---------------- sem a moldura do Windows ----------------

        /// <summary>O canto das janelas do Windows 11.</summary>
        const double Raio = 8;

        /// <summary>O fundo de uma janela sem moldura (nulo: ainda não está pronto, ou não há; vale a cor sólida).</summary>
        protected virtual Brush Material => null;
        /// <summary>O material chegou ou mudou.</summary>
        protected void MudouMaterial() => Fundo();

        void SemAMoldura(IntPtr h)
        {
            if (HwndSource.FromHwnd(h) is { } src)
            {
                if (src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                src.AddHook((IntPtr j, int msg, IntPtr w, IntPtr l, ref bool tratada) => { if (msg == 0x031E /*WM_DWMCOMPOSITIONCHANGED*/) PorPixel(j); return IntPtr.Zero; });
                if (_solta) src.AddHook(SemBarraDeTitulo);
            }
            PorPixel(h);
            // sem título nem borda não há moldura, e sem moldura não há sombra. A solta tem menu do sistema e minimizar (o clique no botão da barra);
            // o WS_CAPTION, que o DWM exige para animar, só existe enquanto ela minimiza e volta (Legenda)
            int style = GetWindowLong(h, -16) & ~(0x00080000 | 0x00020000 | 0x00010000 | 0x00C00000 | 0x00040000) | unchecked((int)0x80000000);
            if (_solta) style |= 0x00080000 | 0x00020000;
            SetWindowLong(h, -16, style);
            SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
            Fundo();
        }

        DispatcherTimer _semLegenda;

        /// <summary>
        /// O DWM só anima o minimizar e o restaurar de quem tem WS_CAPTION. Parada na tela com esse estilo, a janela ganha a moldura cinza do
        /// Windows 7: a DefWindowProc a pinta por cima do conteúdo, com os botões antigos, em vários avisos (mouse, foco, uma janela de abrir
        /// arquivo). Então ele entra logo antes de minimizar e sai quando a animação da volta termina.
        /// </summary>
        void Legenda(IntPtr h, bool sim)
        {
            _semLegenda?.Stop();
            int s = GetWindowLong(h, -16), novo = sim ? s | 0x00C00000 : s & ~0x00C00000;
            if (novo == s) return;
            SetWindowLong(h, -16, novo);
            SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
        }

        /// <summary>Minimiza com a animação do Windows. Numa janela sem moldura, mudar só o WindowState a faria sumir num quadro.</summary>
        public void Minimizar()
        {
            if (_semMoldura && _solta) Legenda(Handle, true);
            WindowState = WindowState.Minimized;
        }

        /// <summary>A janela solta sem moldura: a tela é a janela inteira, e o Windows não pinta nem reconhece título, borda ou botões dele.</summary>
        IntPtr SemBarraDeTitulo(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool tratada)
        {
            switch (msg)
            {
                // o clique no botão da barra de tarefas e o menu dela
                case 0x0112 /*WM_SYSCOMMAND*/ when (w.ToInt64() & 0xFFF0) is 0xF020 /*SC_MINIMIZE*/ or 0xF120 /*SC_RESTORE*/: Legenda(h, true); break;
                case 0x0005 /*WM_SIZE*/ when w == IntPtr.Zero && (GetWindowLong(h, -16) & 0x00C00000) != 0:
                    if (_semLegenda == null) { _semLegenda = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; _semLegenda.Tick += (_, __) => { _semLegenda.Stop(); var j = new WindowInteropHelper(this).Handle; if (j != IntPtr.Zero && !IsIconic(j)) Legenda(j, false); }; }
                    _semLegenda.Stop(); _semLegenda.Start(); break;
                case 0x0084 /*WM_NCHITTEST*/: tratada = true; return new IntPtr(1 /*HTCLIENT*/);      // nunca os botões do Windows: passar o mouse neles os desenharia
                case 0x0083 /*WM_NCCALCSIZE*/ when w != IntPtr.Zero && !IsIconic(h): tratada = true; break;
                case 0x0085 /*WM_NCPAINT*/ or 0x00AE /*WM_NCUAHDRAWCAPTION*/ or 0x00AF /*WM_NCUAHDRAWFRAME*/: tratada = true; break;
                case 0x0086 /*WM_NCACTIVATE*/: tratada = true; return new IntPtr(1);      // aceita a troca de foco sem deixar repintar nada
            }
            return IntPtr.Zero;
        }

        /// <summary>A transparência do WPF passa a valer na tela, sem desfoque nenhum (região vazia) e sem o preço de uma janela em camadas.</summary>
        static void PorPixel(IntPtr h)
        {
            var nada = CreateRectRgn(0, 0, -1, -1);
            try { var b = new BLURBEHIND { Flags = 3 /*ENABLE | BLURREGION*/, Enable = 1, Region = nada }; DwmEnableBlurBehindWindow(h, ref b); }
            finally { DeleteObject(nada); }
        }

        /// <summary>Desenhada pelo processador a janela não tem transparência: os cantos saem de um recorte, como nas listas.</summary>
        void RecortarSemPlaca()
        {
            var h = new WindowInteropHelper(this).Handle; if (h == IntPtr.Zero || RenderKit.Modo == RenderMode.Default) return;
            SemSombra.Recortar(h, ActualWidth, ActualHeight, Raio, VisualTreeHelper.GetDpi(this).DpiScaleX);
        }

        bool _acrilico;

        // o Mica vira cinza chapado quando a janela perde o foco: um painel fixado ou solto continua com o tom de ativo
        static IntPtr SempreAtiva(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool tratada)
        {
            if (msg != 0x0086 /*WM_NCACTIVATE*/) return IntPtr.Zero;
            tratada = true;
            return DefWindowProc(h, msg, new IntPtr(1), new IntPtr(-1) /*sem redesenhar a moldura antiga*/);
        }

        /// <summary>O tema trocou com a janela viva: moldura, Mica e fundo de reserva no tema novo.</summary>
        public void Retemar()
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            int dark = ThemeKit.Light ? 0 : 1; DwmSetWindowAttribute(h, 20, ref dark, 4);
            Fundo();
            // o Windows só repinta o material quando a janela muda de tamanho
            if (IsVisible && WindowState == WindowState.Normal) RenderKit.RefazerSuperficie(h);
        }

        // pelo processador o WPF não desenha transparência sobre o acrílico: aí o fundo é o sólido (com o conteúdo por cima)
        // só mexe quando muda: no tema claro o Utilo já converteu esta cor, e pintar de novo a cada abertura a escureceria
        Color? _corFundo;
        /// <summary>O fundo sem acrílico de uma janela que cuida do próprio tema (nulo: o do Utilo, que ele converte).</summary>
        protected virtual Color? SolidaPropria => null;
        void Fundo()
        {
            if (_semMoldura)
            {
                _risco.BorderBrush = Tokens.Pincel(ThemeKit.Light ? Color.FromArgb(0x2B, 0, 0, 0) : Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
                _surface.Background = Material ?? Tokens.Pincel(SolidaPropria ?? Tokens.SuperficieSolida);
                RecortarSemPlaca(); return;
            }
            var c = _acrilico && RenderKit.Modo == System.Windows.Interop.RenderMode.Default ? (_mica ? Colors.Transparent : Tokens.Superficie) : SolidaPropria ?? Tokens.SuperficieSolida;
            if (_corFundo == c) return;
            _corFundo = c;
            _surface.Background = Tokens.Pincel(c);
        }

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int Left, Right, Top, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct WTA_OPTIONS { public uint Flags, Mask; }
        [StructLayout(LayoutKind.Sequential)] struct BLURBEHIND { public uint Flags; public int Enable; public IntPtr Region; public int Maximizado; }
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] static extern IntPtr DefWindowProc(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr h, IntPtr r, bool apaga);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint x, out uint y);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("uxtheme.dll")] static extern int SetWindowThemeAttribute(IntPtr h, int tipo, ref WTA_OPTIONS o, int tamanho);
        [DllImport("dwmapi.dll")] static extern int DwmEnableBlurBehindWindow(IntPtr h, ref BLURBEHIND b);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    }
}
