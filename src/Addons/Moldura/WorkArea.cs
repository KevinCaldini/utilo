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
    /// "Ajustar janelas maximizadas à moldura": diminui a área de trabalho do Windows (SPI_SETWORKAREA) pela espessura da
    /// moldura nos 4 lados de cada monitor. Assim toda janela maximizada continua maximizada, só que dentro da moldura.
    /// A área original (já sem a barra de tarefas) volta quando a opção desliga, quando a extensão para e quando o Utilo
    /// fecha; se o Utilo cair, volta na próxima vez que ele abrir (fica gravada em area.json).
    /// </summary>
    static class WorkArea
    {
        sealed class Entry
        {
            public RECT Base;     // área de trabalho do Windows (sem a barra de tarefas)
            public RECT Applied;  // área que o Utilo pôs no lugar
        }

        static readonly Dictionary<string, Entry> _on = new();   // por monitor (área dele na tela)
        static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
        static string FilePath => Path.Combine(Disk.AppData("Moldura"), "area.json");
        static bool _hooked;
        static readonly Queue<DateTime> _recent = new();

        /// <summary>A área de trabalho de verdade do monitor (a de antes do ajuste), para desenhar a moldura.</summary>
        public static RECT Base(string monKey, RECT current) =>
            _on.TryGetValue(monKey, out var e) && Same(current, e.Applied) ? e.Base : current;

        /// <summary>Ao abrir: devolve a área de trabalho que ficou diminuída se o Utilo fechou sem conseguir.</summary>
        public static void Recover()
        {
            if (!_hooked)
            {
                _hooked = true;
                AppDomain.CurrentDomain.ProcessExit += (_, __) => RestoreAll();
                AppDomain.CurrentDomain.UnhandledException += (_, __) => RestoreAll();
            }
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

        /// <summary>Confere cada monitor: diminui a área pela espessura (ou devolve, se não for para ajustar).</summary>
        public static void Sync(IEnumerable<(string key, RECT current, int thickness)> monitors, bool enabled)
        {
            bool changed = false;
            var keys = new HashSet<string>();
            foreach (var (key, current, t) in monitors)
            {
                keys.Add(key);
                var basis = Base(key, current);
                if (!enabled || t <= 0)
                {
                    if (_on.Remove(key, out var old)) { if (Same(current, old.Applied)) Set(old.Base); changed = true; }
                    continue;
                }
                var want = new RECT { Left = basis.Left + t, Top = basis.Top + t, Right = basis.Right - t, Bottom = basis.Bottom - t };
                if (want.Width < 200 || want.Height < 200) continue;
                if (!_on.TryGetValue(key, out var e) || !Same(e.Base, basis) || !Same(e.Applied, want)) { _on[key] = new Entry { Base = basis, Applied = want }; changed = true; }
                if (Same(current, want)) continue;
                if (TooOften()) { Shell.Log("área de trabalho: o Windows desfez o ajuste várias vezes seguidas; parando por agora"); continue; }
                Set(want);
            }
            foreach (var k in _on.Keys.Where(k => !keys.Contains(k)).ToList()) { _on.Remove(k); changed = true; } // monitor desligado
            if (changed) Save();
        }

        /// <summary>Devolve a área de trabalho original de todos os monitores.</summary>
        public static void RestoreAll()
        {
            if (_on.Count == 0) return;
            foreach (var e in _on.Values.ToList())
                if (Current(e.Base, out var now) && Same(now, e.Applied)) Set(e.Base);
            _on.Clear();
            Save();
        }

        /// <summary>Se o Windows (Explorer) refizer a área sozinho sem parar, o Utilo não fica brigando com ele.</summary>
        static bool TooOften()
        {
            var now = DateTime.UtcNow;
            while (_recent.Count > 0 && (now - _recent.Peek()).TotalSeconds > 20) _recent.Dequeue();
            if (_recent.Count >= 6) return true;
            _recent.Enqueue(now);
            return false;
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

        static void Save()
        {
            try
            {
                if (_on.Count == 0) { if (File.Exists(FilePath)) File.Delete(FilePath); return; }
                Disk.WriteAtomic(FilePath, JsonSerializer.Serialize(_on, Json));
            }
            catch (Exception ex) { Shell.Log("área de trabalho (gravar): " + ex.Message); }
        }

        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, ref RECT r, uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref RECT r, uint flags);
    }
}
