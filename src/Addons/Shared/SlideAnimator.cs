using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Threading;

namespace Utilo.Addons
{
    /// <summary>
    /// Desliza uma janela (o fundo acrílico vai junto) na linha da interface, um passo por quadro da tela.
    /// Tem uma trava: se por algum motivo os quadros pararem, termina a animação na marra
    /// (o painel nunca fica parado no meio do caminho, sem conteúdo).
    /// </summary>
    public sealed class SlideAnimator
    {
        int _gen;
        IntPtr _h, _after;
        int _x, _startY, _endY;
        double _ms;
        bool _opening;
        Action _done;
        readonly Stopwatch _sw = new();
        DispatcherTimer _watchdog;
        public bool Running { get; private set; }

        public void Start(IntPtr h, IntPtr after, int x, int startY, int endY, double ms, bool opening, Action done)
        {
            Stop();
            _gen++;
            _h = h; _after = after; _x = x; _startY = startY; _endY = endY; _ms = ms; _opening = opening; _done = done;
            Running = true;
            _sw.Restart();
            Step();
            CompositionTarget.Rendering += OnFrame;
            int gen = _gen;
            _watchdog = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms + 250) };
            _watchdog.Tick += (s, e) => { _watchdog?.Stop(); if (gen == _gen && Running) { Shell.Log("animação não terminou a tempo: indo direto para o fim"); Finish(); } };
            _watchdog.Start();
        }

        /// <summary>Para sem chamar o "terminou" (uma animação nova vai começar).</summary>
        public void Stop()
        {
            if (!Running) return;
            Running = false;
            CompositionTarget.Rendering -= OnFrame;
            _watchdog?.Stop();
        }

        void OnFrame(object sender, EventArgs e)
        {
            if (!Running) return;
            if (Step()) Finish();
        }

        bool Step()
        {
            double t = Math.Min(1, _sw.Elapsed.TotalMilliseconds / _ms);
            double k = _opening ? 1 - Math.Pow(1 - t, 3.5)   // rápido no começo, freando no fim
                                : t * t;                      // acelera para dentro da barra
            int y = (int)Math.Round(_startY + (_endY - _startY) * k);
            SetWindowPos(_h, _after, _x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
            return t >= 1;
        }

        void Finish()
        {
            Stop();
            SetWindowPos(_h, _after, _x, _endY, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
            var d = _done; _done = null;
            d?.Invoke();
        }

        /// <summary>Esconde de verdade: some da tela mesmo se o desenho da janela travar.</summary>
        public static void Cloak(IntPtr h, bool on)
        {
            if (h == IntPtr.Zero) return;
            int v = on ? 1 : 0;
            try { DwmSetWindowAttribute(h, 13 /*DWMWA_CLOAK*/, ref v, 4); } catch { }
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

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);

        const uint SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010;
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    }
}
