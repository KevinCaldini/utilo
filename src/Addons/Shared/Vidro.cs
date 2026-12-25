using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Utilo.Addons
{
    /// <summary>
    /// O vidro dos painéis com cantos de 8 px e sombra nenhuma.
    ///
    /// O Windows não dá as três coisas na mesma janela (medido no PC do Kevin, sobre branco): o canto de 8 px do DWM traz a sombra pesada
    /// (191 na borda, até uns 60 px), o de 4 px ainda deixa a pequena, e o desfoque pedido por SetWindowCompositionAttribute ignora o recorte da
    /// janela e sobra quadrado para fora da curva. Então a janela do painel fica sem moldura (<see cref="SemMoldura"/>) e quem desfoca é outra, vazia e
    /// colada logo atrás dela, com o desfoque do compositor do Windows (HostBackdropBrush) já recortado na curva. As duas andam juntas: a de trás segue a
    /// da frente dentro do próprio aviso de mudança de lugar, na mesma passada da linha da interface.
    ///
    /// Sem transparência no Windows, na economia de bateria, sem placa de vídeo ou se algo falhar, o fundo é o sólido, com os mesmos cantos.
    /// </summary>
    public sealed class Vidro
    {
        const string Ligacao = "Utilo.Vidro";       // propriedade da janela da frente: a de trás
        readonly Window _w;
        readonly Border _fundo;
        readonly Color _veu, _solida;
        IntPtr _h, _tras;
        IntPtr _alvo, _folha, _forma;               // objetos do compositor desta janela
        Brush _posto;
        bool? _ligado;
        int _larg, _alt;

        /// <summary>
        /// Veste a janela no SourceInitialized: tira a moldura, arredonda <paramref name="superficie"/>, põe o risco de 1 px e o vidro por trás.
        /// A janela precisa ter WindowStyle.None, sem WindowChrome e sem AllowsTransparency.
        /// </summary>
        /// <param name="veu">A cor por cima do desfoque (nulo: <see cref="Tokens.Superficie"/>).</param>
        /// <param name="solida">O fundo sem vidro (nulo: <see cref="Tokens.SuperficieSolida"/>).</param>
        public static Vidro Vestir(Window w, Border superficie, Color? veu = null, Color? solida = null)
        {
            var v = new Vidro(w, superficie, veu ?? Tokens.Superficie, solida ?? Tokens.SuperficieSolida);
            v.Ligar();
            return v;
        }

        Vidro(Window w, Border fundo, Color veu, Color solida) { _w = w; _fundo = fundo; _veu = veu; _solida = solida; }

        void Ligar()
        {
            _h = new WindowInteropHelper(_w).Handle;
            HwndSource.FromHwnd(_h)?.AddHook(Gancho);
            Conferir();
        }

        /// <summary>A transparência pode ter sido ligada ou desligada desde a última vez. Chamado sozinho a cada abertura.</summary>
        public void Conferir()
        {
            bool quer = Pode();
            if (quer && _tras == IntPtr.Zero && !Criar()) quer = false;
            if (_ligado != quer)
            {
                _ligado = quer;
                var c = quer ? _veu : _solida;
                // no tema claro o Utilo converte as cores da janela uma vez, quando ela aparece; a que chega depois disso já vai convertida
                if (_posto != null && !ReferenceEquals(_fundo.Background, _posto) && ThemeKit.Light) c = ThemeKit.ToLight(c);
                _fundo.Background = _posto = Tokens.Pincel(c);
            }
            Seguir();
        }

        static bool Pode()
        {
            if (Environment.OSVersion.Version.Build < 22000 || RenderKit.Modo != RenderMode.Default) return false;
            // na economia de bateria o Windows desliga os desfoques
            if (GetSystemPowerStatus(out var e) && e.Economia == 1) return false;
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("EnableTransparency") is not int t || t != 0;
        }

        // ---------------- a janela de trás ----------------

        bool Criar()
        {
            try
            {
                var comp = Compositor();
                var eu = GetModuleHandle(null);
                var classe = new WNDCLASS { lpfnWndProc = GetProcAddress(GetModuleHandle("user32.dll"), "DefWindowProcW"), hInstance = eu, lpszClassName = "UtiloVidro" };
                RegisterClass(ref classe);      // já registrada por outra extensão: a mesma serve
                const uint NOREDIRECTIONBITMAP = 0x200000, NOACTIVATE = 0x8000000, TOOLWINDOW = 0x80, TRANSPARENT = 0x20;
                _tras = CreateWindowEx(NOREDIRECTIONBITMAP | NOACTIVATE | TOOLWINDOW | TRANSPARENT, "UtiloVidro", "", 0x80000000 /*WS_POPUP*/, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, eu, IntPtr.Zero);
                if (_tras == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                int v = 1; DwmSetWindowAttribute(_tras, 33 /*cantos: nenhum, e com eles a sombra*/, ref v, 4);
                v = 1; Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(_tras, 17 /*DWMWA_USE_HOSTBACKDROPBRUSH*/, ref v, 4));

                IntPtr interop = Com.Como(comp, "29E691FA-4567-4DCA-B319-D0F207EB6807") /*ICompositorDesktopInterop*/, visual = IntPtr.Zero, pincel = IntPtr.Zero, corte = IntPtr.Zero, c3 = IntPtr.Zero, c5 = IntPtr.Zero, c6 = IntPtr.Zero;
                try
                {
                    Marshal.ThrowExceptionForHR(Com.Metodo<Com.CriaAlvo>(interop, 3)(interop, _tras, 0, out var bruto));
                    _alvo = Com.Como(bruto, "A1BEA8BA-D726-4663-8129-6B5E7927FFA6"); Marshal.Release(bruto);        // ICompositionTarget
                    visual = Com.Pedir(comp, 22);                                                                    // ICompositor.CreateSpriteVisual
                    _folha = Com.Como(visual, "117E202D-A859-4C89-873B-C2AA566788E3");                               // IVisual
                    c3 = Com.Como(comp, "C9DD8EF0-6EB1-4E3C-A658-675D9C64D4AB"); pincel = Com.Pedir(c3, 6);          // ICompositor3.CreateHostBackdropBrush
                    var cor = Com.Como(pincel, "AB0D7608-30C0-40E9-B568-B60A6BD1FB46");                              // ICompositionBrush
                    try { Com.Por(visual, 7, cor); } finally { Marshal.Release(cor); }                               // ISpriteVisual.Brush
                    c5 = Com.Como(comp, "48EA31AD-7FCD-4076-A79C-90CC4B852C9B"); _forma = Com.Pedir(c5, 20);         // ICompositor5.CreateRoundedRectangleGeometry
                    var geo = Com.Como(_forma, "E985217C-6A17-4207-ABD8-5FD3DD612A9D");                              // ICompositionGeometry
                    c6 = Com.Como(comp, "7A38B2BD-CEC8-4EEB-830F-D8D07AEDEBC3");
                    try { corte = Com.PedirCom(c6, 7, geo); } finally { Marshal.Release(geo); }                      // ICompositor6.CreateGeometricClip
                    var clip = Com.Como(corte, "1CCD2A52-CFC7-4ACE-9983-146BB8EB6A3C");                              // ICompositionClip
                    try { Com.Por(_folha, 15, clip); } finally { Marshal.Release(clip); }                            // IVisual.Clip
                    Com.Por(_alvo, 7, _folha);                                                                       // ICompositionTarget.Root
                }
                finally { foreach (var p in new[] { interop, visual, pincel, corte, c3, c5, c6 }) if (p != IntPtr.Zero) Marshal.Release(p); }
                SetProp(_h, Ligacao, _tras);
                return true;
            }
            catch (Exception ex) { Falha.Registrar(ex); Soltar(); return false; }
        }

        void Soltar()
        {
            RemoveProp(_h, Ligacao);
            foreach (var p in new[] { _forma, _folha, _alvo }) if (p != IntPtr.Zero) Marshal.Release(p);
            _forma = _folha = _alvo = IntPtr.Zero;
            if (_tras != IntPtr.Zero) DestroyWindow(_tras);
            _tras = IntPtr.Zero; _larg = _alt = 0;
        }

        /// <summary>Mesmo lugar, mesmo tamanho, logo atrás na pilha, e na tela só quando a da frente está.</summary>
        void Seguir()
        {
            if (_tras == IntPtr.Zero) return;
            const uint NOSIZE = 1, NOMOVE = 2, NOZORDER = 4, NOACTIVATE = 0x10, SHOW = 0x40, HIDE = 0x80, NOOWNER = 0x200;
            if (_ligado != true || !IsWindowVisible(_h) || IsIconic(_h) || !GetWindowRect(_h, out var r))
            {
                if (IsWindowVisible(_tras)) SetWindowPos(_tras, IntPtr.Zero, 0, 0, 0, 0, NOSIZE | NOMOVE | NOZORDER | NOACTIVATE | HIDE);
                return;
            }
            int w = r.R - r.L, a = r.B - r.T;
            if (w != _larg || a != _alt)
            {
                _larg = w; _alt = a;
                float curva = (float)(SemMoldura.Raio * GetDpiForWindow(_h) / 96.0);
                var t = new Vector2(w, a);
                Com.PorVetor(_folha, 36, t);                         // IVisual.Size
                Com.PorVetor(_forma, 11, t);                         // ICompositionRoundedRectangleGeometry.Size
                Com.PorVetor(_forma, 7, new Vector2(curva, curva));  // .CornerRadius
            }
            bool cima = PorCima(_h);
            // a faixa das "sempre por cima" tem de ser a mesma, senão ela ficaria atrás de janelas comuns
            if (PorCima(_tras) != cima) SetWindowPos(_tras, new IntPtr(cima ? -1 : -2), 0, 0, 0, 0, NOSIZE | NOMOVE | NOACTIVATE | NOOWNER);
            uint f = NOACTIVATE | NOOWNER | SHOW;
            if (GetWindow(_h, 2 /*GW_HWNDNEXT*/) == _tras) f |= NOZORDER;
            SetWindowPos(_tras, _h, r.L, r.T, w, a, f);
        }

        IntPtr Gancho(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool tratada)
        {
            switch (msg)
            {
                case 0x0018 /*WM_SHOWWINDOW*/ when w != IntPtr.Zero: Conferir(); break;
                case 0x0047 /*WM_WINDOWPOSCHANGED*/: Seguir(); break;
                case 0x02E0 /*WM_DPICHANGED*/: _larg = 0; break;
                case 0x001A /*WM_SETTINGCHANGE*/ when IsWindowVisible(h): Conferir(); break;
                case 0x0002 /*WM_DESTROY*/: Soltar(); break;
            }
            return IntPtr.Zero;
        }

        /// <summary>A janela da frente some (cloak) ou volta: a de trás junto. Chamado por quem esconde (RenderKit, SlideAnimator).</summary>
        internal static void Esconder(IntPtr h, bool sim)
        {
            var tras = GetProp(h, Ligacao);
            if (tras == IntPtr.Zero) return;
            int v = sim ? 1 : 0;
            DwmSetWindowAttribute(tras, 13 /*DWMWA_CLOAK*/, ref v, 4);
        }

        static bool PorCima(IntPtr h) => (GetWindowLong(h, -20) & 0x8) != 0;

        // ---------------- o compositor do Windows ----------------

        const string ChaveCompositor = "Utilo.Vidro.Compositor";
        static object _fila;

        /// <summary>Um só para o processo inteiro (cada extensão tem a própria cópia desta classe), criado no primeiro painel que abre.</summary>
        static IntPtr Compositor()
        {
            if (AppDomain.CurrentDomain.GetData(ChaveCompositor) is IntPtr ja) return ja;
            // o compositor exige uma fila de tarefas do Windows na linha da interface; ela é atendida pelo próprio laço de mensagens do WPF
            int hr = CreateDispatcherQueueController(new DQOPCOES { Tamanho = Marshal.SizeOf<DQOPCOES>(), Linha = 2 /*a atual*/, Com = 0 }, out _fila);
            if (hr < 0 && hr != unchecked((int)0x8001010E /*RPC_E_WRONG_THREAD*/)) Falha.Registrar(new COMException("fila do compositor", hr));
            const string nome = "Windows.UI.Composition.Compositor";
            Marshal.ThrowExceptionForHR(WindowsCreateString(nome, nome.Length, out var s));
            try
            {
                Marshal.ThrowExceptionForHR(RoActivateInstance(s, out var bruto));
                var c = Com.Como(bruto, "B403CA50-7F8C-4E83-985F-CC45060036D8"); Marshal.Release(bruto);
                AppDomain.CurrentDomain.SetData(ChaveCompositor, c);
                return c;
            }
            finally { WindowsDeleteString(s); }
        }

        /// <summary>
        /// As poucas chamadas do WinRT usadas aqui, pela posição do método na interface (conferidas na Windows.winmd da SDK 10.0.22621). A projeção
        /// oficial levaria uma DLL de 25 MB para dentro de cada extensão.
        /// </summary>
        static class Com
        {
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int CriaAlvo(IntPtr eu, IntPtr janela, int porCima, out IntPtr alvo);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Devolve(IntPtr eu, out IntPtr valor);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DevolveCom(IntPtr eu, IntPtr com, out IntPtr valor);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Recebe(IntPtr eu, IntPtr valor);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int RecebeVetor(IntPtr eu, Vector2 valor);

            public static T Metodo<T>(IntPtr eu, int posicao) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(eu), posicao * IntPtr.Size));
            public static IntPtr Como(IntPtr eu, string iid) { var g = new Guid(iid); Marshal.ThrowExceptionForHR(Marshal.QueryInterface(eu, in g, out var p)); return p; }
            public static IntPtr Pedir(IntPtr eu, int posicao) { Marshal.ThrowExceptionForHR(Metodo<Devolve>(eu, posicao)(eu, out var p)); return p; }
            public static IntPtr PedirCom(IntPtr eu, int posicao, IntPtr com) { Marshal.ThrowExceptionForHR(Metodo<DevolveCom>(eu, posicao)(eu, com, out var p)); return p; }
            public static void Por(IntPtr eu, int posicao, IntPtr valor) => Marshal.ThrowExceptionForHR(Metodo<Recebe>(eu, posicao)(eu, valor));
            public static void PorVetor(IntPtr eu, int posicao, Vector2 valor) => Metodo<RecebeVetor>(eu, posicao)(eu, valor);
        }

        [StructLayout(LayoutKind.Sequential)] struct DQOPCOES { public int Tamanho, Linha, Com; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct ENERGIA { public byte Tomada, Bateria, Carga, Economia; public int Resta, Total; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WNDCLASS { public uint style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra; public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; }
        [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(DQOPCOES o, [MarshalAs(UnmanagedType.IUnknown)] out object fila);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int n, out IntPtr h);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
        [DllImport("combase.dll")] static extern int RoActivateInstance(IntPtr classe, out IntPtr objeto);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out ENERGIA e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string nome);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)] static extern IntPtr GetProcAddress(IntPtr m, string nome);
        [DllImport("user32.dll", EntryPoint = "RegisterClassW", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(ref WNDCLASS c);
        [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(uint ex, string classe, string nome, uint estilo, int x, int y, int w, int h, IntPtr pai, IntPtr menu, IntPtr inst, IntPtr p);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetProp(IntPtr h, string nome, IntPtr v);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h, string nome);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr h, string nome);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    }
}
