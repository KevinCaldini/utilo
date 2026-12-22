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
    /// Para a animação do Windows não brigar com a nossa, a janela perde a transição própria
    /// (DWMWA_TRANSITIONS_FORCEDISABLED) só para o próximo passo que for nosso: aberta, conta o minimizar; minimizada,
    /// conta o restaurar (Acertar). O acerto nunca acontece com uma animação andando, nossa ou do Windows. Ao desligar
    /// a opção ou fechar o Utilo, todas voltam ao normal.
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
        readonly Dictionary<IntPtr, Veu> _hidden = new();    // janelas que escondemos durante a volta
        IntPtr _fg;
        DateTime _lastMin = DateTime.MinValue;
        readonly Dictionary<IntPtr, Voo> _voos = new();      // animações na tela (ou se preparando), uma por janela
        readonly Dictionary<IntPtr, int> _espera = new();    // janelas com um acerto marcado (o último pedido é que vale)
        int _vez;
        bool _morto;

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

        /// <summary>A opção ou o modo mudou: liga a escuta e acerta as janelas conhecidas, ou devolve a transição do Windows a todas.</summary>
        public void Refresh()
        {
            if (!On)
            {
                PararDeEscutar();
                PararVoos();
                foreach (var h in _hidden.Keys.ToList()) Mostrar(h);
                foreach (var h in _off.ToList()) Transicao(h, true);
                _off.Clear(); _snaps.Clear(); _where.Clear(); _espera.Clear();
                return;
            }
            Escutar();
            var fg = GetForegroundWindow();
            _fg = fg;
            // com um acerto já marcado, a janela pode estar no meio da animação do Windows: ele cuida dela
            foreach (var h in _where.Keys.Append(fg).Distinct().Where(h => !_espera.ContainsKey(h)).ToList()) Acertar(h);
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
                        if (On && Elegivel(hwnd)) { Lembrar(hwnd); if (!_off.Contains(hwnd)) AcertarDepois(hwnd); }
                        SeguirLugar(hwnd);
                        break;
                    case EVENT_OBJECT_DESTROY:
                        if (hwnd == _fg) SeguirLugar(IntPtr.Zero);
                        _off.Remove(hwnd); _where.Remove(hwnd); _snaps.Remove(hwnd); _hidden.Remove(hwnd); _espera.Remove(hwnd);
                        BotaoDaBarra.Esquecer(hwnd);
                        if (_voos.Remove(hwnd, out var orfao)) { orfao.Cancelado = true; orfao.Palco?.Close(); }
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

        /// <summary>
        /// Deixa a transição do Windows desligada só se o próximo passo desta janela for animado por nós: minimizada, o
        /// próximo é restaurar; aberta, é minimizar.
        /// </summary>
        void Acertar(IntPtr h)
        {
            if (_morto || !On || _voos.ContainsKey(h) || !Elegivel(h)) return;
            _espera.Remove(h);
            Lembrar(h);
            bool nossa = IsIconic(h) ? Settings.Current.AnimaAbrir : Settings.Current.AnimaFechar;
            if (nossa) { if (!_off.Contains(h) && Transicao(h, false)) _off.Add(h); }
            else if (_off.Remove(h)) Transicao(h, true);
            if (h == _fg) SeguirLugar(h);
            // já deixa o lugar do botão guardado: na hora de animar a barra pode demorar a responder
            if (_where.TryGetValue(h, out var pl))
            {
                var mon = MonitorAt(new POINT((pl.Frame.L + pl.Frame.R) / 2, (pl.Frame.T + pl.Frame.B) / 2));
                if (BotaoDaBarra.Ultimo(h, mon) == null) _ = BotaoDaBarra.Procurar(h, mon);
            }
        }

        /// <summary>
        /// Acerta quando a animação do próprio Windows (abrir, minimizar ou restaurar, uns 250 ms) já tiver acabado:
        /// desligá-la no meio cortaria o movimento e a janela piscaria.
        /// </summary>
        async void AcertarDepois(IntPtr h)
        {
            int vez = _espera[h] = ++_vez;
            await Task.Delay(450);
            if (!_espera.TryGetValue(h, out int atual) || atual != vez) return;
            _espera.Remove(h);
            try { Acertar(h); }
            catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
        }

        static bool Transicao(IntPtr h, bool on)
        {
            int v = on ? 0 : 1;
            return DwmSetWindowAttribute(h, 3 /*DWMWA_TRANSITIONS_FORCEDISABLED*/, ref v, 4) == 0;
        }

        // ---------------- minimizar ----------------

        async void Minimizou(IntPtr h)
        {
            if (!On) return;
            if (_voos.TryGetValue(h, out var voando)) { Inverter(voando, false); return; }
            var cfg = Settings.Current;
            // a transição do Windows está ligada nesta janela: quem anima é ele
            if (!cfg.AnimaFechar || !_off.Contains(h) || !_where.TryGetValue(h, out var pl)) { AcertarDepois(h); return; }
            if (DateTime.UtcNow - _lastMin < TimeSpan.FromMilliseconds(150)) { AcertarDepois(h); return; } // várias de uma vez (Win+M): só a primeira
            _lastMin = DateTime.UtcNow;
            var mon = MonitorAt(new POINT((pl.Frame.L + pl.Frame.R) / 2, (pl.Frame.T + pl.Frame.B) / 2));
            if (!cfg.Fullscreen && TelaCheia(pl, mon)) { AcertarDepois(h); return; }
            var voo = _voos[h] = new Voo(h, false);
            Captura host = null;
            try
            {
                var icon = BotaoDaBarra.Procurar(h, mon);
                // a miniatura do DWM aparece no lugar da janela (fica igual a ela) e é fotografada dali
                host = Captura.Segurar(h, pl);
                voo.Img = host?.Imagem;
                if (voo.Img == null) { host?.Dispose(); Terminou(voo); return; }
                if (cfg.AnimaAbrir) Guardar(h, voo.Img);
                var ir = await Esperar(icon, 180) ?? BotaoDaBarra.Ultimo(h, mon);
                if (voo.Cancelado) { host.Dispose(); return; }
                Tocar(voo, mon, pl.Frame, ir, host.Dispose);
            }
            catch (Exception ex) { Shell.Log("minimizar: " + ex.Message); host?.Dispose(); Terminou(voo); }
        }

        static bool TelaCheia(Lugar pl, Monitor mon) =>
            pl.Frame.L <= mon.Full.L && pl.Frame.T <= mon.Full.T && pl.Frame.R >= mon.Full.R && pl.Frame.B >= mon.Full.B && !pl.Max;

        /// <summary>O botão da barra, se a busca acabar a tempo; sem ele vale o último lugar conhecido.</summary>
        static async Task<RECT?> Esperar(Task<RECT?> icon, int ms)
        {
            var done = await Task.WhenAny(icon, Task.Delay(ms));
            return done == icon ? await icon : null;
        }

        void Guardar(IntPtr h, BitmapSource img)
        {
            _snaps[h] = img;
            while (_snaps.Count > 6) _snaps.Remove(_snaps.Keys.First(k => k != h));
        }

        // ---------------- restaurar ----------------

        async void Restaurou(IntPtr h)
        {
            if (!On) return;
            if (_voos.TryGetValue(h, out var voando)) { Inverter(voando, true); return; }
            _snaps.Remove(h, out var img);
            var cfg = Settings.Current;
            // a transição do Windows está ligada nesta janela: quem anima é ele
            if (!cfg.AnimaAbrir || !_off.Contains(h) || IsIconic(h) || !GetWindowRect(h, out var wr)) { AcertarDepois(h); return; }
            var fr = Moldura(h, wr);
            var mon = MonitorAt(new POINT((fr.L + fr.R) / 2, (fr.T + fr.B) / 2));
            if (fr.W < 40 || fr.H < 40 || (!cfg.Fullscreen && TelaCheia(new Lugar { Frame = fr, Win = wr, Max = IsZoomed(h) }, mon))) { AcertarDepois(h); return; }
            // some com a janela de verdade enquanto a animação a traz de volta
            if (!Esconder(h)) { AcertarDepois(h); return; }
            var voo = _voos[h] = new Voo(h, true) { Img = img };
            try
            {
                var icon = BotaoDaBarra.Procurar(h, mon);
                // sem imagem guardada (quem minimizou foi o Windows): a própria janela se desenha; logo depois de voltar ela
                // pode ainda estar em branco, então tenta de novo por um instante
                for (int i = 0; voo.Img == null && i < 5; i++)
                {
                    if (i > 0) await Task.Delay(35);
                    if (voo.Cancelado) return;
                    var foto = Captura.Imprimir(h, wr, fr);
                    if (foto != null && !Captura.EmBranco(foto)) voo.Img = foto;
                }
                if (voo.Img == null) { Terminou(voo); return; }
                var ir = await Esperar(icon, 120) ?? BotaoDaBarra.Ultimo(h, mon);
                if (voo.Cancelado) return;
                Tocar(voo, mon, fr, ir, null);
            }
            catch (Exception ex) { Shell.Log("restaurar: " + ex.Message); Terminou(voo); }
        }

        /// <summary>Como a janela era antes de escondê-la. Nosso: não era em camadas, e volta a não ser.</summary>
        readonly record struct Veu(bool Nosso, uint Cor, byte Alfa, uint Modo);

        /// <summary>A janela some da vista sem deixar de valer: com 1 de 255 de opacidade ela não aparece, mas já recebe
        /// cliques e teclado, então ninguém espera a animação acabar para usar a janela.</summary>
        bool Esconder(IntPtr h)
        {
            long ex = GetWindowLongPtr(h, -20).ToInt64();
            if ((ex & 0x80000 /*WS_EX_LAYERED*/) != 0)
            {
                // já é em camadas (o Claude e outros feitos em Electron são): guarda a opacidade dela para devolver igual
                if (_hidden.ContainsKey(h)) return true;
                if (!GetLayeredWindowAttributes(h, out uint cor, out byte alfa, out uint modo)) { Shell.Log("restaurar: janela em camadas sem opacidade própria"); return false; }
                if (!SetLayeredWindowAttributes(h, cor, 1, modo | 2)) return false;
                _hidden[h] = new Veu(false, cor, (modo & 2) != 0 && alfa > 1 ? alfa : (byte)255, modo);
                return true;
            }
            SetWindowLongPtr(h, -20, new IntPtr(ex | 0x80000));
            if (!SetLayeredWindowAttributes(h, 0, 1, 2 /*LWA_ALPHA*/)) { SetWindowLongPtr(h, -20, new IntPtr(ex)); return false; }
            _hidden[h] = new Veu(true, 0, 255, 2);
            return true;
        }

        void Mostrar(IntPtr h)
        {
            if (!_hidden.Remove(h, out var veu)) return;
            try
            {
                if (!veu.Nosso) { SetLayeredWindowAttributes(h, veu.Cor, veu.Alfa, veu.Modo == 0 ? 2 : veu.Modo); return; }
                SetLayeredWindowAttributes(h, 0, 255, 2);
                long ex = GetWindowLongPtr(h, -20).ToInt64();
                SetWindowLongPtr(h, -20, new IntPtr(ex & ~0x80000L));
                RedrawWindow(h, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0400 /*INVALIDATE|ERASE|ALLCHILDREN|FRAME*/);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        // ---------------- voo ----------------

        /// <summary>
        /// Uma janela indo para o ícone da barra ou voltando dele. Pos vai de 0 (no lugar) a 1 (dentro do ícone); inverter
        /// no meio do caminho só troca o sentido, no mesmo palco, sem nada piscar.
        /// </summary>
        sealed class Voo
        {
            public readonly IntPtr H;
            public bool Volta, Cancelado;
            public double Pos;
            public BitmapSource Img;
            public Stage Palco; // só depois que a animação começou
            public Voo(IntPtr h, bool volta) { H = h; Volta = volta; Pos = volta ? 1 : 0; }
        }

        /// <summary>Toca no palco. A volta termina com a janela de verdade aparecendo um instante antes do palco sumir.</summary>
        void Tocar(Voo voo, Monitor mon, RECT frame, RECT? icon, Action shown)
        {
            var cfg = Settings.Current;
            string preset = cfg.MinPreset;
            double abrir = cfg.DurAbrir, fechar = cfg.DurFechar;
            Stage.Play(mon, st =>
            {
                if (voo.Cancelado) return null; // desistiu antes de o palco abrir
                voo.Palco = st;
                st.Prazo(abrir + fechar + 4);
                var r = st.Dip(frame);
                Point alvo; double iconDip;
                if (icon is RECT ir && mon.Full.Contains(new POINT((ir.L + ir.R) / 2, (ir.T + ir.B) / 2)))
                {
                    alvo = st.Dip(new POINT((ir.L + ir.R) / 2, (ir.T + ir.B) / 2));
                    iconDip = Math.Max(16, Math.Min(ir.W, ir.H) * 0.55 / st.Scale);
                }
                else { alvo = st.Dip(Taskbar.Perto(mon, frame)); iconDip = 24; } // sem o botão: a barra bem embaixo da janela
                var quadro = Minimizar.Montar(st, voo.Img, r, alvo, iconDip, preset, (int)(frame.L * 31 + frame.T));
                double antes = 0, chegou = -1;
                return t =>
                {
                    double dt = t - antes;
                    antes = t;
                    if (chegou >= 0)
                    {
                        if (voo.Volta) return t - chegou < 0.05;
                        chegou = -1; // minimizada de novo bem no fim da volta: segue para a barra
                    }
                    voo.Pos = Math.Clamp(voo.Pos + (voo.Volta ? -dt / abrir : dt / fechar), 0, 1);
                    quadro(voo.Pos);
                    if (!voo.Volta) return voo.Pos < 1;
                    if (voo.Pos <= 0) { chegou = t; Mostrar(voo.H); }
                    return true;
                };
            }, shown, () => Terminou(voo));
        }

        /// <summary>A janela foi restaurada (volta) ou minimizada no meio da animação: ela dá meia-volta dali mesmo.</summary>
        void Inverter(Voo voo, bool volta)
        {
            if (voo.Volta == volta) return;
            if (volta) _snaps.Remove(voo.H); // a janela está aberta: a imagem guardada não vale mais
            if (voo.Palco == null)
            {
                // ainda se preparando: não há nada na tela para inverter
                if (!volta && voo.Img != null && Settings.Current.AnimaAbrir) Guardar(voo.H, voo.Img);
                Terminou(voo);
                return;
            }
            if (volta)
            {
                if (!Esconder(voo.H)) { voo.Palco.Close(); return; }
            }
            else
            {
                Mostrar(voo.H); // já está minimizada: só devolve a opacidade
                if (Settings.Current.AnimaAbrir) Guardar(voo.H, voo.Img);
            }
            voo.Volta = volta;
            voo.Palco.Prazo(2 * Config.MinMax + 4);
        }

        /// <summary>Fim da animação, inteira ou não: a janela aparece e a transição do Windows fica certa para a próxima vez.</summary>
        void Terminou(Voo voo)
        {
            voo.Cancelado = true;
            if (!_voos.TryGetValue(voo.H, out var atual) || atual != voo) return;
            _voos.Remove(voo.H);
            Mostrar(voo.H);
            if (voo.Palco != null) Acertar(voo.H); else AcertarDepois(voo.H);
        }

        void PararVoos()
        {
            foreach (var v in _voos.Values.ToList()) { v.Cancelado = true; v.Palco?.Close(); Terminou(v); }
        }

        public void Dispose()
        {
            _morto = true;
            PararDeEscutar();
            PararVoos();
            foreach (var h in _hidden.Keys.ToList()) Mostrar(h);
            foreach (var h in _off) Transicao(h, true);
            _off.Clear(); _snaps.Clear(); _where.Clear(); _espera.Clear();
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
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr rgn, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT value, int size);
    }

    /// <summary>Onde a janela fica: a parte visível (sem as bordas invisíveis) e o retângulo inteiro.</summary>
    struct Lugar { public RECT Frame, Win; public bool Max; }
}
