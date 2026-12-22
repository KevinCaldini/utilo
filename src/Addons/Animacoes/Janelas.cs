using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static Utilo.Addons.Animacoes.Native;

namespace Utilo.Addons.Animacoes
{
    /// <summary>
    /// Minimizar e restaurar janelas. Escuta os avisos do Windows (SetWinEventHook, fora do processo dos outros).
    /// Para a animação do Windows não brigar com a nossa, a janela que fica na frente perde a transição própria
    /// (DWMWA_TRANSITIONS_FORCEDISABLED); ao desligar a opção ou fechar o Utilo, todas voltam ao normal.
    /// A imagem da janela minimizada vem da miniatura do DWM (que guarda o último quadro), e só fica guardada
    /// enquanto a janela está minimizada, para a volta.
    /// </summary>
    sealed class MinWatch : IDisposable
    {
        public static MinWatch Current { get; private set; }

        const uint EVENT_SYSTEM_FOREGROUND = 3, EVENT_SYSTEM_MOVESIZEEND = 0x0B, EVENT_SYSTEM_MINIMIZESTART = 0x16, EVENT_SYSTEM_MINIMIZEEND = 0x17;
        const uint EVENT_OBJECT_DESTROY = 0x8001, EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        const uint WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;

        readonly List<IntPtr> _hooks = new();                // só existem com a opção ligada
        IntPtr _hookLugar;                                   // LOCATIONCHANGE, preso à linha da janela da frente
        uint _hookLinha;
        readonly WinEventProc _proc;
        readonly HashSet<IntPtr> _off = new();               // janelas sem a transição do Windows (para devolver depois)
        readonly Dictionary<IntPtr, Lugar> _where = new();   // último lugar conhecido de cada janela (não minimizada)
        readonly Dictionary<IntPtr, BitmapSource> _snaps = new(); // imagem das janelas minimizadas (para a volta)
        readonly Dictionary<IntPtr, int> _hidden = new();    // janelas que escondemos durante a volta (estilo original)
        IntPtr _fg;
        DateTime _lastMin = DateTime.MinValue;


        public MinWatch()
        {
            Current = this;
            _proc = OnEvent;
            Refresh();
        }

        void Escutar()
        {
            if (_hooks.Count > 0) return;
            void Add(uint a, uint b)
            {
                var h = SetWinEventHook(a, b, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                if (h != IntPtr.Zero) _hooks.Add(h);
            }
            Add(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND);
            Add(EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MOVESIZEEND);
            Add(EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND);
            Add(EVENT_OBJECT_DESTROY, EVENT_OBJECT_DESTROY);
        }

        void PararDeEscutar()
        {
            foreach (var h in _hooks) UnhookWinEvent(h);
            _hooks.Clear();
            SeguirLugar(IntPtr.Zero);
        }

        /// <summary>
        /// Os avisos de mudança de lugar são os mais frequentes do Windows (cursor, listas, animações de todos os
        /// programas): só escuta os da linha que é dona da janela da frente, e só se ela pode ser animada.
        /// </summary>
        void SeguirLugar(IntPtr h)
        {
            uint pid = 0, linha = 0;
            if (h != IntPtr.Zero && _off.Contains(h)) linha = GetWindowThreadProcessId(h, out pid);
            if (linha == _hookLinha) return;
            if (_hookLugar != IntPtr.Zero) UnhookWinEvent(_hookLugar);
            _hookLugar = linha == 0 ? IntPtr.Zero
                : SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _proc, pid, linha, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            _hookLinha = _hookLugar == IntPtr.Zero ? 0 : linha;
        }

        static bool On => Settings.Current.MinRestore;

        /// <summary>A opção mudou: liga a escuta na janela da frente ou a solta e devolve a transição do Windows a todas.</summary>
        public void Refresh()
        {
            if (!On)
            {
                PararDeEscutar();
                foreach (var h in _hidden.Keys.ToList()) Mostrar(h);
                foreach (var h in _off.ToList()) Transicao(h, true);
                _off.Clear(); _snaps.Clear(); _where.Clear();
                return;
            }
            Escutar();
            var fg = GetForegroundWindow();
            _fg = fg;
            if (Elegivel(fg)) { Lembrar(fg); Desligar(fg); }
            SeguirLugar(fg);
        }

        void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero) return;
            try
            {
                switch (ev)
                {
                    case EVENT_OBJECT_LOCATIONCHANGE:
                        if (hwnd == _fg && On) Lembrar(hwnd);
                        break;
                    case EVENT_SYSTEM_MOVESIZEEND:
                        if (On) Lembrar(hwnd);
                        break;
                    case EVENT_SYSTEM_FOREGROUND:
                        _fg = hwnd;
                        if (On && Elegivel(hwnd)) { Lembrar(hwnd); Desligar(hwnd); }
                        SeguirLugar(hwnd);
                        break;
                    case EVENT_OBJECT_DESTROY:
                        if (hwnd == _fg) SeguirLugar(IntPtr.Zero);
                        _off.Remove(hwnd); _where.Remove(hwnd); _snaps.Remove(hwnd); _hidden.Remove(hwnd);
                        break;
                    case EVENT_SYSTEM_MINIMIZESTART:
                        Minimizou(hwnd);
                        break;
                    case EVENT_SYSTEM_MINIMIZEEND:
                        Restaurou(hwnd);
                        break;
                }
            }
            catch (Exception ex) { Shell.Log("minimizar: " + ex.Message); }
        }

