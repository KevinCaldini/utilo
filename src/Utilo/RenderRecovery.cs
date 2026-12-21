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
            _proc = (h, ev, hwnd, o, c, t, tm) => { global::Utilo.Addons.RenderKit.NovaGeracao(); _timer.Stop(); _timer.Start(); };
            try { _hook = SetWinEventHook(EVENT_SYSTEM_DESKTOPSWITCH, EVENT_SYSTEM_DESKTOPSWITCH, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT); }
            catch (Exception ex) { Log.Write("erro ao observar troca de área de trabalho: " + ex.Message); }
            RenderCapability.TierChanged += (s, e) =>
            {
                global::Utilo.Addons.RenderKit.NovaGeracao();
                if ((RenderCapability.Tier >> 16) == 0) Log.Write("placa de vídeo indisponível: painéis pelo processador até ela voltar");
                _timer.Stop(); _timer.Start();
            };
        }

        static void Redraw()
        {
            var app = Application.Current;
            if (app == null) return;
            int n = 0, later = 0;
            foreach (Window w in app.Windows)
            {
                try
                {
                    // os painéis das extensões (PanelWindow, MicaWindow) refazem a própria superfície antes de aparecer
                    if (global::Utilo.Addons.RenderKit.Marcada(w)) continue;
                    // escondida agora (o painel da bandeja, os das extensões): conserta quando aparecer de novo,
                    // senão ela volta só com o vidro, sem nada desenhado
                    if (!w.IsVisible)
                    {
                        if (_pending.Add(w)) w.IsVisibleChanged += OnShown;
                        later++;
                        continue;
                    }
                    if (Fix(w)) n++;
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            if (n > 0 || later > 0) Log.Write($"redesenhando {n} janela(s) após troca de área de trabalho ({later} ao reaparecer)");
        }

        static readonly System.Collections.Generic.HashSet<Window> _pending = new();

        static void OnShown(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is not Window w || !(bool)e.NewValue) return;
            w.IsVisibleChanged -= OnShown;
            _pending.Remove(w);
            w.Dispatcher.BeginInvoke(new Action(() => { try { if (Fix(w)) Log.Write("redesenhada ao reaparecer: " + w.GetType().Name); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }), DispatcherPriority.Loaded);
        }

        /// <summary>Falha da linha de desenho do WPF (placa de vídeo perdida de vez): passa para o processador.</summary>
        public static bool FalhaDeDesenho(Exception ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
                if (e is System.Runtime.InteropServices.COMException c && (uint)c.HResult is 0x88980406 or 0x88980403 /*UCEERR_RENDERTHREADFAILURE, UCEERR_CHANNELSYNCTIMEDOUT*/
                    || e.Message.Contains("UCEERR", StringComparison.Ordinal))
                {
                    global::Utilo.Addons.RenderKit.UsarProcessador(e.GetType().Name + ": " + e.Message);
                    return true;
                }
            return false;
        }

        static bool Fix(Window w)
        {
            if (PresentationSource.FromVisual(w) is not HwndSource src || src.CompositionTarget == null) return false;
            var target = src.CompositionTarget;
            // janela que já desenha pelo processador: trocar o modo só atrapalha
            if (target.RenderMode == RenderMode.SoftwareOnly) return false;
            target.RenderMode = RenderMode.SoftwareOnly;
            w.Dispatcher.BeginInvoke(new Action(() =>
            {
                try { target.RenderMode = RenderMode.Default; w.InvalidateVisual(); w.UpdateLayout(); }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }), DispatcherPriority.Render);
            return true;
        }
    }
}
