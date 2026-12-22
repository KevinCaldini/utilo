using System;
using System.Threading.Tasks;
using System.Windows.Automation;
using Microsoft.Win32;
using static Utilo.Addons.Animacoes.Native;

namespace Utilo.Addons.Animacoes
{
    /// <summary>Onde fica o botão Iniciar (para a captura voar até ele). Procura pela acessibilidade da barra, guarda
    /// por um minuto e, se não achar, usa a beira da barra de tarefas (centro ou esquerda, como a barra estiver).</summary>
    static class Taskbar
    {
        static RECT? _start;
        static DateTime _at = DateTime.MinValue;
        static Task _busy;
        static readonly object _lock = new();

        /// <summary>Atualiza a posição em segundo plano (no máximo uma busca por vez).</summary>
        public static Task Refresh()
        {
            lock (_lock)
            {
                if (_busy != null && !_busy.IsCompleted) return _busy;
                if (DateTime.UtcNow - _at < TimeSpan.FromSeconds(60) && _start != null) return Task.CompletedTask;
                _busy = Task.Run(() =>
                {
                    var r = FindStart();
                    lock (_lock) { _start = r; _at = DateTime.UtcNow; }
                });
                return _busy;
            }
        }

        static RECT? FindStart()
        {
            try
            {
                var tray = FindWindow("Shell_TrayWnd", null);
                if (tray == IntPtr.Zero) return null;
                var root = AutomationElement.FromHandle(tray);
                var el = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "StartButton"));
                if (el == null) return null;
                var b = el.Current.BoundingRectangle;
                if (b.IsEmpty || b.Width < 4 || b.Height < 4) return null;
                return new RECT((int)b.Left, (int)b.Top, (int)b.Right, (int)b.Bottom);
            }
            catch (Exception ex) { Shell.Log("botão Iniciar: " + ex.Message); return null; }
        }

        /// <summary>Centro do botão Iniciar neste monitor, em pixels da tela; sem ele, a beira da barra; sem barra, o pé do monitor.</summary>
        public static POINT Target(Monitor m)
        {
            RECT? s;
            lock (_lock) s = _start;
            if (s is RECT r)
            {
                var c = new POINT((r.L + r.R) / 2, (r.T + r.B) / 2);
                if (m.Full.Contains(c)) return c;
            }
            if (!Barra(m, out var bar)) return new POINT((m.Full.L + m.Full.R) / 2, m.Full.B - 24);
            bool vertical = bar.H > bar.W;
            if (vertical) return new POINT((bar.L + bar.R) / 2, bar.T + Math.Min(bar.H / 2, 40));
            return LeftAligned() ? new POINT(bar.L + Math.Min(bar.H / 2 + 8, 48), (bar.T + bar.B) / 2) : new POINT((bar.L + bar.R) / 2, (bar.T + bar.B) / 2);
        }

        /// <summary>A barra deste monitor (a principal ou a de outro monitor).</summary>
        static bool Barra(Monitor m, out RECT bar)
        {
            bar = default; bool found = false;
            var main = FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero && GetWindowRect(main, out var mr) && m.Full.Contains(new POINT((mr.L + mr.R) / 2, (mr.T + mr.B) / 2))) { bar = mr; found = true; }
            for (IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_SecondaryTrayWnd", null); !found && h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null))
                if (GetWindowRect(h, out var sr) && m.Full.Contains(new POINT((sr.L + sr.R) / 2, (sr.T + sr.B) / 2))) { bar = sr; found = true; }
            return found;
        }

        /// <summary>O ponto da barra bem embaixo (ou ao lado) desta janela: para onde ela vai quando o botão dela não foi achado.</summary>
        public static POINT Perto(Monitor m, RECT janela)
        {
            int x = Math.Clamp((janela.L + janela.R) / 2, m.Full.L + 24, m.Full.R - 24), y = Math.Clamp((janela.T + janela.B) / 2, m.Full.T + 24, m.Full.B - 24);
            if (!Barra(m, out var bar)) return new POINT(x, m.Full.B - 24);
            return bar.H > bar.W ? new POINT((bar.L + bar.R) / 2, y) : new POINT(x, (bar.T + bar.B) / 2);
        }

        static bool LeftAligned()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
                return k?.GetValue("TaskbarAl") is int v && v == 0;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }
    }
}
