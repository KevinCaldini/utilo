using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// Liga o efeito em cada monitor, decide onde aparece conforme o modo de visibilidade e roda o quadro a quadro.
    /// O laço só existe enquanto algum monitor está mostrando: escondido em todos, nada roda (só a escuta da janela
    /// da frente, que é aviso do Windows, e uma conferência leve a cada segundo).
    /// </summary>
    static class Clima
    {
        static readonly List<Tela> _telas = new();
        static readonly Random _rnd = new();
        static readonly Stopwatch _clock = new();
        static DispatcherTimer _check, _rebuild;
        static Native.WinEventProc _proc;
        static readonly List<IntPtr> _hooks = new();
        static bool _running, _looping;
        static double _last;
        static string _sig;

        public static void Start()
        {
            if (_running) return;
            _running = true;
            _check = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _check.Tick += (_, __) => { if (Assinatura() != _sig) Refazer(); else Visibilidade(); };
            _rebuild = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _rebuild.Tick += (_, __) => { _rebuild.Stop(); Montar(); };
            _proc = (h, ev, hwnd, o, c, t, tm) => { if (_running) Visibilidade(); };
            foreach (var (a, b) in new[] { (3u, 3u) /*FOREGROUND*/, (0x16u, 0x17u) /*MINIMIZE*/, (0x0Bu, 0x0Bu) /*MOVESIZEEND*/ })
            {
                var h = Native.SetWinEventHook(a, b, IntPtr.Zero, _proc, 0, 0, 0 /*OUTOFCONTEXT: avisa também quando o próprio Utilo ganha o foco*/);
                if (h != IntPtr.Zero) _hooks.Add(h);
            }
            SystemEvents.DisplaySettingsChanged += OnDisplay;
            SystemEvents.UserPreferenceChanged += OnPref;
            Montar();
            _check.Start();
        }

        public static void Stop()
        {
            if (!_running) return;
            _running = false;
            _check?.Stop(); _rebuild?.Stop();
            foreach (var h in _hooks) Native.UnhookWinEvent(h);
            _hooks.Clear();
            SystemEvents.DisplaySettingsChanged -= OnDisplay;
            SystemEvents.UserPreferenceChanged -= OnPref;
            Limpar();
        }

        static void OnDisplay(object s, EventArgs e) => Refazer();
        static void OnPref(object s, UserPreferenceChangedEventArgs e) { if (e.Category is UserPreferenceCategory.Desktop or UserPreferenceCategory.General) Refazer(); }

        /// <summary>Monitor, escala ou barra mudou: monta de novo (agrupando avisos seguidos).</summary>
        public static void Refazer()
        {
            if (!_running) return;
            _rebuild.Stop(); _rebuild.Start();
        }

        /// <summary>As opções mudaram (efeito, modo): monta de novo na hora.</summary>
        public static void Aplicar()
        {
            if (!_running) return;
            Montar();
        }

        /// <summary>Esvazia o monte de neve ou a poça (com a queda para trás da barra).</summary>
        public static void Resetar()
        {
            foreach (var t in _telas) t.Efeito.Resetar();
        }

        static void Limpar()
        {
            Laco(false);
            foreach (var t in _telas) t.Fechar();
            _telas.Clear();
        }

        static void Montar()
        {
            Limpar();
            _sig = Assinatura();
            var c = Settings.Current;
            if (!c.Ligado) return;
            foreach (var (mon, full, work) in Monitores())
            {
                try
                {
                    var area = new Native.RECT { Left = full.Left, Top = full.Top, Right = full.Right, Bottom = Beira(full, work) };
                    if (area.Bottom - area.Top < 50) continue;
                    double scale = Native.GetDpiForMonitor(mon, 0, out uint dx, out _) == 0 ? dx / 96.0 : 1;
                    _telas.Add(new Tela(mon, area, scale, c.Efeito, _rnd));
                }
                catch (Exception ex) { Shell.Log("monitor: " + ex.Message); }
            }
            Visibilidade();
        }

        /// <summary>
        /// A linha de baixo: a beira de cima da barra de tarefas deste monitor (se ela estiver embaixo e fixa); sem ela,
        /// o fim da área de trabalho.
        /// </summary>
        static int Beira(Native.RECT full, Native.RECT work)
        {
            foreach (var bar in Barras())
            {
                if (!Native.GetWindowRect(bar, out var r)) continue;
                int cx = (r.Left + r.Right) / 2, cy = (r.Top + r.Bottom) / 2;
                if (cx < full.Left || cx >= full.Right || cy < full.Top || cy >= full.Bottom) continue; // outro monitor
                bool bottom = r.Right - r.Left > r.Bottom - r.Top && r.Top > (full.Top + full.Bottom) / 2;
                if (bottom && r.Top < full.Bottom - 2) return Math.Min(work.Bottom, r.Top);
            }
            return work.Bottom;
        }

        static IEnumerable<IntPtr> Barras()
        {
            var main = Native.FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero) yield return main;
            for (IntPtr h = Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_SecondaryTrayWnd", null); h != IntPtr.Zero; h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null))
                yield return h;
        }

        static List<(IntPtr, Native.RECT, Native.RECT)> Monitores()
        {
            var list = new List<(IntPtr, Native.RECT, Native.RECT)>();
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref Native.RECT r, IntPtr d) =>
            {
                var mi = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
                if (Native.GetMonitorInfo(h, ref mi)) list.Add((h, mi.rcMonitor, mi.rcWork));
                return true;
            }, IntPtr.Zero);
            return list;
        }

        /// <summary>Monitores, áreas de trabalho, barras e escalas: se algo mudar, monta de novo.</summary>
        static string Assinatura()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var (h, f, w) in Monitores())
            {
                Native.GetDpiForMonitor(h, 0, out uint dx, out _);
                sb.Append($"{f.Left},{f.Top},{f.Right},{f.Bottom}/{w.Left},{w.Top},{w.Right},{w.Bottom}/{dx}/{Beira(f, w)};");
            }
            return sb.ToString();
        }

        // ---------------- visibilidade ----------------

        static void Visibilidade()
        {
            if (!_running || _telas.Count == 0) { Laco(false); return; }
            var c = Settings.Current;
            var desktop = Native.GetShellWindow();
            var fg = Native.GetAncestor(Native.GetForegroundWindow(), 2);
            var foco = Foco(fg);
            foreach (var t in _telas)
            {
                bool show = c.Visibilidade switch
                {
                    "desktop" => !Coberto(t.Monitor),
                    // a janela em foco cobre o monitor inteiro (F11, vídeo, jogo): a neve estaria toda atrás dela
                    "todas" => !(foco != IntPtr.Zero && TelaCheia(foco, t.Monitor)),
                    _ => !(foco != IntPtr.Zero && TelaCheia(foco, t.Monitor)) && !AlgumaTelaCheia(t.Monitor),
                };
                if (!show) { t.Esconder(); continue; }
                t.Mostrar();
                if (c.Visibilidade == "desktop") t.Fundo(desktop);
                else t.Ordem(foco);
            }
            Laco(_telas.Any(t => t.Mostrando));
        }

        /// <summary>
        /// A janela em que a pessoa está trabalhando (a da frente, com o tracinho azul na barra), ou nada quando o
        /// foco está na barra de tarefas, na Área de Trabalho, no Iniciar/pesquisa, numa janela "sempre por cima" ou
        /// numa janela escondida.
        /// </summary>
        static IntPtr Foco(IntPtr fg)
        {
            if (fg == IntPtr.Zero || !Native.IsWindowVisible(fg) || Native.IsIconic(fg)) return IntPtr.Zero;
            foreach (var t in _telas) if (t.Hwnd == fg) return IntPtr.Zero;
            if (Native.DwmGetWindowAttribute(fg, 14 /*DWMWA_CLOAKED*/, out int cloak, 4) == 0 && cloak != 0) return IntPtr.Zero;
            if ((Native.GetWindowLongPtr(fg, -20).ToInt64() & 0x8 /*TOPMOST*/) != 0) return IntPtr.Zero;
            if (Native.ClassOf(fg) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow"
                or "XamlExplorerHostIslandWindow" or "TopLevelWindowForOverflowXamlIsland" or "NotifyIconOverflowWindow" or "tooltips_class32"
                or "ForegroundStaging" or "MultitaskingViewFrame" or "TaskListThumbnailWnd") return IntPtr.Zero;
            return fg;
        }

        /// <summary>Alguma janela visível cobre este monitor inteiro sem ser uma maximizada comum?</summary>
        static bool AlgumaTelaCheia(IntPtr mon)
        {
            bool found = false;
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Nosso(h) || Shell_(h)) return true;
                if (Native.DwmGetWindowAttribute(h, 14, out int cloak, 4) == 0 && cloak != 0) return true;
                if ((Native.GetWindowLongPtr(h, -20).ToInt64() & 0x80 /*TOOLWINDOW*/) != 0) return true;
                if (TelaCheia(h, mon)) { found = true; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        static bool Nosso(IntPtr h)
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            return pid == (uint)Environment.ProcessId;
        }

        static bool Shell_(IntPtr h) => Native.ClassOf(h) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";

        /// <summary>A janela da frente ocupa o monitor inteiro sem ser uma maximizada comum (F11, vídeo, jogo).</summary>
        static bool TelaCheia(IntPtr fg, IntPtr mon)
        {
            if (fg == IntPtr.Zero || Shell_(fg) || !Native.IsWindowVisible(fg) || Native.IsIconic(fg)) return false;
            foreach (var t in _telas) if (t.Hwnd == fg) return false;
            if (Native.MonitorFromWindow(fg, 2) != mon) return false;
            var mi = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
            if (!Native.GetMonitorInfo(mon, ref mi) || !Native.GetWindowRect(fg, out var r)) return false;
            var m = mi.rcMonitor;
            bool covers = r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
            if (!covers) return false;
            bool plainMax = Native.IsZoomed(fg) && (Native.GetWindowLongPtr(fg, -16).ToInt64() & 0x00C00000) == 0x00C00000;
            return !plainMax;
        }

        /// <summary>Só a Área de Trabalho: alguma janela maximizada ou em tela cheia cobre este monitor?</summary>
        static bool Coberto(IntPtr mon)
        {
            var mi = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
            if (!Native.GetMonitorInfo(mon, ref mi)) return false;
            var w = mi.rcWork;
            long area = (long)(w.Right - w.Left) * (w.Bottom - w.Top);
            bool covered = false;
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Nosso(h) || Shell_(h)) return true;
                if (Native.DwmGetWindowAttribute(h, 14 /*DWMWA_CLOAKED*/, out int cloak, 4) == 0 && cloak != 0) return true; // outra área de trabalho virtual
                if ((Native.GetWindowLongPtr(h, -20).ToInt64() & 0x80 /*TOOLWINDOW*/) != 0) return true;
                if (!Native.GetWindowRect(h, out var r)) return true;
                long ix = Math.Max(0, Math.Min(r.Right, w.Right) - Math.Max(r.Left, w.Left));
                long iy = Math.Max(0, Math.Min(r.Bottom, w.Bottom) - Math.Max(r.Top, w.Top));
                if (ix * iy >= area * 0.92) { covered = true; return false; }
                return true;
            }, IntPtr.Zero);
            return covered;
        }

        // ---------------- quadro a quadro ----------------

        static void Laco(bool on)
        {
            if (on == _looping) return;
            _looping = on;
            if (on)
            {
                _clock.Restart(); _last = 0;
                CompositionTarget.Rendering += OnFrame;
            }
            else
            {
                CompositionTarget.Rendering -= OnFrame;
                _clock.Stop();
            }
        }

        static TimeSpan _ultimo;

        static void OnFrame(object s, EventArgs e)
        {
            // o WPF pode avisar mais de uma vez no mesmo quadro: só um passo por quadro da tela
            if (e is RenderingEventArgs re) { if (re.RenderingTime == _ultimo) return; _ultimo = re.RenderingTime; }
            double now = _clock.Elapsed.TotalSeconds;
            double dt = Math.Clamp(now - _last, 0, 0.05); // depois de travar ou dormir, não dá saltos
            _last = now;
            if (dt <= 0) return;
            foreach (var t in _telas)
            {
                try { t.Quadro(dt); }
                catch (Exception ex) { Shell.Log("quadro: " + ex.Message); }
            }
        }
    }
}
