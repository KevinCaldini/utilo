using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Utilo.Addons.PastasBarra
{
    /// <summary>Uma janela aberta que aparece na barra de tarefas.</summary>
    sealed class Win
    {
        public IntPtr Handle;
        public string Exe;
        public string Title;
    }

    /// <summary>
    /// Janelas abertas de cada pasta, e os botões delas na barra: some da barra quando a janela está numa pasta
    /// (ITaskbarList.DeleteTab) e volta (AddTab) quando sai da pasta, a opção é desligada, a extensão fecha ou cai.
    /// A lista do que foi escondido fica gravada: se o Utilo cair, na volta tudo é devolvido antes de qualquer coisa.
    /// </summary>
    static class OpenWindows
    {
        static ITaskbarList _list;
        static readonly HashSet<IntPtr> _hidden = new();
        static readonly Dictionary<string, string> _targets = new(StringComparer.OrdinalIgnoreCase);
        static string HiddenFile => Path.Combine(Disk.AppData("PastasBarra"), "escondidas.json");

        public static void Start()
        {
            try
            {
                _list = (ITaskbarList)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11d0-958A-006097C9A090")));
                _list.HrInit();
            }
            catch (Exception ex) { Shell.Log("lista da barra: " + ex.Message); _list = null; }
            RestoreSaved();
        }

        public static void Stop()
        {
            RestoreAll();
            if (_list != null) { try { Marshal.ReleaseComObject(_list); } catch { } _list = null; }
        }

        /// <summary>Devolve à barra os botões escondidos numa sessão que não terminou direito.</summary>
        static void RestoreSaved()
        {
            try
            {
                if (!File.Exists(HiddenFile)) return;
                var list = JsonSerializer.Deserialize<List<long>>(File.ReadAllText(HiddenFile)) ?? new();
                foreach (var h in list) if (IsWindow(new IntPtr(h))) Add(new IntPtr(h));
                File.Delete(HiddenFile);
            }
            catch (Exception ex) { Shell.Log("devolver botões: " + ex.Message); }
        }

        static void SaveHidden()
        {
            try
            {
                if (_hidden.Count == 0) { if (File.Exists(HiddenFile)) File.Delete(HiddenFile); return; }
                Disk.WriteAtomic(HiddenFile, JsonSerializer.Serialize(_hidden.Select(h => (long)h).ToList()));
            }
            catch { }
        }

        public static void RestoreAll()
        {
            foreach (var h in _hidden.ToList()) if (IsWindow(h)) Add(h);
            _hidden.Clear();
            SaveHidden();
        }

        static void Add(IntPtr h) { try { _list?.AddTab(h); } catch { } }
        static void Delete(IntPtr h) { try { _list?.DeleteTab(h); } catch { } }

        /// <summary>Esconde os botões das janelas que estão em pastas e devolve os que não estão mais.</summary>
        public static void Reconcile(IEnumerable<Win> grouped, bool hide)
        {
            var want = hide ? grouped.Select(w => w.Handle).ToHashSet() : new HashSet<IntPtr>();
            bool changed = false;
            foreach (var h in _hidden.Where(h => !want.Contains(h)).ToList())
            {
                if (IsWindow(h)) Add(h);
                _hidden.Remove(h); changed = true;
            }
            foreach (var h in want)
            {
                // o Windows às vezes põe o botão de volta (troca de título, janela reaparecendo): tirar de novo não custa nada
                Delete(h);
                if (_hidden.Add(h)) changed = true;
            }
            if (changed) SaveHidden();
        }

        /// <summary>Janelas que têm botão na barra (as mesmas regras da barra do Windows).</summary>
        public static List<Win> Open()
        {
            var list = new List<Win>();
            var shell = GetShellWindow();
            EnumWindows((h, _) =>
            {
                if (h == shell || !IsWindowVisible(h) || GetWindow(h, 4 /*GW_OWNER*/) != IntPtr.Zero && !_hidden.Contains(h)) return true;
                long ex = (long)GetWindowLongPtr(h, -20);
                if ((ex & 0x80) != 0 /*TOOLWINDOW*/ && (ex & 0x40000) == 0 /*APPWINDOW*/) return true;
                if ((ex & 0x08000000) != 0 /*NOACTIVATE*/ && (ex & 0x40000) == 0) return true;
                if (DwmGetWindowAttribute(h, 14 /*CLOAKED*/, out int cloaked, 4) == 0 && cloaked != 0) return true;
                var exe = ExeOf(h);
                if (exe == null) return true;
                var sb = new StringBuilder(256);
                GetWindowText(h, sb, 256);
                list.Add(new Win { Handle = h, Exe = exe, Title = sb.ToString() });
                return true;
            }, IntPtr.Zero);
            return list;
        }

        /// <summary>As janelas abertas de um app da pasta (pelo programa que ele abre).</summary>
        public static bool Matches(AppRef app, Win w)
        {
            var target = Target(app.Path);
            return target != null && string.Equals(target, w.Exe, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>O programa que um atalho abre (o próprio caminho, se já for um .exe).</summary>
        public static string Target(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return path;
            lock (_targets)
            {
                if (_targets.TryGetValue(path, out var t)) return t;
                t = ResolveLink(path);
                _targets[path] = t;
                return t;
            }
        }

        static string ResolveLink(string lnk)
        {
            IShellLinkW link = null;
            try
            {
                link = (IShellLinkW)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
                ((IPersistFile)link).Load(lnk, 0);
                var sb = new StringBuilder(1024);
                link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                var p = sb.ToString();
                return string.IsNullOrEmpty(p) ? null : p;
            }
            catch { return null; }
            finally { if (link != null) Marshal.ReleaseComObject(link); }
        }

        public static string ExeOf(IntPtr h)
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == 0 || pid == (uint)Environment.ProcessId) return null;
            var proc = OpenProcess(0x1000 /*QUERY_LIMITED*/, false, pid);
            if (proc == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int n = sb.Capacity;
                return QueryFullProcessImageName(proc, 0, sb, ref n) ? sb.ToString() : null;
            }
            finally { CloseHandle(proc); }
        }

        public static void Launch(AppRef app)
        {
            try { Process.Start(new ProcessStartInfo(app.Path) { UseShellExecute = true }); }
            catch (Exception ex) { Shell.Log("abrir " + app.Name + ": " + ex.Message); }
        }

        /// <summary>Clique no app: traz a janela; se ela já está na frente, minimiza (como a barra do Windows).</summary>
        public static void Activate(IntPtr h)
        {
            if (GetForegroundWindow() == h && !IsIconic(h)) { ShowWindow(h, 6 /*MINIMIZE*/); return; }
            if (IsIconic(h)) ShowWindow(h, 9 /*RESTORE*/);
            // o Windows só deixa trocar a janela da frente logo depois de uma tecla: Alt solto libera
            keybd_event(0x12, 0, 0, UIntPtr.Zero); keybd_event(0x12, 0, 2, UIntPtr.Zero);
            SetForegroundWindow(h);
        }

        [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList
        {
            void HrInit();
            void AddTab(IntPtr hwnd);
            void DeleteTab(IntPtr hwnd);
            void ActivateTab(IntPtr hwnd);
            void SetActiveAlt(IntPtr hwnd);
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr fd, uint flags);
        }

        [ComImport, Guid("0000010b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPersistFile
        {
            void GetClassID(out Guid clsid);
            [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode);
        }

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, int flags, StringBuilder s, ref int n);
    }
}
