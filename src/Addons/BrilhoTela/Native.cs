using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>As chamadas do Windows usadas aqui: lista de telas, DDC/CI (dxva2), brilho da tela interna, rampa de cor e atalhos.</summary>
    static class Native
    {
        // ---------------- telas ----------------

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX
        {
            public int Size; public RECT Monitor, Work; public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }

        public delegate bool MonitorProc(IntPtr h, IntPtr dc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFOEX mi);

        public static List<(IntPtr Handle, string Device, RECT Area)> Monitores()
        {
            var l = new List<(IntPtr, string, RECT)>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
            {
                var mi = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() };
                if (GetMonitorInfo(h, ref mi)) l.Add((h, mi.Device, mi.Monitor));
                return true;
            }, IntPtr.Zero);
            return l;
        }

        // ---------------- QueryDisplayConfig: nome, conexão e caminho de cada tela ----------------

        [StructLayout(LayoutKind.Sequential)] struct LUID { public uint Low; public int High; }

        // DISPLAYCONFIG_PATH_INFO: origem (20 bytes), destino (48) e sinalizadores (4)
        [StructLayout(LayoutKind.Sequential)]
        struct PATH
        {
            public LUID SrcAdapter; public uint SrcId, SrcMode, SrcStatus;
            public LUID DstAdapter; public uint DstId, DstMode; public uint Tech, Rotation, Scaling, RateNum, RateDen, ScanLine; public int Available; public uint DstStatus;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential, Size = 64)] struct MODE { public uint Type; }

        [StructLayout(LayoutKind.Sequential)] struct HEADER { public uint Type, Size; public LUID Adapter; public uint Id; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SOURCE_NAME { public HEADER H; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Gdi; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TARGET_NAME
        {
            public HEADER H; public uint Flags, Tech; public ushort Maker, Product; public uint Connector;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Friendly;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Path;
        }

        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] PATH[] p, ref uint modes, [Out] MODE[] m, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME r);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TARGET_NAME r);

        /// <summary>Uma tela ligada: o nome GDI da área dela (\\.\DISPLAY1), o nome do fabricante, o caminho no registro e o tipo de conexão.</summary>
        public readonly record struct Caminho(string Device, string Nome, string Registro, uint Conexao);

        public static List<Caminho> Caminhos()
        {
            var l = new List<Caminho>();
            const uint Ativas = 2;  // QDC_ONLY_ACTIVE_PATHS
            for (int vez = 0; vez < 3; vez++)
            {
                if (GetDisplayConfigBufferSizes(Ativas, out uint np, out uint nm) != 0) return l;
                var paths = new PATH[np]; var modes = new MODE[nm];
                int r = QueryDisplayConfig(Ativas, ref np, paths, ref nm, modes, IntPtr.Zero);
                if (r == 122 /*ERROR_INSUFFICIENT_BUFFER*/) continue; // uma tela entrou entre as duas chamadas
                if (r != 0) return l;
                for (int i = 0; i < np; i++)
                {
                    var s = new SOURCE_NAME { H = new HEADER { Type = 1, Size = (uint)Marshal.SizeOf<SOURCE_NAME>(), Adapter = paths[i].SrcAdapter, Id = paths[i].SrcId } };
                    var t = new TARGET_NAME { H = new HEADER { Type = 2, Size = (uint)Marshal.SizeOf<TARGET_NAME>(), Adapter = paths[i].DstAdapter, Id = paths[i].DstId } };
                    if (DisplayConfigGetDeviceInfo(ref s) != 0) continue;
                    bool nome = DisplayConfigGetDeviceInfo(ref t) == 0;
                    l.Add(new Caminho(s.Gdi, nome ? t.Friendly : null, nome ? t.Path : null, nome ? t.Tech : paths[i].Tech));
                }
                return l;
            }
            return l;
        }

        // ---------------- DDC/CI ----------------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        public struct PHYSICAL_MONITOR { public IntPtr Handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description; }

        [DllImport("dxva2.dll", SetLastError = true)] public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h, out uint n);
        [DllImport("dxva2.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h, uint n, [Out] PHYSICAL_MONITOR[] p);
        [DllImport("dxva2.dll", SetLastError = true)] public static extern bool DestroyPhysicalMonitors(uint n, [In] PHYSICAL_MONITOR[] p);
        [DllImport("dxva2.dll", SetLastError = true)] public static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, IntPtr type, out uint current, out uint max);
        [DllImport("dxva2.dll", SetLastError = true)] public static extern bool SetVCPFeature(IntPtr h, byte code, uint value);
        [DllImport("dxva2.dll", SetLastError = true)] public static extern bool GetCapabilitiesStringLength(IntPtr h, out uint n);
        [DllImport("dxva2.dll", SetLastError = true)] public static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr h, [Out] byte[] s, uint n);

        // ---------------- tela interna do notebook ----------------

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, [In] byte[] i, int ni, [Out] byte[] o, int no, out int got, IntPtr ov);

        // ---------------- rampa de cor (gama) ----------------

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr CreateDC(string driver, string device, string port, IntPtr mode);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool GetDeviceGammaRamp(IntPtr dc, [Out] ushort[] ramp);
        [DllImport("gdi32.dll")] public static extern bool SetDeviceGammaRamp(IntPtr dc, [In] ushort[] ramp);

        // ---------------- janelas e atalhos ----------------

        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, int mods, int vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        public static void Dwm(IntPtr h, int attr, int value) => DwmSetWindowAttribute(h, attr, ref value, 4);
    }
}
