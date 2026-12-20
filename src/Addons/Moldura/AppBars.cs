using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static Utilo.Addons.Moldura.Native;

namespace Utilo.Addons.Moldura
{
    /// <summary>
    /// "Ajustar janelas maximizadas à moldura": reserva a espessura da moldura nas bordas ligadas de cada monitor do jeito
    /// oficial do Windows, com barras de aplicativo (as mesmas que a barra de tarefas usa). O próprio Explorer tira esse
    /// espaço da área de trabalho e reposiciona as janelas maximizadas, que continuam maximizadas, sem briga com o Utilo
    /// e sem mexer na barra de tarefas. Se o Utilo fechar ou cair, o Windows libera o espaço sozinho (a barra some junto).
    /// </summary>
    static class AppBars
    {
        const int Callback = 0x8000 + 0x4D; // WM_APP + 'M'
        const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3;
        const int ABN_POSCHANGED = 1, ABN_FULLSCREENAPP = 2;
        const uint ABE_LEFT = 0, ABE_TOP = 1, ABE_RIGHT = 2, ABE_BOTTOM = 3;

        sealed class Bar : NativeWindow
        {
            public string Monitor;
            public RECT Full;
            public uint Edge;
            public int Thickness;
            public RECT Placed;

            public Bar(string monitor, RECT full, uint edge)
            {
                Monitor = monitor; Full = full; Edge = edge;
                // invisível e sem cliques: só ocupa o lugar na borda
                CreateHandle(new CreateParams
                {
                    Caption = "Utilo.Moldura.Reserva", Style = WS_POPUP,
                    ExStyle = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TRANSPARENT,
                });
                SetLayeredWindowAttributes(Handle, 0, 0, 2 /*LWA_ALPHA*/);
                var abd = Data();
                SHAppBarMessage(ABM_NEW, ref abd);
            }

            APPBARDATA Data() => new() { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = Handle, uCallbackMessage = Callback, uEdge = Edge };

            /// <summary>Pede a borda ao Windows (ele encaixa ao lado da barra de tarefas) e fixa a espessura.</summary>
            public void Place(int t, bool force = true)
            {
                var abd = Data();
                var rc = Full;
                switch (Edge)
                {
                    case ABE_TOP: rc.Bottom = rc.Top + t; break;
                    case ABE_BOTTOM: rc.Top = rc.Bottom - t; break;
                    case ABE_LEFT: rc.Right = rc.Left + t; break;
                    default: rc.Left = rc.Right - t; break;
                }
                abd.rc = rc;
                SHAppBarMessage(ABM_QUERYPOS, ref abd);
                rc = abd.rc;
                switch (Edge)
                {
                    case ABE_TOP: rc.Bottom = rc.Top + t; break;
                    case ABE_BOTTOM: rc.Top = rc.Bottom - t; break;
                    case ABE_LEFT: rc.Right = rc.Left + t; break;
                    default: rc.Left = rc.Right - t; break;
                }
                if (!force && t == Thickness && Same(rc, Placed)) return; // nada mudou: não avisa ninguém (evita ciclo)
                Thickness = t;
                abd.rc = rc;
                SHAppBarMessage(ABM_SETPOS, ref abd);
                Placed = abd.rc;
                SetWindowPos(Handle, IntPtr.Zero, Placed.Left, Placed.Top, Math.Max(1, Placed.Width), Math.Max(1, Placed.Height),
                    SWP_NOACTIVATE | 0x4 /*NOZORDER*/ | SWP_SHOWWINDOW);
            }

