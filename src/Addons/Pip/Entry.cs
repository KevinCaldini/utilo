using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Utilo.Addons;

namespace Utilo.Addons.Pip
{
    /// <summary>
    /// Extensão "PiP de qualquer janela": recorta uma área de qualquer programa e mostra ao vivo numa janelinha
    /// flutuante, sempre no topo, que pode ser movida e redimensionada. Cliques e rolagem dentro dela vão para o programa original.
    /// </summary>
    public static class Entry
    {
        static readonly List<PipWindow> _open = new();
        static bool _selecting;

        public static void Start(string dir) { Shell.LogName = "pip"; }

        public static void Stop()
        {
            foreach (var p in _open.ToList()) { try { p.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
            _open.Clear();
        }

        public static void Launch()
        {
            if (_selecting) return;
            _selecting = true;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            t.Tick += (_, __) =>
            {
                t.Stop();
                try
                {
                    new ScreenSelector().StartRegion(r =>
                    {
                        _selecting = false;
                        if (r is not System.Drawing.Rectangle region) return;
                        var src = SourceAt(region);
                        Shell.Log("pip: área " + region + " → " + (src == IntPtr.Zero ? "nenhuma janela" : Shell.ClassOf(src)));
                        if (src == IntPtr.Zero || IsDesktop(src))
                        {
                            var c = new System.Drawing.Point(region.Left + region.Width / 2, region.Top + region.Height / 2);
                            ScreenToast.Show("Não é possível usar o PiP na área de trabalho", c);
                            return;
                        }
                        var w = new PipWindow(src, region);
                        w.Closed += (_, ___) => _open.Remove(w);
                        _open.Add(w);
                        w.Open();
                    });
                }
                catch (Exception ex) { _selecting = false; Shell.Log("pip: " + ex); }
            };
            t.Start();
        }

        /// <summary>O fundo da área de trabalho (papel de parede e ícones) não pode ser espelhado: o DWM não gera miniatura dele.</summary>
        static bool IsDesktop(IntPtr h) => Shell.ClassOf(h) is "Progman" or "WorkerW";

        /// <summary>A janela de cima no centro da área escolhida (ignorando os próprios PiPs).</summary>
        static IntPtr SourceAt(System.Drawing.Rectangle r)
        {
            int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
            var mine = _open.Select(p => p.Handle).ToHashSet();
            for (IntPtr h = Native.GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = Native.GetWindow(h, 2))
            {
                if (mine.Contains(h) || !Native.IsWindowVisible(h) || Native.IsIconic(h) || ScreenSelector.Overlay(h)) continue;
                Native.DwmGetWindowAttribute(h, 14, out int cloaked, 4);
                if (cloaked != 0) continue;
                if (Native.DwmGetWindowAttribute(h, 9, out Native.RECT b, Marshal.SizeOf<Native.RECT>()) != 0) Native.GetWindowRect(h, out b);
                if (cx < b.L || cx >= b.R || cy < b.T || cy >= b.B) continue;
                if (b.R - b.L < 20 || b.B - b.T < 20) continue;
                var cls = Shell.ClassOf(h);
                if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") continue;
                return h;
            }
            return IntPtr.Zero;
        }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        public struct THUMB
        {
            public int dwFlags;
            public RECT rcDestination;
            public RECT rcSource;
            public byte opacity;
            public int fVisible;
            public int fSourceClientAreaOnly;
        }

        [DllImport("user32.dll")] public static extern IntPtr GetTopWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] public static extern IntPtr ChildWindowFromPointEx(IntPtr h, POINT p, uint flags);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT v, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] public static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] public static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref THUMB props);
    }
}
