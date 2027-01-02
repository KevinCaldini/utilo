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
using Utilo.Addons;
using Forms = System.Windows.Forms;

namespace Utilo
{
    public partial class App : Application
    {
        const string FlyoutMutex = "Local\\Utilo.Flyout.5C1E";
        internal const string ResidentMutex = "Local\\Utilo.Resident.5C1E";
        const string ShowEvent = "Local\\Utilo.Show.5C1E";
        // as extensões que se fixam na barra de tarefas com ícone próprio: o argumento que o atalho traz (escrito pela extensão, em
        // SoundIdentity.cs, FaixasIdentity.cs, UtiloDocsIdentity.cs, UtiloPdfIdentity.cs, UtiloFotosIdentity.cs, RgbIdentity.cs, SynthIdentity.cs, TeletextoIdentity.cs, GamepadIdentity.cs e RecordIdentity.cs) e o aviso que pede ao Utilo já aberto para abrir a janela dela
        sealed record Fixavel(string Id, string Arg, string Evento);
        static readonly Fixavel[] Fixaveis =
        {
            new("sound", "--open-utilo-sound", "Local\\Utilo.Sound.Abrir.5C1E"),
            new("faixas", "--open-utilo-faixas", "Local\\Utilo.Faixas.Abrir.5C1E"),
            new("docs", "--open-utilo-docs", "Local\\Utilo.Docs.Abrir.5C1E"),
            new("pdf", "--open-utilo-pdf", "Local\\Utilo.Pdf.Abrir.5C1E"),
            new("fotos", "--open-utilo-fotos", "Local\\Utilo.Fotos.Abrir.5C1E"),
            new("rgb", "--open-utilo-rgb", "Local\\Utilo.Rgb.Abrir.5C1E"),
            new("record", "--open-utilo-record", "Local\\Utilo.Record.Abrir.5C1E"),
            new("synth", "--open-utilo-synth", "Local\\Utilo.Synth.Abrir.5C1E"),
            new("teletexto", "--open-teletexto", "Local\\Utilo.Teletexto.Abrir.5C1E"),
            new("gamepad", "--open-utilo-gamepad", "Local\\Utilo.Gamepad.Abrir.5C1E"),
        };
        const string PipeName = "Utilo.Paths.5C1E";
        internal const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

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
            // dicas (nome ao passar o mouse) aparecem em 0,3 s em todo o Utilo, não no segundo padrão do WPF
            System.Windows.Controls.ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(300));
            System.Windows.Controls.ToolTipService.BetweenShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(60));
            // sombra zero (CLAUDE.md): nem na dica, nem no menu de Recortar e Colar que o WPF põe em toda caixa de texto
            EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ToolTip), System.Windows.Controls.ToolTip.OpenedEvent, new RoutedEventHandler((s, _) => Utilo.Addons.SemSombra.Menu((System.Windows.Media.Visual)s)));
            Utilo.Addons.MenuDeContexto.VestirCaixasDeTexto();
            DispatcherUnhandledException += (s, ev) => { Log.Write("erro: " + ev.Exception); RenderRecovery.FalhaDeDesenho(ev.Exception); ev.Handled = true; };
            AppDomain.CurrentDomain.UnhandledException += (s, ev) => { Log.Fatal("erro fatal: " + ev.ExceptionObject); Utilo.Addons.RegistroDisco.Descarregar(); };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, ev) => { Log.Write("erro em tarefa: " + ev.Exception); ev.SetObserved(); };
            IsElevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            var args = e.Args.ToList();

            // desinstalador: devolve os arquivos, os cursores e o registro desta conta, e sai (sem janela)
            if (args.Count >= 1 && args[0] == "--limpar")
            {
                Shutdown(Limpar.Executar(args.Skip(1).ToArray(), IsElevated));
                return;
            }
            // ajudante dos nomes do microfone virtual ("CABLE Output" vira "Utilo Sound - Entrada"): troca e sai (sem janela)
            if (args.Count >= 1 && args[0] == Utilo.Addons.NomesDoCabo.Argumento)
            {
                Shutdown(Utilo.Addons.NomesDoCabo.Executar(args.Count > 1 ? args[1] : ""));
                return;
            }
            // ajudante que põe as duas pontas do HI-FI Cable em 48000 Hz: troca e sai (sem janela)
            if (args.Count >= 1 && args[0] == Utilo.Addons.TaxaDoHiFi.Argumento)
            {
                Shutdown(Utilo.Addons.TaxaDoHiFi.Executar());
                return;
            }
            // ajudante elevado que autoriza o OpenRGB a abrir sempre como administrador: cria a tarefa e sai (sem janela)
            if (args.Count >= 1 && args[0] == OpenRgbAdmin.Argumento)
            {
                Shutdown(OpenRgbAdmin.Executar(args.Skip(1).ToArray()));
                return;
            }
            // o processo que escuta e transcreve o Ditado: sai quando o Utilo fecha a ligação (sem janela)
            if (args.Count >= 1 && args[0] == DitadoMotor.Argumento)
            {
                Shutdown(DitadoMotor.Executar());
                return;
            }
            RenderRecovery.Start();
            Vigia.Start(Dispatcher);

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
            // --background: aberto pelo Windows no logon (Inicio.cs). Os outros são os nomes antigos e o comum para a mesma coisa
            bool logon = args.Remove(Inicio.Argumento) | args.Remove("--minimized");
            bool tray = args.Remove("--tray") | args.Remove("--agent") | logon;
            bool restart = args.Remove("--restart");
            var fixavel = Fixaveis.FirstOrDefault(f => args.Remove(f.Arg));
            string page = null;
            int hi = args.IndexOf("--hub");
            if (hi >= 0) { if (hi + 1 < args.Count) { page = args[hi + 1]; args.RemoveAt(hi + 1); } args.RemoveAt(hi); }
            var paths = ReadPaths(args);

            // sem arquivos: é o Utilo de sempre, que fica na bandeja
            if (paths.Count == 0) { RunResident(!tray && fixavel == null, restart, page, fixavel, logon); return; }

            // com arquivos (botão direito > Quem está usando?): painel só para isso
            _mutex = new Mutex(true, FlyoutMutex, out bool created);
            if (!created && !fresh && SendPaths(paths)) { Shutdown(); return; }

            // este processo é só do painel: o tema vem do arquivo do Utilo, e a escolha feita aqui volta para ele
            Config = Settings.Load();
            ApplyTheme();
            AddonTheme.Install();
            Utilo.Addons.ThemeKit.AoEscolher((dona, tema) => { EscolherTema(dona, tema); Avisar(TemaEvent); });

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
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
            }
            try { AllowSetForegroundWindow(-1); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            if (Try(path)) return;
            // o Utilo não está aberto: abre na bandeja e espera o complemento ficar pronto
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath, "--tray") { UseShellExecute = false }); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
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
                    catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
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
            try { return Path.GetFullPath(p); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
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
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); Thread.Sleep(100); }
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
        System.Drawing.Icon _trayIcon;
        AddonHost _host;
        Hotkeys _hotkeys;
        FileInUseWatcher _watcher;
        HubWindow _hub;

        public AddonHost Host => _host;
        public bool HubVisible => _hub?.IsVisible == true;
        public void RefreshHub() => _hub?.CatalogChanged();

        void RunResident(bool showNow, bool restart, string page, Fixavel fixavel, bool logon)
        {
            _mutex = new Mutex(true, ResidentMutex, out bool created);
            if (!created && restart)
            {
                // reabrindo depois de atualizar uma extensão: espera o Utilo anterior fechar
                try { created = _mutex.WaitOne(10000); } catch (AbandonedMutexException) { created = true; }
            }
            if (!created)
            {
                // já está rodando: só pede para abrir a janela
                if (showNow) Pedir(ShowEvent);
                if (fixavel != null) Pedir(fixavel.Evento);
                Shutdown();
                return;
            }
            Log.Write("Utilo " + VersionText + " na bandeja" + (IsElevated ? " (como administrador: extensões em pastas do usuário não são carregadas)" : ""));
            Config = Settings.Load();
            _salvo = Config.Texto();
            // atalho padrão do menu rápido: Win + U (uma vez; quem já escolheu outro, ou tirou, fica como está)
            if (!Config.MenuHotkeyPadrao)
            {
                Config.MenuHotkeyPadrao = true;
                if (!Config.Hotkeys.ContainsKey(MenuHotkeyId)) { Config.Hotkeys[MenuHotkeyId] = "8:85"; Config.MenuHotkey = true; }
            }

            // primeiro o que a pessoa procura logo que entra no Windows: outro Utilo já consegue falar com este, o ícone
            // aparece e os atalhos respondem. Tudo o que lê disco ou monta tela vem depois
            Ouvir(ShowEvent, () => ShowHub(null));
            Ouvir(TemaEvent, TemaDeFora);
            _abrirDepois = fixavel?.Id;
            foreach (var f in Fixaveis) Ouvir(f.Evento, () => AbrirFixavel(f.Id));
            _host = new AddonHost();
            CreateTray();
            Ditado.Mudou += PontoNaBandeja;
            Ditado.Aplicar(Config.Ditado);
            _hotkeys = new Hotkeys();
            _hotkeys.Pressed += id => { if (id == MenuHotkeyId) { ToggleLauncher(); return; } if (id == DitadoService.Id) { AtalhoDoDitado(); return; } var a = Addon.Find(id); if (a != null) LaunchAddon(a); };
            RegistrarAtalhos();
            Log.Write($"bandeja e atalhos prontos em {DesdeQueAbriu()} ms");

            AddonTheme.Install();
            ApplyTheme();
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, __) => Dispatcher.BeginInvoke(new Action(ApplyTheme));
            LigarPontes();
            Addon.CatalogChanged += () => Dispatcher.BeginInvoke(new Action(() => _hub?.CatalogChanged()));
            _ = StartAddonsAsync(logon);

            if (showNow) Dispatcher.BeginInvoke(new Action(() => ShowHub(page)), DispatcherPriority.ApplicationIdle);
        }

        string _salvo;

        static long DesdeQueAbriu()
        {
            using var p = Process.GetCurrentProcess();
            return (long)(DateTime.Now - p.StartTime).TotalMilliseconds;
        }

        const string TemaEvent = "Local\\Utilo.Tema.5C1E";

        /// <summary>O tema foi escolhido no "Quem está usando?", que é outro processo e já o gravou.</summary>
        void TemaDeFora()
        {
            Config.Theme = Settings.Load().Theme;
            ApplyTheme();
        }

        static void Avisar(string evento)
        {
            if (!EventWaitHandle.TryOpenExisting(evento, out var aviso)) return;
            using (aviso) aviso.Set();
        }

        void Ouvir(string evento, Action feito)
        {
            var aviso = new EventWaitHandle(false, EventResetMode.AutoReset, evento);
            new Thread(() => { while (aviso.WaitOne()) Dispatcher.BeginInvoke(feito); }) { IsBackground = true, Name = evento }.Start();
        }

        async System.Threading.Tasks.Task StartAddonsAsync(bool logon)
        {
            try
            {
                await Addon.Housekeeping(Config);
                Addon.Migrate(Config);
                // antes de carregar: a cópia do instalador de teste e o formato antigo (até a 1.1) trocam sozinhos
                foreach (var a in Addon.All.Where(a => a.Installed && a.UpdateAvailable && !_host.IsLoaded(a.Id) && (a.LocalUpdate || a.InstalledStamp.StartsWith("v"))).ToList())
                {
                    var err = await a.InstallAsync();
                    Log.Write("atualizar extensão " + a.Id + ": " + (err ?? "ok"));
                }
            }
            catch (Exception ex) { Log.Write("preparar as extensões: " + ex); }
            Addon.Settling = false;
            if (Config.Texto() != _salvo) Config.Save();
            Inicio.Acertar(Config);
            _hub?.CatalogChanged();
            if (_abrirDepois is { } id) { _abrirDepois = null; AbrirFixavel(id); }
            try
            {
                await _host.SubirAsync(Config);
                ApplySettings(); // o que foi instalado, ligado ou trocado enquanto elas entravam
                Log.Write($"extensões no ar em {DesdeQueAbriu()} ms");
                // o resto espera o Windows terminar de abrir
                if (logon) await System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(45));
                StartMemoryGuard();
                SetupUpdates();
                await Addon.RefreshCatalogAsync();
            }
            catch (Exception ex) { Log.Write("abrir as extensões: " + ex); }
        }

        // ---------------- extensões fixadas na barra de tarefas (Utilo Sound e Utilo Faixas) ----------------

        string _abrirDepois;

        /// <summary>Abre (ou traz para a frente) a janela da extensão. Com o Utilo ainda trocando os arquivos delas, abre assim que terminar.</summary>
        void AbrirFixavel(string id)
        {
            // removida, ou de fora por segurança: a janela do Utilo mostra o que houve
            if (Addon.Find(id) is not { } a || !LaunchAddon(a)) ShowHub("meusapps");
        }

        /// <summary>O Utilo já está aberto: passa o pedido (e o direito de vir para a frente) e sai.</summary>
        static void Pedir(string evento)
        {
            AllowSetForegroundWindow(-1);
            // ele pode ter acabado de começar: o aviso só existe alguns instantes depois
            try
            {
                for (int i = 0; i < 40; i++, Thread.Sleep(100))
                    if (EventWaitHandle.TryOpenExisting(evento, out var ev)) { using (ev) ev.Set(); return; }
                Log.Write(evento + ": o Utilo aberto não respondeu");
            }
            catch (UnauthorizedAccessException ex) { global::Utilo.Addons.Falha.Registrar(ex); }   // aberto como administrador
        }

        /// <summary>Salva e aplica tudo. Devolve as extensões cujo atalho o Windows recusou.</summary>
        public List<string> ApplySettings()
        {
            Config.Save();
            Inicio.Acertar(Config);
            _host.Apply(Config);
            Ditado.Aplicar(Config.Ditado);
            NotifyBlocked();
            var failed = RegistrarAtalhos();
            if (_watcher == null) { _watcher = new FileInUseWatcher(); _watcher.Detected += OnFileInUse; }
            _watcher.Enabled = Config.AvisoArquivoEmUso && !IsElevated;
            return failed;
        }

        List<string> RegistrarAtalhos()
        {
            var failed = _hotkeys.Apply(Config.Hotkeys.Where(kv => kv.Key == MenuHotkeyId ? Config.MenuHotkey : kv.Key == DitadoService.Id ? Config.Ditado : Addon.Find(kv.Key)?.Installed == true).ToDictionary(kv => kv.Key, kv => kv.Value));
            foreach (var f in failed) Log.Write("atalho recusado pelo Windows: " + f);
            return failed;
        }

        bool _blockedNotified;

        /// <summary>Avisa uma vez por sessão que extensões ficaram de fora, em vez de elas só sumirem.</summary>
        void NotifyBlocked()
        {
            if (_blockedNotified) return;
            var blocked = Addon.All.Where(a => _host.Blocked(a) != null).ToList();
            if (blocked.Count == 0) return;
            _blockedNotified = true;
            var title = blocked.Count == 1 ? blocked[0].Title + ": não carregou" : $"{blocked.Count} extensões não foram carregadas";
            Balloon(title, IsElevated ? AddonHost.BlockedElevated : AddonHost.BlockedChanged, false);
        }

        bool? _light;

        /// <summary>Aplica o tema escolhido (ou o do Windows, no automático). Trocou: recria a janela principal nas cores novas.</summary>
        public void ApplyTheme()
        {
            Utilo.Addons.ThemeKit.Choice = Config.Theme ?? "auto";
            foreach (var (dona, tema) in Config.TemasDasJanelas) Utilo.Addons.ThemeKit.Por(dona, tema);
            bool light = Utilo.Addons.ThemeKit.Light;
            if (_light != light) Bordas.Aplicar(light);     // antes das janelas: elas já se refazem com as bordas do tema novo
            AddonTheme.Refresh();
            if (_light == light) return;
            bool first = _light == null;
            _light = light;
            if (first && !light) return; // o XAML já vem nas cores do escuro
            Dispatcher.BeginInvoke(new Action(() => _avisoNovo?.Pintar()), DispatcherPriority.Background);     // com os recursos já trocados
            try
            {
                var dict = Utilo.Addons.ThemeKit.Load(typeof(App).Assembly, "HubTheme.xaml.txt");
                if (dict != null) Resources.MergedDictionaries[0] = dict;
            }
            catch (Exception ex) { Log.Write("tema: " + ex.Message); }
            if (_hub == null) return;
            var old = _hub;
            bool visible = old.IsVisible, active = old.IsActive, minimized = old.WindowState == WindowState.Minimized;
            _hub = new HubWindow(this);
            try
            {
                _hub.TakePlaceOf(old);
                if (visible) _hub.ShowQuietly(old.CurrentPage, active, minimized);
            }
            catch (Exception ex) { Log.Write("tema (janela): " + ex.Message); }
            old.Dispose();
        }

        /// <summary>
        /// O tema das janelas de uma extensão. Igual ao do Utilo é o mesmo que não ter um próprio: ela volta a acompanhar o dele.
        /// </summary>
        public void EscolherTema(string dona, string tema)
        {
            if (dona == Utilo.Addons.ThemeKit.Dona) Config.Theme = tema;
            else if (tema == (Config.Theme ?? "auto")) { Config.TemasDasJanelas.Remove(dona); Utilo.Addons.ThemeKit.Por(dona, null); }
            else Config.TemasDasJanelas[dona] = tema;
            Config.Save();
            ApplyTheme();
        }

        public void ShowHub(string page)
        {
            long before = PrivateMB();
            _hub ??= new HubWindow(this);
            try { _hub.BringUp(page); }
            catch (Exception ex)
            {
                // nunca deixa a bandeja "presa": descarta a janela com problema e abre uma nova
                Log.Write("tela: " + ex.Message);
                try { _hub.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                _hub = new HubWindow(this);
                _hub.BringUp(page);
            }
            // registra a memória ao abrir a tela e alguns segundos depois (para achar qualquer pulo)
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            t.Tick += (_, __) => { t.Stop(); Log.Write($"tela aberta ({page ?? "loja"}): memória {before} MB -> {PrivateMB()} MB"); };
            t.Start();
        }

        static long PrivateMB()
        {
            try { using var p = Process.GetCurrentProcess(); return p.PrivateMemorySize64 / (1024 * 1024); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return 0; }
        }

        DispatcherTimer _memTimer;
        long _memLogged;

        /// <summary>
        /// Vigia de memória: o Utilo normal fica em 150 a 300 MB. Se um dia passar de 3 GB (já aconteceu uma vez de
        /// reservar 52 GB e travar o PC), ele anota o que estava aberto e reabre sozinho na bandeja, devolvendo a memória.
        /// </summary>
        void StartMemoryGuard()
        {
            _memTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            _memTimer.Tick += (_, __) =>
            {
                long mb = PrivateMB();
                if (mb > 1024 && mb > _memLogged + 512)
                {
                    _memLogged = mb;
                    var open = string.Join(", ", Windows.Cast<Window>().Where(w => w.IsVisible).Select(w => w.GetType().Name + (w.WindowState == WindowState.Maximized ? " (maximizada)" : "")));
                    Log.Write($"memória alta: {mb} MB; janelas abertas: {(open.Length > 0 ? open : "nenhuma")}");
                }
                if (mb > 3072)
                {
                    _memTimer.Stop();
                    Log.Write("memória passou de 3 GB: reabrindo o Utilo para devolver a memória");
                    try { Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--restart --tray") { UseShellExecute = false }); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    ExitApp();
                }
            };
            _memTimer.Start();
        }

        /// <summary>Aciona a ferramenta de uma extensão (linha de Meus Apps, favorito ou atalho de teclado).</summary>
        public bool LaunchAddon(Addon a)
        {
            if (a.Id == DitadoService.Id) { Ditado.Clique(); return true; }
            if (!a.Installed) return false;
            // logo depois de abrir, com os arquivos das extensões ainda sendo trocados: abre assim que terminar
            if (Addon.Settling) { _abrirDepois = a.Id; return true; }
            if (Config.Paused.Remove(a.Id)) ApplySettings();
            if (_host.Launch(a)) return true;
            NotifyBlocked();
            return false;
        }

        /// <summary>Instala pela Loja e já deixa rodando.</summary>
        public async System.Threading.Tasks.Task<string> InstallAddon(Addon a)
        {
            if (a.Removed && a.OnDisk)
            {
                // removida nesta sessão e instalada de novo: a DLL ainda está aqui, só volta a rodar
                a.Removed = false;
                Config.PendingRemoval.Remove(a.Id);
                if (a.UpdateAvailable) { var e = await a.UpdateAsync(staged: true); if (e != null) return e; }
                ApplySettings();
                return null;
            }
            var err = await a.InstallAsync(staged: _host.IsLoaded(a.Id));
            if (err != null) return err;
            Config.PendingRemoval.Remove(a.Id);
            Config.Paused.Remove(a.Id);
            ApplySettings();
            return null;
        }

        /// <summary>Baixa a versão nova. Se a extensão já estava carregada, o Utilo reabre sozinho para trocar.</summary>
        public async System.Threading.Tasks.Task<string> UpdateAddon(Addon a)
        {
            bool loaded = _host.IsLoaded(a.Id);
            var err = await a.UpdateAsync(staged: loaded);
            if (err != null) return err;
            if (loaded) Restart("meusapps");
            else ApplySettings();
            return null;
        }

        public void RemoveAddon(Addon a)
        {
            _host.Stop(a);
            Config.Pinned.Remove(a.Id);
            Config.Hotkeys.Remove(a.Id);
            Config.Paused.Remove(a.Id);
            if (_host.IsLoaded(a.Id))
            {
                a.Removed = true;
                if (!Config.PendingRemoval.Contains(a.Id)) Config.PendingRemoval.Add(a.Id);
            }
            else
            {
                try { Directory.Delete(a.Dir, true); } catch (Exception ex) { Log.Write("remover " + a.Id + ": " + ex.Message); a.Removed = true; Config.PendingRemoval.Add(a.Id); }
            }
            ApplySettings();
        }

        /// <summary>Fecha e abre o Utilo de novo (para trocar DLLs de extensões em uso).</summary>
        public void Restart(string page)
        {
            try { Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--restart --hub " + page) { UseShellExecute = false }); }
            catch (Exception ex) { Log.Write("reabrir: " + ex.Message); return; }
            ExitApp();
        }

        FlyoutWindow _attached;

        // o Windows mostrou "Arquivo em Uso": o Utilo aparece do lado com quem está usando
        void OnFileInUse(IntPtr dialog, List<string> paths)
        {
            if (_attached != null && _attached.IsOpen && _attached.Dialog == dialog) return;
            _attached ??= new FlyoutWindow(new FlyoutVM(), FlyoutMode.Attached);
            _attached.AttachTo(dialog, paths);
        }

        // ---------------- atualizações (pelos lançamentos do GitHub, igual ao Vitals) ----------------

        DispatcherTimer _updateTimer;
        AvisoDeAtualizacao _avisoNovo;
        int _semInternet;

        void SetupUpdates()
        {
            var cur = Updater.CurrentText;
            if (Config.LastRunVersion != cur)
            {
                bool before = Config.LastRunVersion != null;
                Config.LastRunVersion = cur;
                Config.Save();
                if (before)
                    Dispatcher.BeginInvoke(new Action(() => Balloon($"Utilo atualizado para a versão {cur}", "Veja o que mudou em Notas de atualização.")), DispatcherPriority.ApplicationIdle);
            }
            Updater.UpdateReady += info => Dispatcher.BeginInvoke(new Action(() => _hub?.RefreshUpdates()));
            // primeira verificação alguns segundos depois de abrir, depois a cada 1 hora, em segundo plano
            _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            _updateTimer.Tick += async (s, e) =>
            {
                _updateTimer.Interval = TimeSpan.FromHours(1);
                if (!Config.AutoUpdate) return;
                await ProcurarVersao();
                await AutoUpdateAddonsAsync();
            };
            _updateTimer.Start();
            // extensão em uso que já baixou a versão nova: troca quando ninguém estiver mexendo no PC
            _quietTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _quietTimer.Tick += (s, e) => TryQuietRestart();
            _quietTimer.Start();
        }

        async System.Threading.Tasks.Task ProcurarVersao()
        {
            var (r, info) = await Updater.CheckAsync();
            // o PC acabou de ligar e a rede ainda não entrou: tenta de novo logo, sem esperar a hora cheia
            if (r == Updater.Result.Offline) { if (_semInternet++ < 5) { _updateTimer.Stop(); _updateTimer.Interval = TimeSpan.FromMinutes(2); _updateTimer.Start(); } return; }
            _semInternet = 0;
            if (r != Updater.Result.Found) return;
            _hub?.RefreshUpdates();
            if (Config.VersaoAdiada == info.Version.ToString() && DateTime.UtcNow - Config.AdiadaEm < TimeSpan.FromDays(1))
            {
                await Updater.DownloadAsync(info);      // "Instalar depois": o que faltou baixar (sem internet, PC desligado no meio) termina agora
                return;
            }
            Avisar(info);
        }

        void Avisar(UpdateInfo info)
        {
            if (_avisoNovo != null) return;
            _avisoNovo = new AvisoDeAtualizacao(info, AtualizarAsync, () => Adiar(info));
            _avisoNovo.Closed += (_, __) => _avisoNovo = null;
            _avisoNovo.Pedir();
        }

        /// <summary>"Instalar depois": baixa e confere em segundo plano. Quando a pessoa mandar atualizar, o instalador já está pronto.</summary>
        void Adiar(UpdateInfo info)
        {
            Config.VersaoAdiada = info.Version.ToString(); Config.AdiadaEm = DateTime.UtcNow; Config.Save();
            _ = Updater.DownloadAsync(info);
        }

        /// <summary>
        /// Baixa se ainda não baixou, confere o SHA-256 e abre o instalador, que fecha o Utilo e abre de novo no fim. Devolve null quando deu certo (o
        /// Utilo já está fechando) ou o que dizer à pessoa.
        /// </summary>
        public async System.Threading.Tasks.Task<string> AtualizarAsync(UpdateInfo info, IProgress<double> andamento)
        {
            if (await Updater.DownloadAsync(info, andamento) && InstallUpdate()) return null;
            return Updater.Erro ?? "A atualização foi cancelada.";
        }

        /// <summary>O que as extensões pedem ao Utilo, e o clique nas notificações.</summary>
        void LigarPontes()
        {
            // as extensões (Lembretes) avisam pela notificação do Windows saindo do ícone do Utilo
            AppDomain.CurrentDomain.SetData("Utilo.Notificar", new Action<string, string, Action>((t, m, click) => Dispatcher.BeginInvoke(new Action(() =>
            {
                Balloon(t, m);
                _balloonClick = click;
            }))));
            // a engrenagem de cada janela escolhe o tema dela
            ThemeKit.AoEscolher(EscolherTema);
            // as extensões avisam quando soltaram algo grande (a Tela de Descanso ao sumir): a memória volta ao Windows
            AppDomain.CurrentDomain.SetData("Utilo.Aliviar", new Action(() => Dispatcher.BeginInvoke(new Action(Memoria.Aliviar), DispatcherPriority.ApplicationIdle)));
            // as extensões pedem a tela completa delas dentro do Utilo (a engrenagem do painel)
            AppDomain.CurrentDomain.SetData("Utilo.AbrirConfig", new Action<string>(id => Dispatcher.BeginInvoke(new Action(() =>
            {
                var a = Addon.Find(id);
                if (a == null) return;
                ShowHub("meusapps");
                _hub?.ShowConfig(a);
            }))));
            // o Utilo Sound pede a tela que instala os drivers da VB-Audio
            AppDomain.CurrentDomain.SetData("Utilo.PrepararSom", new Action(() => Dispatcher.BeginInvoke(new Action(() =>
            {
                ShowHub("meusapps");
                _hub?.PrepararSom(false);
            }))));
            // o Utilo RGB precisa abrir com o Windows para um efeito continuar: sem valor só lê; com valor, a pessoa ligou ou desligou lá
            AppDomain.CurrentDomain.SetData("Utilo.InicioComWindows", new Func<bool?, bool>(quer =>
            {
                if (quer is { } sim && sim != Config.StartWithWindows) { Config.StartWithWindows = sim; ApplySettings(); Inicio.Acertar(Config, pelaPessoa: true); }
                return Config.StartWithWindows;
            }));
            // o OpenRGB como administrador, para o Utilo RGB alcançar as memórias: a extensão chama fora da linha da interface
            AppDomain.CurrentDomain.SetData("Utilo.OpenRgbAdmin", new Func<string, string, int>(OpenRgbAdmin.Pedir));
            // a mesma, sem o som do Windows (a extensão toca o próprio sino e depois fala)
            AppDomain.CurrentDomain.SetData("Utilo.NotificarMudo", new Action<string, string, Action>((t, m, click) => Dispatcher.BeginInvoke(new Action(() =>
            {
                Balloon(t, m, true);
                _balloonClick = click;
            }))));
            _tray.BalloonClicked += () => Dispatcher.BeginInvoke(new Action(() =>
            {
                var click = _balloonClick; _balloonClick = null;
                if (click != null) { try { click(); } catch (Exception ex) { Log.Write("notificação: " + ex.Message); } }
                else ShowHub(null);
            }));
        }

        // extensões instaladas com versão nova: as que não estão carregadas trocam na hora,
        // as que estão em uso ficam baixadas e entram quando o Utilo reabrir
        async System.Threading.Tasks.Task AutoUpdateAddonsAsync()
        {
            try
            {
                await Addon.RefreshCatalogAsync();
                bool changed = false;
                foreach (var a in Addon.All.Where(a => a.UpdateAvailable).ToList())
                {
                    var err = await a.UpdateAsync(staged: _host.IsLoaded(a.Id));
                    Log.Write("atualizar extensão " + a.Id + " sozinho: " + (err ?? "ok"));
                    changed |= err == null;
                }
                if (changed) { ApplySettings(); _hub?.CatalogChanged(); }
            }
            catch (Exception ex) { Log.Write("atualizar extensões: " + ex.Message); }
        }

        Action _balloonClick;
        DispatcherTimer _quietTimer;

        /// <summary>
        /// Uma extensão que estava aberta ficou com a versão nova esperando. Para ela entrar sem pedir nada, o Utilo
        /// reabre sozinho (sem mostrar janela) quando o PC está parado há 5 minutos, com a janela do Utilo fechada,
        /// nenhuma janela de extensão na tela e nada em tela cheia (vídeo, jogo, apresentação).
        /// </summary>
        void TryQuietRestart()
        {
            try
            {
                if (!Config.AutoUpdate || !Addon.All.Any(a => a.Staged)) return;
                if (IdleTime() < TimeSpan.FromMinutes(5)) return;
                if (Windows.Cast<Window>().Any(w => w.IsVisible && w.ActualWidth > 1 && w.Left > -10000)) return;
                if (!TelaCheia.Livre()) return;
                Log.Write("reabrindo sozinho para trocar extensões: " + string.Join(", ", Addon.All.Where(a => a.Staged).Select(a => a.Id)));
                _quietTimer.Stop();
                Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--restart --tray") { UseShellExecute = false });
                ExitApp();
            }
            catch (Exception ex) { Log.Write("reabrir sozinho: " + ex.Message); }
        }

        static TimeSpan IdleTime()
        {
            var li = new LASTINPUTINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<LASTINPUTINFO>() };
            if (!GetLastInputInfo(ref li)) return TimeSpan.Zero;
            return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - li.dwTime));
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        void Balloon(string title, string text, bool silent = false)
        {
            _balloonClick = null;
            try { _tray?.ShowBalloon(title, text, silent); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        /// <summary>Roda o instalador baixado e fecha o Utilo; o instalador abre ele de novo no fim.</summary>
        public bool InstallUpdate()
        {
            if (!Updater.Install()) return false;
            ExitApp();
            return true;
        }

        TrayLauncher _launcher;
        /// <summary>Chave do atalho do menu rápido em Config.Hotkeys (as outras chaves são ids de extensões).</summary>
        public const string MenuHotkeyId = "utilo.menu";

        /// <summary>Abre o menu rápido no centro da barra; se já estiver aberto, fecha.</summary>
        void ToggleLauncher()
        {
            if (_launcher != null) { _launcher.Retract(); return; }
            if ((DateTime.Now - TrayLauncher.LastClosed).TotalMilliseconds < 300) return;
            _launcher = new TrayLauncher(this);
            _launcher.Closed += (_, __) => _launcher = null;
            _launcher.Show();
            _launcher.Activate();
        }

        internal DitadoService Ditado { get; } = new();

        void AtalhoDoDitado()
        {
            if (Hotkeys.TryParse(Config.Hotkeys.GetValueOrDefault(DitadoService.Id), out _, out int tecla)) Ditado.Atalho(tecla, Config.DitadoSegurar);
        }

        System.Drawing.Icon _trayOuvindo;

        /// <summary>Com o microfone do Ditado aberto, o ícone da bandeja ganha um ponto azul.</summary>
        void PontoNaBandeja()
        {
            if (Ditado.Ouvindo && _trayOuvindo == null)
            {
                using var b = _trayIcon.ToBitmap();
                using (var g = System.Drawing.Graphics.FromImage(b))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    float d = b.Width * 0.5f;
                    g.FillEllipse(System.Drawing.Brushes.White, b.Width - d, b.Height - d, d - 0.5f, d - 0.5f);
                    using var azul = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(0, 120, 212));
                    g.FillEllipse(azul, b.Width - d + 1, b.Height - d + 1, d - 2.5f, d - 2.5f);
                }
                _trayOuvindo = System.Drawing.Icon.FromHandle(b.GetHicon());     // um só, guardado até o Utilo fechar
            }
            _tray?.Update(Ditado.Ouvindo ? _trayOuvindo : _trayIcon, Ditado.Ouvindo ? "Utilo: Ditado ouvindo" : "Utilo");
        }

        void CreateTray()
        {
            try { _trayIcon = new System.Drawing.Icon(GetResourceStream(new Uri("pack://application:,,,/Assets/utilo.ico")).Stream, Forms.SystemInformation.SmallIconSize); }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); _trayIcon = System.Drawing.SystemIcons.Application; }
            // ícone próprio (GUID do Utilo), nasce dentro da setinha dos ícones ocultos
            _tray = new Utilo.Addons.GuidTrayIcon(Utilo.Addons.GuidTrayIcon.UtiloGuid, "Utilo", visible: false);
            _tray.Clicked += b => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (b == 0)
                {
                    // painel rápido no centro da barra; clicar de novo fecha
                    ToggleLauncher();
                }
                else if (b == 2)
                {
                    Utilo.Addons.TrayMenu.Show(new[]
                    {
                        new Utilo.Addons.TrayMenu.Item { Glyph = "\uE8A7", Text = "Abrir o Utilo", Act = () => ShowHub(null) },
                        new Utilo.Addons.TrayMenu.Item { Glyph = "\uE713", Text = "Configurações", Act = () => ShowHub("config") },
                        Utilo.Addons.TrayMenu.Item.Sep(),
                        new Utilo.Addons.TrayMenu.Item { Glyph = "\uE711", Text = "Sair do Utilo", Act = ExitApp },
                    });
                }
            }));
            _tray.Update(_trayIcon, "Utilo");
        }

        public void ExitApp()
        {
            try { _host?.StopAll(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { _hotkeys?.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Ditado.Dispose();
            try { if (_watcher != null) _watcher.Enabled = false; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            if (_tray != null) { _tray.Dispose(); _tray = null; }
            Shutdown();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        protected override void OnExit(ExitEventArgs e)
        {
            try { _host?.StopAll(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { _tray?.Dispose(); _tray = null; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            base.OnExit(e);
            Utilo.Addons.RegistroDisco.Descarregar();
        }
    }
}
