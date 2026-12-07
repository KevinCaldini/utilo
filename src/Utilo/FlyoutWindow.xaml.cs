using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
    public partial class FlyoutWindow : Window
    {
        public event Action Finished;
        const double ShadowMargin = 16;
        const double Gap = 12;

        FlyoutVM VM => (FlyoutVM)DataContext;
        public List<string> Paths { get; private set; } = new();

        public FlyoutWindow(FlyoutVM vm)
        {
            InitializeComponent();
            DataContext = vm;
            Deactivated += (s, e) => { if (_hold == 0) HideFlyout(); };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { if (VM.Page != "main") OnBack(null, null); else HideFlyout(); }
                else if (e.Key == Key.F5 && VM.State != "empty") OnRefresh(null, null);
            };
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW);
            };
            SizeChanged += (s, e) => { if (IsVisible) Reposition(); };
            VersionText.Text = "Utilo " + App.VersionText;
            if (App.IsElevated) Title = "Utilo (administrador)";
        }

        // enquanto > 0 o painel não fecha ao perder o foco (janela do UAC, escolher arquivo...)
        int _hold;

        // ---------------- abrir / fechar (igual aos painéis do Windows 11) ----------------

        Native.POINT _anchor;
        bool _closing;

        public void ShowFlyout()
        {
            Native.GetCursorPos(out _anchor);
            try
            {
                var scr = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(_anchor.X, _anchor.Y));
                double sc = Native.GetMonitorScale(_anchor);
                MaxHeight = scr.WorkingArea.Height / sc - 2 * Gap + 2 * ShadowMargin;
            }
            catch { }
            bool wasOpen = IsVisible && !_closing;
            _closing = false;
            if (!IsVisible)
            {
                Left = -32000; Top = -32000;
                Show();
            }
            UpdateLayout();
            Reposition();
            Activate();
            Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
            Focus();
            if (wasOpen) return;

            Root.BeginAnimation(OpacityProperty, null);
            Slide.BeginAnimation(TranslateTransform.YProperty, null);
            Root.Opacity = 0;
            double from = Math.Min(Math.Max(Root.ActualHeight * 0.35, 80), 220);
            Slide.BeginAnimation(TranslateTransform.YProperty, Spline(from, 0, 300, 0.1, 0.9, 0.2, 1.0));
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
        }

        public void HideFlyout()
        {
            if (!IsVisible || _closing) return;
            _closing = true;
            _cts?.Cancel();
            double to = Math.Min(Math.Max(Root.ActualHeight * 0.25, 60), 160);
            var slide = Spline(Slide.Y, to, 160, 0.7, 0.0, 1.0, 0.5);
            slide.Completed += (s, e) =>
            {
                if (!_closing) return;
                Hide();
                Finished?.Invoke();
            };
            Slide.BeginAnimation(TranslateTransform.YProperty, slide);
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(Root.Opacity, 0, TimeSpan.FromMilliseconds(160)) { BeginTime = TimeSpan.FromMilliseconds(20) });
        }

        static DoubleAnimationUsingKeyFrames Spline(double from, double to, int ms, double x1, double y1, double x2, double y2)
        {
            var a = new DoubleAnimationUsingKeyFrames();
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new KeySpline(x1, y1, x2, y2)));
            return a;
        }

        void Reposition()
        {
            var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(_anchor.X, _anchor.Y));
            var wa = screen.WorkingArea;
            var b = screen.Bounds;
            double scale = Native.GetMonitorScale(_anchor);
            int w = (int)Math.Round(ActualWidth * scale);
            int hgt = (int)Math.Round(ActualHeight * scale);
            int margin = (int)Math.Round(ShadowMargin * scale);
            int gap = (int)Math.Round(Gap * scale);

            int x = wa.Right - gap - w + margin;
            int y;
            if (wa.Top > b.Top) y = wa.Top + gap - margin;
            else y = wa.Bottom - gap - hgt + margin;
            if (wa.Left > b.Left) x = wa.Left + gap - margin;
            if (y < wa.Top - margin) y = wa.Top - margin;
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE);
        }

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

        // ---------------- escolher arquivo (aberto pelo menu Iniciar) ----------------

        void OnPickFile(object sender, RoutedEventArgs e)
        {
            _hold++;
            try
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = "Qual arquivo está em uso?", Multiselect = true };
                if (d.ShowDialog(this) == true) StartScan(d.FileNames.ToList());
            }
            finally { _hold--; Activate(); }
        }

        void OnPickFolder(object sender, RoutedEventArgs e)
        {
            _hold++;
            try
            {
                var d = new Microsoft.Win32.OpenFolderDialog { Title = "Qual pasta está em uso?" };
                if (d.ShowDialog(this) == true) StartScan(new List<string> { d.FolderName });
            }
            finally { _hold--; Activate(); }
        }

        // ---------------- configurações ----------------

        void OnSettings(object sender, RoutedEventArgs e)
        {
            var st = Settings.Load();
            VM.Addons.Clear();
            foreach (var a in Addon.All)
                VM.Addons.Add(new AddonVM(a) { Enabled = st.Enabled.Contains(a.Id) && a.Installed });
            VM.Page = "settings";
        }

        void OnBack(object sender, RoutedEventArgs e) => VM.Page = VM.Page == "notes" ? "settings" : "main";

        async void OnAddonToggle(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not AddonVM a) return;
            bool want = a.Enabled; // TwoWay: o clique já trocou
            a.StatusError = false;
            a.Status = null;
            if (want && !a.Def.Installed)
            {
                a.Busy = true;
                a.Status = "Baixando o complemento...";
                var err = await a.Def.InstallAsync();
                a.Busy = false;
                if (err != null) { a.Enabled = false; a.StatusError = true; a.Status = err; return; }
                a.Status = null;
            }
            var st = Settings.Load();
            st.Enabled.Remove(a.Def.Id);
            if (want) st.Enabled.Add(a.Def.Id);
            st.Save();
            Agent.Sync(st);
        }

        void OnShowNotes(object sender, RoutedEventArgs e)
        {
            NotesList.Children.Clear();
            var cur = App.VersionText;
            foreach (var n in ReleaseNotes.All())
            {
                var card = new Border { CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromRgb(0x32, 0x32, 0x32)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x38, 0x38, 0x38)), BorderThickness = new Thickness(1), Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 0, 6) };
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
