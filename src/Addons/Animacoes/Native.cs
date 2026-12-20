using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Utilo.Addons.Animacoes
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int L, T, R, B;
            public RECT(int l, int t, int r, int b) { L = l; T = t; R = r; B = b; }
            public int W => R - L;
            public int H => B - T;
            public bool Contains(POINT p) => p.X >= L && p.X < R && p.Y >= T && p.Y < B;
        }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [StructLayout(LayoutKind.Sequential)] public struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }

        public readonly struct Monitor
        {
            public readonly RECT Full, Work;
            public Monitor(RECT full, RECT work) { Full = full; Work = work; }
        }

        public static POINT Cursor() { GetCursorPos(out var p); return p; }

        public static Monitor MonitorAt(POINT p)
        {
            var h = MonitorFromPoint(p, 2 /*MONITOR_DEFAULTTONEAREST*/);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (h != IntPtr.Zero && GetMonitorInfo(h, ref mi)) return new Monitor(mi.rcMonitor, mi.rcWork);
            var s = System.Windows.Forms.Screen.PrimaryScreen;
            return new Monitor(new RECT(s.Bounds.Left, s.Bounds.Top, s.Bounds.Right, s.Bounds.Bottom), new RECT(s.WorkingArea.Left, s.WorkingArea.Top, s.WorkingArea.Right, s.WorkingArea.Bottom));
        }

        public static string ClassOf(IntPtr h)
        {
            if (h == IntPtr.Zero) return "";
            var sb = new StringBuilder(128);
            GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }

        /// <summary>A janela da frente ocupa o monitor inteiro (jogo, vídeo em tela cheia, F11)?</summary>
        public static bool FullscreenOn(Monitor m)
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            var cls = ClassOf(fg);
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false;
            if (!GetWindowRect(fg, out var r)) return false;
            return r.L <= m.Full.L && r.T <= m.Full.T && r.R >= m.Full.R && r.B >= m.Full.B;
        }

        public static string ProcessName(uint pid)
        {
            try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); return p.ProcessName.ToLowerInvariant(); }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return ""; }
        }

        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFO mi);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] public static extern bool IsClipboardFormatAvailable(uint fmt);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterClipboardFormat(string name);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
    }
}