            public void Remove()
            {
                try
                {
                    if (Handle == IntPtr.Zero) return;
                    var abd = Data();
                    SHAppBarMessage(ABM_REMOVE, ref abd);
                    DestroyHandle();
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }

            protected override void WndProc(ref Message m)
            {
                switch (m.Msg)
                {
                    case Callback:
                        // outra barra mudou: confere de novo (só refaz se o lugar mudou, para não entrar em ciclo)
                        if ((int)(long)m.WParam == ABN_POSCHANGED) Repaint?.Invoke();
                        else if ((int)(long)m.WParam == ABN_FULLSCREENAPP) Fullscreen?.Invoke();
                        return;
                    case 0x0084: m.Result = new IntPtr(-1); return;  // HTTRANSPARENT
                    case 0x0021: m.Result = new IntPtr(3); return;   // MA_NOACTIVATE
                    case 0x02E0: m.Result = IntPtr.Zero; return;     // WM_DPICHANGED: o Utilo refaz tudo
                }
                base.WndProc(ref m);
            }
        }

        static readonly List<Bar> _bars = new();
        static bool _hooked;
        public static event Action Repaint, Fullscreen;

        /// <summary>
        /// Área de trabalho de verdade do monitor (a de antes da reserva): as nossas barras ficam coladas nas bordas dela.
        /// Não depende de o Windows já ter atualizado a área de trabalho.
        /// </summary>
        public static bool Base(string monKey, RECT work, out RECT r)
        {
            r = work; // bordas sem reserva: a área de trabalho de agora já é a de verdade
            var mine = _bars.Where(b => b.Monitor == monKey && b.Thickness > 0).ToList();
            if (mine.Count == 0) return false;
            foreach (var b in mine)
                switch (b.Edge)
                {
                    case ABE_TOP: r.Top = b.Placed.Top; break;
                    case ABE_BOTTOM: r.Bottom = b.Placed.Bottom; break;
                    case ABE_LEFT: r.Left = b.Placed.Left; break;
                    default: r.Right = b.Placed.Right; break;
                }
            return r.Width > 0 && r.Height > 0;
        }

        /// <summary>Liga, ajusta ou desliga as reservas (uma por borda ligada). Só chama o Windows quando algo mudou.</summary>
        public static void Sync(IEnumerable<(string key, RECT full, (int top, int bottom, int left, int right) edges)> monitors, bool enabled)
        {
            if (!_hooked)
            {
                _hooked = true;
                AppDomain.CurrentDomain.ProcessExit += (_, __) => RemoveAll();
            }
            // o que cada monitor quer: borda -> espessura (só as maiores que 0)
            var want = new List<(string key, RECT full, uint edge, int t)>();
            if (enabled)
                foreach (var (key, full, e) in monitors)
                    foreach (var (edge, t) in new[] { (ABE_TOP, e.top), (ABE_BOTTOM, e.bottom), (ABE_LEFT, e.left), (ABE_RIGHT, e.right) })
                        if (t > 0) want.Add((key, full, edge, t));
            // reservas que não servem mais (monitor saiu ou mudou de lugar, borda desligada)
            foreach (var b in _bars.Where(b => !want.Any(w => w.key == b.Monitor && w.edge == b.Edge && Same(w.full, b.Full))).ToList())
            { b.Remove(); _bars.Remove(b); }
            foreach (var (key, full, edge, t) in want)
            {
                var b = _bars.FirstOrDefault(x => x.Monitor == key && x.Edge == edge);
                if (b == null)
                {
                    try { b = new Bar(key, full, edge); _bars.Add(b); }
                    catch (Exception ex) { Shell.Log("reservar borda: " + ex.Message); continue; }
                }
                if (b.Thickness != t) b.Place(t);
            }
        }

        /// <summary>Outra barra (ou a barra de tarefas) mudou: recoloca as nossas só se o lugar delas mudou.</summary>
        public static void Recheck()
        {
            foreach (var b in _bars.ToList())
                if (b.Handle != IntPtr.Zero) b.Place(b.Thickness, force: false);
        }

        public static void RemoveAll()
        {
            foreach (var b in _bars) b.Remove();
            _bars.Clear();
        }

        static bool Same(RECT a, RECT b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;

        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int cbSize; public IntPtr hWnd; public int uCallbackMessage; public uint uEdge; public RECT rc; public IntPtr lParam; }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    }
}
