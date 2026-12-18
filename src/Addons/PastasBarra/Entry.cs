using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.PastasBarra
{
    /// <summary>
    /// Extensão "Pastas na Barra de Tarefas": pastas de apps dentro da fileira de ícones da barra do Windows 11.
    /// Cada pasta mostra até 4 apps em miniatura (+N quando há mais), o tracinho de aberto, as miniaturas das janelas ao
    /// passar o mouse e abre para o lado ao clicar. As janelas das pastas saem da barra e voltam quando saem da pasta.
    /// A parte que abre o espaço na barra roda dentro do Explorer; a proteção desliga tudo se o Explorer reiniciar duas
    /// vezes seguidas. As opções ficam só no Utilo (sem ícone na bandeja).
    /// </summary>
    public static class Entry
    {
        static Dispatcher _ui;
        static Bar _bar;
        static PanelWindow _panel;
        static FolderView _view;
        static DispatcherTimer _scan, _soon, _retry;
        static readonly List<IntPtr> _hooks = new();
        static WinEventProc _onEvent;
        static bool _active, _connecting, _running;
        static string _signature;

        /// <summary>Aviso mostrado no topo das opções (proteção ligada, barra não reconhecida). Nulo quando está tudo certo.</summary>
        public static string Status { get; private set; }
        public static event Action StatusChanged;

        public static void Start(string dir)
        {
            Shell.LogName = "pastasbarra";
            _ui = Dispatcher.CurrentDispatcher;
            _running = true;
            Settings.Load();
            OpenWindows.Start();
            Bridge.Start(dir);
            Bridge.GapChanged += OnGap;
            Bridge.ExplorerRestarted += OnExplorerRestarted;
            Bridge.Tripped += OnTripped;
            Bridge.NewFolderRequested += OnNewFolder;
            Settings.Changed += OnSettings;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnTheme;

            _bar = new Bar();
            _bar.Resized += RequestGap;
            _bar.OptionsRequested += id => OpenOptions(id);

            _scan = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(1500) };
            _scan.Tick += (_, __) => Refresh(false);
            _soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _soon.Tick += (_, __) => { _soon.Stop(); Refresh(false); };
            _retry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _retry.Tick += (_, __) => { _retry.Stop(); Connect(); };

            if (Settings.Current.Tripped) SetStatus("Desligada por segurança: o Explorer reiniciou duas vezes seguidas. Os botões das janelas voltaram para a barra.");
            else Connect();
            Shell.Log($"ativo ({Settings.Current.Folders.Count} pastas, {Settings.Current.Style})");
        }

        public static void Stop()
        {
            _running = false;
            Unhook();
            NativeDrag.Stop();
            _scan?.Stop(); _soon?.Stop(); _retry?.Stop();
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnTheme;
            Settings.Changed -= OnSettings;
            Bridge.GapChanged -= OnGap;
            Bridge.ExplorerRestarted -= OnExplorerRestarted;
            Bridge.Tripped -= OnTripped;
            Bridge.NewFolderRequested -= OnNewFolder;
            Settings.Flush();
            OpenWindows.Stop();      // botões de volta na barra
            Bridge.Stop();           // espaço fechado na barra
            try { _bar?.End(); } catch { }
            try { _panel?.Close(); } catch { }
            _bar = null; _panel = null; _view = null; _active = false;
        }

        // ---------------- entrar na barra ----------------

        static void Connect()
        {
            if (!_running || _connecting || Settings.Current.Tripped) return;
            _connecting = true;
            Task.Run(() =>
            {
                string why;
                try { why = Bridge.Inject(); } catch (Exception ex) { why = ex.Message; }
                _ui.BeginInvoke(new Action(() =>
                {
                    _connecting = false;
                    if (!_running) return;
                    if (why != null)
                    {
                        Shell.Log("barra: " + why);
                        SetStatus("As pastas não conseguiram entrar na barra: " + why + ".");
                        return;
                    }
                    var s = Bridge.Read();
                    if (s.error != 0) Shell.Log($"barra: aviso 0x{s.error:X8}");
                    Shell.Log("na barra");
                    SetStatus(null);
                    _active = true;
                    _bar.Begin();
                    Hook();
                    NativeDrag.Start(_bar);
                    _scan.Start();
                    Refresh(true);
                    RequestGap();
                }));
            });
        }

        static void Disconnect()
        {
            _active = false;
            _scan?.Stop();
            Unhook();
            NativeDrag.Stop();
            Bridge.Want(0, 0);
            OpenWindows.RestoreAll();
            _bar?.Place(default);
        }

        static void RequestGap()
        {
            if (!_active) return;
            int w = _bar.WantedWidth();
            _bar.Expect(w);
            Bridge.Want(w, 200);
        }

        static bool _infoLogged;

        static void OnGap()
        {
            if (_bar == null) return;
            var s = Bridge.Read();
            if (!_infoLogged && !string.IsNullOrEmpty(s.info)) { _infoLogged = true; Shell.Log("fileira: " + s.info.Trim() + $" | menu da barra: {s.menuHooks}"); }
            _bar.Place(s);
        }

        /// <summary>"Nova pasta" no menu da área vazia da barra: pasta vazia na barra, pronta para receber apps.</summary>
        static void OnNewFolder()
        {
            var c = Settings.Current;
            c.Folders.Add(new Folder { Name = "Pasta " + (c.Folders.Count + 1) });
            Settings.Touch();
        }

        static void OnExplorerRestarted()
        {
            if (!_running) return;
            Shell.Log("explorer reiniciou");
            Disconnect();
            // dá um tempo para a barra nova montar antes de entrar de novo
            _retry.Stop(); _retry.Start();
        }

        static void OnTripped(string reason)
        {
            Shell.Log("proteção: " + reason);
            Settings.Current.Tripped = true;
            Settings.SaveNow();
            Disconnect();
            SetStatus("Desligada por segurança: " + reason + ". Os botões das janelas voltaram para a barra.");
            try
            {
                var wa = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
                ScreenToast.Show("Pastas na barra desligadas por segurança", new System.Drawing.Point(wa.Right - 200, wa.Bottom - 60), "\uE7BA");
            }
            catch { }
        }

        /// <summary>"Ligar de novo" depois da proteção.</summary>
        public static void Rearm()
        {
            Settings.Current.Tripped = false;
            Settings.SaveNow();
            SetStatus(null);
            Connect();
        }

        static void SetStatus(string s)
        {
            Status = s;
            StatusChanged?.Invoke();
        }

        // ---------------- janelas ----------------

        static void OnSettings()
        {
            if (!_running) return;
            Bar.ForgetIcons();
            Refresh(true);
            RequestGap();
        }

        static void OnTheme(object s, Microsoft.Win32.UserPreferenceChangedEventArgs e)
        {
            if (e.Category is Microsoft.Win32.UserPreferenceCategory.General or Microsoft.Win32.UserPreferenceCategory.Color or Microsoft.Win32.UserPreferenceCategory.VisualStyle)
                _ui?.BeginInvoke(new Action(() => Refresh(true)));
        }

        static IntPtr _fg;
        static string _layout;

        /// <summary>
        /// Confere as janelas abertas. Pastas, apps ou estilo mudaram: monta de novo. Só janelas abrindo, fechando ou
        /// vindo para a frente: atualiza os tracinhos (sem redesenhar, nada pisca).
        /// </summary>
        static void Refresh(bool force)
        {
            if (!_active || _bar == null) return;
            try
            {
                var c = Settings.Current;
                var open = OpenWindows.Open();
                var grouped = open.Where(w => c.Folders.Any(f => f.Apps.Any(a => OpenWindows.Matches(a, w)))).ToList();
                OpenWindows.Reconcile(grouped, c.HideButtons);
                var fg = Foreground();
                string layout = Look.SystemLight().ToString();
                string sig = string.Join(",", grouped.Select(w => (long)w.Handle)) + "|" + (grouped.Any(w => w.Handle == fg) ? (long)fg : 0);
                if (force || layout != _layout) { _layout = layout; _signature = sig; _bar.Render(open, fg); return; }
                if (sig == _signature) return;
                _signature = sig;
                _bar.Update(open, fg);
            }
            catch (Exception ex) { Shell.Log("atualizar: " + ex.Message); }
        }

        /// <summary>
        /// A janela da frente para o tracinho azul. Clicar na barra, nas pastas ou na prévia não conta como trocar de
        /// janela (a barra do Windows também não apaga o app por isso): fica a última janela de verdade.
        /// </summary>
        static IntPtr Foreground()
        {
            var h = OpenWindows.GetForegroundWindow();
            if (h == IntPtr.Zero) return _fg;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == (uint)Environment.ProcessId) return _fg;
            var cls = Shell.ClassOf(h);
            if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow" or "TaskListThumbnailWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland")
                return _fg;
            return _fg = h;
        }

        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

        static void Hook()
        {
            if (_hooks.Count > 0) return;
            _onEvent ??= OnEvent;
            foreach (var (a, b) in new[] { (0x0003u, 0x0003u) /*FOREGROUND*/, (0x8000u, 0x8003u) /*CREATE..HIDE*/ })
            {
                var h = SetWinEventHook(a, b, IntPtr.Zero, _onEvent, 0, 0, 0 /*OUTOFCONTEXT*/ | 2 /*SKIPOWNPROCESS*/);
                if (h != IntPtr.Zero) _hooks.Add(h);
            }
        }

        static void Unhook()
        {
            foreach (var h in _hooks) UnhookWinEvent(h);
            _hooks.Clear();
        }

        static void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (!_active || idObject != 0 || idChild != 0) return;
            if (ev != 0x0003 && GetAncestor(hwnd, 2 /*GA_ROOT*/) != hwnd) return;
            if (!_soon.IsEnabled) _soon.Start();
        }

        // ---------------- opções ----------------

        static void Ensure()
        {
            if (_panel != null) return;
            _panel = new PanelWindow { Title = "Pastas na barra" };
            _view = new FolderView(_panel);
            _panel.Body = _view;
            _panel.Hidden += Settings.Flush;
        }

        static void OpenOptions(string folder)
        {
            Ensure();
            _view.Prepare(null, folder);
            _panel.ShowSliding(700);
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): sobe da barra de tarefas.</summary>
        public static void Launch() => OpenOptions(null);

        public static void Options() => Launch();

        /// <summary>Aberto pelo card do Utilo: aparece no mesmo lugar e do mesmo tamanho da tela do Utilo.</summary>
        public static void Open(int x, int y, int w, int h, Action back)
        {
            Ensure();
            _view.Prepare(back, null);
            _panel.ShowInPlace(x, y, w, h);
        }

        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    }
}
