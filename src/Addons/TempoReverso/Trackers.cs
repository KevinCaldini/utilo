using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.TempoReverso
{
    /// <summary>
    /// Janelas de programas: guarda programa, linha de comando, identidade do app e posição de cada janela principal.
    /// Quando ela é destruída (fechada de verdade, não escondida na bandeja), vira um item da linha do tempo.
    /// </summary>
    public sealed class WindowTracker
    {
        sealed class Info { public uint Pid; public string Exe, Args, Aumid, Title, App; public Native.RECT Rect; public bool Max; public DateTime Seen; }

        static readonly HashSet<string> Ignore = new(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "searchhost", "searchapp", "shellexperiencehost", "startmenuexperiencehost", "textinputhost", "lockapp", "consent",
            "applicationframehost_ignored", "systemsettingsbroker", "dwm", "ctfmon", "sihost", "taskmgr_ignored", "utilo", "rundll32", "dllhost",
            "openwith", "pickerhost", "credentialuibroker", "useroobebroker", "widgets", "phoneexperiencehost", "gamebar"
        };

        readonly Dictionary<IntPtr, Info> _known = new();
        readonly List<IntPtr> _hooks = new();
        Native.WinEventProc _proc;
        DispatcherTimer _refresh;
        readonly uint _self = (uint)Environment.ProcessId;

        public void Start()
        {
            _proc = OnEvent;
            foreach (var (a, b) in new[] { (0x8001u, 0x8002u), (0x0003u, 0x0003u), (0x800Cu, 0x800Cu), (0x000Bu, 0x000Bu) })
                _hooks.Add(Native.SetWinEventHook(a, b, IntPtr.Zero, _proc, 0, 0, 0));
            EnumAll();
            _refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _refresh.Tick += (_, __) => { foreach (var h in _known.Keys.ToList()) Update(h, false); };
            _refresh.Start();
        }

        public void Stop()
        {
            _refresh?.Stop();
            foreach (var h in _hooks) if (h != IntPtr.Zero) Native.UnhookWinEvent(h);
            _hooks.Clear();
        }

        void EnumAll()
        {
            for (IntPtr h = Native.GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = Native.GetWindow(h, 2))
                if (Candidate(h)) Update(h, true);
        }

        void OnEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
        {
            if (obj != 0 || child != 0 || h == IntPtr.Zero) return;
            if (ev == 0x8001) { Closed(h); return; }
            if (_known.ContainsKey(h)) { Update(h, false); return; }
            if (Candidate(h)) Update(h, true);
        }

        bool Candidate(IntPtr h)
        {
            if (!Native.IsWindowVisible(h) || Native.GetWindow(h, 4) != IntPtr.Zero) return false;
            int st = Native.GetWindowLong(h, -16), ex = Native.GetWindowLong(h, -20);
            if ((st & 0x00C00000) != 0x00C00000 || (ex & 0x80) != 0 || (ex & 0x08000000) != 0) return false;
            Native.GetWindowRect(h, out var r);
            if (r.R - r.L < 240 || r.B - r.T < 160) return false; // barrinhas e sobreposições não são janelas de verdade
            var cls = Shell.ClassOf(h);
            if (cls is "CabinetWClass" or "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow" or "#32770") return false;
            Native.GetWindowThreadProcessId(h, out uint pid);
            return pid != _self;
        }

        void Update(IntPtr h, bool fresh)
        {
            if (!Native.IsWindow(h)) return;
            if (!_known.TryGetValue(h, out var i))
            {
                Native.GetWindowThreadProcessId(h, out uint pid);
                var exe = Proc.ImagePath(pid);
                if (exe == null) return;
                var name = System.IO.Path.GetFileNameWithoutExtension(exe);
                if (Ignore.Contains(name)) return;
                i = new Info { Pid = pid, Exe = exe, Args = Proc.Arguments(pid, exe), Aumid = Proc.Aumid(h), Seen = DateTime.Now, App = Proc.FriendlyName(exe) };
                _known[h] = i;
            }
            var t = Native.Title(h);
            if (!string.IsNullOrWhiteSpace(t)) i.Title = t;
            if (i.Aumid == null) i.Aumid = Proc.Aumid(h);
            var wp = new Native.WINDOWPLACEMENT { length = Marshal.SizeOf<Native.WINDOWPLACEMENT>() };
            if (Native.GetWindowPlacement(h, ref wp) && wp.showCmd != 2)
            {
                i.Max = wp.showCmd == 3;
                if (!Native.IsIconic(h) && !i.Max) Native.GetWindowRect(h, out i.Rect);
                else if (i.Rect.R == 0) i.Rect = wp.rcNormalPosition;
            }
        }

        void Closed(IntPtr h)
        {
            if (!_known.TryGetValue(h, out var i)) return;
            _known.Remove(h);
            if ((DateTime.Now - i.Seen).TotalSeconds < 2 || string.IsNullOrWhiteSpace(i.Title)) return;
            History.Add(new Ev
            {
                Kind = "janela", Title = i.Title, App = i.App, Exe = i.Exe, Args = i.Args, Aumid = i.Aumid,
                L = i.Rect.L, T = i.Rect.T, W = i.Rect.R - i.Rect.L, H = i.Rect.B - i.Rect.T, Maximized = i.Max
            });
        }

        /// <summary>Reabre o programa e devolve a janela nova ao lugar onde a antiga estava.</summary>
        public static bool Reopen(Ev e)
        {
            try
            {
                bool packaged = e.Aumid != null && (e.Exe == null || e.Exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) || e.Exe.Contains("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase));
                var before = new HashSet<IntPtr>(TopWindows());
                if (packaged) Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + e.Aumid) { UseShellExecute = true });
                else if (File.Exists(e.Exe)) Process.Start(new ProcessStartInfo(e.Exe, e.Args ?? "") { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(e.Exe) });
                else return false;
                if (e.W > 100 && e.H > 60) _ = PlaceLater(e, before);
                return true;
            }
            catch (Exception ex) { Shell.Log("reabrir: " + ex.Message); return false; }
        }

        static IEnumerable<IntPtr> TopWindows()
        {
            for (IntPtr h = Native.GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = Native.GetWindow(h, 2)) yield return h;
        }

        static async Task PlaceLater(Ev e, HashSet<IntPtr> before)
        {
            var name = e.Exe == null ? null : System.IO.Path.GetFileName(e.Exe);
            for (int i = 0; i < 40; i++)
            {
                await Task.Delay(200);
                foreach (var h in TopWindows())
                {
                    if (before.Contains(h) || !Native.IsWindowVisible(h) || Native.GetWindow(h, 4) != IntPtr.Zero) continue;
                    int st = Native.GetWindowLong(h, -16);
                    if ((st & 0x00C00000) != 0x00C00000) continue;
                    Native.GetWindowThreadProcessId(h, out uint pid);
                    var exe = Proc.ImagePath(pid);
                    bool match = name != null && exe != null && string.Equals(System.IO.Path.GetFileName(exe), name, StringComparison.OrdinalIgnoreCase);
                    if (!match && e.Aumid != null) match = Proc.Aumid(h) == e.Aumid;
                    if (!match) continue;
                    await Task.Delay(150);
                    if (e.Maximized) Native.ShowWindow(h, 3);
                    else Native.SetWindowPos(h, IntPtr.Zero, e.L, e.T, e.W, e.H, 0x0004 | 0x0010);
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Pastas do Explorador (janelas e abas): a cada instante guarda qual pasta cada aba mostra.
    /// Uma aba a menos numa janela, ou uma janela a menos, vira "pasta fechada". Navegar dentro da aba não conta.
    /// </summary>
    public sealed class FolderTracker
    {
        DispatcherTimer _t;
        List<(long hwnd, string path)> _last = new();
        readonly Dictionary<long, Native.RECT> _rects = new();

        public void Start()
        {
            _last = Snapshot() ?? new();
            _t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            _t.Tick += (_, __) => Tick();
            _t.Start();
        }

        public void Stop() => _t?.Stop();

        void Tick()
        {
            var now = Snapshot();
            if (now == null) return;
            foreach (var g in _last.GroupBy(x => x.hwnd))
            {
                var cur = now.Where(x => x.hwnd == g.Key).ToList();
                if (cur.Count >= g.Count()) continue; // mesma quantidade de abas: só navegou
                var gone = g.Select(x => x.path).ToList();
                foreach (var c in cur) gone.Remove(c.path);
                if (gone.Count == 0) gone.Add(g.Last().path);
                _rects.TryGetValue(g.Key, out var r);
                foreach (var p in gone.Take(g.Count() - cur.Count))
                    History.Add(new Ev { Kind = "pasta", Title = FolderName(p), Path = p, App = "Explorador de Arquivos", L = r.L, T = r.T, W = r.R - r.L, H = r.B - r.T });
            }
            _last = now;
            foreach (var h in now.Select(x => x.hwnd).Distinct())
                if (Native.GetWindowRect(new IntPtr(h), out var r) && !Native.IsIconic(new IntPtr(h))) _rects[h] = r;
        }

        static string FolderName(string p)
        {
            if (p.StartsWith("::")) return "Este Computador";
            var n = System.IO.Path.GetFileName(p.TrimEnd('\\'));
            return string.IsNullOrEmpty(n) ? p : n;
        }

        static List<(long hwnd, string path)> Snapshot()
        {
            try
            {
                var type = Type.GetTypeFromProgID("Shell.Application");
                dynamic shell = Activator.CreateInstance(type);
                dynamic windows = shell.Windows();
                var list = new List<(long hwnd, string path)>();
                int n = windows.Count;
                for (int i = 0; i < n; i++)
                {
                    try
                    {
                        dynamic w = windows.Item(i);
                        if (w == null) continue;
                        long hwnd = (long)w.HWND;
                        string path = null;
                        try { path = (string)w.Document.Folder.Self.Path; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                        if (!string.IsNullOrEmpty(path)) list.Add((hwnd, path));
                    }
                    catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                }
                return list;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        public static bool Reopen(Ev e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + e.Path + "\"") { UseShellExecute = true });
                return true;
            }
            catch (Exception ex) { Shell.Log("pasta: " + ex.Message); return false; }
        }
    }

    /// <summary>Informações de processos de outros programas.</summary>
    public static class Proc
    {
        public static string ImagePath(uint pid)
        {
            var h = Native.OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024); int len = sb.Capacity;
                return Native.QueryFullProcessImageName(h, 0, sb, ref len) ? sb.ToString() : null;
            }
            finally { Native.CloseHandle(h); }
        }

        /// <summary>Argumentos com que o programa foi aberto (sem o caminho do .exe).</summary>
        public static string Arguments(uint pid, string exe)
        {
            var h = Native.OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                Native.NtQueryInformationProcess(h, 60, IntPtr.Zero, 0, out int need);
                if (need <= 0 || need > 65536) return null;
                var buf = Marshal.AllocHGlobal(need);
                try
                {
                    if (Native.NtQueryInformationProcess(h, 60, buf, need, out _) != 0) return null;
                    var us = Marshal.PtrToStructure<Native.UNICODE_STRING>(buf);
                    var cmd = Marshal.PtrToStringUni(us.Buffer, us.Length / 2)?.Trim();
                    if (string.IsNullOrEmpty(cmd)) return null;
                    string rest;
                    if (cmd.StartsWith("\"")) { int q = cmd.IndexOf('"', 1); rest = q < 0 ? "" : cmd.Substring(q + 1); }
                    else { int s = cmd.IndexOf(' '); rest = s < 0 ? "" : cmd.Substring(s + 1); }
                    return rest.Trim();
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
            finally { Native.CloseHandle(h); }
        }

        /// <summary>Identidade do app (AppUserModelID) da janela, quando há: serve para reabrir apps da Loja.</summary>
        public static string Aumid(IntPtr hwnd)
        {
            try
            {
                var iid = typeof(Native.IPropertyStore).GUID;
                if (Native.SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0 || store == null) return null;
                try
                {
                    var key = new Native.PROPERTYKEY { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
                    var pv = new Native.PROPVARIANT();
                    if (store.GetValue(ref key, ref pv) != 0) return null;
                    string s = pv.vt == 31 ? Marshal.PtrToStringUni(pv.p) : null;
                    Native.PropVariantClear(ref pv);
                    return string.IsNullOrEmpty(s) ? null : s;
                }
                finally { Marshal.ReleaseComObject(store); }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        public static string FriendlyName(string exe)
        {
            try
            {
                var v = FileVersionInfo.GetVersionInfo(exe);
                if (!string.IsNullOrWhiteSpace(v.FileDescription)) return v.FileDescription.Trim();
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return System.IO.Path.GetFileNameWithoutExtension(exe);
        }
    }

    static class Native
    {
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPLACEMENT { public int length, flags, showCmd; public POINT min, max; public RECT rcNormalPosition; }
        [StructLayout(LayoutKind.Sequential)] public struct UNICODE_STRING { public ushort Length, MaximumLength; public IntPtr Buffer; }
        [StructLayout(LayoutKind.Sequential)] public struct PROPERTYKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] public struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p; public IntPtr p2; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint c);
            [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
            [PreserveSig] int GetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            [PreserveSig] int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            [PreserveSig] int Commit();
        }

        public static string Title(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, sb.Capacity); return sb.ToString(); }

        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetTopWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT wp);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int len);
        [DllImport("ntdll.dll")] public static extern int NtQueryInformationProcess(IntPtr h, int cls, IntPtr info, int len, out int ret);
        [DllImport("shell32.dll")] public static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
        [DllImport("ole32.dll")] public static extern int PropVariantClear(ref PROPVARIANT pv);
    }
}
