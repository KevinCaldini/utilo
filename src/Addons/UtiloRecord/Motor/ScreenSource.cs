using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using SharpGen.Runtime;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Foundation.Metadata;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace Utilo.Addons.Record
{
    /// <summary>De onde vem a imagem principal. A linha de desenho pergunta a cada quadro; nada aqui tem linha ou timer próprio.</summary>
    abstract class Tela : IDisposable
    {
        public Textura Imagem { get; protected set; }
        /// <summary>A janela fechou ou o monitor saiu: não volta mais.</summary>
        public bool Perdida { get; protected set; }
        /// <summary>O pedaço da imagem que interessa (a região), em frações.</summary>
        public Vector4 Pedaco { get; protected set; } = Gpu.Inteiro;
        /// <summary>Onde o pedaço está na área de trabalho, em pixels: serve para achar o cursor dentro da imagem.</summary>
        public virtual (int X, int Y, int W, int H) Lugar { get; protected set; }
        public string Metodo { get; protected init; }
        public bool CursorNaImagem { get; protected init; }
        public int W => Imagem == null ? 0 : (int)Math.Round(Imagem.W * Pedaco.Z);
        public int H => Imagem == null ? 0 : (int)Math.Round(Imagem.H * Pedaco.W);
        /// <summary>Verdadeiro: chegou uma imagem nova.</summary>
        public abstract bool Atualizar();
        public virtual void Dispose() { Imagem?.Dispose(); Imagem = null; }

        protected void Guardar(Gpu g, ID3D11Texture2D t, int w, int h)
        {
            if (Imagem == null || Imagem.W != w || Imagem.H != h) { Imagem?.Dispose(); Imagem = g.Nova(w, h); }
            var d = t.Description;
            if (d.Width == w && d.Height == h) g.Ctx.CopyResource(Imagem.Tex, t);
            else g.Ctx.CopySubresourceRegion(Imagem.Tex, 0, 0, 0, 0, t, 0, new Vortice.Mathematics.Box(0, 0, 0, (int)Math.Min(d.Width, w), (int)Math.Min(d.Height, h), 1));
        }

        /// <summary>O Windows acabou de entregar uma imagem: a prévia a desenha na hora, em vez de esperar a batida do relógio.</summary>
        public static readonly System.Threading.AutoResetEvent Nova = new(false);

        /// <summary>De quantos em quantos segundos o Windows manda uma imagem nova, no máximo. Só a prévia não precisa de todas.</summary>
        public virtual void Ritmo(double segundos) { }

        public static Tela Abrir(Gpu g, Ajustes a, Origem o)
        {
            if (o.DeTeste) return new TelaDeTeste(g, o.Tipo == "teste2");
            if (o.Tipo == "janela") return new TelaWgc(g, a, o, (IntPtr)o.Janela);
            bool dxgi = a.Metodo == "dxgi" || a.Metodo == "auto" && !TelaWgc.Serve;
            if (dxgi)
                try { return new TelaDxgi(g, o); }
                catch (Exception ex) when (TelaWgc.Serve) { Fala.Falha("DXGI não abriu, vai pelo WGC", ex); }
            try { return new TelaWgc(g, a, o, IntPtr.Zero); }
            catch (Exception ex) when (!dxgi && ex is COMException or SharpGenException or ArgumentException) { Fala.Falha("WGC não abriu, vai pelo DXGI", ex); return new TelaDxgi(g, o); }
        }

        /// <summary>A região escolhida dentro do monitor, em pixels dele e em frações.</summary>
        protected void Recortar(Origem a, RECT m)
        {
            int mw = m.R - m.L, mh = m.B - m.T;
            int x = 0, y = 0, w = mw, h = mh;
            if (a.Tipo == "regiao" && a.W >= 16 && a.H >= 16)
            {
                x = Math.Clamp(a.X - m.L, 0, mw - 16); y = Math.Clamp(a.Y - m.T, 0, mh - 16); w = Math.Clamp(a.W, 16, mw - x); h = Math.Clamp(a.H, 16, mh - y);
            }
            Lugar = (m.L + x, m.T + y, w, h); Pedaco = new((float)x / mw, (float)y / mh, (float)w / mw, (float)h / mh);
        }

        protected static bool Existe(IntPtr monitor) { var m = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() }; return GetMonitorInfo(monitor, ref m); }

        protected static (IntPtr H, MONITORINFOEX M) Monitor(Origem a)
        {
            (IntPtr, MONITORINFOEX) certo = default, principal = default;
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref RECT r, IntPtr __) =>
            {
                var m = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() };
                if (!GetMonitorInfo(h, ref m)) return true;
                if ((m.Flags & 1) != 0) principal = (h, m);
                if (a.Tipo == "regiao" ? a.X + a.W / 2 >= m.Tudo.L && a.X + a.W / 2 < m.Tudo.R && a.Y + a.H / 2 >= m.Tudo.T && a.Y + a.H / 2 < m.Tudo.B : m.Nome == a.Monitor) certo = (h, m);
                return true;
            }, IntPtr.Zero);
            return certo.Item1 != IntPtr.Zero ? certo : principal;
        }

        /// <summary>O monitor (nome) em que a fonte está: decide a placa de vídeo do motor.</summary>
        public static string MonitorDe(Origem a)
        {
            if (a.DeTeste) return null;
            if (a.Tipo != "janela") return Monitor(a).M.Nome;
            var m = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() };
            return GetMonitorInfo(MonitorFromWindow((IntPtr)a.Janela, 2), ref m) ? m.Nome : null;
        }

        /// <summary>O tamanho da tela principal: a medida da imagem quando as cenas têm fontes diferentes.</summary>
        public static (int W, int H) Principal()
        {
            var m = Monitor(new Origem()).M.Tudo; int w = m.R - m.L, h = m.B - m.T;
            return w >= 64 && h >= 64 ? (w, h) : (1920, 1080);
        }

        /// <summary>O tamanho de uma fonte sem abrir a captura dela.</summary>
        public static (int W, int H) Medida(Origem o)
        {
            if (o.DeTeste) return o.Tipo == "teste" ? (1920, 1080) : (800, 1000);
            if (o.Tipo == "regiao") return (o.W, o.H);
            var r = o.Tipo == "tela" ? Monitor(o).M.Tudo : DwmGetWindowAttribute((IntPtr)o.Janela, 9, out var j, 16) == 0 ? j : default;
            return r.R - r.L >= 64 && r.B - r.T >= 64 ? (r.R - r.L, r.B - r.T) : Principal();
        }

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX { public int Size; public RECT Tudo, Util; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Nome; }
        delegate bool MonitorProc(IntPtr h, IntPtr dc, ref RECT r, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc f, IntPtr p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFOEX m);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint programa);

        /// <summary>O programa dono da janela, ou 0 se ela não existe mais.</summary>
        protected static uint DonoDe(IntPtr janela) => GetWindowThreadProcessId(janela, out var programa) == 0 ? 0 : programa;
        [DllImport("dwmapi.dll")] protected static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int n);
    }

    /// <summary>O padrão desenhado pelo motor, para medir a gravação sem mostrar a tela de ninguém.</summary>
    sealed class TelaDeTeste : Tela
    {
        readonly Gpu _g;
        /// <param name="outra">Uma segunda, em pé e menor, para as trocas entre fontes diferentes.</param>
        public TelaDeTeste(Gpu g, bool outra) { _g = g; Metodo = "teste"; int w = outra ? 800 : 1920, h = outra ? 1000 : 1080; Imagem = g.Nova(w, h); Lugar = (0, 0, w, h); }
        public override bool Atualizar()
        {
            _g.Alvo(Imagem.Alvo, Imagem.W, Imagem.H);
            _g.Pintar("PsTeste", new Parametros { Ret = Gpu.Inteiro, Uv = Gpu.Inteiro, Tam = new(Imagem.W, Imagem.H, 1, 1), A = new((float)(Relogio.Segundos % 3600), 0, 0, 0) }, null);
            return true;
        }
    }

    /// <summary>O relógio de tudo: o contador do Windows (QPC), o mesmo que carimba o áudio.</summary>
    static class Relogio
    {
        public static readonly long Inicio = Stopwatch.GetTimestamp();
        public static readonly double PorSegundo = Stopwatch.Frequency;
        public static double Segundos => (Stopwatch.GetTimestamp() - Inicio) / PorSegundo;
        /// <summary>De um carimbo do áudio (QPC em unidades de 100 ns) para segundos deste relógio.</summary>
        public static double DoAudio(long qpc100ns) => qpc100ns / 1e7 - Inicio / PorSegundo;
    }

    /// <summary>Windows.Graphics.Capture: a captura que o próprio Windows faz, na placa, de uma tela ou de uma janela.</summary>
    sealed unsafe class TelaWgc : Tela
    {
        readonly Gpu _g;
        readonly GraphicsCaptureItem _item;
        readonly GraphicsCaptureSession _sessao;
        readonly Direct3D11CaptureFramePool _quadros;
        readonly IDirect3DDevice _disp;
        readonly IntPtr _janela, _monitor;
        readonly uint _dono;
        SizeInt32 _tam;
        volatile bool _fechou;

        public static bool Serve { get { try { return GraphicsCaptureSession.IsSupported(); } catch (Exception ex) { Fala.Falha("WGC", ex); return false; } } }

        public TelaWgc(Gpu g, Ajustes a, Origem o, IntPtr janela)
        {
            _g = g; _janela = janela; Metodo = "WGC"; CursorNaImagem = a.Cursor;
            if (janela != IntPtr.Zero || o.Tipo == "janela")
            {
                if ((_dono = DonoDe(janela)) == 0) throw new ArgumentException("a janela não existe mais");
                _item = Item(janela, true);
            }
            else { var (h, m) = Monitor(o); _monitor = h; _item = Item(h, false); Recortar(o, m.Tudo); }
            using (var x = g.Disp.QueryInterface<IDXGIDevice>())
            {
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(x.NativePointer, out var p));
                try { _disp = WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(p); } finally { Marshal.Release(p); }
            }
            _tam = _item.Size;
            _quadros = Direct3D11CaptureFramePool.CreateFreeThreaded(_disp, DirectXPixelFormat.B8G8R8A8UIntNormalized, 3, _tam);
            _sessao = _quadros.CreateCaptureSession(_item);
            const string tipo = "Windows.Graphics.Capture.GraphicsCaptureSession";
            if (ApiInformation.IsPropertyPresent(tipo, "IsCursorCaptureEnabled")) _sessao.IsCursorCaptureEnabled = a.Cursor;
            // sem a borda amarela em volta do que é gravado (Windows 11)
            if (ApiInformation.IsPropertyPresent(tipo, "IsBorderRequired")) try { _sessao.IsBorderRequired = false; } catch (Exception ex) { Fala.Falha("borda do WGC", ex); }
            _temRitmo = ApiInformation.IsPropertyPresent(tipo, "MinUpdateInterval");
            _item.Closed += Fechou; _quadros.FrameArrived += Avisar;
            _sessao.StartCapture();
        }

        void Fechou(GraphicsCaptureItem i, object o) => _fechou = true;
        static void Avisar(Direct3D11CaptureFramePool q, object o) => Nova.Set();

        // no Windows 11 24H2 a captura vem limitada a 60 por segundo e pode ser solta; sem limite nenhum, porém, num monitor de 165 Hz o Windows monta a
        // área de trabalho inteira de novo 165 vezes por segundo, e o mouse e as outras janelas sentem
        readonly bool _temRitmo; double _ritmo = -1;
        public override void Ritmo(double s)
        {
            if (!_temRitmo || Math.Abs(s - _ritmo) < 0.0005) return;
            _ritmo = s;
            try { _sessao.MinUpdateInterval = TimeSpan.FromSeconds(Math.Max(s, 0.001)); } catch (Exception ex) { Fala.Falha("intervalo do WGC", ex); }
        }

        public override (int X, int Y, int W, int H) Lugar
        {
            get => _janela == IntPtr.Zero ? base.Lugar : DwmGetWindowAttribute(_janela, 9, out var r, 16) == 0 ? (r.L, r.T, r.R - r.L, r.B - r.T) : base.Lugar;
            protected set => base.Lugar = value;
        }

        public override bool Atualizar()
        {
            // o aviso de fechada do Windows não chega num programa sem fila de mensagens como este: a janela (ou o monitor) é conferida aqui, e o
            // dono também, porque o Windows reaproveita o número de uma janela fechada
            if (_fechou || (_dono != 0 ? DonoDe(_janela) != _dono : !Existe(_monitor))) { Perdida = true; return false; }
            Direct3D11CaptureFrame novo = null;
            // a fila pode ter mais de um: só o último interessa
            while (_quadros.TryGetNextFrame() is { } q) { novo?.Dispose(); novo = q; }
            if (novo == null) return false;
            var tam = novo.ContentSize;
            using (novo)
            {
                var sup = ((WinRT.IWinRTObject)novo.Surface).NativeObject.ThisPtr;
                Guid acesso = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), textura = typeof(ID3D11Texture2D).GUID;
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(sup, in acesso, out var ac));
                IntPtr t;
                try { Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)(*(void***)ac)[3])(ac, &textura, &t)); }
                finally { Marshal.Release(ac); }
                using var tex = new ID3D11Texture2D(t);
                if (tam.Width > 0 && tam.Height > 0) Guardar(_g, tex, tam.Width, tam.Height);
            }
            if (tam.Width > 0 && tam.Height > 0 && (tam.Width != _tam.Width || tam.Height != _tam.Height))
            {
                _tam = tam;
                _quadros.Recreate(_disp, DirectXPixelFormat.B8G8R8A8UIntNormalized, 3, tam);
            }
            return true;
        }

        public override void Dispose()
        {
            _item.Closed -= Fechou; _quadros.FrameArrived -= Avisar;
            _sessao.Dispose(); _quadros.Dispose(); (_disp as IDisposable)?.Dispose();
            base.Dispose();
        }

        static GraphicsCaptureItem Item(IntPtr h, bool janela)
        {
            const string classe = "Windows.Graphics.Capture.GraphicsCaptureItem";
            Marshal.ThrowExceptionForHR(WindowsCreateString(classe, classe.Length, out var nome));
            try
            {
                Guid fab = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), item = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
                Marshal.ThrowExceptionForHR(RoGetActivationFactory(nome, in fab, out var f));
                try
                {
                    IntPtr r;
                    Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Guid*, IntPtr*, int>)(*(void***)f)[janela ? 3 : 4])(f, h, &item, &r));
                    try { return GraphicsCaptureItem.FromAbi(r); } finally { Marshal.Release(r); }
                }
                finally { Marshal.Release(f); }
            }
            finally { WindowsDeleteString(nome); }
        }

        [DllImport("d3d11.dll", ExactSpelling = true)] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr disp);
        [DllImport("combase.dll", ExactSpelling = true)] static extern int RoGetActivationFactory(IntPtr nome, in Guid iid, out IntPtr f);
        [DllImport("combase.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int n, out IntPtr h);
        [DllImport("combase.dll", ExactSpelling = true)] static extern int WindowsDeleteString(IntPtr h);
    }

    /// <summary>DXGI Desktop Duplication: a reserva para telas inteiras. O cursor não vem na imagem; quem o desenha é o compositor.</summary>
    sealed class TelaDxgi : Tela
    {
        readonly Gpu _g;
        readonly string _monitor;
        IDXGIOutputDuplication _dup;
        double _proxima, _falhando;

        public TelaDxgi(Gpu g, Origem a)
        {
            _g = g; Metodo = "DXGI";
            var (_, m) = Monitor(a); _monitor = m.Nome;
            Recortar(a, m.Tudo);
            Duplicar();
        }

        void Duplicar()
        {
            _dup?.Dispose(); _dup = null;
            using var x = _g.Disp.QueryInterface<IDXGIDevice>();
            using var ad = x.GetAdapter();
            for (uint i = 0; ad.EnumOutputs(i, out var o).Success; i++) using (o)
            {
                if (o.Description.DeviceName != _monitor) continue;
                if (o.Description.Rotation is not (ModeRotation.Identity or ModeRotation.Unspecified)) throw new NotSupportedException("tela girada");
                using var o1 = o.QueryInterface<IDXGIOutput1>();
                _dup = o1.DuplicateOutput(_g.Disp);
                return;
            }
            throw new NotSupportedException("a tela está em outra placa de vídeo");
        }

        public override bool Atualizar()
        {
            if (_dup == null)
            {
                // UAC, troca de resolução ou jogo em tela cheia: o Windows derruba a cópia e ela volta em seguida
                double agora = Relogio.Segundos;
                if (agora < _proxima) return false;
                try { Duplicar(); _falhando = 0; }
                catch (Exception ex) when (ex is SharpGenException or NotSupportedException)
                {
                    if (_falhando == 0) { _falhando = agora; Fala.Falha("DXGI", ex); }
                    _proxima = agora + 0.25; if (agora - _falhando > 10) Perdida = true;
                    return false;
                }
            }
            var r = _dup.AcquireNextFrame(0, out var info, out var rec);
            if (r.Code == Vortice.DXGI.ResultCode.WaitTimeout.Code) return false;
            if (r.Failure) { _dup.Dispose(); _dup = null; return false; }
            bool nova = info.LastPresentTime != 0 || info.LastMouseUpdateTime != 0;
            using (rec) if (info.LastPresentTime != 0 || Imagem == null) using (var t = rec.QueryInterface<ID3D11Texture2D>()) { var d = t.Description; Guardar(_g, t, (int)d.Width, (int)d.Height); }
            _dup.ReleaseFrame();
            return nova;
        }

        public override void Dispose() { _dup?.Dispose(); base.Dispose(); }
    }
}
