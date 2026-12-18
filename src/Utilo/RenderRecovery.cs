using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Utilo
{
    // Um pedido de administrador (UAC) troca o Windows para a área de trabalho segura e a placa de vídeo
    // é reiniciada; as janelas de vidro do WPF voltam sem desenho. Ao voltar, refaz o desenho de todas.
    static class RenderRecovery
    {
        const uint EVENT_SYSTEM_DESKTOPSWITCH = 0x0020;
        const uint WINEVENT_OUTOFCONTEXT = 0x0000;

        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

        [DllImport("user32.dll")]
        static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);

        static WinEventProc _proc; // mantido para o coletor de lixo não apagar
        static IntPtr _hook;
        static DispatcherTimer _timer;

        public static void Start()
        {
            if (_hook != IntPtr.Zero) return;
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(600) };
            _timer.Tick += (s, e) => { _timer.Stop(); Redraw(); };
            _proc = (h, ev, hwnd, o, c, t, tm) => { _timer.Stop(); _timer.Start(); };
            try { _hook = SetWinEventHook(EVENT_SYSTEM_DESKTOPSWITCH, EVENT_SYSTEM_DESKTOPSWITCH, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT); }
            catch (Exception ex) { Log.Write("erro ao observar troca de área de trabalho: " + ex.Message); }
            RenderCapability.TierChanged += (s, e) => { _timer.Stop(); _timer.Start(); };
        }

        static void Redraw()
        {
            var app = Application.Current;
            if (app == null) return;
            int n = 0;
            foreach (Window w in app.Windows)
            {
                try
                {
                    if (PresentationSource.FromVisual(w) is not HwndSource src || src.CompositionTarget == null) continue;
                    src.CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
                    var target = src.CompositionTarget;
                    var win = w;
                    app.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { target.RenderMode = RenderMode.Default; win.InvalidateVisual(); win.UpdateLayout(); }
                        catch { }
                    }), DispatcherPriority.Render);
                    n++;
                }
                catch { }
            }
            if (n > 0) Log.Write($"redesenhando {n} janela(s) após troca de área de trabalho");
        }
    }
}
