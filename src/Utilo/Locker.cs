using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Utilo
{
    public enum LockKind { App, Console, Service, Explorer, System, Folder }

    /// <summary>Um programa que está segurando o arquivo ou a pasta.</summary>
    public sealed class LockInfo
    {
        public int Pid;
        public long StartTime;           // FILETIME de quando o processo abriu (garante que é o mesmo processo)
        public string Name;              // nome amigável
        public string ExePath;
        public string ExeName;
        public string Service;           // nome curto do serviço, se for serviço
        public LockKind Kind;
        public uint Session;
        public List<string> Files = new(); // arquivos que ele segura (quando dá para saber)
    }

    public sealed class ScanResult
    {
        public List<LockInfo> Items = new();
        public int FileCount;
        public bool Truncated;
        public string Error;
    }

    /// <summary>Descobre quem está usando arquivos/pastas com a API Restart Manager do Windows.</summary>
    public static class Locker
    {
        public const int MaxFiles = 20000;
        const int PerFileLimit = 48;     // até aqui dá para dizer qual arquivo cada programa segura

        public static ScanResult Scan(IList<string> paths, CancellationToken ct)
        {
            var res = new ScanResult();
            var files = new List<string>();
            var folders = new List<string>();
            foreach (var p in paths)
            {
                if (Directory.Exists(p)) { folders.Add(p); Collect(p, files, ref res.Truncated, ct); }
                else if (File.Exists(p)) { if (files.Count < MaxFiles) files.Add(p); }
            }
            res.FileCount = files.Count;
            ct.ThrowIfCancellationRequested();

            var map = new Dictionary<(int, long), LockInfo>();
            if (files.Count > 0)
            {
                var found = Query(files, out var err);
                foreach (var info in found) Merge(map, info, null);
                if (err != null && map.Count == 0) res.Error = err;

                // poucos arquivos e mais de uma coisa: descobre qual arquivo cada um segura
                if (map.Count > 0 && files.Count > 1 && files.Count <= PerFileLimit)
                {
                    foreach (var f in files)
                    {
                        ct.ThrowIfCancellationRequested();
                        foreach (var info in Query(new[] { f }, out _))
                            Merge(map, info, f);
                    }
                }
            }

            // pasta aberta como "pasta atual" de um programa (terminal, prompt...) também impede apagar
            if (folders.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                foreach (var info in FindByCurrentDirectory(folders))
                {
                    var key = (info.Pid, info.StartTime);
                    if (!map.ContainsKey(key)) map[key] = info;
                }
            }

            int self = Environment.ProcessId;
            res.Items = map.Values.Where(i => i.Pid != self)
                .OrderBy(i => i.Kind == LockKind.System ? 2 : i.Kind == LockKind.Service ? 1 : 0)
                .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            return res;
        }

        static void Merge(Dictionary<(int, long), LockInfo> map, LockInfo info, string file)
        {
            var key = (info.Pid, info.StartTime);
            if (!map.TryGetValue(key, out var cur)) { map[key] = cur = info; }
            if (file != null && !cur.Files.Contains(file)) cur.Files.Add(file);
        }

        static void Collect(string dir, List<string> files, ref bool truncated, CancellationToken ct)
        {
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var d = stack.Pop();
                try
                {
                    foreach (var f in Directory.EnumerateFiles(d))
                    {
                        if (files.Count >= MaxFiles) { truncated = true; return; }
                        files.Add(f);
                    }
                    foreach (var sub in Directory.EnumerateDirectories(d))
                    {
                        try { if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); continue; }
                        stack.Push(sub);
                    }
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
        }

        static List<LockInfo> Query(IList<string> files, out string error)
        {
            error = null;
            var list = new List<LockInfo>();
            var key = new StringBuilder(Native.CCH_RM_SESSION_KEY + 1);
            int rc = Native.RmStartSession(out uint h, 0, key);
            if (rc != 0) { error = "Restart Manager " + rc; return list; }
            try
            {
                const int chunk = 1000;
                for (int i = 0; i < files.Count; i += chunk)
                {
                    var part = files.Skip(i).Take(chunk).ToArray();
                    rc = Native.RmRegisterResources(h, (uint)part.Length, part, 0, null, 0, null);
                    if (rc != 0) { error = "Restart Manager " + rc; return list; }
                }

                uint needed = 0, count = 0, reasons = 0;
                Native.RM_PROCESS_INFO[] arr = null;
                for (int tries = 0; tries < 5; tries++)
                {
                    rc = Native.RmGetList(h, out needed, ref count, arr, ref reasons);
                    if (rc == 0) break;
                    if (rc != Native.ERROR_MORE_DATA) { error = "Restart Manager " + rc; return list; }
                    count = needed + 4;
                    arr = new Native.RM_PROCESS_INFO[count];
                }
                if (rc != 0 || arr == null) return list;

                for (int i = 0; i < count; i++)
                {
                    var p = arr[i];
                    long start = ((long)(uint)p.Process.ProcessStartTime.dwHighDateTime << 32) | (uint)p.Process.ProcessStartTime.dwLowDateTime;
                    var info = new LockInfo
                    {
                        Pid = p.Process.dwProcessId,
                        StartTime = start,
                        Name = p.strAppName,
                        Service = string.IsNullOrWhiteSpace(p.strServiceShortName) ? null : p.strServiceShortName,
                        Session = p.TSSessionId,
                        Kind = p.ApplicationType switch
                        {
                            Native.RM_APP_TYPE.RmService => LockKind.Service,
                            Native.RM_APP_TYPE.RmExplorer => LockKind.Explorer,
                            Native.RM_APP_TYPE.RmCritical => LockKind.System,
                            Native.RM_APP_TYPE.RmConsole => LockKind.Console,
                            _ => LockKind.App
                        }
                    };
                    Describe(info);
                    list.Add(info);
                }
            }
            finally { Native.RmEndSession(h); }
            return list;
        }

        /// <summary>Completa nome, caminho do .exe e tipo.</summary>
        static void Describe(LockInfo info)
        {
            info.ExePath = ImagePath(info.Pid);
            if (info.ExePath != null) info.ExeName = Path.GetFileName(info.ExePath);
            if (info.Pid == 4 || info.Pid == 0) { info.Kind = LockKind.System; info.Name = "Sistema do Windows"; info.ExeName = null; return; }

            string desc = null;
            try { if (info.ExePath != null) desc = FileVersionInfo.GetVersionInfo(info.ExePath).FileDescription?.Trim(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            if (info.Kind == LockKind.Explorer) info.Name = "Explorador de Arquivos";
            else if (info.Kind == LockKind.Service)
            {
                // RM devolve o nome de exibição do serviço em strAppName
                if (string.IsNullOrWhiteSpace(info.Name)) info.Name = info.Service;
            }
            else if (!string.IsNullOrWhiteSpace(desc) && desc.Length <= 60) info.Name = desc;
            if (string.IsNullOrWhiteSpace(info.Name)) info.Name = info.ExeName ?? ("Processo " + info.Pid);
            if (info.ExeName != null && info.ExeName.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) { info.Kind = LockKind.Explorer; info.Name = "Explorador de Arquivos"; }
        }

        public static string ImagePath(int pid)
        {
            var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return Native.QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
            }
            finally { Native.CloseHandle(h); }
        }

        public static long StartTimeOf(int pid)
        {
            var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return 0;
            try { return Native.GetProcessTimes(h, out long c, out _, out _, out _) ? c : 0; }
            finally { Native.CloseHandle(h); }
        }

        // ---------------- pasta atual dos processos ----------------

        static IEnumerable<LockInfo> FindByCurrentDirectory(List<string> folders)
        {
            var roots = folders.Select(f => Path.TrimEndingDirectorySeparator(Path.GetFullPath(f))).ToList();
            var found = new List<LockInfo>();
            if (!Environment.Is64BitOperatingSystem) return found;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id <= 4 || p.Id == Environment.ProcessId) continue;
                    var cwd = CurrentDirectory(p.Id);
                    if (cwd == null) continue;
                    cwd = Path.TrimEndingDirectorySeparator(cwd);
                    if (!roots.Any(r => cwd.Equals(r, StringComparison.OrdinalIgnoreCase) || cwd.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase))) continue;
                    var info = new LockInfo { Pid = p.Id, StartTime = StartTimeOf(p.Id), Kind = LockKind.Console, Session = (uint)p.SessionId };
                    Describe(info);
                    if (info.Kind == LockKind.Explorer) continue; // o Explorer não trava a pasta só por estar nela
                    if (HasVisibleWindow(p.Id)) info.Kind = LockKind.App;
                    found.Add(info);
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                finally { p.Dispose(); }
            }
            return found;
        }

        /// <summary>Lê a pasta atual de um processo de 64 bits (PEB → ProcessParameters → CurrentDirectory).</summary>
        static string CurrentDirectory(int pid)
        {
            var h = Native.OpenProcess(Native.PROCESS_QUERY_INFORMATION | Native.PROCESS_VM_READ, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                if (Native.IsWow64Process(h, out bool wow) && wow) return null;
                var pbi = new Native.PROCESS_BASIC_INFORMATION();
                if (Native.NtQueryInformationProcess(h, 0, ref pbi, Marshal.SizeOf(pbi), out _) != 0) return null;
                var buf = new byte[8];
                if (!Read(h, pbi.PebBaseAddress + 0x20, buf)) return null;
                var parms = (IntPtr)BitConverter.ToInt64(buf, 0);
                var us = new byte[16];
                if (!Read(h, parms + 0x38, us)) return null;
                int len = BitConverter.ToUInt16(us, 0);
                var ptr = (IntPtr)BitConverter.ToInt64(us, 8);
                if (len <= 0 || len > 4096 || ptr == IntPtr.Zero) return null;
                var str = new byte[len];
                if (!Read(h, ptr, str)) return null;
                return Encoding.Unicode.GetString(str);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
            finally { Native.CloseHandle(h); }
        }

        static bool Read(IntPtr h, IntPtr addr, byte[] buf) =>
            Native.ReadProcessMemory(h, addr, buf, (IntPtr)buf.Length, out var n) && (long)n == buf.Length;

        // ---------------- ações ----------------

        public static List<IntPtr> TopWindows(int pid)
        {
            var list = new List<IntPtr>();
            Native.EnumWindows((w, l) =>
            {
                Native.GetWindowThreadProcessId(w, out int wp);
                if (wp == pid && Native.IsWindowVisible(w) && Native.GetWindow(w, Native.GW_OWNER) == IntPtr.Zero) list.Add(w);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        public static bool HasVisibleWindow(int pid) => TopWindows(pid).Count > 0;

        public static bool IsAlive(LockInfo i)
        {
            var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, i.Pid);
            if (h == IntPtr.Zero)
            {
                try { using var p = Process.GetProcessById(i.Pid); return !p.HasExited; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
            }
            try
            {
                if (Native.WaitForSingleObject(h, 0) == 0) return false;
                if (i.StartTime != 0 && Native.GetProcessTimes(h, out long c, out _, out _, out _) && c != i.StartTime) return false;
                return true;
            }
            finally { Native.CloseHandle(h); }
        }

        /// <summary>Pede para o programa fechar como se fosse no X (deixa ele perguntar se quer salvar).</summary>
        public static bool AskToClose(LockInfo i)
        {
            var wins = TopWindows(i.Pid);
            foreach (var w in wins) Native.PostMessage(w, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            return wins.Count > 0;
        }

        /// <summary>Traz a janela do programa para frente (para a pessoa salvar o que precisa).</summary>
        public static void BringToFront(LockInfo i)
        {
            var w = TopWindows(i.Pid).FirstOrDefault();
            if (w == IntPtr.Zero) return;
            if (Native.IsIconic(w)) Native.ShowWindow(w, 9);
            Native.SetForegroundWindow(w);
        }

        public enum KillResult { Ok, Denied, Gone }

        public static KillResult Kill(int pid, long startTime)
        {
            var h = Native.OpenProcess(Native.PROCESS_TERMINATE | Native.PROCESS_QUERY_LIMITED_INFORMATION | Native.SYNCHRONIZE, false, pid);
            if (h == IntPtr.Zero) return Marshal.GetLastWin32Error() == 87 ? KillResult.Gone : KillResult.Denied;
            try
            {
                if (startTime != 0 && Native.GetProcessTimes(h, out long c, out _, out _, out _) && c != startTime) return KillResult.Gone;
                if (!Native.TerminateProcess(h, 1)) return KillResult.Denied;
                Native.WaitForSingleObject(h, 3000);
                return KillResult.Ok;
            }
            finally { Native.CloseHandle(h); }
        }
    }
}
