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
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Utilo
{
    public partial class App : Application
    {
        const string FlyoutMutex = "Local\\Utilo.Flyout.5C1E";
        const string PipeName = "Utilo.Paths.5C1E";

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

            if (args.Count >= 1 && args[0] == "--agent") { RunAgent(); return; }

            bool fresh = args.Remove("--fresh");
            var paths = ReadPaths(args);

            // várias seleções pelo menu clássico abrem vários Utilo ao mesmo tempo: junta tudo no primeiro
            _mutex = new Mutex(true, FlyoutMutex, out bool created);
            if (!created && !fresh)
            {
                if (paths.Count > 0 && SendPaths(paths)) { Shutdown(); return; }
                if (paths.Count == 0) { Shutdown(); return; }
            }

            // complementos ativados: garante que o agente está rodando (depois de atualizar, reiniciar o Explorer...)
            if (!IsElevated)
            {
                try { var st = Settings.Load(); if (st.Enabled.Count > 0) Agent.Sync(st); } catch { }
            }

            _vm = new FlyoutVM();
            _flyout = new FlyoutWindow(_vm);
            _flyout.Finished += () => Shutdown();
            StartPipeServer();

            if (paths.Count > 0) _flyout.StartScan(paths);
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

        // ---------------- vários arquivos: junta no Utilo que já está aberto ----------------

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
                            // chegou junto com a primeira (seleção de vários itens): soma; senão, troca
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

        // ---------------- agente dos complementos ----------------

        AddonHost _host;
        Mutex _agentMutex;
        DispatcherTimer _reload;
        FileSystemWatcher _watch;

        void RunAgent()
        {
            _agentMutex = new Mutex(true, Agent.MutexName, out bool created);
            if (!created) { Shutdown(); return; }
            _host = new AddonHost();
            if (!_host.Apply(Settings.Load())) { Shutdown(); return; }
            Log.Write("agente iniciado");

            _reload = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _reload.Tick += (s, e) =>
            {
                _reload.Stop();
                if (!_host.Apply(Settings.Load())) { Log.Write("agente sem complementos ativos, saindo"); _host.StopAll(); Shutdown(); }
            };
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                _watch = new FileSystemWatcher(Settings.Folder, "config.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
                FileSystemEventHandler h = (s, e) => Dispatcher.BeginInvoke(new Action(() => { _reload.Stop(); _reload.Start(); }));
                _watch.Changed += h; _watch.Created += h;
                _watch.Renamed += (s, e) => h(s, null);
                _watch.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Log.Write("watch: " + ex.Message); }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { _host?.StopAll(); } catch { }
            base.OnExit(e);
        }
    }
}
