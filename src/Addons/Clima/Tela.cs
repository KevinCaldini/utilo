using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// A janela de um monitor: do topo do monitor até a beira de cima da barra de tarefas (ou o fim da área de
    /// trabalho, se a barra não está embaixo nesse monitor). Por isso nada passa por cima da barra: o que desce além
    /// dessa linha simplesmente some "atrás" dela.
    ///
    /// Clique e foco: a janela é em camadas (WS_EX_LAYERED com opacidade fixa) e WS_EX_TRANSPARENT, então o Windows
    /// entrega o mouse direto para o que está embaixo, em qualquer programa. O WPF tira o WS_EX_LAYERED de janelas
    /// que ele não desenha "em camadas" (era isso que fazia o efeito segurar os cliques): aqui a mensagem que muda o
    /// estilo é interceptada antes dele e o estilo volta sempre completo.
    ///
    /// Desenho: a placa de vídeo desenha direto na janela, com o fundo transparente pelo DWM (sem copiar a imagem
    /// de volta para a memória a cada quadro). Tudo em pixels reais da tela.
    /// </summary>
    sealed class Tela
    {
        const int ExFlags = 0x80 | 0x08000000 | 0x20 | 0x80000; // TOOLWINDOW|NOACTIVATE|TRANSPARENT|LAYERED
        public readonly Native.RECT Area;     // pixels da tela
        public readonly int W, H;
        public readonly IEfeito Efeito;
        public readonly IntPtr Monitor;
        readonly HwndSource _src;
        readonly Canvas _root;
        readonly Particulas _part;
        readonly Desenho _monte;
        readonly Image _chao;
        bool _ordenando;
        double _monteT = 1;
        readonly TranslateTransform _desce = new();
        public readonly IntPtr Hwnd;
        public bool Mostrando { get; private set; }

        public Tela(IntPtr monitor, Native.RECT area, double scale, string efeito, Random rnd)
        {
            Monitor = monitor;
            Area = area;
            W = Math.Max(8, area.Right - area.Left);
            H = Math.Max(8, area.Bottom - area.Top);
            Efeito = Efeitos.Registro[efeito].Criar();
            Efeito.Iniciar(W, H, scale, rnd);

            var p = new HwndSourceParameters("Utilo.Clima")
            {
                WindowStyle = unchecked((int)0x80000000) /*WS_POPUP, escondida*/, ExtendedWindowStyle = ExFlags,
                PositionX = area.Left, PositionY = area.Top, Width = W, Height = H,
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

            _part = new Particulas(Efeito);
            _monte = new Desenho { RenderTransform = _desce };
            _chao = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false, RenderTransform = _desce };
            RenderOptions.SetBitmapScalingMode(_chao, BitmapScalingMode.NearestNeighbor);
            _root = new Canvas { Width = W, Height = H, IsHitTestVisible = false, Focusable = false };
            _root.Children.Add(_part);
            _root.Children.Add(_monte);
            _root.Children.Add(_chao);
            _src.RootVisual = _root;
            // desenha em pixels reais: desfaz a escala do monitor
            var t = _src.CompositionTarget.TransformFromDevice;
            _root.RenderTransform = new MatrixTransform(t);
            Encaixar();
        }

        void Encaixar()
        {
            var c = Efeito.Chao;
            if (c == null) return;
            _chao.Width = c.PixelWidth; _chao.Height = c.PixelHeight;
            Canvas.SetTop(_chao, H - c.PixelHeight);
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
                case 0x02E0: handled = true; Clima.Refazer(); break; // WM_DPICHANGED: monta de novo (sem o WPF redimensionar)
                case 0x0046: // WM_WINDOWPOSCHANGING: sempre no lugar e no tamanho exatos
                    var wp = Marshal.PtrToStructure<Native.WINDOWPOS>(l);
                    wp.x = Area.Left; wp.y = Area.Top; wp.cx = W; wp.cy = H; wp.flags &= ~0x3u;
                    // só o próprio Clima muda a camada: nada de fora (nem o Windows) puxa a neve para a frente
                    if (!_ordenando) wp.flags |= 0x4u /*SWP_NOZORDER*/;
                    Marshal.StructureToPtr(wp, l, false);
                    break;
            }
            return IntPtr.Zero;
        }

        /// <summary>Confere que o estilo que deixa o clique passar continua lá (e põe de volta se não estiver).</summary>
        public void ConferirEstilo()
        {
            long ex = Native.GetWindowLongPtr(Hwnd, -20).ToInt64();
            if ((ex & ExFlags) == ExFlags) return;
            Native.SetWindowLongPtr(Hwnd, -20, new IntPtr(ex | ExFlags));
            Native.SetLayeredWindowAttributes(Hwnd, 0, 255, 2);
        }

        public void Mostrar()
        {
            if (Mostrando) return;
            _chao.Source = Efeito.Chao;
            _monteT = 1;
            _monte.Desenhar(Efeito.DesenharMonte); // o que já estava acumulado volta na hora
            Encaixar();
            ConferirEstilo();
            Native.ShowWindow(Hwnd, 4 /*SW_SHOWNOACTIVATE*/);
            Mostrando = true;
        }

        const uint Z = 0x0001 | 0x0002 | 0x0010 | 0x0200; // NOSIZE|NOMOVE|NOACTIVATE|NOOWNERZORDER

        /// <summary>
        /// Logo atrás da janela em foco (ela fica na frente da neve); sem janela em foco neste monitor, no alto das
        /// janelas comuns (na frente das que não estão em foco, mas sempre abaixo da barra de tarefas, que fica na
        /// faixa "sempre por cima"). Nunca fica "sempre por cima" ela mesma.
        /// </summary>
        public void Ordem(IntPtr foco)
        {
            if (!Mostrando) return;
            _ordenando = true;
            try { OrdemDe(foco); } finally { _ordenando = false; }
        }

        void OrdemDe(IntPtr foco)
        {
            if (Native.GetWindowLongPtr(Hwnd, -8) != IntPtr.Zero) Native.SetWindowLongPtr(Hwnd, -8, IntPtr.Zero);
            if ((Native.GetWindowLongPtr(Hwnd, -20).ToInt64() & 0x8 /*TOPMOST*/) != 0)
                Native.SetWindowPos(Hwnd, new IntPtr(-2) /*NOTOPMOST*/, 0, 0, 0, 0, Z);
            if (foco != IntPtr.Zero && Cruza(foco))
            {
                if (Native.GetWindow(foco, 2 /*GW_HWNDNEXT*/) != Hwnd) Native.SetWindowPos(Hwnd, foco, 0, 0, 0, 0, Z);
                return;
            }
            // já no alto da faixa comum? (acima só janelas "sempre por cima" ou nada)
            var prev = Native.GetWindow(Hwnd, 3 /*GW_HWNDPREV*/);
            while (prev != IntPtr.Zero && !Native.IsWindowVisible(prev)) prev = Native.GetWindow(prev, 3);
            if (prev == IntPtr.Zero || (Native.GetWindowLongPtr(prev, -20).ToInt64() & 0x8) != 0) return;
            Native.SetWindowPos(Hwnd, IntPtr.Zero /*HWND_TOP*/, 0, 0, 0, 0, Z);
        }

        /// <summary>
        /// Só a Área de Trabalho: logo acima das janelas da Área de Trabalho (Progman/WorkerW) e abaixo de TODAS as
        /// outras janelas, sempre. "acima": a janela visível que está imediatamente acima do fundo (calculada a cada
        /// vez, sem olhar qual janela está em foco, então menus e painéis abrindo nunca trazem a neve para a frente).
        /// </summary>
        public void Fundo(IntPtr acima)
        {
            if (!Mostrando) return;
            _ordenando = true;
            try
            {
                if (Native.GetWindowLongPtr(Hwnd, -8) != IntPtr.Zero) Native.SetWindowLongPtr(Hwnd, -8, IntPtr.Zero);
                if ((Native.GetWindowLongPtr(Hwnd, -20).ToInt64() & 0x8) != 0) Native.SetWindowPos(Hwnd, new IntPtr(-2), 0, 0, 0, 0, Z);
                bool topo = acima == IntPtr.Zero || (Native.GetWindowLongPtr(acima, -20).ToInt64() & 0x8) != 0;
                if (topo) { Native.SetWindowPos(Hwnd, IntPtr.Zero, 0, 0, 0, 0, Z); return; }
                if (Native.GetWindow(acima, 2 /*GW_HWNDNEXT*/) == Hwnd) return;
                Native.SetWindowPos(Hwnd, acima, 0, 0, 0, 0, Z);
            }
            finally { _ordenando = false; }
        }

        bool Cruza(IntPtr h)
        {
            if (!Native.GetWindowRect(h, out var r)) return false;
            return r.Left < Area.Right && r.Right > Area.Left && r.Top < Area.Bottom && r.Bottom > Area.Top;
        }

        /// <summary>Esconde e para de desenhar (a simulação fica parada onde estava).</summary>
        public void Esconder()
        {
            if (!Mostrando) return;
            Mostrando = false;
            Native.ShowWindow(Hwnd, 0 /*SW_HIDE*/);
            _part.Limpar();
            _monte.Limpar();
            _chao.Source = null;
        }

        public void Quadro(double dt)
        {
            if (!Mostrando) return;
            Efeito.Passo(dt);
            Efeito.AtualizarChao();
            // o monte é refeito só quando muda, no máximo ~30 vezes por segundo
            _monteT += dt;
            if (Efeito.MonteSujo && _monteT >= 1 / 30.0) { _monteT = 0; _monte.Desenhar(Efeito.DesenharMonte); }
            if (_desce.Y != Efeito.Queda) _desce.Y = Efeito.Queda;
            _part.Desenhar();
        }

        public void Fechar()
        {
            Esconder();
            try { _src.Dispose(); } catch { }
        }

        /// <summary>Um desenho refeito só quando pedido (o monte de neve).</summary>
        sealed class Desenho : FrameworkElement
        {
            readonly DrawingVisual _dv = new();
            public Desenho() { IsHitTestVisible = false; AddVisualChild(_dv); }
            protected override int VisualChildrenCount => 1;
            protected override Visual GetVisualChild(int i) => _dv;
            public void Desenhar(Action<DrawingContext> d) { using var dc = _dv.RenderOpen(); d(dc); }
            public void Limpar() { using var dc = _dv.RenderOpen(); }
        }

        /// <summary>As partículas: um desenho só, refeito a cada quadro (sem medir nem arrumar layout).</summary>
        sealed class Particulas : FrameworkElement
        {
            readonly DrawingVisual _dv = new();
            readonly IEfeito _ef;
            public Particulas(IEfeito ef)
            {
                _ef = ef;
                IsHitTestVisible = false;
                RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
                RenderOptions.SetBitmapScalingMode(_dv, BitmapScalingMode.HighQuality);
                AddVisualChild(_dv);
            }
            protected override int VisualChildrenCount => 1;
            protected override Visual GetVisualChild(int i) => _dv;
            public void Desenhar() { using var dc = _dv.RenderOpen(); _ef.Desenhar(dc); }
            public void Limpar() { using var dc = _dv.RenderOpen(); }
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

        public static string ClassOf(IntPtr h)
        {
            var sb = new System.Text.StringBuilder(128);
            GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }
    }
}
