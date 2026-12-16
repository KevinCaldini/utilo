using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using static Utilo.Addons.Moldura.Native;

namespace Utilo.Addons.Moldura
{
    /// <summary>
    /// Teste anterior da extensão (diminuía a área de trabalho com SPI_SETWORKAREA, que o Explorer desfazia): se ficou
    /// alguma área diminuída gravada em area.json, devolve a original ao abrir. O ajuste agora é feito por AppBars.
    /// </summary>
    static class WorkArea
    {
        sealed class Entry
        {
            public RECT Base;     // área de trabalho do Windows (sem a barra de tarefas)
            public RECT Applied;  // área que o Utilo pôs no lugar
        }

        static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
        static string FilePath => Path.Combine(Disk.AppData("Moldura"), "area.json");

        /// <summary>Ao abrir: devolve a área de trabalho que ficou diminuída se o Utilo fechou sem conseguir.</summary>
        public static void Recover()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                var saved = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(FilePath), Json) ?? new();
                foreach (var e in saved.Values)
                    if (Current(e.Base, out var now) && Same(now, e.Applied)) Set(e.Base);
                File.Delete(FilePath);
            }
            catch (Exception ex) { Shell.Log("área de trabalho (recuperar): " + ex.Message); }
        }

        static void Set(RECT r)
        {
            if (!SystemParametersInfo(0x2F /*SPI_SETWORKAREA*/, 0, ref r, 0x2 /*SPIF_SENDCHANGE*/))
                Shell.Log("área de trabalho: erro " + Marshal.GetLastWin32Error());
        }

        static bool Current(RECT inside, out RECT work)
        {
            work = default;
            var mon = MonitorFromRect(ref inside, 0 /*MONITOR_DEFAULTTONULL*/);
            if (mon == IntPtr.Zero) return false;
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (!GetMonitorInfo(mon, ref mi)) return false;
            work = mi.rcWork;
            return true;
        }

        static bool Same(RECT a, RECT b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;

        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, ref RECT r, uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref RECT r, uint flags);
    }
}
