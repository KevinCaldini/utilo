using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Utilo.Addons.ScrollSuave
{
    /// <summary>Chamadas do Windows usadas pelo gancho do mouse e pelo envio da rolagem.</summary>
    static class Native
    {
        public const int WH_MOUSE_LL = 14;
        public const int WM_MOUSEWHEEL = 0x020A, WM_MOUSEHWHEEL = 0x020E;
        public const uint LLMHF_INJECTED = 0x1, LLMHF_LOWER_IL_INJECTED = 0x2;
        public const uint GA_ROOT = 2;
        public const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LBUTTON = 0x01, VK_RBUTTON = 0x02, VK_MBUTTON = 0x04;

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr extra; }
        public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref int size);

        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint action, uint param, out int value, uint ini);
        public const uint SPI_GETWHEELSCROLLLINES = 0x0068;

        /// <summary>Linhas por clique da roda nas opções do Windows (só leitura, sem aviso a ninguém); "uma tela" vira 3.</summary>
        public static int LinhasPorClique()
        {
            if (!SystemParametersInfo(SPI_GETWHEELSCROLLLINES, 0, out int n, 0) || n <= 0 || n > 100) return 3;
            return n;
        }

        public static string Classe(IntPtr h)
        {
            var sb = new StringBuilder(64);
            return GetClassName(h, sb, sb.Capacity) > 0 ? sb.ToString() : "";
        }

        public static bool Apertada(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        /// <summary>Nome do executável do processo (sem exceção; vazio se não der para ler).</summary>
        public static string Processo(uint pid)
        {
            var h = OpenProcess(0x1000 /*PROCESS_QUERY_LIMITED_INFORMATION*/, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                var sb = new StringBuilder(520); int n = sb.Capacity;
                if (!QueryFullProcessImageName(h, 0, sb, ref n)) return "";
                var s = sb.ToString(); int i = s.LastIndexOf('\\');
                return i >= 0 ? s.Substring(i + 1) : s;
            }
            finally { CloseHandle(h); }
        }
    }
}
