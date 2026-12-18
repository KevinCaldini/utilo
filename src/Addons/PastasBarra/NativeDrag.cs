using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Threading;

namespace Utilo.Addons.PastasBarra
{
    /// <summary>
    /// Arrastar um ícone da própria barra de tarefas para cima de uma pasta põe o app nela. O arrastar é do Windows
    /// (nenhum programa recebe esse "soltar"), então o Utilo só observa o mouse: onde o botão desceu na barra, qual
    /// ícone estava ali (pela acessibilidade do Windows) e se o botão subiu em cima de uma pasta.
    /// </summary>
    static class NativeDrag
    {
        static IntPtr _hook;
        static HookProc _proc;
        static Dispatcher _ui;
        static Bar _bar;
        static bool _down, _dragging;
        static int _sx, _sy;
        static Task<AppRef> _picked;

        public static void Start(Bar bar)
        {
            if (_hook != IntPtr.Zero) return;
            _bar = bar;
            _ui = Dispatcher.CurrentDispatcher;
            _proc ??= Proc;
            _hook = SetWindowsHookEx(14 /*WH_MOUSE_LL*/, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) Shell.Log("arrastar da barra: gancho do mouse recusado");
        }

        public static void Stop()
        {
            if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
            _down = _dragging = false;
        }

        // roda a cada movimento do mouse no sistema todo: só guarda o estado e passa o trabalho para a tela
        static IntPtr Proc(int code, IntPtr msg, IntPtr data)
        {
            try
            {
                if (code >= 0)
                {
                    var m = Marshal.PtrToStructure<MSLL>(data);
                    int x = m.x, y = m.y;
                    switch ((int)msg)
                    {
                        case 0x0201: // botão esquerdo desceu
                            _down = false; _dragging = false;
                            if (OnTaskbar(x, y))
                            {
                                _down = true; _sx = x; _sy = y;
                                _picked = Task.Run(() => Pick(x, y));
                            }
                            break;
                        case 0x0200: // mexeu
                            if (!_down) break;
                            if (!_dragging && Math.Abs(x - _sx) + Math.Abs(y - _sy) > 10) _dragging = true;
                            if (_dragging) _ui.BeginInvoke(new Action(() => _bar?.Highlight(_bar.FolderAt(x, y))), DispatcherPriority.Input);
                            break;
                        case 0x0202: // subiu
                            if (!_down) break;
                            _down = false;
                            if (!_dragging) break;
                            _dragging = false;
                            var picked = _picked;
                            _ui.BeginInvoke(new Action(() => Drop(x, y, picked)));
                            break;
                    }
                }
            }
            catch { }
            return CallNextHookEx(_hook, code, msg, data);
        }

        static void Drop(int x, int y, Task<AppRef> picked)
        {
            _bar?.Highlight(null);
            var folder = _bar?.FolderAt(x, y);
            if (folder == null || picked == null) return;
            picked.ContinueWith(t =>
            {
                var app = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
                _ui.BeginInvoke(new Action(() =>
                {
                    if (app == null) { Shell.Log("arrastar da barra: ícone não reconhecido"); return; }
                    folder.Collapsed = false;
                    if (Drops.Add(folder, app)) Shell.Log("arrastar da barra: " + app.Name + " → " + folder.Name);
                }));
            });
        }

        static bool OnTaskbar(int x, int y)
        {
            var tray = FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero || !GetWindowRect(tray, out var r)) return false;
            if (!(x >= r.L && x < r.R && y >= r.T && y < r.B)) return false;
            // em cima das pastas (janela do próprio Utilo) não é ícone da barra
            GetWindowThreadProcessId(WindowFromPoint(new POINT { x = x, y = y }), out uint pid);
            return pid != (uint)Environment.ProcessId;
        }

        /// <summary>O app do ícone da barra neste ponto (pela acessibilidade do Windows).</summary>
        static AppRef Pick(int x, int y)
        {
            try
            {
                var el = AutomationElement.FromPoint(new System.Windows.Point(x, y));
                for (int i = 0; i < 4 && el != null; i++)
                {
                    string cls = el.Current.ClassName ?? "";
                    if (cls.Contains("TaskListButton"))
                    {
                        string id = el.Current.AutomationId, name = el.Current.Name;
                        var app = Resolve(id, name);
                        if (app == null) Shell.Log($"arrastar da barra: id \"{id}\" sem app");
                        return app;
                    }
                    el = TreeWalker.ControlViewWalker.GetParent(el);
                }
            }
            catch (Exception ex) { Shell.Log("arrastar da barra: " + ex.Message); }
            return null;
        }

        /// <summary>
        /// "Appid: ..." do botão da barra: caminho do programa (às vezes começando por uma pasta conhecida do Windows,
        /// como {GUID}\pasta\app.exe) ou a identidade do app (apps da loja e apps que definem a própria).
        /// </summary>
        public static AppRef Resolve(string id, string name)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            var s = id.Trim();
            int i = s.IndexOf("Appid:", StringComparison.OrdinalIgnoreCase);
            if (i >= 0) s = s[(i + 6)..].Trim();
            if (s.StartsWith("{"))
            {
                int j = s.IndexOf('}');
                if (j > 0 && Guid.TryParse(s[..(j + 1)], out var g))
                {
                    var root = KnownFolder(g);
                    if (root != null) s = Path.Combine(root, s[(j + 1)..].TrimStart('\\'));
                }
            }
            string label = string.IsNullOrWhiteSpace(name) ? null : Regex.Replace(name, @"\s+-\s+\d+\s.*$", "").Trim();
            if (s.Contains('\\') || s.Contains('/'))
            {
                if (!File.Exists(s)) return null;
                return new AppRef { Path = s, Name = label ?? Path.GetFileNameWithoutExtension(s) };
            }
            return new AppRef { Path = OpenWindows.AppsFolder + s, Name = label ?? s };
        }

        static string KnownFolder(Guid g)
        {
            try
            {
                if (SHGetKnownFolderPath(ref g, 0, IntPtr.Zero, out var p) != 0) return null;
                try { return Marshal.PtrToStringUni(p); }
                finally { Marshal.FreeCoTaskMem(p); }
            }
            catch { return null; }
        }

        [StructLayout(LayoutKind.Sequential)] struct MSLL { public int x, y; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    }
}
