using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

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
        readonly Lote _lote = new();
        readonly Pintor _pintor = new();
        IntPtr _ancora;
        int _monteEm = -1;      // em qual camada o acúmulo está desenhado
        double _monteT;         // tempo desde a última reconstrução da forma do acúmulo (no máximo ~40 por segundo)
        float _quedaAntes = -1;
        volatile bool _mostrando;
        public bool Mostrando => _mostrando;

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
        /// O que o desenho lê (chamado com a trava): a janela de trabalho, se está em foco e quais camadas aparecem.
        /// desktop: só a de trás.
        /// </summary>
        public void Ordem(bool desktop, IntPtr ancora, bool focado)
        {
            if (!Mostrando) return;
            _foco.SoFundo = desktop;
            _ancora = desktop ? IntPtr.Zero : ancora;
            _foco.Focado = focado;
            Recortar();
            if (desktop) _frente.Esconder();
            else _frente.Mostrar();
        }

        /// <summary>
        /// Onde fica cada camada na pilha de janelas (sem a trava: percorre janelas e o desenho não lê nada daqui).
        /// desktop: a de trás abaixo de todas as janelas ("acima" = a janela logo acima do fundo). Senão: a de trás logo
        /// abaixo da janela de trabalho; a da frente na faixa "sempre por cima", logo abaixo de "topo" (o último
        /// painel/menu que precisa ficar por cima).
        /// </summary>
        public void Empilhar(IntPtr acima, IntPtr teto, IntPtr topo, IReadOnlyList<IntPtr> fundos)
        {
            if (!Mostrando) return;
            if (_foco.SoFundo) { _atras.Fundo(acima); return; }
            _frente.Topo(topo);
            _frente.PorCima(fundos);
            if (_ancora != IntPtr.Zero && Cruza(_ancora)) _atras.Depois(_ancora);
            else _atras.Abaixo(teto);
        }

        /// <summary>O retângulo visível da janela de trabalho em pixels desta tela (sem as bordas invisíveis).</summary>
        void Recortar()
        {
            var a = _ancora;
            if (a == IntPtr.Zero || !Native.IsWindowVisible(a) || Native.IsIconic(a)) { _foco.Tem = false; return; }
            Native.RECT r;
            if (Native.DwmGetWindowAttribute(a, 9 /*EXTENDED_FRAME_BOUNDS*/, out r, Marshal.SizeOf<Native.RECT>()) != 0 && !Native.GetWindowRect(a, out r)) { _foco.Tem = false; return; }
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
            _mostrando = true;
            _atras.Mostrar();
            if (!_foco.SoFundo) _frente.Mostrar();
            _monteEm = -1; // o que já estava acumulado volta na hora
            Motor.Acordar();
        }

        /// <summary>Esconde e para de desenhar (a simulação fica parada onde estava).</summary>
        public void Esconder()
        {
            if (!Mostrando) return;
            _mostrando = false;
            _atras.Esconder();
            _frente.Esconder();
        }

        /// <summary>Um quadro, na thread de desenho (com a trava das telas): avança e desenha as camadas que mudaram.</summary>
        public void Quadro(double dt)
        {
            if (!Mostrando) return;
            Recortar(); // a janela de trabalho pode ter andado
            Efeito.Passo(dt);
            var c = Efeito.Imagens(out string chave);
            _lote.Atlas = _pintor.Monte.Atlas = Motor.AtlasDe(chave, c);
            // o acúmulo fica na camada da frente quando a janela de trabalho não está em foco
            int em = _foco.SoFundo || (_foco.Tem && _foco.Focado) ? 0 : 1;
            bool trocou = em != _monteEm;
            bool refazer = trocou || (Efeito.MonteSujo && (_monteT += dt) >= 1 / 40.0);
            if (refazer) _monteT = 0;
            float queda = (float)Efeito.Queda;
            bool desceu = queda != _quedaAntes;
            _quedaAntes = queda;
            _monteEm = em;
            for (int n = 0; n < 2; n++)
            {
                if (n == 1 && _foco.SoFundo) break;
                var cam = n == 0 ? _atras : _frente;
                bool monte = em == n && Efeito.TemMonte;
                int qtd = Efeito.Quantos(n);
                // nada mudou nesta camada (sem partículas agora nem no quadro anterior, e o acúmulo parado): o último
                // quadro apresentado continua na tela, sem desenhar nem apresentar de novo
                bool precisa = qtd > 0 || cam.Particulas || (monte && (refazer || desceu || trocou)) || (!monte && cam.Monte);
                if (!precisa) continue;
                _pintor.Queda = queda;
                cam.Pintar(n, qtd, monte, refazer && monte);
                if (monte) refazer = false; // a forma já foi refeita para este quadro
            }
        }

        /// <summary>O conteúdo de uma camada (chamado dentro do BeginDraw dela): o acúmulo, depois as partículas.</summary>
        void Conteudo(int camada, int qtd, bool monte, bool refazer)
        {
            if (monte) Efeito.DesenharMonte(_pintor, refazer);
            if (qtd > 0) { _lote.Limpar(); Efeito.Desenhar(_lote, camada); _pintor.Sprites(_lote, false); }
        }

        /// <summary>Solta o que é da placa de vídeo (dispositivo perdido ou motor desligando).</summary>
        public void SoltarGpu() { _atras.SoltarGpu(); _frente.SoltarGpu(); Efeito.SoltarGpu(); }

        public void Fechar()
        {
            Esconder();
            _atras.Fechar();
            _frente.Fechar();
            Efeito.SoltarGpu();
        }

        /// <summary>
        /// Uma das duas janelas de uma tela: uma janela Win32 pura (sem WPF), transparente ao clique, com o desenho
        /// posto pelo DirectComposition (WS_EX_NOREDIRECTIONBITMAP) a partir de uma swapchain na placa de vídeo.
        /// </summary>
        sealed class Camada : IRitmo
        {
            const int ExFlags = 0x80 | 0x08000000 | 0x20 | 0x80000; // TOOLWINDOW|NOACTIVATE|TRANSPARENT|LAYERED
            const int NoRedirection = 0x00200000;                    // WS_EX_NOREDIRECTIONBITMAP
            const uint Z = 0x0001 | 0x0002 | 0x0010 | 0x0200;       // NOSIZE|NOMOVE|NOACTIVATE|NOOWNERZORDER
            readonly Tela _t;
            public readonly IntPtr Hwnd;
            bool _ordenando, _mostrando;
            // da placa de vídeo (recriados quando muda a geração do motor)
            Vortice.DXGI.IDXGISwapChain1 _sc;
            Vortice.Direct2D1.ID2D1Bitmap1 _alvo;
            Vortice.DirectComposition.IDCompositionTarget _ct;
            Vortice.DirectComposition.IDCompositionVisual _vis;
            IntPtr _espera;
            int _ger = -1;
            /// <summary>O último quadro apresentado tinha partículas / o acúmulo.</summary>
            public bool Particulas { get; private set; }
            public bool Pronto { get; set; }
            public bool Monte { get; private set; }

            static readonly Native.WndProc _proc = Proc;
            static readonly System.Collections.Generic.Dictionary<IntPtr, Camada> _todas = new();
            static ushort _classe;
            // um nome por carga da extensão: atualizada sem reiniciar o Utilo, a classe antiga (com o procedimento da
            // versão antiga) não é reaproveitada
            static readonly string NomeClasse = "Utilo.Clima." + Guid.NewGuid().ToString("N").Substring(0, 8);

            public Camada(Tela t, int n)
            {
                _t = t;
                if (_classe == 0)
                {
                    var wc = new Native.WNDCLASSEX { cbSize = Marshal.SizeOf<Native.WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), hInstance = Native.GetModuleHandle(null), lpszClassName = NomeClasse };
                    _classe = Native.RegisterClassEx(ref wc);
                }
                Hwnd = Native.CreateWindowEx(ExFlags | NoRedirection, NomeClasse, "", unchecked((int)0x80000000) /*WS_POPUP, escondida*/,
                    t.Area.Left, t.Area.Top, t.W, t.H, IntPtr.Zero, IntPtr.Zero, Native.GetModuleHandle(null), IntPtr.Zero);
                if (Hwnd == IntPtr.Zero) throw new InvalidOperationException("CreateWindowEx: " + Marshal.GetLastWin32Error());
                lock (_todas) _todas[Hwnd] = this;
                Native.SetLayeredWindowAttributes(Hwnd, 0, 255, 2 /*LWA_ALPHA*/);
                int v = 1; Native.DwmSetWindowAttribute(Hwnd, 33 /*CORNER: não arredondar*/, ref v, 4);
                v = 1; Native.DwmSetWindowAttribute(Hwnd, 12 /*EXCLUDED_FROM_PEEK*/, ref v, 4);
                v = 1; Native.DwmSetWindowAttribute(Hwnd, 3 /*TRANSITIONS_FORCEDISABLED*/, ref v, 4);
                v = unchecked((int)0xFFFFFFFE); Native.DwmSetWindowAttribute(Hwnd, 34 /*BORDER_COLOR: nenhuma*/, ref v, 4);
                Native.SetProp(Hwnd, "NonRudeHWND", new IntPtr(1)); // nunca conta como "tela cheia" para a barra de tarefas
            }

            static IntPtr Proc(IntPtr h, uint msg, IntPtr w, IntPtr l)
            {
                Camada c;
                lock (_todas) _todas.TryGetValue(h, out c);
                switch (msg)
                {
                    case 0x0084: return new IntPtr(-1);  // WM_NCHITTEST: HTTRANSPARENT
                    case 0x0021: return new IntPtr(3);   // WM_MOUSEACTIVATE: MA_NOACTIVATE
                    case 0x02E0: Clima.Refazer(); return IntPtr.Zero; // WM_DPICHANGED: monta de novo
                    case 0x0046: // WM_WINDOWPOSCHANGING: sempre no lugar e no tamanho exatos
                        if (c == null) break;
                        var wp = Marshal.PtrToStructure<Native.WINDOWPOS>(l);
                        wp.x = c._t.Area.Left; wp.y = c._t.Area.Top; wp.cx = c._t.W; wp.cy = c._t.H; wp.flags &= ~0x3u;
                        // só o próprio Clima muda a camada: nada de fora (nem o Windows) puxa a neve para a frente
                        if (!c._ordenando) wp.flags |= 0x4u /*SWP_NOZORDER*/;
                        Marshal.StructureToPtr(wp, l, false);
                        return IntPtr.Zero;
                }
                return Native.DefWindowProc(h, msg, w, l);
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
                Particulas = true; // ao voltar, o primeiro quadro redesenha tudo (o que ficou na tela pode ser antigo)
            }

            /// <summary>Swapchain, alvo do Direct2D e ligação com a janela (uma vez por dispositivo).</summary>
            void Preparar()
            {
                if (_ger == Motor.Geracao && _sc != null) return;
                SoltarGpu();
                var desc = new Vortice.DXGI.SwapChainDescription1
                {
                    Width = (uint)_t.W, Height = (uint)_t.H, Format = Vortice.DXGI.Format.B8G8R8A8_UNorm,
                    SampleDescription = new Vortice.DXGI.SampleDescription(1, 0), BufferUsage = Vortice.DXGI.Usage.RenderTargetOutput,
                    BufferCount = 2, Scaling = Vortice.DXGI.Scaling.Stretch, SwapEffect = Vortice.DXGI.SwapEffect.FlipSequential,
                    AlphaMode = Vortice.DXGI.AlphaMode.Premultiplied, Flags = Vortice.DXGI.SwapChainFlags.FrameLatencyWaitableObject,
                };
                _sc = Motor.Fabrica.CreateSwapChainForComposition(Motor.D3d, desc);
                using (var sc2 = _sc.QueryInterface<Vortice.DXGI.IDXGISwapChain2>())
                {
                    sc2.MaximumFrameLatency = 1;
                    _espera = sc2.FrameLatencyWaitableObject;
                }
                using (var surf = _sc.GetBuffer<Vortice.DXGI.IDXGISurface>(0))
                    _alvo = Motor.Ctx.CreateBitmapFromDxgiSurface(surf, new Vortice.Direct2D1.BitmapProperties1(
                        new Vortice.DCommon.PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96,
                        Vortice.Direct2D1.BitmapOptions.Target | Vortice.Direct2D1.BitmapOptions.CannotDraw));
                Motor.Comp.CreateTargetForHwnd(Hwnd, true, out _ct).CheckError();
                _vis = Motor.Comp.CreateVisual();
                _vis.SetContent(_sc).CheckError();
                _ct.SetRoot(_vis).CheckError();
                Motor.Comp.Commit().CheckError();
                _ger = Motor.Geracao;
                Particulas = true; // o conteúdo novo começa indefinido: o primeiro quadro limpa
            }

            /// <summary>Desenha e apresenta (sem partículas nem acúmulo: só limpa). Buffer ainda não liberado pelo compositor: pula este quadro.</summary>
            public void Pintar(int camada, int particulas, bool monte, bool refazer)
            {
                if (!_mostrando) return;
                Preparar();
                if (Pronto) Pronto = false;
                else if (_espera != IntPtr.Zero && Native.WaitForSingleObjectEx(_espera, 0, true) != 0) return;
                var ctx = Motor.Ctx;
                ctx.Target = _alvo;
                ctx.BeginDraw();
                ctx.Clear(new Vortice.Mathematics.Color4(0, 0, 0, 0));
                _t.Conteudo(camada, particulas, monte, refazer);
                var r = ctx.EndDraw();
                ctx.Target = null;
                r.CheckError();
                _sc.Present(1, Vortice.DXGI.PresentFlags.None).CheckError();
                Motor.Apresentou(this, _espera);
                Particulas = particulas > 0; Monte = monte;
            }

            public void SoltarGpu()
            {
                if (_sc == null && _ct == null) return;
                Motor.Esquecer(this);
                Pronto = false;
                try { _ct?.SetRoot(null); } catch (Exception ex) { Falha.Registrar(ex); }
                _vis?.Dispose(); _vis = null;
                _ct?.Dispose(); _ct = null;
                _alvo?.Dispose(); _alvo = null;
                if (_espera != IntPtr.Zero) { Native.CloseHandle(_espera); _espera = IntPtr.Zero; }
                _sc?.Dispose(); _sc = null;
                _ger = -1;
                Particulas = Monte = false;
            }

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

            /// <summary>Janelas de fundo que estejam na frente desta camada descem para logo abaixo dela.</summary>
            public void PorCima(IReadOnlyList<IntPtr> fundos)
            {
                if (!_mostrando || fundos.Count == 0 || !Topmost(Hwnd)) return;
                foreach (var f in fundos)
                {
                    var p = Native.GetWindow(Hwnd, 3 /*GW_HWNDPREV*/);
                    while (p != IntPtr.Zero && p != f) p = Native.GetWindow(p, 3);
                    if (p == f) Native.SetWindowPos(f, Hwnd, 0, 0, 0, 0, Z);
                }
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
                SoltarGpu();
                lock (_todas) _todas.Remove(Hwnd);
                if (!Native.DestroyWindow(Hwnd)) Shell.Log("fechar camada: " + Marshal.GetLastWin32Error());
            }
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
        public delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WNDCLASSEX
        {
            public int cbSize; public uint style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; public IntPtr hIconSm;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] public static extern uint WaitForSingleObjectEx(IntPtr h, uint ms, bool alertable);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SetProp(IntPtr h, string name, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetProp(IntPtr h, string name);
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