        static bool Elegivel(IntPtr h)
        {
            if (h == IntPtr.Zero || !IsWindowVisible(h) || GetAncestor(h, 2 /*GA_ROOT*/) != h) return false;
            long st = GetWindowLongPtr(h, -16).ToInt64(), ex = GetWindowLongPtr(h, -20).ToInt64();
            if ((ex & 0x80 /*WS_EX_TOOLWINDOW*/) != 0) return false;
            if ((st & 0x20000 /*WS_MINIMIZEBOX*/) == 0) return false;
            if (GetWindow(h, 4 /*GW_OWNER*/) != IntPtr.Zero && (ex & 0x40000 /*WS_EX_APPWINDOW*/) == 0) return false;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false;
            var cls = ClassOf(h);
            return cls is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow");
        }

        void Lembrar(IntPtr h)
        {
            if (IsIconic(h) || !IsWindowVisible(h) || !GetWindowRect(h, out var wr)) return;
            var fr = Moldura(h, wr);
            if (fr.W < 40 || fr.H < 40) return;
            _where[h] = new Lugar { Frame = fr, Win = wr, Max = IsZoomed(h) };
        }

        static RECT Moldura(IntPtr h, RECT fallback) =>
            DwmGetWindowAttribute(h, 9 /*DWMWA_EXTENDED_FRAME_BOUNDS*/, out RECT r, Marshal.SizeOf<RECT>()) == 0 && r.W > 0 && r.H > 0 ? r : fallback;

        void Desligar(IntPtr h)
        {
            if (_off.Contains(h)) return;
            if (Transicao(h, false)) _off.Add(h);
        }

        static bool Transicao(IntPtr h, bool on)
        {
            int v = on ? 0 : 1;
            return DwmSetWindowAttribute(h, 3 /*DWMWA_TRANSITIONS_FORCEDISABLED*/, ref v, 4) == 0;
        }

        // ---------------- minimizar ----------------

