using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace Utilo.Addons
{
    /// <summary>
    /// Desliza uma janela (o vidro de trás vai junto), igual ao Vitals 1.2: numa linha própria, um passo por quadro
    /// da tela (DwmFlush), assim não engasga quando a interface está ocupada. Por baixo da barra de tarefas.
    /// Tem uma trava: se a animação não terminar a tempo, vai direto para o fim (nunca fica parada no meio).
    /// </summary>
    public sealed class SlideAnimator
    {
        volatile int _gen;
        Action _done;
        DispatcherTimer _watchdog;
        IntPtr _h, _after;
        int _x, _endY;
        public bool Running { get; private set; }

        public void Start(IntPtr h, IntPtr after, int x, int startY, int endY, double ms, bool opening, Action done)
        {
            Stop();
            int gen = ++_gen;
            _h = h; _after = after; _x = x; _endY = endY; _done = done;
            Running = true;
            var disp = Dispatcher.CurrentDispatcher;
            var th = new Thread(() =>
            {
                var sw = Stopwatch.StartNew();
                int last = int.MinValue;
                while (gen == _gen)
                {
                    double t = Math.Min(1, sw.Elapsed.TotalMilliseconds / ms);
                    double k = opening ? 1 - Math.Pow(1 - t, 3.5)   // rápido no começo, freando no fim
                                       : t * t;                      // acelera para dentro da barra
                    int y = (int)Math.Round(startY + (endY - startY) * k);
                    if (y != last)
                    {
                        last = y;
                        SetWindowPos(h, after, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
                    }
                    if (t >= 1) break;
                    if (DwmFlush() != 0) Thread.Sleep(8);
                }
                if (gen != _gen) return;
                disp.BeginInvoke(new Action(() => { if (gen == _gen && Running) Finish(); }));
            }) { IsBackground = true, Name = "Utilo.Slide", Priority = ThreadPriority.AboveNormal };
            th.Start();
            _watchdog = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms + 400) };
            _watchdog.Tick += (s, e) => { _watchdog?.Stop(); if (gen == _gen && Running) { Shell.Log("animação não terminou a tempo: indo direto para o fim"); Finish(); } };
            _watchdog.Start();
        }

        /// <summary>Para sem chamar o "terminou" (uma animação nova vai começar).</summary>
        public void Stop()
        {
            _gen++;
            Running = false;
            _watchdog?.Stop();
        }

        void Finish()
        {
            Running = false;
            _watchdog?.Stop();
            _gen++;
            SetWindowPos(_h, _after, _x, _endY, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
            var d = _done; _done = null;
            d?.Invoke();
        }

        /// <summary>Esconde de verdade: some da tela mesmo se o desenho da janela travar.</summary>
        public static void Cloak(IntPtr h, bool on)
        {
            if (h == IntPtr.Zero) return;
            int v = on ? 1 : 0;
            try { Vidro.Esconder(h, on); DwmSetWindowAttribute(h, 13 /*DWMWA_CLOAK*/, ref v, 4); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            if (on) ShowWindow(h, 0 /*SW_HIDE*/);
        }

        /// <summary>A janelinha dos ícones ocultos (setinha) está aberta? Ela fica por cima da barra por um instante.</summary>
        public static bool OverflowOpen()
        {
            foreach (var cls in new[] { "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow" })
            {
                var h = FindWindow(cls, null);
                if (h != IntPtr.Zero && IsWindowVisible(h)) return true;
            }
            return false;
        }

        /// <summary>
        /// Fecha a janelinha dos ícones ocultos (aberta quando o clique veio da setinha).
        /// Primeiro aperta a própria setinha pela UI Automation (o Windows fecha do jeito dele); se não der, esconde a janela.
        /// </summary>
        public static void DismissOverflow()
        {
            if (!OverflowOpen()) return;
            new Thread(() =>
            {
                try
                {
                    var bar = FindWindow("Shell_TrayWnd", null);
                    var root = System.Windows.Automation.AutomationElement.FromHandle(bar);
                    var cond = new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button);
                    foreach (System.Windows.Automation.AutomationElement b in root.FindAll(System.Windows.Automation.TreeScope.Descendants, cond))
                    {
                        string n = "", id = "";
                        try { n = b.Current.Name ?? ""; id = b.Current.AutomationId ?? ""; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                        bool chevron = n.Contains("ocult", StringComparison.OrdinalIgnoreCase) || n.Contains("hidden", StringComparison.OrdinalIgnoreCase)
                                    || id.Contains("Chevron", StringComparison.OrdinalIgnoreCase);
                        if (!chevron) continue;
                        Shell.Log($"fechando a janelinha dos ocultos pela setinha ({n})");
                        if (b.TryGetCurrentPattern(System.Windows.Automation.TogglePattern.Pattern, out var tp)) ((System.Windows.Automation.TogglePattern)tp).Toggle();
                        else if (b.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern, out var ip)) ((System.Windows.Automation.InvokePattern)ip).Invoke();
                        Thread.Sleep(400);
                        break;
                    }
                }
                catch (Exception ex) { Shell.Log("setinha dos ocultos: " + ex.Message); }
                if (OverflowOpen())
                {
                    Shell.Log("janelinha dos ocultos continua aberta: escondendo");
                    foreach (var cls in new[] { "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow" })
                    {
                        var h = FindWindow(cls, null);
                        if (h != IntPtr.Zero && IsWindowVisible(h)) ShowWindow(h, 0);
                    }
                }
            }) { IsBackground = true, Name = "Utilo.Overflow" }.Start();
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);

        const uint SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010, SWP_ASYNCWINDOWPOS = 0x4000;
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    }
}
