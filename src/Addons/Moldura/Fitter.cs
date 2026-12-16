using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using static Utilo.Addons.Moldura.Native;

namespace Utilo.Addons.Moldura
{
    /// <summary>
    /// "Ajustar janelas maximizadas à moldura": cada janela maximizada (com barra de título) é encolhida pela espessura da
    /// moldura nos 4 lados, dentro da área de trabalho do monitor. A área de trabalho do Windows não é mexida (mexer nela
    /// sobe a barra de tarefas). Janelas em tela cheia (F11, jogos, vídeos) não são tocadas.
    /// Cada janela ajustada volta ao tamanho de antes quando a opção desliga, quando o Utilo fecha e, se o Utilo cair,
    /// na próxima vez que ele abrir (a lista fica gravada em ajustadas.json).
    /// </summary>
    static class Fitter
    {
        sealed class Fit
        {
            public long Hwnd { get; set; }
            public RECT Original { get; set; }
            public RECT Applied { get; set; }
        }

        static readonly Dictionary<IntPtr, Fit> _done = new();
        static string FilePath => Path.Combine(Disk.AppData("Moldura"), "ajustadas.json");
        static bool _hooked;
        static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
        const uint SWP_ASYNC = 0x4000, SWP_NOZORDER = 0x4;
        const int WS_EX_TOOLWINDOW_ = WS_EX_TOOLWINDOW;

        public struct Area { public RECT Full, Work; public int Thickness; }

        /// <summary>Ao abrir: devolve o tamanho das janelas que ficaram encolhidas se o Utilo fechou sem conseguir.</summary>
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
                var list = JsonSerializer.Deserialize<List<Fit>>(File.ReadAllText(FilePath), Json) ?? new();
                foreach (var f in list) Undo(new IntPtr(f.Hwnd), f);
                File.Delete(FilePath);
            }
            catch (Exception ex) { Shell.Log("ajustadas (recuperar): " + ex.Message); }
        }

        /// <summary>Confere todas as janelas: encolhe as maximizadas e esquece as que deixaram de ser.</summary>
        public static void Scan(IReadOnlyList<Area> areas, HashSet<IntPtr> ours)
        {
            if (areas.Count == 0) { RestoreAll(); return; }
            var seen = new HashSet<IntPtr>();
            bool changed = false;
            EnumWindows((h, _) =>
            {
                if (ours.Contains(h) || !IsWindowVisible(h) || IsIconic(h) || !IsZoomed(h) || Cloaked(h)) return true;
                if ((GetWindowLong(h, GWL_STYLE) & WS_CAPTION) != WS_CAPTION) return true;      // tela cheia sem barra: não mexe
                if ((GetWindowLong(h, GWL_EXSTYLE) & WS_EX_TOOLWINDOW_) != 0) return true;
                if (!GetWindowRect(h, out var wr)) return true;
                if (DwmGetWindowAttribute(h, 9 /*DWMWA_EXTENDED_FRAME_BOUNDS*/, out RECT vis, 16) != 0) return true;
                // monitor da janela: o que contém o meio da parte visível
                int cx = (vis.Left + vis.Right) / 2, cy = (vis.Top + vis.Bottom) / 2;
                Area? area = null;
                foreach (var a in areas)
                    if (cx >= a.Full.Left && cx < a.Full.Right && cy >= a.Full.Top && cy < a.Full.Bottom) { area = a; break; }
                if (area == null || area.Value.Thickness <= 0) return true;
                var ar = area.Value;
                // a janela maximizada tem bordas invisíveis para fora da parte visível; mantém a mesma folga
                int l = vis.Left - wr.Left, t = vis.Top - wr.Top, r = wr.Right - vis.Right, b = wr.Bottom - vis.Bottom;
                var want = new RECT
                {
                    Left = ar.Work.Left + ar.Thickness - l, Top = ar.Work.Top + ar.Thickness - t,
                    Right = ar.Work.Right - ar.Thickness + r, Bottom = ar.Work.Bottom - ar.Thickness + b,
                };
                if (want.Width <= 0 || want.Height <= 0) return true;
                seen.Add(h);
                if (Same(wr, want)) return true;
                if (!_done.TryGetValue(h, out var fit)) { fit = new Fit { Hwnd = (long)h, Original = wr, Applied = want }; _done[h] = fit; changed = true; }
                else
                {
                    // ainda não aplicou (pedido em andamento, ou programa de administrador que não aceita): não regrava nada
                    if (Same(fit.Applied, want) && Same(wr, fit.Original)) { SetWindowPos(h, IntPtr.Zero, want.Left, want.Top, want.Width, want.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_ASYNC); return true; }
                    if (!Same(wr, fit.Applied)) fit.Original = wr; // maximizada de novo (ou em outro monitor): o tamanho normal mudou
                    fit.Applied = want;
                    changed = true;
                }
                SetWindowPos(h, IntPtr.Zero, want.Left, want.Top, want.Width, want.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_ASYNC);
                return true;
            }, IntPtr.Zero);
            // saíram de maximizadas (ou fecharam): o Windows já cuidou do tamanho delas
            foreach (var h in _done.Keys.Where(h => !seen.Contains(h) && !(IsWindow(h) && IsIconic(h))).ToList()) { _done.Remove(h); changed = true; }
            if (changed) Save();
        }

        /// <summary>Devolve todas as janelas ajustadas ao tamanho maximizado normal.</summary>
        public static void RestoreAll()
        {
            if (_done.Count == 0) return;
            foreach (var kv in _done.ToList()) Undo(kv.Key, kv.Value);
            _done.Clear();
            Save();
        }

        static void Undo(IntPtr h, Fit f)
        {
            try
            {
                if (!IsWindow(h) || !IsZoomed(h) || !GetWindowRect(h, out var wr)) return;
                if (!Same(wr, f.Applied)) return; // o usuário (ou o programa) já mudou: não mexe
                var o = f.Original;
                SetWindowPos(h, IntPtr.Zero, o.Left, o.Top, o.Width, o.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_ASYNC);
            }
            catch { }
        }

        static bool Same(RECT a, RECT b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;

        static void Save()
        {
            try
            {
                if (_done.Count == 0) { if (File.Exists(FilePath)) File.Delete(FilePath); return; }
                Disk.WriteAtomic(FilePath, JsonSerializer.Serialize(_done.Values.ToList(), Json));
            }
            catch (Exception ex) { Shell.Log("ajustadas (gravar): " + ex.Message); }
        }
    }
}