        async void Minimizou(IntPtr h)
        {
            if (!On || !_off.Contains(h) || !_where.TryGetValue(h, out var pl)) return;
            if (DateTime.UtcNow - _lastMin < TimeSpan.FromMilliseconds(150)) return; // várias de uma vez (Win+M): só a primeira
            _lastMin = DateTime.UtcNow;
            string preset = Settings.Current.MinPreset;
            var mon = MonitorAt(new POINT((pl.Frame.L + pl.Frame.R) / 2, (pl.Frame.T + pl.Frame.B) / 2));
            if (!Settings.Current.Fullscreen && pl.Frame.L <= mon.Full.L && pl.Frame.T <= mon.Full.T && pl.Frame.R >= mon.Full.R && pl.Frame.B >= mon.Full.B && !pl.Max) return;
            var icon = BotaoDaBarra.Procurar(h, mon);
            // a miniatura do DWM aparece no lugar da janela (fica igual a ela) e é fotografada dali
            var host = Captura.Segurar(h, pl);
            BitmapSource img = host?.Imagem;
            if (img == null) { host?.Dispose(); return; }
            if (preset != Minimizar.Tecido) Guardar(h, img);
            RECT? ir = null;
            try { var done = await Task.WhenAny(icon, Task.Delay(180)); if (done == icon) ir = icon.Result; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Tocar(mon, img, pl.Frame, ir, preset, false, host.Dispose, () =>
            {
                // a pinça de tecido não tem volta: o Windows restaura do jeito dele
                if (preset == Minimizar.Tecido && _off.Remove(h)) Transicao(h, true);
            });
        }

        void Guardar(IntPtr h, BitmapSource img)
        {
            _snaps[h] = img;
            while (_snaps.Count > 6) _snaps.Remove(_snaps.Keys.First(k => k != h));
        }

        // ---------------- restaurar ----------------

        async void Restaurou(IntPtr h)
        {
            _snaps.Remove(h, out var img);
            if (!On || !_off.Contains(h) || !Minimizar.TemVolta(Settings.Current.MinPreset)) return;
            if (!GetWindowRect(h, out var wr) || IsIconic(h)) return;
            var fr = Moldura(h, wr);
            if (fr.W < 40 || fr.H < 40) return;
            // some com a janela de verdade enquanto a animação a traz de volta
            bool hid = Esconder(h);
            img ??= Captura.Imprimir(h, wr, fr);
            if (img == null || !hid) { Mostrar(h); return; }
            var mon = MonitorAt(new POINT((fr.L + fr.R) / 2, (fr.T + fr.B) / 2));
            var icon = BotaoDaBarra.Procurar(h, mon);
            RECT? ir = null;
            try { var done = await Task.WhenAny(icon, Task.Delay(120)); if (done == icon) ir = icon.Result; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Tocar(mon, img, fr, ir, Settings.Current.MinPreset, true, null, () => Mostrar(h));
        }

        bool Esconder(IntPtr h)
        {
            long ex = GetWindowLongPtr(h, -20).ToInt64();
            if ((ex & 0x80000 /*WS_EX_LAYERED*/) != 0) return false; // já é em camadas: não mexemos na transparência dela
            SetWindowLongPtr(h, -20, new IntPtr(ex | 0x80000));
            if (!SetLayeredWindowAttributes(h, 0, 0, 2 /*LWA_ALPHA*/)) { SetWindowLongPtr(h, -20, new IntPtr(ex)); return false; }
            _hidden[h] = 1;
            return true;
        }

        void Mostrar(IntPtr h)
        {
            if (!_hidden.Remove(h)) return;
            try
            {
                SetLayeredWindowAttributes(h, 0, 255, 2);
                long ex = GetWindowLongPtr(h, -20).ToInt64();
                SetWindowLongPtr(h, -20, new IntPtr(ex & ~0x80000L));
                RedrawWindow(h, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0400 /*INVALIDATE|ERASE|ALLCHILDREN|FRAME*/);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        /// <summary>Toca no palco. A volta termina com a janela de verdade aparecendo um instante antes do palco sumir.</summary>
        static void Tocar(Monitor mon, BitmapSource img, RECT frame, RECT? icon, string preset, bool volta, Action shown, Action end)
        {
            Stage.Play(mon, st =>
            {
                var r = st.Dip(frame);
                Point alvo; double iconDip;
                if (icon is RECT ir && mon.Full.Contains(new POINT((ir.L + ir.R) / 2, (ir.T + ir.B) / 2)))
                {
                    alvo = st.Dip(new POINT((ir.L + ir.R) / 2, (ir.T + ir.B) / 2));
                    iconDip = Math.Max(16, Math.Min(ir.W, ir.H) * 0.55 / st.Scale);
                }
                else { alvo = st.Dip(Taskbar.Target(mon)); iconDip = 24; }
                var inner = Minimizar.Montar(st, img, r, alvo, iconDip, preset, volta, (int)(frame.L * 31 + frame.T));
                if (!volta) return inner;
                bool over = false; double tEnd = 0;
                return t =>
                {
                    if (!over)
                    {
                        if (inner(t)) return true;
                        over = true; tEnd = t;
                        var e = end; end = null; e?.Invoke();
                        return true;
                    }
                    return t - tEnd < 0.05;
                };
            }, shown, () => end?.Invoke());
        }

        // ---------------- prévia ----------------

        /// <summary>Uma janela de mentira no meio da tela minimiza para a barra e, se o efeito tiver volta, restaura.</summary>
        public static void Previa(string preset)
        {
            var at = Native.Cursor();
            var mon = MonitorAt(at);
            Taskbar.Refresh();
            Stage.Play(mon, st =>
            {
                var work = st.Dip(mon.Work);
                double w = Math.Min(640, work.Width * 0.5), h = Math.Min(400, work.Height * 0.5);
                var r = new Rect(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2 - 20, w, h);
                var img = Falsa(w, h, st.Scale);
                var still = new System.Windows.Controls.Image { Source = img, Width = w, Height = h };
                System.Windows.Controls.Canvas.SetLeft(still, r.X); System.Windows.Controls.Canvas.SetTop(still, r.Y);
                st.Layer.Children.Add(still);
                var alvo = st.Dip(Taskbar.Target(mon));
                var ida = Minimizar.Montar(st, img, r, alvo, 24, preset, false);
                var mIda = st.Layer.Children[st.Layer.Children.Count - 1];
                mIda.Visibility = Visibility.Hidden;
                Func<double, bool> volta = null; UIElement mVolta = null;
                bool comVolta = Minimizar.TemVolta(preset);
                if (comVolta)
                {
                    volta = Minimizar.Montar(st, img, r, alvo, 24, preset, true);
                    mVolta = st.Layer.Children[st.Layer.Children.Count - 1];
                    mVolta.Visibility = Visibility.Hidden;
                }
                double t0 = 0.45, d1 = Minimizar.Duracao(preset, false), pausa = 0.5, d2 = Minimizar.Duracao(preset, true);
                double t1 = t0 + d1 + pausa, t2 = t1 + d2;
                return t =>
                {
                    if (t < t0) { still.Opacity = Math.Min(1, t / 0.15); return true; }
                    if (t < t0 + d1) { still.Visibility = Visibility.Hidden; mIda.Visibility = Visibility.Visible; ida(t - t0); return true; }
                    mIda.Visibility = Visibility.Hidden;
                    if (!comVolta) return t < t0 + d1 + 0.1;
                    if (t < t1) return true;
                    if (t < t2) { mVolta.Visibility = Visibility.Visible; volta(t - t1); return true; }
                    mVolta.Visibility = Visibility.Hidden;
                    still.Visibility = Visibility.Visible;
                    still.Opacity = 1 - Math.Clamp((t - t2 - 0.35) / 0.15, 0, 1);
                    return t < t2 + 0.5;
                };
            });
        }

        /// <summary>Uma janela escura no estilo do Windows 11, desenhada na hora.</summary>
        static BitmapSource Falsa(double w, double h, double scale)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var bg = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
                dc.DrawRoundedRectangle(bg, new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1), new Rect(0.5, 0.5, w - 1, h - 1), 8, 8);
                var ui = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                var icons = new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                var fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6));
                double ppd = scale;
                dc.DrawText(new FormattedText("Prévia", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, ui, 12, fg, ppd), new Point(16, 10));
                double x = w - 46 * 3;
                foreach (var g in new[] { "\uE921", "\uE922", "\uE8BB" })
                {
                    dc.DrawText(new FormattedText(g, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, icons, 10, fg, ppd), new Point(x + 18, 11));
                    x += 46;
                }
                var card = new SolidColorBrush(Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF));
                var line = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
                var acc = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
                dc.DrawRoundedRectangle(card, null, new Rect(16, 44, w * 0.28, h - 60), 6, 6);
                for (int i = 0; i < 5; i++) dc.DrawRoundedRectangle(i == 0 ? acc : line, null, new Rect(28, 60 + i * 26, w * 0.28 - 24 - (i % 2) * 20, 8), 4, 4);
                double cx = 16 + w * 0.28 + 12, cw = w - cx - 16;
                dc.DrawRoundedRectangle(card, null, new Rect(cx, 44, cw, (h - 60) * 0.45), 6, 6);
                dc.DrawRoundedRectangle(card, null, new Rect(cx, 44 + (h - 60) * 0.45 + 12, (cw - 12) / 2, (h - 60) * 0.55 - 12), 6, 6);
                dc.DrawRoundedRectangle(card, null, new Rect(cx + (cw - 12) / 2 + 12, 44 + (h - 60) * 0.45 + 12, (cw - 12) / 2, (h - 60) * 0.55 - 12), 6, 6);
                for (int i = 0; i < 3; i++) dc.DrawRoundedRectangle(line, null, new Rect(cx + 14, 62 + i * 22, cw * (0.7 - i * 0.15), 8), 4, 4);
            }
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        public void Dispose()
        {
            PararDeEscutar();
            foreach (var h in _hidden.Keys.ToList()) Mostrar(h);
            foreach (var h in _off) Transicao(h, true);
            _off.Clear(); _snaps.Clear(); _where.Clear();
            if (Current == this) Current = null;
        }

        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr rgn, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT value, int size);
    }

    /// <summary>Onde a janela fica: a parte visível (sem as bordas invisíveis) e o retângulo inteiro.</summary>
    struct Lugar { public RECT Frame, Win; public bool Max; }

    /// <summary>A imagem de uma janela: pela miniatura do DWM (vale para a janela já minimizada) ou pelo PrintWindow.</summary>
    sealed class Captura : IDisposable
    {
        HwndSource _host;
        IntPtr _thumb;
        public BitmapSource Imagem { get; private set; }

        /// <summary>
        /// Mostra a miniatura da janela exatamente onde ela estava (por cima de tudo, sem foco e sem clique) e fotografa
        /// a tela ali. A miniatura fica até a animação aparecer, para não piscar o fundo no meio.
        /// </summary>
        public static Captura Segurar(IntPtr src, Lugar pl)
        {
            var f = new Captura();
            try
            {
                var fr = pl.Frame;
                var p = new HwndSourceParameters("UtiloMinimizar")
                {
                    WindowStyle = unchecked((int)0x80000000) /*WS_POPUP*/,
                    ExtendedWindowStyle = 0x80 | 0x08000000 | 0x20 | 0x8 /*TOOLWINDOW|NOACTIVATE|TRANSPARENT|TOPMOST*/,
                    PositionX = fr.L, PositionY = fr.T, Width = fr.W, Height = fr.H,
                };
                f._host = new HwndSource(p);
                var hh = f._host.Handle;
                if (DwmRegisterThumbnail(hh, src, out f._thumb) != 0) { f.Dispose(); return null; }
                // só a parte visível da janela (sem as bordas invisíveis de redimensionar)
                int l = fr.L - pl.Win.L, t = fr.T - pl.Win.T;
                var props = new DWM_THUMBNAIL_PROPERTIES
                {
                    dwFlags = 0x1 | 0x2 | 0x4 | 0x8 | 0x10 /*DEST|SOURCE|OPACITY|VISIBLE|CLIENTONLY*/,
                    rcDestination = new RECT(0, 0, fr.W, fr.H),
                    rcSource = new RECT(l, t, l + fr.W, t + fr.H),
                    opacity = 255, fVisible = true, fSourceClientAreaOnly = false,
                };
                DwmUpdateThumbnailProperties(f._thumb, ref props);
                SetWindowPos(hh, new IntPtr(-1), fr.L, fr.T, fr.W, fr.H, 0x0010 | 0x0040 /*NOACTIVATE|SHOWWINDOW*/);
                DwmFlush(); DwmFlush();
                f.Imagem = Tela(fr, !pl.Max);
                return f;
            }
            catch (Exception ex) { Shell.Log("minimizar (foto): " + ex.Message); f.Dispose(); return null; }
        }

        /// <summary>A janela já aberta, desenhada por ela mesma (para a volta quando não guardamos a imagem).</summary>
        public static BitmapSource Imprimir(IntPtr h, RECT wr, RECT fr)
        {
            IntPtr screen = IntPtr.Zero, dc = IntPtr.Zero, bmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                screen = GetDC(IntPtr.Zero);
                dc = CreateCompatibleDC(screen);
                bmp = CreateCompatibleBitmap(screen, wr.W, wr.H);
                old = SelectObject(dc, bmp);
                if (!PrintWindow(h, dc, 2 /*PW_RENDERFULLCONTENT*/)) return null;
                SelectObject(dc, old); old = IntPtr.Zero;
                var full = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, new Int32Rect(fr.L - wr.L, fr.T - wr.T, Math.Min(fr.W, wr.W - (fr.L - wr.L)), Math.Min(fr.H, wr.H - (fr.T - wr.T))), BitmapSizeOptions.FromEmptyOptions());
                return Ajustar(full, true);
            }
            catch (Exception ex) { Shell.Log("minimizar (imprimir): " + ex.Message); return null; }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(dc, old);
                if (bmp != IntPtr.Zero) DeleteObject(bmp);
                if (dc != IntPtr.Zero) DeleteDC(dc);
                if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen);
            }
        }

        static BitmapSource Tela(RECT r, bool round)
        {
            IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, r.W, r.H);
            var old = SelectObject(dc, bmp);
            try
            {
                BitBlt(dc, 0, 0, r.W, r.H, screen, r.L, r.T, 0x00CC0020 | 0x40000000 /*SRCCOPY|CAPTUREBLT*/);
                SelectObject(dc, old); old = IntPtr.Zero;
                var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                return Ajustar(src, round);
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(dc, old);
                DeleteObject(bmp); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen);
            }
        }

        /// <summary>Reduz janelas muito grandes e apaga os cantos fora do arredondado do Windows 11.</summary>
        static BitmapSource Ajustar(BitmapSource src, bool round)
        {
            BitmapSource b = src;
            double k = Math.Min(1, 1600.0 / Math.Max(src.PixelWidth, src.PixelHeight));
            if (k < 0.999) b = new TransformedBitmap(src, new ScaleTransform(k, k));
            var wb = new WriteableBitmap(new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0));
            int w = wb.PixelWidth, h = wb.PixelHeight;
            var px = new int[w * h];
            wb.CopyPixels(px, w * 4, 0);
            for (int i = 0; i < px.Length; i++) px[i] |= unchecked((int)0xFF000000);
            if (round)
            {
                int rad = (int)Math.Round(8 * k * Math.Max(1, src.PixelWidth / Math.Max(1.0, src.Width)));
                rad = Math.Max(4, Math.Min(rad, Math.Min(w, h) / 4));
                for (int y = 0; y < rad; y++)
                    for (int x = 0; x < rad; x++)
                    {
                        double dx = rad - x - 0.5, dy = rad - y - 0.5, d = Math.Sqrt(dx * dx + dy * dy);
                        if (d <= rad - 1) continue;
                        double a = Math.Clamp(rad - d, 0, 1);
                        foreach (var (xx, yy) in new[] { (x, y), (w - 1 - x, y), (x, h - 1 - y), (w - 1 - x, h - 1 - y) })
                        {
                            int i = yy * w + xx, c = px[i];
                            byte A = (byte)(255 * a);
                            int r = (int)(((c >> 16) & 255) * a), g = (int)(((c >> 8) & 255) * a), bl = (int)((c & 255) * a);
                            px[i] = (A << 24) | (r << 16) | (g << 8) | bl;
                        }
                    }
            }
            wb.WritePixels(new Int32Rect(0, 0, w, h), px, w * 4, 0);
            wb.Freeze();
            return wb;
        }

        public void Dispose()
        {
            if (_thumb != IntPtr.Zero) { try { DwmUnregisterThumbnail(_thumb); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } _thumb = IntPtr.Zero; }
            try { _host?.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _host = null;
            Imagem = null;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DWM_THUMBNAIL_PROPERTIES
        {
            public uint dwFlags;
            public RECT rcDestination, rcSource;
            public byte opacity;
            [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
            [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
        }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES props);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    }

    /// <summary>
    /// O botão de uma janela na barra de tarefas, pela acessibilidade: no Windows 11 cada botão traz o id do app
    /// ("Appid: ...") e o nome. Comparamos com o id do app da janela, o nome do executável e a descrição dele.
    /// A lista de botões fica guardada por alguns segundos; sem achar, quem chama usa a beira da barra.
    /// </summary>
    static class BotaoDaBarra
    {
        sealed class Btn { public string Id, Name; public RECT R; }
        static List<Btn> _list;
        static IntPtr _listBar;
        static DateTime _at = DateTime.MinValue;
        static readonly object _lock = new();

        public static Task<RECT?> Procurar(IntPtr h, Monitor mon)
        {
            string aumid = AppId(h), exe = null, desc = null;
            try
            {
                GetWindowThreadProcessId(h, out uint pid);
                using var p = Process.GetProcessById((int)pid);
                exe = p.MainModule?.FileName;
                if (exe != null) desc = FileVersionInfo.GetVersionInfo(exe).FileDescription;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return Task.Run<RECT?>(() =>
            {
                try
                {
                    var list = Botoes(mon);
                    if (list == null) return null;
                    string exeName = exe != null ? Path.GetFileName(exe) : null;
                    Btn best = null; int score = 0;
                    foreach (var b in list)
                    {
                        int s = 0;
                        if (!string.IsNullOrEmpty(aumid) && b.Id.IndexOf(aumid, StringComparison.OrdinalIgnoreCase) >= 0) s = 3;
                        else if (exeName != null && b.Id.EndsWith(exeName, StringComparison.OrdinalIgnoreCase)) s = 2;
                        else if (!string.IsNullOrWhiteSpace(desc) && b.Name.StartsWith(desc.Trim(), StringComparison.OrdinalIgnoreCase)) s = 1;
                        if (s > score) { score = s; best = b; }
                    }
                    return best?.R;
                }
                catch (Exception ex) { Shell.Log("botão da barra: " + ex.Message); return null; }
            });
        }

        static List<Btn> Botoes(Monitor mon)
        {
            // a barra deste monitor (a principal ou a de outro monitor)
            IntPtr bar = IntPtr.Zero;
            var main = FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero && GetWindowRect(main, out var mr) && mon.Full.Contains(new POINT((mr.L + mr.R) / 2, (mr.T + mr.B) / 2))) bar = main;
            for (IntPtr s = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_SecondaryTrayWnd", null); bar == IntPtr.Zero && s != IntPtr.Zero; s = FindWindowEx(IntPtr.Zero, s, "Shell_SecondaryTrayWnd", null))
                if (GetWindowRect(s, out var sr) && mon.Full.Contains(new POINT((sr.L + sr.R) / 2, (sr.T + sr.B) / 2))) bar = s;
            if (bar == IntPtr.Zero) bar = main;
            if (bar == IntPtr.Zero) return null;
            lock (_lock)
                if (_list != null && _listBar == bar && DateTime.UtcNow - _at < TimeSpan.FromSeconds(4)) return _list;
            var list = new List<Btn>();
            var root = AutomationElement.FromHandle(bar);
            var all = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            foreach (AutomationElement e in all)
            {
                try
                {
                    var c = e.Current;
                    var id = c.AutomationId ?? "";
                    if (!id.StartsWith("Appid:", StringComparison.OrdinalIgnoreCase)) continue;
                    var b = c.BoundingRectangle;
                    if (b.IsEmpty || b.Width < 4) continue;
                    list.Add(new Btn { Id = id.Substring(6).Trim(), Name = c.Name ?? "", R = new RECT((int)b.Left, (int)b.Top, (int)b.Right, (int)b.Bottom) });
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            lock (_lock) { _list = list; _listBar = bar; _at = DateTime.UtcNow; }
            return list;
        }

        static string AppId(IntPtr h)
        {
            try
            {
                var iid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
                if (SHGetPropertyStoreForWindow(h, ref iid, out var store) != 0 || store == null) return null;
                try
                {
                    var key = new PROPERTYKEY { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
                    if (store.GetValue(ref key, out var pv) != 0) return null;
                    string s = pv.vt == 31 && pv.p != IntPtr.Zero ? Marshal.PtrToStringUni(pv.p) : null;
                    PropVariantClear(ref pv);
                    return s;
                }
                finally { Marshal.ReleaseComObject(store); }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            int GetCount(out uint c);
            int GetAt(uint i, out PROPERTYKEY k);
            int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
            int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            int Commit();
        }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p; public IntPtr p2; }
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT pv);
    }
}
