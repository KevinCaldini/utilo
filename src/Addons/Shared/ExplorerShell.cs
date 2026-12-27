using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Utilo.Addons
{
    /// <summary>Atalho de teclado global (WH_KEYBOARD_LL). O callback roda na thread da interface e precisa ser rápido.</summary>
    public sealed class KeyboardHook : IDisposable
    {
        public delegate bool KeyHandler(int vk, bool down, bool repeat);
        readonly KeyHandler _handler;
        readonly HookProc _proc;
        IntPtr _hook;
        readonly HashSet<int> _down = new();

        public KeyboardHook(KeyHandler handler)
        {
            _handler = handler;
            _proc = Callback;
            _hook = SetWindowsHookEx(13, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) Trace("hook falhou: " + Marshal.GetLastWin32Error());
        }

        IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                    bool injected = (info.flags & 0x10) != 0;
                    if (!injected)
                    {
                        bool down = msg == 0x100 || msg == 0x104;
                        bool repeat = down && !_down.Add(info.vkCode);
                        if (!down) _down.Remove(info.vkCode);
                        if (_handler(info.vkCode, down, repeat)) return (IntPtr)1;
                    }
                }
                catch (Exception ex) { Trace("hook: " + ex.Message); }
            }
            return CallNextHookEx(_hook, code, wParam, lParam);
        }

        public void Dispose()
        {
            if (_hook != IntPtr.Zero) { UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
        }

        public static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
        public static bool Ctrl => IsDown(0x11);
        public static bool Shift => IsDown(0x10);
        public static bool Alt => IsDown(0x12);
        public static bool Win => IsDown(0x5B) || IsDown(0x5C);

        delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public int vkCode, scanCode, flags, time; public IntPtr extra; }
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        public static void Trace(string msg) => Shell.Log(msg);
    }

    public enum ExplorerKind { None, Window, Desktop }

    /// <summary>Conversa com o Explorador de Arquivos: janela ativa, aba ativa, seleção e pasta atual.</summary>
    public static class Shell
    {
        public static string LogName = "complementos";

        /// <summary>Registro: vai para uma fila e é gravado em segundo plano (nunca trava a tela com disco).</summary>
        public static void Log(string msg) => RegistroDisco.Escrever(LogName, msg);

        /// <summary>
        /// O Explorador está na frente e o foco está na lista de arquivos (não renomeando, nem na barra de endereço/pesquisa)?
        /// Rápido o suficiente para rodar dentro do hook de teclado.
        /// </summary>
        public static ExplorerKind ForegroundFileList(out IntPtr top)
        {
            top = GetForegroundWindow();
            if (top == IntPtr.Zero) return ExplorerKind.None;
            var cls = ClassOf(top);
            ExplorerKind kind = cls == "CabinetWClass" || cls == "ExploreWClass" ? ExplorerKind.Window
                              : cls == "Progman" || cls == "WorkerW" ? ExplorerKind.Desktop : ExplorerKind.None;
            if (kind == ExplorerKind.None) return kind;

            uint tid = GetWindowThreadProcessId(top, out _);
            var gti = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
            if (!GetGUIThreadInfo(tid, ref gti)) return ExplorerKind.None;
            if (gti.hwndCaret != IntPtr.Zero) return ExplorerKind.None; // tem cursor de texto: está digitando
            var focus = ClassOf(gti.hwndFocus);
            if (focus == "DirectUIHWND" || focus == "SysListView32")
            {
                // a lista de arquivos fica dentro de SHELLDLL_DefView; a barra de comandos e a pesquisa também são DirectUIHWND
                for (var p = GetParent(gti.hwndFocus); p != IntPtr.Zero; p = GetParent(p))
                    if (ClassOf(p) == "SHELLDLL_DefView") return kind;
            }
            return ExplorerKind.None;
        }

        public static string ClassOf(IntPtr h)
        {
            if (h == IntPtr.Zero) return "";
            var sb = new StringBuilder(128);
            GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }

        /// <summary>Objeto da aba ativa (InternetExplorer/ShellBrowserWindow) para a janela do Explorador, ou da área de trabalho.</summary>
        public static dynamic ActiveView(IntPtr top, ExplorerKind kind)
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            dynamic shell = Activator.CreateInstance(type);
            try
            {
                if (kind == ExplorerKind.Desktop)
                {
                    var sw = (IShellWindows)shell.Windows();
                    object loc = 0; // CSIDL_DESKTOP
                    object root = null;
                    return sw.FindWindowSW(ref loc, ref root, 8 /*SWC_DESKTOP*/, out _, 1 /*SWFO_NEEDDISPATCH*/);
                }

                IntPtr activeTab = FindWindowEx(top, IntPtr.Zero, "ShellTabWindowClass", null);
                dynamic windows = shell.Windows();
                dynamic fallback = null;
                int n = windows.Count;
                for (int i = 0; i < n; i++)
                {
                    dynamic w = null;
                    try { w = windows.Item(i); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    if (w == null) continue;
                    long hwnd;
                    try { hwnd = (long)w.HWND; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); continue; }
                    if (hwnd != top.ToInt64()) continue;
                    fallback ??= w;
                    if (activeTab == IntPtr.Zero) return w;
                    try
                    {
                        var sp = (IServiceProvider)w;
                        var sid = SID_STopLevelBrowser; var iid = typeof(IShellBrowserWindow).GUID;
                        if (sp.QueryService(ref sid, ref iid, out object sb) == 0 && sb is IShellBrowserWindow b)
                        {
                            b.GetWindow(out IntPtr tab);
                            Marshal.ReleaseComObject(b);
                            if (tab == activeTab) return w;
                        }
                    }
                    catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                }
                return fallback;
            }
            catch (Exception ex) { Log("ActiveView: " + ex.Message); return null; }
        }

        public static List<string> SelectedPaths(dynamic view)
        {
            var list = new List<string>();
            if (view == null) return list;
            try
            {
                dynamic doc = view.Document;
                dynamic items = doc.SelectedItems();
                int n = items.Count;
                for (int i = 0; i < n; i++)
                {
                    try { string p = items.Item(i).Path; if (!string.IsNullOrEmpty(p)) list.Add(p); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                }
                // o item com foco primeiro
                try
                {
                    string f = doc.FocusedItem?.Path;
                    if (f != null && list.Remove(f)) list.Insert(0, f);
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            catch (Exception ex) { Log("SelectedPaths: " + ex.Message); }
            return list;
        }

        public static string FolderPath(dynamic view)
        {
            if (view == null) return null;
            try
            {
                string p = view.Document.Folder.Self.Path;
                return Directory.Exists(p) ? p : null;
            }
            catch (Exception ex) { Log("FolderPath: " + ex.Message); return null; }
        }

        /// <summary>Lista os arquivos da pasta na ordem em que o Explorador está mostrando.</summary>
        public static List<string> ViewOrder(dynamic view)
        {
            var list = new List<string>();
            try
            {
                dynamic items = view.Document.Folder.Items();
                int n = items.Count;
                if (n > 5000) return list;
                for (int i = 0; i < n; i++)
                {
                    try { dynamic it = items.Item(i); if (!(bool)it.IsFolder) list.Add((string)it.Path); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return list;
        }

        public static bool Select(dynamic view, string fileName)
        {
            try
            {
                dynamic doc = view.Document;
                dynamic item = doc.Folder.ParseName(fileName);
                if (item == null) return false;
                doc.SelectItem(item, 1 | 4 | 8 | 16); // seleciona, tira o resto, mostra e foca
                return true;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }

        static readonly Guid SID_STopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IServiceProvider
        {
            [PreserveSig] int QueryService(ref Guid service, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object obj);
        }

        // IShellBrowser (só o primeiro método, herdado de IOleWindow)
        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellBrowserWindow
        {
            void GetWindow(out IntPtr hwnd);
        }

        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IShellWindows
        {
            int Count { get; }
            [return: MarshalAs(UnmanagedType.IDispatch)] object Item([MarshalAs(UnmanagedType.Struct)] object index);
            [return: MarshalAs(UnmanagedType.IUnknown)] object _NewEnum();
            void Register();
            void RegisterPending();
            void Revoke();
            void OnNavigate();
            void OnActivated();
            [return: MarshalAs(UnmanagedType.IDispatch)]
            object FindWindowSW([MarshalAs(UnmanagedType.Struct)] ref object loc, [MarshalAs(UnmanagedType.Struct)] ref object locRoot, int swClass, out int hwnd, int options);
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        struct GUITHREADINFO
        {
            public int cbSize, flags;
            public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
            public RECT rcCaret;
        }

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    }

    /// <summary>
    /// Registro em %LocalAppData%\Utilo\logs\utilo-AAAAMMDD.log (um arquivo por dia, guarda 7 dias). As linhas
    /// entram numa fila e uma tarefa de fundo grava (com data, hora e o nome de quem escreveu).
    /// </summary>
    /// <summary>
    /// Registro de falhas que antes eram engolidas em silêncio. Cada local (arquivo:linha) grava no máximo uma vez por
    /// minuto, e o total fica limitado a 120 linhas por minuto, para um erro repetido em laço não encher o disco.
    /// </summary>
    static class Falha
    {
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _ultimo = new();
        static long _janela;
        static int _naJanela;

        public static void Registrar(Exception ex,
            [System.Runtime.CompilerServices.CallerFilePath] string arquivo = "",
            [System.Runtime.CompilerServices.CallerMemberName] string membro = "",
            [System.Runtime.CompilerServices.CallerLineNumber] int linha = 0)
        {
            try
            {
                long agora = Environment.TickCount64;
                string local = Path.GetFileName(arquivo) + ":" + linha;
                if (_ultimo.TryGetValue(local, out var t) && agora - t < 60_000) return;
                _ultimo[local] = agora;
                long jan = agora / 60_000;
                if (System.Threading.Interlocked.Exchange(ref _janela, jan) != jan) System.Threading.Interlocked.Exchange(ref _naJanela, 0);
                if (System.Threading.Interlocked.Increment(ref _naJanela) > 120) return;
                string asm = typeof(Falha).Assembly.GetName().Name;
                RegistroDisco.Escrever(asm, $"{local} {membro}: {ex?.GetType().Name}{(ex is COMException ? $" 0x{ex.HResult:X8}" : "")}: {ex?.Message}");
            }
            catch (Exception) { /* o registro de falhas nunca pode derrubar quem o chamou */ }
        }
    }

    /// <summary>Gravação segura em disco: escreve num arquivo temporário e troca no fim (nunca fica pela metade).</summary>
    public static class Disk
    {
        // arquivos ilegíveis que não deu para renomear: ninguém grava por cima deles
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _protegidos = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Grava em .tmp, garante no disco e troca de uma vez, guardando a versão anterior em .bak.</summary>
        public static void WriteAtomic(string path, string text)
        {
            if (_protegidos.ContainsKey(path)) throw new IOException("arquivo ilegível preservado, nada foi gravado por cima: " + path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var bytes = new UTF8Encoding(false).GetBytes(text);
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true); // sem isso uma queda de energia deixa o arquivo novo vazio
            }
            if (File.Exists(path))
            {
                try { File.Replace(tmp, path, path + ".bak", true); return; }
                catch (IOException) { } // disco/antivírus segurando o .bak: troca sem ele
                catch (UnauthorizedAccessException) { }
            }
            File.Move(tmp, path, true);
        }

        /// <summary>
        /// Lê as opções: o arquivo, ou a cópia .bak se ele estiver faltando, vazio ou não passar em "valido"
        /// (gravação interrompida). Nulo se nenhum servir.
        /// </summary>
        public static string ReadWithBackup(string path, Func<string, bool> valido = null) => ReadWithBackup(path, valido, out _);

        static string ReadWithBackup(string path, Func<string, bool> valido, out string origem)
        {
            origem = null;
            foreach (var p in new[] { path, path + ".bak" })
            {
                for (int i = 0; i < 4; i++)
                {
                    try
                    {
                        if (!File.Exists(p)) break;
                        var t = File.ReadAllText(p);
                        if (string.IsNullOrWhiteSpace(t) || (valido != null && !valido(t))) break;
                        origem = p;
                        return t;
                    }
                    // antivírus ou sincronização segurando o arquivo por um instante: tenta de novo
                    catch (IOException) { System.Threading.Thread.Sleep(60); }
                    catch (UnauthorizedAccessException) { System.Threading.Thread.Sleep(60); }
                }
            }
            return null;
        }

        /// <summary>
        /// Lê um JSON de dados com a cópia .bak de reserva. Nulo na primeira vez (não há arquivo) ou se nada servir.
        /// Arquivo que existe e não dá para ler é renomeado para ".corrompido" antes de qualquer gravação nova.
        /// </summary>
        public static T Load<T>(string path, System.Text.Json.JsonSerializerOptions options = null) where T : class
        {
            _protegidos.TryRemove(path, out _);
            T value = null;
            bool Valido(string t)
            {
                try { value = System.Text.Json.JsonSerializer.Deserialize<T>(t, options); return value != null; }
                catch (Exception ex) { Falha.Registrar(ex); return false; }
            }
            ReadWithBackup(path, Valido, out var origem);
            if (origem == path) return value;
            Quarentena(path, path);
            if (origem == null) Quarentena(path + ".bak", path);
            return value;
        }

        static void Quarentena(string arquivo, string dono)
        {
            if (!File.Exists(arquivo)) return;
            var destino = $"{arquivo}.{DateTime.Now:yyyyMMdd-HHmmss-fff}.corrompido";
            try
            {
                File.Move(arquivo, destino);
                RegistroDisco.Escrever("disco", $"arquivo ilegível guardado como {destino}");
            }
            catch (Exception ex)
            {
                _protegidos[dono] = 0;
                RegistroDisco.Escrever("disco", $"arquivo ilegível e preso ({ex.Message}): {arquivo} não será gravado por cima");
            }
        }

        public static string AppData(string sub)
        {
            var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", sub);
            Directory.CreateDirectory(d);
            return d;
        }
    }

    /// <summary>Por que o "Stop" da extensão foi chamado: a pessoa a desligou, ou o Utilo está só fechando.</summary>
    static class Desligamento
    {
        public const string Chave = "Utilo.Desligamento";

        public static bool PelaPessoa(string id)
        {
            switch (AppDomain.CurrentDomain.GetData(Chave) as string)
            {
                case "pessoa": return true;
                case "fechando": return false;
            }
            // Utilo antigo (não diz o motivo): vale a lista de pausadas do config.json
            try
            {
                var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", "config.json");
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f));
                return doc.RootElement.TryGetProperty("Paused", out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Array
                    && p.EnumerateArray().Any(x => x.GetString() == id);
            }
            catch (Exception ex) { Falha.Registrar(ex); return false; }
        }
    }

    static class RegistroDisco
    {
        const int PorMinuto = 300;                  // linhas de cada DLL; um erro em laço não enche o disco
        const long MaxBytes = 5 * 1024 * 1024;      // por arquivo; o dia guarda o atual e o anterior (.1.log)
        const int MaxFila = 2000;                   // disco sem responder: a memória não cresce sem parar

        static readonly System.Collections.Concurrent.ConcurrentQueue<string> _fila = new();
        static int _gravando;
        static DateTime _limpouEm;
        static readonly object _conta = new();
        static long _minuto;
        static int _noMinuto, _descartadas;
        // uma trava só para o processo inteiro: cada DLL tem a sua fila, mas o arquivo é o mesmo
        static readonly object _disco = TravaDoProcesso();
        // cada DLL tem a sua própria fila: todas se inscrevem aqui para Descarregar() esvaziar o processo inteiro
        const string Todas = "Utilo.Descarregar";

        static object TravaDoProcesso()
        {
            const string chave = "Utilo.Log.Trava";
            lock (AppDomain.CurrentDomain)
            {
                var o = AppDomain.CurrentDomain.GetData(chave);
                if (o == null) AppDomain.CurrentDomain.SetData(chave, o = new object());
                return o;
            }
        }

        static RegistroDisco()
        {
            lock (AppDomain.CurrentDomain)
                AppDomain.CurrentDomain.SetData(Todas, Delegate.Combine(AppDomain.CurrentDomain.GetData(Todas) as Action, (Action)DescarregarEsta));
        }

        /// <summary>Grava agora, na linha que chamou, o que ainda está na fila (erro fatal ou Utilo fechando).</summary>
        public static void Descarregar()
        {
            try { (AppDomain.CurrentDomain.GetData(Todas) as Action)?.Invoke(); }
            catch (Exception) { /* o registro nunca derruba o Utilo */ }
        }

        static void DescarregarEsta()
        {
            // espera a gravação de fundo terminar, sem travar o fechamento se o disco não responder
            if (!System.Threading.Monitor.TryEnter(_disco, 2000)) return;
            try { Drenar(); }
            catch (Exception) { /* idem */ }
            finally { System.Threading.Monitor.Exit(_disco); }
        }

        /// <param name="sempre">Erro fatal: entra mesmo com o limite por minuto estourado.</param>
        public static void Escrever(string quem, string msg, bool sempre = false)
        {
            var agora = DateTime.Now;
            lock (_conta)
            {
                long minuto = agora.Ticks / TimeSpan.TicksPerMinute;
                if (minuto != _minuto)
                {
                    if (_descartadas > 0) _fila.Enqueue($"{agora:yyyy-MM-dd HH:mm:ss.fff} [{quem}] {_descartadas} linhas descartadas pelo limite por minuto");
                    _minuto = minuto; _noMinuto = 0; _descartadas = 0;
                }
                if (!sempre && (++_noMinuto > PorMinuto || _fila.Count >= MaxFila)) { _descartadas++; return; }
            }
            _fila.Enqueue($"{agora:yyyy-MM-dd HH:mm:ss.fff} [{quem}] {msg}");
            if (System.Threading.Interlocked.CompareExchange(ref _gravando, 1, 0) == 0)
                System.Threading.Tasks.Task.Run(Gravar);
        }

        static void Gravar()
        {
            try { lock (_disco) Drenar(); }
            catch { /* o registro nunca derruba o Utilo */ }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _gravando, 0);
                if (!_fila.IsEmpty && System.Threading.Interlocked.CompareExchange(ref _gravando, 1, 0) == 0)
                    System.Threading.Tasks.Task.Run(Gravar);
            }
        }

        static void Drenar()
        {
            if (_fila.IsEmpty) return; // sem isso, fechar recriaria a pasta de logs que o desinstalador acabou de apagar
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "logs");
            Directory.CreateDirectory(dir);
            if (_limpouEm != DateTime.Today)
            {
                // uma vez por dia, não só quando o Utilo abre (ele fica semanas ligado)
                _limpouEm = DateTime.Today;
                foreach (var f in Directory.GetFiles(dir, "utilo-*.log"))
                    try { if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-7)) File.Delete(f); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
            }
            var sb = new System.Text.StringBuilder();
            while (_fila.TryDequeue(out var l)) sb.AppendLine(l);
            if (sb.Length == 0) return;
            var path = Path.Combine(dir, $"utilo-{DateTime.Now:yyyyMMdd}.log");
            var b = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    var atual = new FileInfo(path);
                    if (atual.Exists && atual.Length + b.Length > MaxBytes)
                        File.Move(path, Path.ChangeExtension(path, ".1.log"), true);
                    // sem dividir a escrita: dois que gravassem juntos escreveriam um por cima do outro
                    using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
                    fs.Write(b, 0, b.Length);
                    break;
                }
                catch (IOException) { System.Threading.Thread.Sleep(30); } // outro processo do Utilo está gravando
            }
        }
    }
}
