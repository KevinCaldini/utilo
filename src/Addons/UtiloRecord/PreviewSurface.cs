using System;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// A imagem ao vivo. Ela tem linha própria: enquanto a tela do Utilo monta uma aba ou abre um menu, a prévia continua andando. O motor deixa cada imagem numa textura da placa
    /// de vídeo e esta linha a mostra sem copiar nada pela memória (<see cref="PelaPlaca"/>); sem placa, copia (<see cref="PelaMemoria"/>). Aparece um ponto da imagem por ponto da
    /// tela, sem esticar.
    /// </summary>
    sealed class Superficie : FrameworkElement
    {
        readonly ContainerVisual _lugar = new(); readonly MatrixTransform _onde = new();
        HostVisual _casa; Trabalho _t; (int W, int H) _tamanho; Matrix _posta;

        public Superficie() { _lugar.Transform = _onde; AddVisualChild(_lugar); IsHitTestVisible = false; }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int i) => _lugar;
        protected override Size ArrangeOverride(Size s) { Encaixar(s, _tamanho); return s; }

        /// <summary>Começa a mostrar o que este motor entrega. "Recusou" chega na linha da interface: a placa não abriu as texturas e a imagem tem de vir pela memória.</summary>
        public void Abrir(string mural, Action recusou)
        {
            if (_t?.Nome == mural) return;
            Fechar(); _casa = new HostVisual(); _lugar.Children.Add(_casa); _t = new Trabalho(mural, _casa, Dispatcher, recusou);
        }

        /// <summary>A janela sumiu ou o motor fechou: a linha acaba, e com ela as texturas e a memória.</summary>
        public void Fechar()
        {
            if (_t == null) return;
            _t.Acabar(); _t = null; _lugar.Children.Clear(); _casa = null; _tamanho = default;
        }

        /// <summary>Quantas imagens por segundo apareceram de verdade.</summary>
        public int Mostradas => _t?.Mostradas ?? 0;
        public bool NaPlaca => _t?.NaPlaca ?? false;

        /// <summary>
        /// A imagem é desenhada num quadrado de lado 1; aqui ele vai para o lugar certo. Se o motor já a mandou no tamanho da área, cada ponto dela cai exatamente num ponto do
        /// monitor. No meio de uma mudança de tamanho ela é esticada, até a seguinte chegar.
        /// </summary>
        public void Encaixar(Size area, (int W, int H) imagem)
        {
            _tamanho = imagem; if (area.Width < 1 || area.Height < 1) return;
            var m = new Matrix(area.Width, 0, 0, area.Height, 0, 0);
            if (imagem.W > 0 && PresentationSource.FromVisual(this)?.CompositionTarget is { RootVisual: { } raiz } alvo && IsDescendantOf(raiz))
            {
                var ate = TransformToAncestor(raiz); Point a = alvo.TransformToDevice.Transform(ate.Transform(new Point())), b = alvo.TransformToDevice.Transform(ate.Transform(new Point(area.Width, area.Height)));
                double kx = (b.X - a.X) / area.Width, ky = (b.Y - a.Y) / area.Height;
                if (kx > 0.01 && ky > 0.01 && Math.Abs(b.X - a.X - imagem.W) < 2 && Math.Abs(b.Y - a.Y - imagem.H) < 2)
                    m = new Matrix(imagem.W / kx, 0, 0, imagem.H / ky, (Math.Round(a.X + (b.X - a.X - imagem.W) / 2) - a.X) / kx, (Math.Round(a.Y + (b.Y - a.Y - imagem.H) / 2) - a.Y) / ky);
            }
            if (m == _posta) return;
            _posta = _onde.Matrix = m;
        }

        /// <summary>A linha da prévia: dorme até o motor avisar que há imagem nova.</summary>
        sealed unsafe class Trabalho
        {
            public readonly string Nome; readonly Dispatcher _tela; readonly Action _recusou; readonly HostVisual _casa; readonly Thread _linha;
            Dispatcher _d; MemoryMappedFile _m; MemoryMappedViewAccessor _v; byte* _p; EventWaitHandle _novo; RegisteredWaitHandle _espera;
            VisualTarget _alvo; DrawingVisual _raiz; Saida _s; int _vez, _avisado, _quantas; long _segundo; volatile bool _fim; bool _avisou;

            public volatile int Mostradas; public volatile bool NaPlaca;

            public Trabalho(string mural, HostVisual casa, Dispatcher tela, Action recusou)
            {
                (Nome, _casa, _tela, _recusou) = (mural, casa, tela, recusou);
                _linha = new Thread(Rodar) { Name = "Utilo Record: prévia", IsBackground = true, Priority = ThreadPriority.AboveNormal }; _linha.SetApartmentState(ApartmentState.STA); _linha.Start();
            }

            public void Acabar() { _fim = true; _d?.BeginInvokeShutdown(DispatcherPriority.Send); }

            void Rodar()
            {
                try
                {
                    _d = Dispatcher.CurrentDispatcher; if (_fim) return;
                    _d.UnhandledException += (_, e) => { Falha.Registrar(e.Exception); e.Handled = true; };
                    _m = MemoryMappedFile.CreateOrOpen(Nome, Mural.Tamanho); _v = _m.CreateViewAccessor(0, Mural.Tamanho); byte* p = null; _v.SafeMemoryMappedViewHandle.AcquirePointer(ref p); _p = p;
                    _novo = new EventWaitHandle(false, EventResetMode.AutoReset, Nome + Mural.AvisoDeQuadro);
                    _d.ShutdownStarted += (_, __) => { _espera?.Unregister(null); _s?.Dispose(); _s = null; _alvo?.Dispose(); _alvo = null; };
                    _raiz = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(_raiz, BitmapScalingMode.Linear); _alvo = new VisualTarget(_casa) { RootVisual = _raiz };
                    // vários avisos com a linha ocupada viram um: aparece sempre a imagem mais nova, nunca uma fila
                    _espera = ThreadPool.RegisterWaitForSingleObject(_novo, (_, __) => { if (Interlocked.Exchange(ref _avisado, 1) == 0) _d.BeginInvoke(DispatcherPriority.Send, Mostrar); }, null, Timeout.Infinite, false);
                    _d.BeginInvoke(DispatcherPriority.Send, Mostrar);      // o motor pode já ter deixado uma
                    if (!_fim) Dispatcher.Run();
                }
                catch (Exception ex) { Falha.Registrar(ex); }
                finally
                {
                    _espera?.Unregister(null); _s?.Dispose(); _s = null;
                    if (_p != null) { _p = null; _v.SafeMemoryMappedViewHandle.ReleasePointer(); } _v?.Dispose(); _m?.Dispose(); _novo?.Dispose();
                }
            }

            int Int(int onde) => Volatile.Read(ref *(int*)(_p + onde));
            long Num(int onde) => Volatile.Read(ref *(long*)(_p + onde));

            void Mostrar()
            {
                Interlocked.Exchange(ref _avisado, 0); if (_fim || _p == null) return;
                int vez = Int(Mural.Vez); if (vez == _vez || vez == 0) return;
                // diz qual está lendo (o motor nunca escreve nela enquanto isso) e só então confere se ainda é a mais nova
                int qual, w, h, remessa;
                while (true)
                {
                    qual = Int(Mural.Qual); Volatile.Write(ref *(int*)(_p + Mural.Lendo), qual + 1); Thread.MemoryBarrier();
                    vez = Int(Mural.Vez); w = Int(Mural.Largura); h = Int(Mural.Altura); remessa = Int(Mural.Remessa);
                    if (qual == Int(Mural.Qual) && vez == Int(Mural.Vez)) break;
                }
                try
                {
                    if (w is < 2 or > 8192 || h is < 2 or > 8192 || qual < 0 || qual >= (remessa != 0 ? Mural.NaPlaca : Mural.Imagens) || remessa == 0 && (long)w * h * 4 > Mural.UmaImagem) return;
                    if (_s == null || !_s.Serve(w, h, remessa))
                    {
                        _s?.Dispose(); _s = null;
                        if (remessa == 0) _s = new PelaMemoria(w, h);
                        else
                        {
                            var alcas = new IntPtr[Mural.NaPlaca]; for (int i = 0; i < alcas.Length; i++) alcas[i] = new IntPtr(Num(Mural.Alcas + i * 8));
                            _s = PelaPlaca.Abrir(w, h, remessa, Num(Mural.Placa), alcas); if (_s == null) { Falhou(); return; }
                        }
                        NaPlaca = remessa != 0; using var d = _raiz.RenderOpen(); d.DrawImage(_s.Imagem, new Rect(0, 0, 1, 1));
                    }
                    if (!_s.Trazer(qual, _p + Mural.Cabecalho + (long)qual * Mural.UmaImagem)) { if (_s.Perdida) { _s.Dispose(); _s = null; if (remessa != 0) Falhou(); } return; }
                    _vez = vez; _quantas++; long agora = Stopwatch.GetTimestamp(); Quadros.Atraso = (agora - Num(Mural.Quando)) * 1000.0 / Stopwatch.Frequency;
                    if (agora - _segundo >= Stopwatch.Frequency) { Mostradas = (int)Math.Round(_quantas * (double)Stopwatch.Frequency / (agora - _segundo)); _quantas = 0; _segundo = agora; _quedas = 0; }
                }
                catch (Exception ex) when (ex is COMException or InvalidOperationException or ArgumentException or OutOfMemoryException) { Falha.Registrar(ex); _s?.Dispose(); _s = null; if (remessa != 0) Falhou(); }
                finally { Volatile.Write(ref *(int*)(_p + Mural.Lendo), 0); }
            }

            int _quedas;
            /// <summary>Uma falha solta é normal (o motor trocou as texturas de tamanho neste instante): só várias seguidas dizem que esta placa não serve.</summary>
            void Falhou() { if (++_quedas < 6 || _avisou) return; _avisou = true; _tela.BeginInvoke(() => { if (!_fim) _recusou(); }); }
        }

        abstract class Saida : IDisposable
        {
            public ImageSource Imagem { get; protected set; }
            /// <summary>A placa reiniciou ou o driver trocou: tudo tem de ser aberto de novo.</summary>
            public bool Perdida { get; protected set; }
            public abstract bool Serve(int w, int h, int remessa);
            /// <summary>Mostra a imagem de número "qual". Falso: não deu agora.</summary>
            public abstract unsafe bool Trazer(int qual, byte* memoria);
            public virtual void Dispose() { }
        }

        /// <summary>Sem placa de vídeo: uma cópia por imagem. Na linha da prévia, esperar o WPF terminar a de antes não prende ninguém.</summary>
        sealed class PelaMemoria : Saida
        {
            readonly WriteableBitmap _b; readonly int _w, _h;
            public PelaMemoria(int w, int h) { (_w, _h) = (w, h); Imagem = _b = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null); }
            public override bool Serve(int w, int h, int remessa) => remessa == 0 && w == _w && h == _h;

            public override unsafe bool Trazer(int qual, byte* de)
            {
                _b.Lock();
                try
                {
                    byte* para = (byte*)_b.BackBuffer; long linha = _w * 4L, passo = _b.BackBufferStride;
                    if (passo == linha) Buffer.MemoryCopy(de, para, linha * _h, linha * _h); else for (int y = 0; y < _h; y++) Buffer.MemoryCopy(de + y * linha, para + y * passo, linha, linha);
                    _b.AddDirtyRect(new Int32Rect(0, 0, _w, _h));
                }
                finally { _b.Unlock(); }
                return true;
            }
        }

        /// <summary>
        /// As texturas do motor abertas aqui, na mesma placa. O WPF desenha com o Direct3D 9, então a imagem passa por ele: uma cópia dentro da placa para a superfície que o WPF
        /// mostra (<see cref="D3DImage"/>). A memória do PC não participa.
        /// </summary>
        sealed unsafe class PelaPlaca : Saida
        {
            const int A8R8G8B8 = 21, Alvo = 1;
            readonly D3DImage _i = new(); readonly int _w, _h, _remessa; IntPtr _d3d, _disp, _frente; readonly IntPtr[] _tex = new IntPtr[Mural.NaPlaca], _sup = new IntPtr[Mural.NaPlaca];
            int _conta;

            PelaPlaca(int w, int h, int remessa) { (_w, _h, _remessa) = (w, h, remessa); Imagem = _i; }

            /// <summary>Nulo: esta placa (ou a falta dela) não serve, e a imagem tem de vir pela memória.</summary>
            public static PelaPlaca Abrir(int w, int h, int remessa, long luid, IntPtr[] alcas)
            {
                if (!Possivel) return null;
                var p = new PelaPlaca(w, h, remessa);
                try { if (p.Ligar(luid, alcas)) return p; }
                catch (Exception ex) when (ex is COMException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or ArgumentException) { Falha.Registrar(ex); }
                p.Dispose(); return null;
            }

            /// <summary>O próprio WPF está desenhando pela placa de vídeo.</summary>
            public static bool Possivel => RenderCapability.Tier >> 16 >= 2 && RenderOptions.ProcessRenderMode == RenderMode.Default && RenderKit.Modo == RenderMode.Default;

            bool Ligar(long luid, IntPtr[] alcas)
            {
                if (Direct3DCreate9Ex(32, out _d3d) < 0) return false;
                uint qual = uint.MaxValue, n = ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Vt(_d3d, 4))(_d3d);
                for (uint i = 0; i < n && qual == uint.MaxValue; i++) { long l; if (((delegate* unmanaged[Stdcall]<IntPtr, uint, long*, int>)Vt(_d3d, 21))(_d3d, i, &l) >= 0 && l == luid) qual = i; }
                // a tela do Utilo está noutra placa que não a do motor: a textura não atravessa de uma para a outra
                if (qual == uint.MaxValue) return false;
                var par = new Apresentar { W = 1, H = 1, Quantas = 1, Troca = 1, Janela = GetDesktopWindow(), EmJanela = 1 }; IntPtr d;
                if (((delegate* unmanaged[Stdcall]<IntPtr, uint, int, IntPtr, uint, Apresentar*, IntPtr, IntPtr*, int>)Vt(_d3d, 20))(_d3d, qual, 1, par.Janela, 0x40 | 0x4 | 0x2, &par, 0, &d) < 0) return false;
                _disp = d;
                for (int i = 0; i < alcas.Length; i++) { var alca = alcas[i]; if (alca == 0 || !Textura(&alca, out _tex[i], out _sup[i])) return false; }
                if (!Textura(null, out var t, out _frente)) return false;
                Marshal.Release(t);
                _i.Lock(); try { _i.SetBackBuffer(D3DResourceType.IDirect3DSurface9, _frente); } finally { _i.Unlock(); }
                // a tela foi bloqueada, passou por um pedido de administrador ou o driver trocou: a superfície é apresentada outra vez
                _i.IsFrontBufferAvailableChanged += (_, __) => { if (_i.IsFrontBufferAvailable && _frente != 0) Perdida = true; };
                return true;
            }

            bool Textura(IntPtr* alca, out IntPtr tex, out IntPtr sup)
            {
                IntPtr t, s = 0; tex = sup = 0;
                if (((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, uint, int, int, IntPtr*, IntPtr*, int>)Vt(_disp, 23))(_disp, (uint)_w, (uint)_h, 1, Alvo, A8R8G8B8, 0, &t, alca) < 0) return false;
                tex = t; if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Vt(t, 18))(t, 0, &s) < 0) { Marshal.Release(t); tex = 0; return false; }
                sup = s; return true;
            }

            public override bool Serve(int w, int h, int remessa) => !Perdida && remessa == _remessa && w == _w && h == _h;

            public override bool Trazer(int qual, byte* memoria)
            {
                if (Perdida) return false;
                // uma vez por segundo, mais ou menos: a placa ainda responde?
                if (++_conta % 60 == 0 && ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Vt(_disp, 128))(_disp, 0) < 0) { Perdida = true; return false; }
                if (!_i.IsFrontBufferAvailable) return false;
                _i.Lock();
                try
                {
                    if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, int, int>)Vt(_disp, 34))(_disp, _sup[qual], 0, _frente, 0, 0) < 0) { Perdida = true; return false; }
                    _i.AddDirtyRect(new Int32Rect(0, 0, _w, _h));
                }
                finally { _i.Unlock(); }
                return true;
            }

            public override void Dispose()
            {
                if (_frente != 0) { _i.Lock(); try { _i.SetBackBuffer(D3DResourceType.IDirect3DSurface9, 0); } finally { _i.Unlock(); } }
                for (int i = 0; i < _tex.Length; i++) { Largar(ref _sup[i]); Largar(ref _tex[i]); }
                Largar(ref _frente); Largar(ref _disp); Largar(ref _d3d);
            }

            static void Largar(ref IntPtr p) { if (p != 0) Marshal.Release(p); p = 0; }
            static IntPtr Vt(IntPtr o, int n) => (*(IntPtr**)o)[n];

            [StructLayout(LayoutKind.Sequential)]
            struct Apresentar { public int W, H, Formato, Quantas, Amostras, Qualidade, Troca; public IntPtr Janela; public int EmJanela, Fundo, FormatoDoFundo, Marcas, Hz, Intervalo; }
            [DllImport("d3d9.dll")] static extern int Direct3DCreate9Ex(uint versao, out IntPtr d);
            [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        }

        /// <summary>O WPF desenha pela placa: vale pedir ao motor a prévia sem passar pela memória.</summary>
        public static bool PorPlaca => PelaPlaca.Possivel;

        /// <summary>Quantas vezes por segundo o monitor desta janela se atualiza (0: não se sabe).</summary>
        public int Hz()
        {
            if (PresentationSource.FromVisual(this) is not HwndSource { Handle: var j } || j == 0) return 0;
            var m = new Monitor { Tamanho = Marshal.SizeOf<Monitor>() }; if (!GetMonitorInfo(MonitorFromWindow(j, 2), ref m)) return 0;
            var d = new Modo { Tamanho = (short)Marshal.SizeOf<Modo>() }; return EnumDisplaySettings(m.Nome, -1, ref d) && d.Hz > 1 ? d.Hz : 0;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Monitor { public int Tamanho, A, B, C, D, E, F, G, H, Marcas; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Nome; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Modo
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Nome; public short Versao, Driver, Tamanho, Extra; public int Campos, X, Y, Giro, Saida; public short Cor, Duplex, Y2, TT, Juntar;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Forma; public short Dpi; public int Bits, W, H, Marcas, Hz, A, B, C, D, E, F, G, I;
        }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h, ref Monitor m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string nome, int qual, ref Modo m);
    }
}
