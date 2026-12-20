using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// O efeito de um monitor: do topo do monitor até a beira de cima da barra de tarefas (ou o fim da área de
    /// trabalho, se a barra não está embaixo nesse monitor). Nada passa por cima da barra: o que desce além dessa
    /// linha some "atrás" dela.
    ///
    /// Duas camadas (duas janelas transparentes que deixam o clique passar), uma só simulação:
    /// - Atrás: logo abaixo da janela de trabalho (a neve em volta dela e por trás).
    /// - Frente: acima das janelas comuns, mas sempre abaixo da barra, do Iniciar, dos menus e de todos os painéis
    ///   do Utilo.
    /// Cada partícula diz em qual camada está (veja <see cref="Recorte"/>); camada sem partícula não é redesenhada.
    /// No modo "Só a Área de Trabalho" só a de trás existe, abaixo de todas as janelas.
    /// </summary>
    sealed class Tela
    {
        public readonly Native.RECT Area;     // pixels da tela
        public readonly int W, H;
        public readonly IEfeito Efeito;
        public readonly IntPtr Monitor;
        readonly Camada _atras, _frente;
        readonly Recorte _foco = new();
        readonly TranslateTransform _desce = new();
        IntPtr _ancora;
        int _monteEm = -1;   // em qual camada o acúmulo está desenhado
        double _monteT;      // tempo desde o último desenho do acúmulo (refeito no máximo ~40 vezes por segundo)
        public bool Mostrando { get; private set; }

        public IntPtr Hwnd => _atras.Hwnd;
        public bool EhNossa(IntPtr h) => h == _atras.Hwnd || h == _frente.Hwnd;

        public Tela(IntPtr monitor, Native.RECT area, double scale, string efeito, Random rnd)
        {
            Monitor = monitor;
            Area = area;
            W = Math.Max(8, area.Right - area.Left);
            H = Math.Max(8, area.Bottom - area.Top);
            Efeito = Efeitos.Registro[efeito].Criar();
            Efeito.Foco = _foco;
            Efeito.Iniciar(W, H, scale, rnd);
            _atras = new Camada(this, 0);
            _frente = new Camada(this, 1);
        }

        /// <summary>
        /// Onde fica cada camada. desktop: só a de trás, abaixo de todas as janelas ("acima" = a janela logo acima do
        /// fundo). Senão: a de trás logo abaixo da janela de trabalho; a da frente no alto das janelas comuns, logo
        /// abaixo de "teto" (o painel/menu mais baixo que precisa ficar por cima; zero: o alto da faixa comum).
        /// </summary>
        public void Ordem(bool desktop, IntPtr acima, IntPtr ancora, bool focado, IntPtr teto, IntPtr topo)
        {
            if (!Mostrando) return;
            _foco.SoFundo = desktop;
            _ancora = desktop ? IntPtr.Zero : ancora;
            _foco.Focado = focado;
            Recortar();
            if (desktop)
            {
                _frente.Esconder();
                _atras.Fundo(acima);
                return;
            }
            _frente.Mostrar();
            _frente.Topo(topo);
            if (_ancora != IntPtr.Zero && Cruza(_ancora)) _atras.Depois(_ancora);
            else _atras.Abaixo(teto);
        }

        /// <summary>O retângulo visível da janela de trabalho em pixels desta tela (sem as bordas invisíveis).</summary>
        void Recortar()
        {
            if (_ancora == IntPtr.Zero || !Native.IsWindowVisible(_ancora) || Native.IsIconic(_ancora)) { _foco.Tem = false; return; }
            Native.RECT r;
            if (Native.DwmGetWindowAttribute(_ancora, 9 /*EXTENDED_FRAME_BOUNDS*/, out r, Marshal.SizeOf<Native.RECT>()) != 0 && !Native.GetWindowRect(_ancora, out r)) { _foco.Tem = false; return; }
            _foco.Tem = r.Right > Area.Left && r.Left < Area.Right && r.Bottom > Area.Top && r.Top < Area.Bottom;
            _foco.L = r.Left - Area.Left; _foco.T = r.Top - Area.Top; _foco.R = r.Right - Area.Left; _foco.B = r.Bottom - Area.Top;
        }

        bool Cruza(IntPtr h)
        {
            if (!Native.GetWindowRect(h, out var r)) return false;
            return r.Left < Area.Right && r.Right > Area.Left && r.Top < Area.Bottom && r.Bottom > Area.Top;
        }

        public void ConferirEstilo() { _atras.ConferirEstilo(); _frente.ConferirEstilo(); }

        public void Mostrar()
        {
            if (Mostrando) return;
            Mostrando = true;
            _atras.Mostrar();
            if (!_foco.SoFundo) _frente.Mostrar();
            _monteEm = -1; // o que já estava acumulado volta na hora
        }

        /// <summary>Esconde e para de desenhar (a simulação fica parada onde estava).</summary>
        public void Esconder()
        {
            if (!Mostrando) return;
            Mostrando = false;
            _atras.Esconder();
            _frente.Esconder();
        }

        public void Quadro(double dt)
        {
            if (!Mostrando) return;
            Recortar(); // a janela de trabalho pode ter andado
            Efeito.Passo(dt);
            // o acúmulo fica na camada da frente quando a janela de trabalho não está em foco
            int em = _foco.SoFundo || (_foco.Tem && _foco.Focado) ? 0 : 1;
            if (em != _monteEm)
            {
                (em == 0 ? _frente : _atras).LimparMonte();
                _monteEm = em;
                (em == 0 ? _atras : _frente).Monte(Efeito.DesenharMonte);
            }
            else if (Efeito.MonteSujo && (_monteT += dt) >= 1 / 40.0) { _monteT = 0; (em == 0 ? _atras : _frente).Monte(Efeito.DesenharMonte); }
            if (_desce.Y != Efeito.Queda) _desce.Y = Efeito.Queda;
            _atras.Particulas(Efeito.Quantos(0));
            if (!_foco.SoFundo) _frente.Particulas(Efeito.Quantos(1));
        }

        public void Fechar()
        {
            Esconder();
            _atras.Fechar();
            _frente.Fechar();
        }

        /// <summary>Uma das duas janelas de uma tela.</summary>
        sealed class Camada
        {
            const int ExFlags = 0x80 | 0x08000000 | 0x20 | 0x80000; // TOOLWINDOW|NOACTIVATE|TRANSPARENT|LAYERED
            const uint Z = 0x0001 | 0x0002 | 0x0010 | 0x0200;       // NOSIZE|NOMOVE|NOACTIVATE|NOOWNERZORDER
            readonly Tela _t;
            readonly int _n;
            readonly HwndSource _src;
            readonly Desenho _part, _monte;
            readonly DrawingVisual _dvPart;
            public readonly IntPtr Hwnd;
            bool _ordenando, _mostrando, _vazia = true;

            public Camada(Tela t, int n)
            {
                _t = t; _n = n;
                var p = new HwndSourceParameters("Utilo.Clima")
                {
                    WindowStyle = unchecked((int)0x80000000) /*WS_POPUP, escondida*/, ExtendedWindowStyle = ExFlags,
                    PositionX = t.Area.Left, PositionY = t.Area.Top, Width = t.W, Height = t.H,
                    UsesPerPixelTransparency = false, HwndSourceHook = Hook,
                };
                _src = new HwndSource(p);
                Hwnd = _src.Handle;
                Native.SetLayeredWindowAttributes(Hwnd, 0, 255, 2 /*LWA_ALPHA*/);
                var m = new Native.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                Native.DwmExtendFrameIntoClientArea(Hwnd, ref m);
                int v = 1; Native.DwmSetWindowAttribute(Hwnd, 33 /*CORNER: não arredondar*/, ref v, 4);
                v = 1; Native.DwmSetWindowAttribute(Hwnd, 12 /*EXCLUDED_FROM_PEEK*/, ref v, 4);
                v = 1; Native.DwmSetWindowAttribute(Hwnd, 3 /*TRANSITIONS_FORCEDISABLED*/, ref v, 4);
                v = unchecked((int)0xFFFFFFFE); Native.DwmSetWindowAttribute(Hwnd, 34 /*BORDER_COLOR: nenhuma*/, ref v, 4);
                _src.CompositionTarget.BackgroundColor = Colors.Transparent;
                Native.SetProp(Hwnd, "NonRudeHWND", new IntPtr(1)); // nunca conta como "tela cheia" para a barra de tarefas

                _part = new Desenho();
                _dvPart = _part.Visual;
                // Linear (filtro bilinear da própria placa de vídeo). Com HighQuality, o WPF reduz cada imagem no
                // PROCESSADOR para cada tamanho diferente em que ela aparece; folhas virando e luzes pulsando mudam de
                // tamanho a todo quadro, então ele refazia essas reduções sem parar (era isso que travava as Folhas).
                // As imagens já são feitas perto do tamanho em que aparecem, então o bilinear fica limpo.
                RenderOptions.SetBitmapScalingMode(_part, BitmapScalingMode.Linear);
                RenderOptions.SetBitmapScalingMode(_dvPart, BitmapScalingMode.Linear);
                _monte = new Desenho { RenderTransform = t._desce };
                RenderOptions.SetBitmapScalingMode(_monte, BitmapScalingMode.Linear);
                RenderOptions.SetBitmapScalingMode(_monte.Visual, BitmapScalingMode.Linear);
                var root = new Canvas { Width = t.W, Height = t.H, IsHitTestVisible = false, Focusable = false };
                root.Children.Add(_part);
                root.Children.Add(_monte);
                _src.RootVisual = root;
                // desenha em pixels reais: desfaz a escala do monitor
                root.RenderTransform = new MatrixTransform(_src.CompositionTarget.TransformFromDevice);
            }

            IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
            {
                switch (msg)
                {
                    case 0x0084: handled = true; return new IntPtr(-1);  // WM_NCHITTEST: HTTRANSPARENT
                    case 0x0021: handled = true; return new IntPtr(3);   // WM_MOUSEACTIVATE: MA_NOACTIVATE
                    case 0x007C: // WM_STYLECHANGING: o WPF tiraria o WS_EX_LAYERED; mantém o estilo completo
                        if (w.ToInt32() == -20)
                        {
                            var ss = Marshal.PtrToStructure<Native.STYLESTRUCT>(l);
                            ss.New |= ExFlags;
                            Marshal.StructureToPtr(ss, l, false);
                            handled = true;
                        }
                        break;
                    case 0x02E0: handled = true; Clima.Refazer(); break; // WM_DPICHANGED: monta de novo
                    case 0x0046: // WM_WINDOWPOSCHANGING: sempre no lugar e no tamanho exatos
                        var wp = Marshal.PtrToStructure<Native.WINDOWPOS>(l);
                        wp.x = _t.Area.Left; wp.y = _t.Area.Top; wp.cx = _t.W; wp.cy = _t.H; wp.flags &= ~0x3u;
                        // só o próprio Clima muda a camada: nada de fora (nem o Windows) puxa a neve para a frente
                        if (!_ordenando) wp.flags |= 0x4u /*SWP_NOZORDER*/;
                        Marshal.StructureToPtr(wp, l, false);
                        break;
                }
                return IntPtr.Zero;
            }

            public void ConferirEstilo()
            {
                long ex = Native.GetWindowLongPtr(Hwnd, -20).ToInt64();
                if ((ex & ExFlags) == ExFlags) return;
                Native.SetWindowLongPtr(Hwnd, -20, new IntPtr(ex | ExFlags));
                Native.SetLayeredWindowAttributes(Hwnd, 0, 255, 2);
            }

            public void Mostrar()
            {
                if (_mostrando) return;
                _mostrando = true;
                ConferirEstilo();
                Native.ShowWindow(Hwnd, 4 /*SW_SHOWNOACTIVATE*/);
            }

            public void Esconder()
            {
                if (!_mostrando) return;
                _mostrando = false;
                Native.ShowWindow(Hwnd, 0 /*SW_HIDE*/);
                _part.Limpar(); _vazia = true;
                _monte.Limpar();
            }

            /// <summary>Redesenha as partículas desta camada (nenhuma, e já estava vazia: nem mexe).</summary>
            public void Particulas(int n)
            {
                if (!_mostrando) return;
                if (n == 0) { if (!_vazia) { _part.Limpar(); _vazia = true; } return; }
                _vazia = false;
                using var dc = _dvPart.RenderOpen();
                _t.Efeito.Desenhar(dc, _n);
            }

            public void Monte(Action<DrawingContext> d) => _monte.Desenhar(d);
            public void LimparMonte() => _monte.Limpar();

            void Tirar()
            {
                if (Native.GetWindowLongPtr(Hwnd, -8) != IntPtr.Zero) Native.SetWindowLongPtr(Hwnd, -8, IntPtr.Zero);
                if ((Native.GetWindowLongPtr(Hwnd, -20).ToInt64() & 0x8 /*TOPMOST*/) != 0)
                    Native.SetWindowPos(Hwnd, new IntPtr(-2) /*NOTOPMOST*/, 0, 0, 0, 0, Z);
            }

            static bool Topmost(IntPtr h) => (Native.GetWindowLongPtr(h, -20).ToInt64() & 0x8) != 0;

            /// <summary>Logo abaixo de "acima" (uma janela comum): nunca vira "sempre por cima".</summary>
            public void Depois(IntPtr acima)
            {
                if (!_mostrando) return;
                _ordenando = true;
                try
                {
                    Tirar();
                    if (Topmost(acima)) { Native.SetWindowPos(Hwnd, IntPtr.Zero, 0, 0, 0, 0, Z); return; }
                    if (Native.GetWindow(acima, 2 /*GW_HWNDNEXT*/) != Hwnd) Native.SetWindowPos(Hwnd, acima, 0, 0, 0, 0, Z);
                }
                finally { _ordenando = false; }
            }

            /// <summary>No alto das janelas comuns, mas logo abaixo de "teto" (painel/menu não "sempre por cima").</summary>
            public void Abaixo(IntPtr teto)
            {
                if (!_mostrando) return;
                if (teto != IntPtr.Zero && !Topmost(teto)) { Depois(teto); return; }
                _ordenando = true;
                try
                {
                    Tirar();
                    // já no alto da faixa comum? (acima só janelas "sempre por cima", a outra camada, ou nada)
                    var prev = Native.GetWindow(Hwnd, 3 /*GW_HWNDPREV*/);
                    while (prev != IntPtr.Zero && (!Native.IsWindowVisible(prev) || _t.EhNossa(prev))) prev = Native.GetWindow(prev, 3);
                    if (prev == IntPtr.Zero || Topmost(prev)) return;
                    Native.SetWindowPos(Hwnd, IntPtr.Zero /*HWND_TOP*/, 0, 0, 0, 0, Z);
                }
                finally { _ordenando = false; }
            }

            /// <summary>
            /// Na faixa "sempre por cima", logo abaixo de "depoisDe" (o último painel/menu que fica por cima; zero: no
            /// alto da faixa). Só mexe se não estiver já no lugar.
            /// </summary>
            public void Topo(IntPtr depoisDe)
            {
                if (!_mostrando) return;
                var prev = Native.GetWindow(Hwnd, 3 /*GW_HWNDPREV*/);
                while (prev != IntPtr.Zero && (!Native.IsWindowVisible(prev) || _t.EhNossa(prev))) prev = Native.GetWindow(prev, 3);
                if (Topmost(Hwnd) && prev == depoisDe) return;
                _ordenando = true;
                try
                {
                    if (Native.GetWindowLongPtr(Hwnd, -8) != IntPtr.Zero) Native.SetWindowLongPtr(Hwnd, -8, IntPtr.Zero);
                    Native.SetWindowPos(Hwnd, depoisDe != IntPtr.Zero ? depoisDe : new IntPtr(-1) /*HWND_TOPMOST*/, 0, 0, 0, 0, Z);
                }
                finally { _ordenando = false; }
            }

            /// <summary>Só a Área de Trabalho: logo acima do fundo e abaixo de TODAS as outras janelas.</summary>
            public void Fundo(IntPtr acima)
            {
                if (!_mostrando) return;
                bool topo = acima == IntPtr.Zero || Topmost(acima);
                if (topo) { Abaixo(IntPtr.Zero); return; }
                Depois(acima);
            }

            public void Fechar()
            {
                Esconder();
                try { _src.Dispose(); } catch (Exception ex) { Shell.Log("fechar camada: " + ex.Message); }
            }
        }

        /// <summary>Um desenho refeito só quando pedido (partículas a cada quadro; o acúmulo só quando muda).</summary>
        sealed class Desenho : FrameworkElement
        {
            public readonly DrawingVisual Visual = new();
            public Desenho() { IsHitTestVisible = false; AddVisualChild(Visual); }
            protected override int VisualChildrenCount => 1;
            protected override Visual GetVisualChild(int i) => Visual;
            public void Desenhar(Action<DrawingContext> d) { using var dc = Visual.RenderOpen(); d(dc); }
            public void Limpar() { using var dc = Visual.RenderOpen(); }
        }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct MARGINS { public int Left, Right, Top, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct STYLESTRUCT { public int Old, New; }
        [StructLayout(LayoutKind.Sequential)] public struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }
        public delegate bool MonitorEnumProc(IntPtr h, IntPtr dc, ref RECT r, IntPtr data);
        public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SetProp(IntPtr h, string name, IntPtr data);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFO mi);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc proc, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr h, int type, out uint x, out uint y);
        [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
        [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT v, int size);

        public static string ClassOf(IntPtr h)
        {
            var sb = new System.Text.StringBuilder(128);
            GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }
    }
}
