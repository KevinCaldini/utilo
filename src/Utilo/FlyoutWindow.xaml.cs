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
    /// <summary>Scan: botão direito > Quem está usando?  Home: tela do ícone da bandeja.  Attached: junto do aviso "Arquivo em Uso".</summary>
    public enum FlyoutMode { Scan, Home, Attached }

    public partial class FlyoutWindow : Window
    {
        public event Action Finished;
        public event Action SettingsChanged;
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
            vm.Page = mode == FlyoutMode.Home ? "home" : "main";
            DataContext = vm;
            if (mode == FlyoutMode.Attached) ShowActivated = false;
            Deactivated += (s, e) => OnDeactivated();
            PreviewMouseWheel += OnSmoothWheel;
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { if (VM.Page == "notes") OnBack(null, null); else HideFlyout(); }
                else if (e.Key == Key.F5 && VM.Page == "main") OnRefresh(null, null);
            };
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW);
                ApplyBackdrop(h);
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
        static string Caller() { try { return new StackTrace(2, false).GetFrame(0)?.GetMethod()?.Name ?? "?"; } catch { return "?"; } }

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
            if (_mode == FlyoutMode.Home && !wasVisible) { VM.Page = "home"; LoadHome(); }
            try
            {
                var scr = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(_anchor.X, _anchor.Y));
                double sc = Native.GetMonitorScale(_anchor);
                // no máximo 2/3 da tela; o resto rola
                MaxHeight = Math.Min(scr.Bounds.Height * 2.0 / 3.0, scr.WorkingArea.Height - 2 * Gap * sc) / sc;
            }
            catch { }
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
            _demo?.HideNow();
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
            _demo?.HideNow();
            ++_animGen;
            _slide.Stop();
            _animating = false;
            Utilo.Addons.SlideAnimator.Cloak(new WindowInteropHelper(this).Handle, true);
            Hide();
            Trace("escondido");
            _closing = false;
            if (_mode == FlyoutMode.Home) VM.Page = "home";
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
            _slide.Start(h, InsertAfter(), _tx, startY, _ty + toOffset, ms, opening, () =>
            {
                _animating = false;
                Trace($"animação {(opening ? "abrir" : "fechar")} terminou");
                if (opening) { if (!_closing) { ComputeTarget(); MoveTo(_ty); KeepAboveOverflow(); } }
                else if (_closing) FinishHide();
            });
        }

        // Na frente de tudo, mas logo abaixo da barra de tarefas: assim o painel "sai" de dentro dela.
        IntPtr InsertAfter()
        {
            if (_mode == FlyoutMode.Attached) return Native.HWND_TOPMOST;
            var tray = FindWindow("Shell_TrayWnd", null);
            return tray != IntPtr.Zero ? tray : Native.HWND_TOPMOST;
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

        bool TaskbarOnTop()
        {
            try
            {
                var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(_anchor.X, _anchor.Y));
                return screen.WorkingArea.Top > screen.Bounds.Top;
            }
            catch { return false; }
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
            if (wa.Top > b.Top) y = wa.Top + gap;           // barra em cima
            else y = wa.Bottom - gap - hgt;                 // barra embaixo (padrão)
            if (wa.Left > b.Left && _anchor.X < wa.Left + w) x = wa.Left + gap; // barra na esquerda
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

        ScrollViewer _wheelSv;
        double _wheelTarget;
        bool _wheelRunning;

        void OnSmoothWheel(object sender, MouseWheelEventArgs e)
        {
            var sv = FindParent<ScrollViewer>(e.OriginalSource as DependencyObject);
            if (sv == null || sv.ScrollableHeight <= 0) return;
            e.Handled = true;
            if (sv != _wheelSv || !_wheelRunning) { _wheelSv = sv; _wheelTarget = sv.VerticalOffset; }
            _wheelTarget = Math.Max(0, Math.Min(sv.ScrollableHeight, _wheelTarget - e.Delta * 0.9));
            if (!_wheelRunning)
            {
                _wheelRunning = true;
                CompositionTarget.Rendering += OnWheelFrame;
            }
        }

        void OnWheelFrame(object sender, EventArgs e)
        {
            var sv = _wheelSv;
            if (sv == null) { StopWheel(); return; }
            double cur = sv.VerticalOffset;
            double diff = _wheelTarget - cur;
            if (Math.Abs(diff) < 0.5) { sv.ScrollToVerticalOffset(_wheelTarget); StopWheel(); return; }
            sv.ScrollToVerticalOffset(cur + diff * 0.22);   // anda uma fração a cada quadro: começa rápido e freia
        }

        void StopWheel()
        {
            _wheelRunning = false;
            CompositionTarget.Rendering -= OnWheelFrame;
        }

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
                int round = DWMWCP_ROUND;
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
            Native.SetWindowLong(h, GWL_STYLE, style & ~(WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX));
            // Tom escuro forte por cima do acrílico: só um toque leve da cor do papel de parede passa.
            Surface.Background = ok
                ? new SolidColorBrush(Color.FromArgb(0xD6, 0x24, 0x24, 0x24))
                : new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
        }

        const int GWL_STYLE = -16, WS_SYSMENU = 0x00080000, WS_MINIMIZEBOX = 0x00020000, WS_MAXIMIZEBOX = 0x00010000;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_SYSTEMBACKDROP_TYPE = 38;
        const int DWMWCP_ROUND = 2, DWMSBT_TRANSIENTWINDOW = 3;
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
                    try { Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true }); } catch { }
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
            try { Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); } catch { }
        }

        // ---------------- tela inicial: cards com ligar/desligar ----------------

        void LoadHome()
        {
            var st = Settings.Load();
            VM.AvisoEnabled = st.AvisoArquivoEmUso;
            if (VM.Addons.Any(x => x.Busy)) return;
            if (VM.Addons.Count == Addon.All.Length)
            {
                foreach (var vm in VM.Addons) vm.Enabled = st.Enabled.Contains(vm.Def.Id) && vm.Def.Installed;
                return;
            }
            VM.Addons.Clear(); VM.TopAddons.Clear(); VM.OtherAddons.Clear();
            foreach (var a in Addon.All)
            {
                var vm = new AddonVM(a) { Enabled = st.Enabled.Contains(a.Id) && a.Installed };
                VM.Addons.Add(vm);
                (a.Opens ? VM.TopAddons : VM.OtherAddons).Add(vm);
            }
        }

        void OnBack(object sender, RoutedEventArgs e) => VM.Page = _mode == FlyoutMode.Home ? "home" : "main";

        // ---------------- configurações (engrenagem) ----------------

        bool _checking;

        void OnSettings(object sender, RoutedEventArgs e)
        {
            var st = Settings.Load();
            AutoUpdateSwitch.IsChecked = st.AutoUpdate;
            StartupSwitch.IsChecked = st.StartWithWindows;
            RefreshUpdateCard();
            VM.Page = "settings";
        }

        public void RefreshUpdateCard()
        {
            VersionText.Text = "Utilo " + Updater.CurrentText;
            if (Updater.Ready != null) ShowReady(Updater.Ready);
            else if (!_checking) { UpdateStatus.Text = "Veja se tem uma versão nova do Utilo."; UpdateButton.Content = "Procurar atualizações"; UpdateButton.Style = (Style)FindResource("Pill"); }
        }

        async void OnCheckUpdates(object sender, RoutedEventArgs e)
        {
            if (Updater.Ready != null) { InstallReady(); return; }
            if (_checking) return;
            _checking = true;
            UpdateButton.IsEnabled = false;
            UpdateStatus.Text = "Procurando...";
            try
            {
                var (r, info) = await Updater.CheckAsync();
                switch (r)
                {
                    case Updater.Result.Found:
                        UpdateStatus.Text = $"Versão {info.Version} encontrada. Baixando...";
                        if (await Updater.DownloadAsync(info)) ShowReady(info);
                        else UpdateStatus.Text = "Não consegui baixar a versão nova. Tente de novo mais tarde.";
                        break;
                    case Updater.Result.UpToDate: UpdateStatus.Text = "Você já tem a versão mais nova."; break;
                    case Updater.Result.NoReleases: UpdateStatus.Text = "Ainda não tem nenhuma versão publicada."; break;
                    default: UpdateStatus.Text = "Sem conexão com a internet. Tente de novo mais tarde."; break;
                }
            }
            finally { _checking = false; UpdateButton.IsEnabled = true; }
        }

        void ShowReady(UpdateInfo info)
        {
            UpdateStatus.Text = $"A versão {info.Version} está pronta. Leva poucos segundos e o Utilo abre de novo sozinho.";
            UpdateButton.Content = "Atualizar agora";
            UpdateButton.Style = (Style)FindResource("AccentPill");
        }

        void InstallReady()
        {
            _hold++;
            bool ok = Application.Current is App app && app.InstallUpdate();
            _hold--;
            if (!ok) UpdateStatus.Text = "A atualização foi cancelada. Clique de novo quando quiser.";
        }

        void OnAutoUpdate(object sender, RoutedEventArgs e)
        {
            var st = Settings.Load();
            st.AutoUpdate = AutoUpdateSwitch.IsChecked == true;
            st.Save();
        }

        void OnStartupToggle(object sender, RoutedEventArgs e)
        {
            var st = Settings.Load();
            st.StartWithWindows = StartupSwitch.IsChecked == true;
            st.Save();
            SettingsChanged?.Invoke();
        }

        void OnAvisoToggle(object sender, RoutedEventArgs e)
        {
            var st = Settings.Load();
            st.AvisoArquivoEmUso = VM.AvisoEnabled;
            st.Save();
            SettingsChanged?.Invoke();
        }

        async void OnAddonToggle(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not AddonVM a) return;
            await SetAddon(a, a.Enabled); // TwoWay: o clique já trocou
        }

        // Card com tela própria (Histórico, Atalhos): o clique abre a tela no lugar do painel, mesmo tamanho.
        DemoWindow _demo;

        // clique no card: janelinha com o vídeo da função (a setinha é que abre as configurações)
        void OnAddonCardClick(object sender, MouseButtonEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not AddonVM a) return;
            if (FindParent<System.Windows.Controls.Primitives.ButtonBase>(e.OriginalSource as DependencyObject) != null) return; // ligar/desligar ou a setinha
            ShowDemo(a.Def.Id, a.Title, a.Description, a.Glyph, a.GlyphBrush);
        }

        void OnWhoCardClick(object sender, MouseButtonEventArgs e)
        {
            if (FindParent<System.Windows.Controls.Primitives.ButtonBase>(e.OriginalSource as DependencyObject) != null) return;
            ShowDemo("quemusa", "Quem está usando?",
                "Quando o Windows avisar que um arquivo ou pasta está em uso, o Utilo aparece do lado e mostra qual programa está segurando, para fechar com um clique.",
                Geometry.Parse("M5,2.5 H11.5 L15,6 V8.5 M5,2.5 V17.5 H9 M11.5,2.5 V6 H15 M18,18 L15.6,15.6 M16.4,13 A3,3 0 1 1 10.4,13 A3,3 0 1 1 16.4,13 Z"),
                new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x4C)));
        }

        void ShowDemo(string id, string title, string desc, Geometry glyph, Brush color)
        {
            try
            {
                var h = new WindowInteropHelper(this).Handle;
                if (!GetWindowRect(h, out var r)) return;
                _demo ??= new DemoWindow();
                _demo.ShowFor(id, title, desc, glyph, color, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            }
            catch (Exception ex) { Log.Write("vídeo " + id + ": " + ex); }
        }

        async void OnAddonSettings(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if ((sender as FrameworkElement)?.DataContext is not AddonVM a || !a.Opens || a.Busy) return;
            _demo?.HideNow();
            if (!a.Enabled)
            {
                a.Enabled = true;
                if (!await SetAddon(a, true)) return;
            }
            if (Application.Current is not App app) return;
            var h = new WindowInteropHelper(this).Handle;
            if (!GetWindowRect(h, out var r)) return;
            _hold++;
            try
            {
                if (app.OpenAddon(a.Def, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, () => ShowFlyout(true)))
                    HideNow();
                else { a.StatusError = true; a.Status = "Não consegui abrir. Desligue e ligue de novo."; }
            }
            finally { _hold--; }
        }

        async Task<bool> SetAddon(AddonVM a, bool want)
        {
            a.StatusError = false;
            a.Status = null;
            if (want && !a.Def.Installed)
            {
                a.Busy = true;
                a.Status = "Baixando...";
                var err = await a.Def.InstallAsync();
                a.Busy = false;
                if (err != null) { a.Enabled = false; a.StatusError = true; a.Status = err; return false; }
                a.Status = null;
            }
            var st = Settings.Load();
            st.Enabled.Remove(a.Def.Id);
            if (want) st.Enabled.Add(a.Def.Id);
            st.Save();
            SettingsChanged?.Invoke();
            return true;
        }

        void OnExit(object sender, RoutedEventArgs e)
        {
            HideFlyout();
            if (Application.Current is App app) app.ExitApp();
        }

        void OnShowNotes(object sender, RoutedEventArgs e)
        {
            NotesList.Children.Clear();
            var cur = App.VersionText;
            foreach (var n in ReleaseNotes.All())
            {
                var card = new Border { CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1), Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 0, 6) };
                var sp = new StackPanel();
                var head = new StackPanel { Orientation = Orientation.Horizontal };
                head.Children.Add(new TextBlock { Text = "Versão " + n.Version, FontSize = 13, FontWeight = FontWeights.SemiBold });
                if (n.Version == cur)
                    head.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Brushes_.Accent, Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock { Text = "ATUAL", FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = Brushes.Black } });
                sp.Children.Add(head);
                foreach (var it in n.Items)
                {
                    var row = new Grid { Margin = new Thickness(0, 5, 0, 0) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
                    row.ColumnDefinitions.Add(new ColumnDefinition());
                    row.Children.Add(new TextBlock { Text = "•", Foreground = Brushes_.Dim });
                    var tb = new TextBlock { Text = it, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xD6, 0xD6, 0xD6)), FontSize = 12 };
                    Grid.SetColumn(tb, 1);
                    row.Children.Add(tb);
                    sp.Children.Add(row);
                }
                card.Child = sp;
                NotesList.Children.Add(card);
            }
            VM.Page = "notes";
        }
    }
}
