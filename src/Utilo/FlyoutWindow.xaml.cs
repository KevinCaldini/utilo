using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo
{
    /// <summary>Scan: botão direito > Quem está usando?  Attached: junto do aviso "Arquivo em Uso".</summary>
    public enum FlyoutMode { Scan, Attached }

    public partial class FlyoutWindow : Window
    {
        public event Action Finished;
        public DateTime LastHidden { get; private set; } = DateTime.MinValue;
        const double Gap = 12;          // distância da barra de tarefas, como no Windows 11

        readonly FlyoutMode _mode;
        FlyoutVM VM => (FlyoutVM)DataContext;
        public List<string> Paths { get; private set; } = new();

        public FlyoutWindow(FlyoutVM vm, FlyoutMode mode)
        {
            InitializeComponent();
            _mode = mode;
            vm.Attached = mode == FlyoutMode.Attached;
            vm.Page = "main";
            DataContext = vm;
            if (mode == FlyoutMode.Attached) ShowActivated = false;
            Deactivated += (s, e) => OnDeactivated();
            Utilo.Addons.SmoothWheel.Attach(this);
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) HideFlyout();
                else if (e.Key == Key.F5 && VM.Page == "main") OnRefresh(null, null);
            };
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW);
                ApplyBackdrop(h);
                Utilo.Addons.SemSombra.Painel(this, DWMWCP_ROUNDSMALL);
            };
            SizeChanged += (s, e) => { if (IsVisible && !_animating) { ComputeTarget(); MoveTo(_ty); } };
            if (App.IsElevated) Title = "Utilo (administrador)";
        }

        // enquanto > 0 o painel não fecha ao perder o foco (janela do UAC...)
        int _hold;

        // ---------------- abrir / fechar ----------------
        // Igual ao Vitals: a janela inteira desliza (o fundo acrílico vai junto),
        // começando por baixo da barra de tarefas, como o painel de configurações rápidas.

        Native.POINT _anchor;
        int _tx, _ty;          // posição final (pixels)
        int _animGen;          // cada animação nova invalida a anterior
        bool _animating, _closing;
        DateTime _shownAt;
        IntPtr _dialog;        // aviso "Arquivo em Uso" do Windows (modo Attached)
        System.Windows.Threading.DispatcherTimer _follow;

        public bool IsOpen => IsVisible && !_closing;

        void Trace(string what) => Log.Write($"painel {_mode}: {what} (visível={IsVisible}, fechando={_closing}, animando={_animating}, foco={(IsActive ? "sim" : "não")})");
        static string Caller() { try { return new StackTrace(2, false).GetFrame(0)?.GetMethod()?.Name ?? "?"; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return "?"; } }

        public void ShowFlyout() => ShowFlyout(false);

        /// <summary>instant: volta de uma tela de complemento, no mesmo lugar e sem subir da barra.</summary>
        public void ShowFlyout(bool instant)
        {
            Trace("abrir, chamado por " + Caller());
            if (instant && IsVisible && !_closing) return;
            if (_mode == FlyoutMode.Attached)
            {
                if (GetWindowRect(_dialog, out var r)) _anchor = new Native.POINT { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 };
            }
            else Native.GetCursorPos(out _anchor);
            bool wasVisible = IsVisible && !_closing;
            try
            {
                var scr = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(_anchor.X, _anchor.Y));
                double sc = Native.GetMonitorScale(_anchor);
                // no máximo 2/3 da tela; o resto rola
                MaxHeight = Math.Min(scr.Bounds.Height * 0.72, scr.WorkingArea.Height - 2 * Gap * sc) / sc;
                // mais alto e retangular, mesmo com pouco conteúdo (sem passar do máximo em telas pequenas)
                MinHeight = Math.Min(620, MaxHeight);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _closing = false;
            _shownAt = DateTime.Now;
            if (!IsVisible)
            {
                Left = -32000; Top = -32000;
                Show();
            }
            Utilo.Addons.SlideAnimator.Cloak(new WindowInteropHelper(this).Handle, false);
            UpdateLayout();
            double scale = Native.GetMonitorScale(_anchor);
            int from;
            if (_mode == FlyoutMode.Attached) from = (int)Math.Round(14 * scale);
            else
            {
                int px = (int)Math.Round(Math.Min(Math.Max(ActualHeight * 0.4, 90), 260) * scale);
                from = TaskbarOnTop() ? -px : px;
            }
            if (!wasVisible) { ComputeTarget(); MoveTo(_ty + from); }
            if (_mode != FlyoutMode.Attached)
            {
                Activate();
                Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
                Focus();
            }
            if (!wasVisible && instant)
            {
                ++_animGen; _slide.Stop(); _animating = false;
                ComputeTarget(); MoveTo(_ty);
                PageIn(Root);
            }
            else if (!wasVisible) StartSlide(true, from, 0, _mode == FlyoutMode.Attached ? 180 : 230);
            if (_mode != FlyoutMode.Attached) StartGuard();
        }

        // trava de segurança: se o painel ficou aberto sem foco (trocou de janela bem na hora de abrir), fecha
        System.Windows.Threading.DispatcherTimer _guard;
        void StartGuard()
        {
            if (_guard == null)
            {
                _guard = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                _guard.Tick += (s, e) =>
                {
                    if (!IsVisible) { _guard.Stop(); return; }
                    if (_closing || _animating || _hold > 0 || (DateTime.Now - _shownAt).TotalMilliseconds < 700) return;
                    if (GetForegroundWindow() != new WindowInteropHelper(this).Handle) { Trace("sem foco: fechando pela trava"); HideFlyout(); }
                };
            }
            _guard.Start();
        }

        void OnDeactivated()
        {
            Trace($"perdeu o foco {(DateTime.Now - _shownAt).TotalMilliseconds:0} ms depois de abrir; na frente agora: {Utilo.Addons.Shell.ClassOf(GetForegroundWindow())}");
            if (_mode == FlyoutMode.Attached || _hold > 0 || _closing) return;
            // Logo depois de abrir, o Windows às vezes tira o foco por um instante
            // (o clique na bandeja). Nesse caso pega o foco de volta em vez de fechar.
            if ((DateTime.Now - _shownAt).TotalMilliseconds < 350)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_closing || !IsVisible) return;
                    Activate();
                    Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
                }), System.Windows.Threading.DispatcherPriority.Input);
                return;
            }
            HideFlyout();
        }

        public void HideFlyout()
        {
            Trace("fechar, chamado por " + Caller());
            if (!IsVisible || _closing) return;
            _closing = true;
            LastHidden = DateTime.Now;
            _cts?.Cancel();
            _follow?.Stop();
            if (_mode == FlyoutMode.Attached) { FinishHide(); return; }
            double scale = Native.GetMonitorScale(_anchor);
            // fecha descendo o painel inteiro para trás da barra (com a altura de agora, lista aberta ou não)
            int px = (int)Math.Round((ActualHeight + Gap) * scale);
            StartSlide(false, 0, TaskbarOnTop() ? -px : px, 190);
        }

        // volta da tela de um complemento: o conteúdo entra deslizando um pouco da esquerda
        static void PageIn(UIElement page)
        {
            var tt = new TranslateTransform(-28, 0);
            page.RenderTransform = tt;
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-28, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }

        /// <summary>Some na hora (abriu a tela de um complemento no lugar).</summary>
        public void HideNow()
        {
            if (!IsVisible) return;
            _closing = true;
            LastHidden = DateTime.Now;
            FinishHide();
        }

        void FinishHide()
        {
            ++_animGen;
            _slide.Stop();
            _animating = false;
            Utilo.Addons.SlideAnimator.Cloak(new WindowInteropHelper(this).Handle, true);
            Hide();
            Trace("escondido");
            _closing = false;
            _dialog = IntPtr.Zero;
            Finished?.Invoke();
        }

        readonly Utilo.Addons.SlideAnimator _slide = new();

        void StartSlide(bool opening, int fromOffset, int toOffset, double ms)
        {
            ++_animGen;
            _animating = true;
            ComputeTarget();
            var h = new WindowInteropHelper(this).Handle;
            int startY = opening ? _ty + fromOffset : CurrentY(h);
            Trace($"animação {(opening ? "abrir" : "fechar")} de {startY} até {_ty + toOffset}");
            _slide.Start(h, InsertAfter(!opening), _tx, startY, _ty + toOffset, ms, opening, () =>
            {
                _animating = false;
                Trace($"animação {(opening ? "abrir" : "fechar")} terminou");
                if (opening) { if (!_closing) { ComputeTarget(); MoveTo(_ty); KeepAboveOverflow(); } }
                else if (_closing) FinishHide();
            });
        }

        // Na frente de tudo, mas logo abaixo da barra de tarefas: assim o painel "sai" de dentro dela.
        IntPtr InsertAfter(bool descendo = false)
        {
            if (_mode == FlyoutMode.Attached) return Native.HWND_TOPMOST;
            // só abaixo da barra se ela estiver "sempre por cima" (senão o painel sairia da faixa de cima)
            var tray = FindWindow("Shell_TrayWnd", null);
            if (tray != IntPtr.Zero && (Native.GetWindowLong(tray, -20) & 0x8) != 0) return tray;
            // descendo, é atrás dela de qualquer jeito: "na frente de tudo" faria o painel passar por cima da barra
            return !descendo ? Native.HWND_TOPMOST : tray != IntPtr.Zero ? tray : new IntPtr(1 /*HWND_BOTTOM*/);
        }

        // Aberto pela setinha dos ocultos: a janelinha dela ainda some devagar e voltaria por cima do painel.
        // Depois que o painel já subiu (não encosta mais na barra), fica por cima dela até ela sumir.
        void KeepAboveOverflow()
        {
            if (!Utilo.Addons.SlideAnimator.OverflowOpen()) return;
            var h = new WindowInteropHelper(this).Handle;
            var started = DateTime.Now;
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            t.Tick += (s, e) =>
            {
                bool open = Utilo.Addons.SlideAnimator.OverflowOpen();
                if (!IsVisible || _closing || _animating || !open || (DateTime.Now - started).TotalMilliseconds > 5000)
                {
                    t.Stop();
                    if (IsVisible && !_closing && !_animating) MoveTo(_ty); // volta para logo abaixo da barra
                    return;
                }
                MoveTo(_ty); // logo abaixo da barra (a sombra não escurece a barra), mas acima da janelinha que está sumindo
            };
            // fechar a janelinha pode tirar o foco do painel por um instante: não fecha por isso e pega o foco de volta
            _hold++;
            Utilo.Addons.SlideAnimator.DismissOverflow();
            var back = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            back.Tick += (s2, e2) =>
            {
                back.Stop();
                _hold--;
                if (IsVisible && !_closing) { Activate(); Native.SetForegroundWindow(h); }
            };
            back.Start();
            t.Start();
        }

        static int CurrentY(IntPtr h) => GetWindowRect(h, out var r) ? r.Top : 0;

        void MoveTo(int y)
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowPos(h, InsertAfter(), _tx, y, 0, 0, Native.SWP_NOSIZE | SWP_NOACTIVATE);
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

        bool TaskbarOnTop()
        {
            try
            {
                var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(_anchor.X, _anchor.Y));
                return TaskbarEdge(screen) == 'T';
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }

        void ComputeTarget()
        {
            var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(_anchor.X, _anchor.Y));
            var wa = screen.WorkingArea;
            var b = screen.Bounds;
            double scale = Native.GetMonitorScale(_anchor);
            int w = (int)Math.Round(ActualWidth * scale);
            int hgt = (int)Math.Round(ActualHeight * scale);
            int gap = (int)Math.Round(Gap * scale);

            if (_mode == FlyoutMode.Attached && GetWindowRect(_dialog, out var d))
            {
                // do lado direito do aviso; se não couber, do lado esquerdo; senão, embaixo
                int g = (int)Math.Round(8 * scale);
                int ax, ay = d.Top;
                if (d.Right + g + w <= wa.Right) ax = d.Right + g;
                else if (d.Left - g - w >= wa.Left) ax = d.Left - g - w;
                else { ax = Math.Max(wa.Left, Math.Min(d.Left, wa.Right - w)); ay = d.Bottom + g; }
                if (ay + hgt > wa.Bottom) ay = wa.Bottom - hgt;
                if (ay < wa.Top) ay = wa.Top;
                _tx = ax; _ty = ay;
                return;
            }

            int x = wa.Right - gap - w;
            int y;
            char edge = TaskbarEdge(screen);
            if (edge == 'T') y = wa.Top + gap;              // barra em cima
            else y = wa.Bottom - gap - hgt;                 // barra embaixo (padrão)
            if (edge == 'L' && _anchor.X < wa.Left + w) x = wa.Left + gap; // barra na esquerda
            if (y < wa.Top) y = wa.Top;
            _tx = x; _ty = y;
        }

        // ---------------- junto do aviso "Arquivo em Uso" ----------------

        public IntPtr Dialog => _dialog;

        public void AttachTo(IntPtr dialog, List<string> paths)
        {
            _dialog = dialog;
            StartScan(paths);
            ShowFlyout();
            if (_follow == null)
            {
                _follow = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
                _follow.Tick += (s, e) =>
                {
                    if (_dialog == IntPtr.Zero || !IsWindow(_dialog) || !Native.IsWindowVisible(_dialog)) { HideFlyout(); return; }
                    if (_animating) return;
                    int ox = _tx, oy = _ty;
                    ComputeTarget();
                    if (ox != _tx || oy != _ty) MoveTo(_ty);
                };
            }
            _follow.Start();
        }

        void OnRetryDialog(object sender, RoutedEventArgs e) => RetryAndClose();

        void RetryAndClose()
        {
            var d = _dialog;
            HideFlyout();
            FileInUseWatcher.PressRetry(d);
        }

        // ---------------- rolagem suave ----------------

        static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null && d is not T) d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as T;
        }

        // ---------------- fundo acrílico (igual ao painel do Windows 11 e ao Vitals) ----------------

        void ApplyBackdrop(IntPtr h)
        {
            bool ok = false;
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(h, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                int round = DWMWCP_ROUNDSMALL;   // canto pequeno = sombra quase nula, que não chega à barra de tarefas (CLAUDE.md)
                DwmSetWindowAttribute(h, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
                if (Environment.OSVersion.Version.Build >= 22621)
                {
                    var src = HwndSource.FromHwnd(h);
                    if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                    var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                    DwmExtendFrameIntoClientArea(h, ref m);
                    int type = DWMSBT_TRANSIENTWINDOW;
                    ok = DwmSetWindowAttribute(h, DWMWA_SYSTEMBACKDROP_TYPE, ref type, sizeof(int)) == 0;
                }
            }
            catch (Exception ex) { Log.Write("backdrop: " + ex.Message); }
            // Sem botões de janela (o "X" que o Windows desenharia no canto).
            int style = Native.GetWindowLong(h, GWL_STYLE);
            Native.SetWindowLong(h, GWL_STYLE, (style & ~(WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | 0x00C00000 | 0x00040000)) | unchecked((int)0x80000000)); // popup: sombra leve como a dos painéis do Windows
            // Tom escuro forte por cima do acrílico: só um toque leve da cor do papel de parede passa.
            Surface.Background = ok
                ? new SolidColorBrush(Color.FromArgb(0xD6, 0x24, 0x24, 0x24))
                : new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
        }

        const int GWL_STYLE = -16, WS_SYSMENU = 0x00080000, WS_MINIMIZEBOX = 0x00020000, WS_MAXIMIZEBOX = 0x00010000;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_SYSTEMBACKDROP_TYPE = 38;
        const int DWMWCP_ROUNDSMALL = 3, DWMSBT_TRANSIENTWINDOW = 3;
        const uint SWP_NOACTIVATE = 0x0010, SWP_ASYNCWINDOWPOS = 0x4000;
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int Left, Right, Top, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);

        // ---------------- procurar ----------------

        CancellationTokenSource _cts;

        public void StartScan(List<string> paths)
        {
            Paths = paths;
            if (paths.Count == 1)
            {
                var p = paths[0];
                var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(p));
                VM.Title = string.IsNullOrEmpty(name) ? p : name;
                VM.Subtitle = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(p)) ?? p;
            }
            else
            {
                VM.Title = $"{paths.Count} itens";
                VM.Subtitle = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(paths[0])) ?? "";
            }
            VM.Page = "main";
            VM.Items.Clear();
            VM.State = "scanning";
            VM.Changed();
            AnimateScanBar(true);
            _ = Scan(false);
        }

        async Task Scan(bool quiet)
        {
            _cts?.Cancel();
            var cts = _cts = new CancellationTokenSource();
            var paths = Paths.ToList();
            ScanResult res;
            try { res = await Task.Run(() => Locker.Scan(paths, cts.Token)); }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Log.Write("scan: " + ex); res = new ScanResult { Error = ex.Message }; }
            if (cts.IsCancellationRequested) return;
            AnimateScanBar(false);

            if (!paths.Any(p => File.Exists(p) || Directory.Exists(p)))
            {
                VM.ErrorText = "O arquivo ou a pasta não existe mais.";
                VM.State = "error";
            }
            else if (res.Error != null && res.Items.Count == 0)
            {
                VM.ErrorText = "O Windows não respondeu (" + res.Error + "). Tente de novo.";
                VM.State = "error";
            }
            else
            {
                // mantém o estado de quem ainda está fechando
                var old = VM.Items.ToDictionary(i => (i.Info.Pid, i.Info.StartTime));
                VM.Items.Clear();
                foreach (var info in res.Items)
                {
                    var vm = new LockVM(info);
                    if (old.TryGetValue((info.Pid, info.StartTime), out var prev) && (prev.State == ItemState.Closing || prev.State == ItemState.Stuck || prev.State == ItemState.Failed))
                        vm = prev;
                    VM.Items.Add(vm);
                }
                VM.Notice = res.Truncated ? $"Pasta muito grande: verifiquei os primeiros {Locker.MaxFiles:N0} arquivos." : null;
                VM.State = res.Items.Count == 0 ? "free" : "list";
            }
            VM.Changed();
        }

        void AnimateScanBar(bool on)
        {
            if (!on) { ScanX.BeginAnimation(TranslateTransform.XProperty, null); return; }
            var a = new DoubleAnimation(-90, 380, TimeSpan.FromMilliseconds(1100)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            ScanX.BeginAnimation(TranslateTransform.XProperty, a);
        }

        void OnRefresh(object sender, RoutedEventArgs e)
        {
            if (Paths.Count == 0) return;
            VM.State = "scanning";
            AnimateScanBar(true);
            _ = Scan(false);
        }

        // ---------------- fechar programas ----------------

        async void OnAction(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not LockVM it) return;
            await Act(it);
            VM.Changed();
            await Task.Delay(500);
            await Scan(true);
            AfterClose();
        }

        // Junto do aviso do Windows: se ficou livre, já aperta "Tentar Novamente" e some.
        void AfterClose()
        {
            if (_mode == FlyoutMode.Attached && VM.State == "free" && IsOpen) RetryAndClose();
        }

        async void OnCloseAll(object sender, RoutedEventArgs e)
        {
            var list = VM.Items.Where(i => i.CanAct && i.State != ItemState.Done && i.State != ItemState.Closing).ToList();
            // primeiro os que não pedem permissão, depois os que pedem (um de cada vez)
            await Task.WhenAll(list.Where(i => i.Info.Kind != LockKind.Service).Select(Act));
            foreach (var s in list.Where(i => i.Info.Kind == LockKind.Service)) await Act(s);
            VM.Changed();
            await Task.Delay(500);
            await Scan(true);
            AfterClose();
        }

        void OnShowApp(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is LockVM it) Locker.BringToFront(it.Info);
        }

        async Task Act(LockVM it)
        {
            var i = it.Info;
            switch (i.Kind)
            {
                case LockKind.System: return;

                case LockKind.Service:
                    it.State = ItemState.Closing;
                    int rc = await RunElevated("sc.exe", "stop \"" + i.Service + "\"", hidden: true);
                    if (rc == -1) { it.Error = "Cancelado."; it.State = ItemState.Failed; }
                    else if (rc != 0 && rc != 1062) { it.Error = "Não consegui parar o serviço."; it.State = ItemState.Failed; }
                    else it.State = ItemState.Done;
                    return;

                case LockKind.Explorer:
                    it.State = ItemState.Closing;
                    await RestartExplorer(i);
                    it.State = ItemState.Done;
                    return;
            }

            // programas comuns: primeiro pede para fechar como no X; se não fechar, oferece "Forçar"
            if (it.State != ItemState.Stuck && i.Kind == LockKind.App && Locker.AskToClose(i))
            {
                it.State = ItemState.Closing;
                for (int t = 0; t < 30; t++)
                {
                    await Task.Delay(200);
                    if (!Locker.IsAlive(i)) { it.State = ItemState.Done; return; }
                }
                it.State = ItemState.Stuck;
                return;
            }

            it.State = ItemState.Closing;
            var r = await Task.Run(() => Locker.Kill(i.Pid, i.StartTime));
            if (r == Locker.KillResult.Denied)
            {
                if (App.IsElevated) { it.Error = "O Windows não deixou fechar este programa."; it.State = ItemState.Failed; return; }
                int code = await RunElevated(Environment.ProcessPath, $"--kill {i.Pid} {i.StartTime}", hidden: false);
                if (code == 0) { it.State = ItemState.Done; return; }
                it.Error = code == -1 ? "Cancelado. Precisa da permissão de administrador." : "O Windows não deixou fechar este programa.";
                it.State = ItemState.Failed;
                return;
            }
            it.State = ItemState.Done;
        }

        /// <summary>Roda um comando como administrador (abre a janela do UAC). -1 = a pessoa recusou.</summary>
        async Task<int> RunElevated(string exe, string args, bool hidden)
        {
            _hold++;
            try
            {
                var psi = new ProcessStartInfo(exe, args) { UseShellExecute = true, WindowStyle = hidden ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal };
                if (!App.IsElevated) psi.Verb = "runas";
                Process p;
                try { p = Process.Start(psi); }
                catch (Win32Exception) { return -1; }
                if (p == null) return -1;
                using (p)
                {
                    await Task.Run(() => p.WaitForExit(20000));
                    return p.HasExited ? p.ExitCode : 1;
                }
            }
            finally
            {
                _hold--;
                if (IsVisible && !_closing) { Activate(); Native.SetForegroundWindow(new WindowInteropHelper(this).Handle); }
            }
        }

        async Task RestartExplorer(LockInfo i)
        {
            _hold++;
            try
            {
                await Task.Run(() => Locker.Kill(i.Pid, i.StartTime));
                // o Windows costuma abrir o Explorer sozinho; se não abrir, abre aqui
                for (int t = 0; t < 15; t++)
                {
                    await Task.Delay(200);
                    if (Process.GetProcessesByName("explorer").Length > 0) break;
                }
                if (Process.GetProcessesByName("explorer").Length == 0)
                    try { Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true }); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                await Task.Delay(1200);
            }
            finally
            {
                _hold--;
                if (IsVisible && !_closing) { Activate(); Native.SetForegroundWindow(new WindowInteropHelper(this).Handle); }
            }
        }

        void OnElevate(object sender, RoutedEventArgs e)
        {
            if (Paths.Count == 0) return;
            _hold++;
            try
            {
                var args = "--fresh " + string.Join(" ", Paths.Select(Quote));
                Process.Start(new ProcessStartInfo(Environment.ProcessPath, args) { UseShellExecute = true, Verb = "runas" });
                _hold--;
                HideFlyout();
            }
            catch (Win32Exception) { _hold--; Activate(); }
        }

        static string Quote(string p) => "\"" + (p.EndsWith("\\") ? p + "\\" : p) + "\"";

        void OnTaskManager(object sender, RoutedEventArgs e)
        {
            HideFlyout();
            try { Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

    }
}
