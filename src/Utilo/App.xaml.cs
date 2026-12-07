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

        Forms.NotifyIcon _tray;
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
            _host = new AddonHost();
            _watcher = new FileInUseWatcher();
            _watcher.Detected += OnFileInUse;
            _ = UpdateAddonsThenApply();

            // o ícone do Utilo fica dentro da setinha dos ícones ocultos (desfaz o que o teste anterior fez)
            var unpromote = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            int tries = 0;
            unpromote.Tick += (s, ev) => { tries++; if (TrayPromoter.UndoOnce() || tries >= 5) unpromote.Stop(); };
            unpromote.Start();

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
            _host.Apply(Config);
            _watcher.Enabled = Config.AvisoArquivoEmUso && !IsElevated;
        }

        FlyoutWindow _attached;

        // o Windows mostrou "Arquivo em Uso": o Utilo aparece do lado com quem está usando
        void OnFileInUse(IntPtr dialog, List<string> paths)
        {
            if (_attached != null && _attached.IsOpen && _attached.Dialog == dialog) return;
            _attached ??= new FlyoutWindow(new FlyoutVM(), FlyoutMode.Attached);
            _attached.AttachTo(dialog, paths);
        }

        static void EnsureStartup()
        {
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(RunKey);
                k.SetValue("Utilo", $"\"{Environment.ProcessPath}\" --tray");
            }
            catch (Exception ex) { Log.Write("run key: " + ex.Message); }
        }

        void CreateTray()
        {
            try { _trayIcon = new System.Drawing.Icon(GetResourceStream(new Uri("pack://application:,,,/Assets/utilo.ico")).Stream, Forms.SystemInformation.SmallIconSize); }
            catch { _trayIcon = System.Drawing.SystemIcons.Application; }
            _tray = new Forms.NotifyIcon { Text = "Utilo", Icon = _trayIcon };
            _tray.MouseClick += (s, e) =>
            {
                if (e.Button != Forms.MouseButtons.Left) return;
                if (_flyout.IsOpen) { _flyout.HideFlyout(); return; }
                if ((DateTime.Now - _flyout.LastHidden).TotalMilliseconds < 400) return;
                _flyout.ShowFlyout();
            };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Abrir o Utilo", null, (s, e) => _flyout.ShowFlyout());
            menu.Items.Add("Sair do Utilo", null, (s, e) => ExitApp());
            _tray.ContextMenuStrip = menu;
            _tray.Visible = true;
        }

        public void ExitApp()
        {
            try { _host?.StopAll(); } catch { }
            try { _watcher.Enabled = false; } catch { }
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { _host?.StopAll(); } catch { }
            try { if (_tray != null) _tray.Visible = false; } catch { }
            base.OnExit(e);
        }
    }

    /// <summary>O teste 3 colocava o ícone do Utilo direto na barra. Agora ele fica na setinha: desfaz uma vez.</summary>
    internal static class TrayPromoter
    {
        public static bool UndoOnce()
        {
            try
            {
                var flag = Path.Combine(Settings.Folder, "tray-promoted");
                if (!File.Exists(flag)) return true;
                var exe = Environment.ProcessPath ?? "";
                using var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
                if (root == null) return false;
                foreach (var name in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(name, true);
                    var path = k?.GetValue("ExecutablePath") as string;
                    if (path == null) continue;
                    if (!string.Equals(ExpandKnownFolder(path), exe, StringComparison.OrdinalIgnoreCase)) continue;
                    k.SetValue("IsPromoted", 0, RegistryValueKind.DWord);
                    File.Delete(flag);
                    return true;
                }
            }
            catch { }
            return false;
        }

        static string ExpandKnownFolder(string p)
        {
            var map = new (string guid, Environment.SpecialFolder folder)[]
            {
                ("{6D809377-6AF0-444B-8957-A3773F02200E}", Environment.SpecialFolder.ProgramFiles),
                ("{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", Environment.SpecialFolder.ProgramFilesX86),
                ("{F38BF404-1D43-42F2-9305-67DE0B28FC23}", Environment.SpecialFolder.Windows),
            };
            foreach (var (guid, folder) in map)
                if (p.StartsWith(guid, StringComparison.OrdinalIgnoreCase))
                    return Environment.GetFolderPath(folder) + p.Substring(guid.Length);
            return p;
        }
    }
}
