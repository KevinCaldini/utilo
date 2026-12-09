using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Utilo
{
    public partial class App : Application
    {
        const string FlyoutMutex = "Local\\Utilo.Flyout.5C1E";
        const string ResidentMutex = "Local\\Utilo.Resident.5C1E";
        const string ShowEvent = "Local\\Utilo.Show.5C1E";
        const string PipeName = "Utilo.Paths.5C1E";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsElevated { get; private set; }
        public static string VersionText
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return v == null ? "1.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
            }
        }

        Mutex _mutex;
        FlyoutWindow _flyout;
        FlyoutVM _vm;
        DateTime _started = DateTime.Now;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += (s, ev) => { Log.Write("erro: " + ev.Exception); ev.Handled = true; };
            IsElevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            var args = e.Args.ToList();

            // ajudante com permissão de administrador: encerra um processo e sai
            if (args.Count >= 2 && args[0] == "--kill")
            {
                int code = 1;
                if (int.TryParse(args[1], out int pid))
                {
                    long.TryParse(args.Count > 2 ? args[2] : "0", out long start);
                    code = Locker.Kill(pid, start) == Locker.KillResult.Denied ? 2 : 0;
                }
                Shutdown(code);
                return;
            }

            // botão direito (menu clássico) > Adicionar nota: entrega o caminho ao complemento Notas e sai
            if (args.Count >= 2 && args[0] == "--nota")
            {
                var target = args[1];
                System.Threading.Tasks.Task.Run(() => SendNote(target)).ContinueWith(_ => Dispatcher.Invoke(() => Shutdown()));
                return;
            }

            bool fresh = args.Remove("--fresh");
            bool tray = args.Remove("--tray") | args.Remove("--agent");
            var paths = ReadPaths(args);

            // sem arquivos: é o Utilo de sempre, que fica na bandeja
            if (paths.Count == 0) { RunResident(showNow: !tray); return; }

            // com arquivos (botão direito > Quem está usando?): painel só para isso
            _mutex = new Mutex(true, FlyoutMutex, out bool created);
            if (!created && !fresh && SendPaths(paths)) { Shutdown(); return; }

            _vm = new FlyoutVM();
            _flyout = new FlyoutWindow(_vm, FlyoutMode.Scan);
            _flyout.Finished += () => Shutdown();
            StartPipeServer();
            _flyout.StartScan(paths);
            Dispatcher.BeginInvoke(new Action(() => _flyout.ShowFlyout()), DispatcherPriority.ApplicationIdle);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        static void SendNote(string path)
        {
            static bool Try(string p)
            {
                try
                {
                    using var c = new System.IO.Pipes.NamedPipeClientStream(".", "Utilo.Notas.5C1E", System.IO.Pipes.PipeDirection.Out);
                    c.Connect(600);
                    var b = System.Text.Encoding.UTF8.GetBytes(p);
                    c.Write(b, 0, b.Length);
                    return true;
                }
                catch { return false; }
            }
            try { AllowSetForegroundWindow(-1); } catch { }
            if (Try(path)) return;
            // o Utilo não está aberto: abre na bandeja e espera o complemento ficar pronto
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath, "--tray") { UseShellExecute = false }); } catch { }
            for (int i = 0; i < 40; i++) { System.Threading.Thread.Sleep(250); if (Try(path)) return; }
        }

        static List<string> ReadPaths(List<string> args)
        {
            var list = new List<string>();
            for (int i = 0; i < args.Count; i++)
            {
                if (args[i] == "--list" && i + 1 < args.Count)
                {
                    var f = args[++i];
                    try
                    {
                        list.AddRange(File.ReadAllLines(f, Encoding.Unicode).Where(l => l.Trim().Length > 0));
                        File.Delete(f);
                    }
                    catch { }
                    continue;
                }
                if (args[i].StartsWith("--")) continue;
                list.Add(args[i]);
            }
            return list.Select(Clean).Where(p => p != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        static string Clean(string p)
        {
            p = p.Trim().Trim('"');
            if (p.Length == 0) return null;
            if (p.Length == 2 && p[1] == ':') p += "\\";
            try { return Path.GetFullPath(p); } catch { return null; }
        }

        // ---------------- vários arquivos: junta no painel que já está aberto ----------------

        static bool SendPaths(List<string> paths)
        {
            for (int i = 0; i < 20; i++)
            {
                try
                {
                    using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                    c.Connect(150);
                    var data = Encoding.UTF8.GetBytes(string.Join("\n", paths));
                    c.Write(data, 0, data.Length);
                    c.Flush();
                    return true;
                }
                catch { Thread.Sleep(100); }
            }
            return false;
        }

        void StartPipeServer()
        {
            var t = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        using var s = new NamedPipeServerStream(PipeName, PipeDirection.In, 1);
                        s.WaitForConnection();
                        using var r = new StreamReader(s, Encoding.UTF8);
                        var got = r.ReadToEnd().Split('\n').Select(Clean).Where(p => p != null).ToList();
                        if (got.Count == 0) continue;
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            bool merge = (DateTime.Now - _started).TotalSeconds < 2.5;
                            var all = merge ? _flyout.Paths.Concat(got).Distinct(StringComparer.OrdinalIgnoreCase).ToList() : got;
                            _started = DateTime.Now;
                            _flyout.StartScan(all);
                            _flyout.ShowFlyout();
                        }));
                    }
                    catch (Exception ex) { Log.Write("pipe: " + ex.Message); Thread.Sleep(300); }
                }
            }) { IsBackground = true };
            t.Start();
        }

        // ---------------- Utilo na bandeja ----------------

        public static Settings Config { get; private set; }

        Utilo.Addons.GuidTrayIcon _tray;
        Forms.ContextMenuStrip _menu;
        System.Drawing.Icon _trayIcon;
        AddonHost _host;
        FileInUseWatcher _watcher;

        void RunResident(bool showNow)
        {
            _mutex = new Mutex(true, ResidentMutex, out bool created);
            if (!created)
            {
                // já está rodando: só pede para abrir o painel
                if (showNow) try { using var ev = EventWaitHandle.OpenExisting(ShowEvent); ev.Set(); } catch { }
                Shutdown();
                return;
            }
            Log.Write("Utilo " + VersionText + " na bandeja");
            Config = Settings.Load();
            EnsureStartup();

            _vm = new FlyoutVM();
            _flyout = new FlyoutWindow(_vm, FlyoutMode.Home);
            _flyout.SettingsChanged += ApplySettings;

            var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEvent);
            new Thread(() => { while (show.WaitOne()) Dispatcher.BeginInvoke(new Action(() => _flyout.ShowFlyout())); }) { IsBackground = true }.Start();

            CreateTray();
            SetupUpdates();
            _host = new AddonHost();
            _watcher = new FileInUseWatcher();
            _watcher.Detected += OnFileInUse;
            _ = UpdateAddonsThenApply();


            if (showNow) Dispatcher.BeginInvoke(new Action(() => _flyout.ShowFlyout()), DispatcherPriority.ApplicationIdle);
        }

        // complementos ativados que ficaram de uma versão anterior são trocados antes de carregar
        async System.Threading.Tasks.Task UpdateAddonsThenApply()
        {
            var st = Settings.Load();
            foreach (var a in Addon.All.Where(a => st.Enabled.Contains(a.Id) && a.Outdated))
            {
                var err = await a.InstallAsync();
                Log.Write("atualizar complemento " + a.Id + ": " + (err ?? "ok"));
            }
            ApplySettings();
        }

        void ApplySettings()
        {
            Config = Settings.Load();
            EnsureStartup();
            _host.Apply(Config);
            _watcher.Enabled = Config.AvisoArquivoEmUso && !IsElevated;
        }

        /// <summary>Tela de um complemento no lugar do painel (mesma posição e tamanho).</summary>
        public bool OpenAddon(Addon a, int x, int y, int w, int h, Action back) => _host != null && _host.Open(a, x, y, w, h, back);

        FlyoutWindow _attached;

        // o Windows mostrou "Arquivo em Uso": o Utilo aparece do lado com quem está usando
        void OnFileInUse(IntPtr dialog, List<string> paths)
        {
            if (_attached != null && _attached.IsOpen && _attached.Dialog == dialog) return;
            _attached ??= new FlyoutWindow(new FlyoutVM(), FlyoutMode.Attached);
            _attached.AttachTo(dialog, paths);
        }

        /// <summary>Liga ou desliga o "Iniciar com o Windows" conforme a configuração.</summary>
        public static void EnsureStartup()
        {
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(RunKey);
                if (Settings.Load().StartWithWindows) k.SetValue("Utilo", $"\"{Environment.ProcessPath}\" --tray");
                else k.DeleteValue("Utilo", false);
            }
            catch (Exception ex) { Log.Write("run key: " + ex.Message); }
        }

        // ---------------- atualizações (pelos lançamentos do GitHub, igual ao Vitals) ----------------

        bool _updateBalloon;
        DispatcherTimer _updateTimer;

        void SetupUpdates()
        {
            var cur = Updater.CurrentText;
            var st = Settings.Load();
            if (st.LastRunVersion != cur)
            {
                bool before = st.LastRunVersion != null;
                st.LastRunVersion = cur;
                st.Save();
                if (before)
                    Dispatcher.BeginInvoke(new Action(() => Balloon($"Utilo atualizado para a versão {cur}", "Veja o que mudou em Notas de atualização.", false)), DispatcherPriority.ApplicationIdle);
            }
            Updater.UpdateReady += info => Dispatcher.BeginInvoke(new Action(() =>
            {
                _flyout.RefreshUpdateCard();
                Balloon($"Utilo {info.Version} está pronto", "Clique aqui para atualizar. Leva poucos segundos e o Utilo abre de novo sozinho.", true);
            }));
            _tray.BalloonClicked += () => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_updateBalloon) InstallUpdate();
                else _flyout.ShowFlyout();
            }));
            // primeira verificação alguns segundos depois de abrir, depois a cada 6 horas
            _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            _updateTimer.Tick += async (s, e) =>
            {
                _updateTimer.Interval = TimeSpan.FromHours(6);
                if (Settings.Load().AutoUpdate && Updater.Ready == null) await Updater.BackgroundCheckAsync();
            };
            _updateTimer.Start();
        }

        void Balloon(string title, string text, bool update)
        {
            _updateBalloon = update;
            try { _tray?.ShowBalloon(title, text); } catch { }
        }

        /// <summary>Roda o instalador baixado e fecha o Utilo; o instalador abre ele de novo no fim.</summary>
        public bool InstallUpdate()
        {
            if (!Updater.Install()) return false;
            ExitApp();
            return true;
        }

        void CreateTray()
        {
            try { _trayIcon = new System.Drawing.Icon(GetResourceStream(new Uri("pack://application:,,,/Assets/utilo.ico")).Stream, Forms.SystemInformation.SmallIconSize); }
            catch { _trayIcon = System.Drawing.SystemIcons.Application; }
            _menu = new Forms.ContextMenuStrip();
            _menu.Items.Add("Abrir o Utilo", null, (s, e) => _flyout.ShowFlyout());
            _menu.Items.Add("Sair do Utilo", null, (s, e) => ExitApp());
            // ícone próprio (GUID do Utilo), nasce dentro da setinha dos ícones ocultos
            _tray = new Utilo.Addons.GuidTrayIcon(Utilo.Addons.GuidTrayIcon.UtiloGuid, "Utilo", visible: false);
            _tray.Clicked += b => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (b == 0)
                {
                    if (_flyout.IsOpen) { _flyout.HideFlyout(); return; }
                    if ((DateTime.Now - _flyout.LastHidden).TotalMilliseconds < 400) return;
                    _flyout.ShowFlyout();
                }
                else if (b == 2)
                {
                    SetForegroundWindow(_tray.Handle);
                    _menu.Show(Forms.Cursor.Position);
                }
            }));
            _tray.Update(_trayIcon, "Utilo");
        }

        public void ExitApp()
        {
            try { _host?.StopAll(); } catch { }
            try { _watcher.Enabled = false; } catch { }
            if (_tray != null) { _tray.Dispose(); _tray = null; }
            Shutdown();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        protected override void OnExit(ExitEventArgs e)
        {
            try { _host?.StopAll(); } catch { }
            try { _tray?.Dispose(); _tray = null; } catch { }
            base.OnExit(e);
        }
    }
}
