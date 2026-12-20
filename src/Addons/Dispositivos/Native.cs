using System;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Dispositivos
{
    [StructLayout(LayoutKind.Sequential)]
    public struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }

    [StructLayout(LayoutKind.Sequential)]
    public struct RC
    {
        public int L, T, R, B;
        public int W => R - L;
        public int H => B - T;
        public bool Contains(double x, double y) => x >= L && x < R && y >= T && y < B;
    }

    /// <summary>Um monitor: área toda, área útil (sem a barra de tarefas) e escala (1 = 100%).</summary>
    public readonly struct Monitor
    {
        public readonly RC Full, Work;
        public readonly double Scale;
        public Monitor(RC full, RC work, double scale) { Full = full; Work = work; Scale = scale; }
    }

    static class Native
    {
        public static PT Cursor() { GetCursorPos(out var p); return p; }

        public static Monitor MonitorAt(double x, double y, bool nearest = true)
        {
            var h = MonitorFromPoint(new PT((int)Math.Round(x), (int)Math.Round(y)), nearest ? 2u : 0u);
            return Of(h);
        }

        /// <summary>O ponto está dentro de algum monitor ligado?</summary>
        public static bool OnAnyMonitor(double x, double y) =>
            MonitorFromPoint(new PT((int)Math.Round(x), (int)Math.Round(y)), 0) != IntPtr.Zero;

        static Monitor Of(IntPtr h)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            GetMonitorInfo(h, ref mi);
            double sc = 1;
            try { if (GetDpiForMonitor(h, 0, out uint dx, out _) == 0 && dx > 0) sc = dx / 96.0; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return new Monitor(mi.rcMonitor, mi.rcWork, sc);
        }

        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
        public static readonly IntPtr HWND_TOP = IntPtr.Zero;

        public static void AddExStyle(IntPtr h, int bits) => SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | bits);

        /// <summary>Move (e redimensiona) as duas janelas do aparelho juntas, num passo só.</summary>
        public static void MoveTogether(IntPtr a, int ax, int ay, int aw, int ah, IntPtr b, int bx, int by, int bw, int bh, bool size)
        {
            uint f = SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | (size ? 0 : SWP_NOSIZE);
            var dwp = BeginDeferWindowPos(2);
            if (dwp != IntPtr.Zero) dwp = DeferWindowPos(dwp, a, IntPtr.Zero, ax, ay, aw, ah, f);
            if (dwp != IntPtr.Zero && b != IntPtr.Zero) dwp = DeferWindowPos(dwp, b, IntPtr.Zero, bx, by, bw, bh, f);
            if (dwp != IntPtr.Zero && EndDeferWindowPos(dwp)) return;
            SetWindowPos(a, IntPtr.Zero, ax, ay, aw, ah, f);
            if (b != IntPtr.Zero) SetWindowPos(b, IntPtr.Zero, bx, by, bw, bh, f);
        }

        public static void Dwm(IntPtr h, int attr, int value) { try { DwmSetWindowAttribute(h, attr, ref value, 4); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }

        // regiões (recorte da tela do aparelho)
        public const int RGN_AND = 1, RGN_OR = 2, RGN_DIFF = 4;
        [DllImport("gdi32.dll")] public static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateEllipticRgn(int l, int t, int r, int b);
        [DllImport("gdi32.dll")] public static extern int CombineRgn(IntPtr dst, IntPtr a, IntPtr b, int mode);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll")] public static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);

        [DllImport("user32.dll")] public static extern bool GetCursorPos(out PT p);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(PT p, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFO mi);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr h, int type, out uint x, out uint y);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] static extern IntPtr BeginDeferWindowPos(int n);
        [DllImport("user32.dll")] static extern IntPtr DeferWindowPos(IntPtr d, IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] static extern bool EndDeferWindowPos(IntPtr d);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RC r);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

        public delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int cbSize; public RC rcMonitor, rcWork; public uint dwFlags; }
    }
}
