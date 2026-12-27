using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Utilo.Addons.Record
{
    /// <summary>Uma textura com as vistas dela.</summary>
    sealed class Textura : IDisposable
    {
        public ID3D11Texture2D Tex; public ID3D11ShaderResourceView Le; public ID3D11RenderTargetView Alvo; public int W, H;
        /// <summary>A alça com que outro programa abre esta mesma textura (0: não é dividida).</summary>
        public IntPtr Alca;
        public void Dispose() { Alvo?.Dispose(); Le?.Dispose(); Tex?.Dispose(); Alvo = null; Le = null; Tex = null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Parametros { public Vector4 Ret, Uv, Tam, A, B, C; }

    /// <summary>
    /// A placa de vídeo do motor: o aparelho do Direct3D 11, os programas e as peças de desenho. Só a linha de desenho usa isto; o codificador
    /// divide o mesmo aparelho, por isso a proteção entre linhas fica ligada.
    /// </summary>
    sealed unsafe class Gpu : IDisposable
    {
        public readonly ID3D11Device Disp;
        public readonly ID3D11DeviceContext Ctx;
        public readonly string Nome;
        public readonly uint Marca;
        /// <summary>O número da placa no Windows: o mesmo em todos os monitores ligados nela.</summary>
        public readonly long Luid;
        /// <summary>Todo o desenho passou para o processador: não há placa.</summary>
        public readonly bool PeloProcessador;
        readonly ID3D11VertexShader _vs;
        readonly Dictionary<string, ID3D11PixelShader> _ps = new();
        readonly ID3D11Buffer _par;
        readonly ID3D11SamplerState _suave;
        readonly ID3D11BlendState _mistura, _cheio;
        static readonly Dictionary<string, byte[]> _prontos = new();

        public const uint Nvidia = 0x10DE, Amd = 0x1002, Intel = 0x8086;

        /// <param name="monitor">A tela a gravar: vale a placa em que ela está ligada, para a imagem não ir e voltar entre duas.</param>
        public Gpu(string monitor = null)
        {
            using var fab = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            IDXGIAdapter1 escolhido = null;
            for (uint i = 0; fab.EnumAdapters1(i, out var ad).Success; i++)
            {
                bool dela = false;
                if ((ad.Description1.Flags & AdapterFlags.Software) == 0)
                    for (uint k = 0; ad.EnumOutputs(k, out var o).Success; k++) using (o)
                        if (monitor == null ? o.Description.DesktopCoordinates is { Left: 0, Top: 0 } : o.Description.DeviceName == monitor) dela = true;
                if (dela && escolhido == null) escolhido = ad; else ad.Dispose();
            }
            var niveis = new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 };
            var marcas = DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport;
            ID3D11Device d = null; ID3D11DeviceContext c = null;
            if (escolhido != null)
            {
                if (D3D11.D3D11CreateDevice(escolhido, DriverType.Unknown, marcas, niveis, out d, out c).Failure) D3D11.D3D11CreateDevice(escolhido, DriverType.Unknown, DeviceCreationFlags.BgraSupport, niveis, out d, out c);
                Nome = escolhido.Description1.Description; Marca = (uint)escolhido.Description1.VendorId; Luid = Numero(escolhido);
                escolhido.Dispose();
            }
            if (d == null && D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Hardware, DeviceCreationFlags.BgraSupport, niveis, out d, out c).Failure)
            {
                PeloProcessador = true;
                D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Warp, DeviceCreationFlags.BgraSupport, niveis, out d, out c).CheckError();
            }
            Nome ??= PeloProcessador ? "sem placa de vídeo" : "placa principal";
            Disp = d; Ctx = c;
            using (var m = Ctx.QueryInterfaceOrNull<ID3D11Multithread>()) m?.SetMultithreadProtected(true);
            using (var x = Disp.QueryInterfaceOrNull<IDXGIDevice1>()) if (x != null) x.MaximumFrameLatency = 1;

            _vs = Disp.CreateVertexShader(Compilar("Vs", "vs_5_0"));
            _par = Disp.CreateBuffer((uint)sizeof(Parametros), BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
            _suave = Disp.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp, 0, 1, ComparisonFunction.Never, 0, float.MaxValue));
            _mistura = Disp.CreateBlendState(new BlendDescription(Blend.SourceAlpha, Blend.InverseSourceAlpha, Blend.One, Blend.InverseSourceAlpha));
            _cheio = Disp.CreateBlendState(new BlendDescription(Blend.One, Blend.Zero));
            foreach (var p in Programas) Ps(p);
        }

        static long Numero(IDXGIAdapter1 a) { var l = a.Description1.Luid; return (long)l.HighPart << 32 | l.LowPart; }

        bool _naFrente;
        /// <summary>
        /// Gravando, o desenho do motor passa na frente do que não tem pressa: um jogo pesado não pode segurar a gravação. Só com a prévia ele espera a
        /// vez: na frente, roubava o tempo do próprio Windows e as janelas e o mouse engasgavam.
        /// </summary>
        public void Pressa(bool sim)
        {
            if (sim == _naFrente) return;
            _naFrente = sim;
            using var x = Disp.QueryInterfaceOrNull<IDXGIDevice1>(); if (x == null) return;
            try { x.GPUThreadPriority = sim ? 5 : 0; } catch (SharpGen.Runtime.SharpGenException ex) { Fala.Falha("prioridade da placa", ex); }
        }

        /// <summary>O número da placa em que o monitor está ligado, ou 0.</summary>
        public static long PlacaDe(string monitor)
        {
            using var fab = DXGI.CreateDXGIFactory1<IDXGIFactory1>(); long r = 0;
            for (uint i = 0; r == 0 && fab.EnumAdapters1(i, out var ad).Success; i++) using (ad)
                for (uint k = 0; ad.EnumOutputs(k, out var o).Success; k++) using (o) if (o.Description.DeviceName == monitor) r = Numero(ad);
            return r;
        }

        static readonly string[] Programas = { "PsOpaca", "PsImagem", "PsBorrar", "PsDisco", "PsBloco", "PsTroca", "PsY", "PsUV", "PsEixo" };

        /// <summary>Traduz todos os programas antes da hora: feito no meio de uma gravação, o primeiro uso de uma transição comeria quadros.</summary>
        public static void Aquecer() { try { Compilar("Vs", "vs_5_0"); foreach (var p in Programas) Compilar(p, "ps_5_0"); } catch (InvalidOperationException ex) { Fala.Falha("programas da placa", ex); } }

        static byte[] Compilar(string entrada, string perfil)
        {
            lock (_prontos)
            {
                if (_prontos.TryGetValue(entrada, out var b)) return b;
                var r = Compiler.Compile(Sombreadores.Fonte, entrada, "utilo-record", perfil, out var cod, out var erros);
                using (erros) if (r.Failure) throw new InvalidOperationException("programa " + entrada + ": " + (erros == null ? r.ToString() : Marshal.PtrToStringAnsi(erros.BufferPointer)));
                using (cod) b = cod.AsBytes();
                return _prontos[entrada] = b;
            }
        }

        ID3D11PixelShader Ps(string n)
        {
            if (!_ps.TryGetValue(n, out var p)) _ps[n] = p = Disp.CreatePixelShader(Compilar(n, "ps_5_0"));
            return p;
        }

        /// <param name="dividida">A tela do Utilo, que é outro programa, abre a mesma textura na placa.</param>
        public Textura Nova(int w, int h, Format f = Format.B8G8R8A8_UNorm, bool alvo = true, bool dividida = false)
        {
            var t = new Textura { W = w, H = h };
            t.Tex = Disp.CreateTexture2D(new Texture2DDescription(f, (uint)w, (uint)h, 1, 1, BindFlags.ShaderResource | (alvo ? BindFlags.RenderTarget : 0), miscFlags: dividida ? ResourceOptionFlags.Shared : ResourceOptionFlags.None));
            if (dividida) using (var r = t.Tex.QueryInterface<IDXGIResource>()) t.Alca = r.SharedHandle;
            t.Le = Disp.CreateShaderResourceView(t.Tex);
            if (alvo) t.Alvo = Disp.CreateRenderTargetView(t.Tex);
            return t;
        }

        /// <summary>Uma textura que o processador consegue ler.</summary>
        public ID3D11Texture2D Leitura(int w, int h, Format f) =>
            Disp.CreateTexture2D(new Texture2DDescription(f, (uint)w, (uint)h, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));

        public void Alvo(ID3D11RenderTargetView v, int w, int h)
        {
            Ctx.PSSetShaderResources(0, 2, new ID3D11ShaderResourceView[] { null, null });     // a mesma textura não pode ser lida e escrita
            Ctx.OMSetRenderTargets(v); Ctx.RSSetViewport(0, 0, w, h);
        }

        public void Limpar(ID3D11RenderTargetView v, float r = 0, float g = 0, float b = 0) => Ctx.ClearRenderTargetView(v, new Color4(r, g, b, 1));

        /// <summary>Desenha um retângulo no alvo da vez.</summary>
        public void Pintar(string programa, in Parametros p, ID3D11ShaderResourceView t0, ID3D11ShaderResourceView t1 = null, bool mistura = false)
        {
            var m = Ctx.Map(_par, MapMode.WriteDiscard);
            *(Parametros*)m.DataPointer = p;
            Ctx.Unmap(_par);
            Ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
            Ctx.VSSetShader(_vs); Ctx.VSSetConstantBuffer(0, _par);
            Ctx.PSSetShader(Ps(programa)); Ctx.PSSetConstantBuffer(0, _par); Ctx.PSSetSampler(0, _suave);
            Ctx.PSSetShaderResource(0, t0); Ctx.PSSetShaderResource(1, t1);
            Ctx.OMSetBlendState(mistura ? _mistura : _cheio);
            Ctx.Draw(4, 0);
        }

        public static readonly Vector4 Inteiro = new(0, 0, 1, 1);

        /// <summary>Uma imagem cheia, sem mistura, do tamanho do alvo.</summary>
        public void Copiar(Textura de, ID3D11RenderTargetView para, int w, int h)
        {
            Alvo(para, w, h);
            Pintar("PsOpaca", new Parametros { Ret = Inteiro, Uv = Inteiro, Tam = new(w, h, de.W, de.H) }, de.Le);
        }

        Textura _eixo;

        /// <summary>
        /// Diminui um pedaço da imagem mantendo as letras nítidas: curva cúbica do tamanho certo para a redução, um eixo de cada vez. A média comum, em uma passada, borrava os
        /// textos da prévia.
        /// </summary>
        /// <param name="uv">O pedaço, em frações da imagem.</param>
        /// <param name="ret">Onde ele fica no alvo, em frações.</param>
        /// <param name="w">A largura dele no alvo, em pixels.</param>
        public void Reduzir(Textura de, Vector4 uv, ID3D11RenderTargetView alvo, int aw, int ah, Vector4 ret, double w, double h)
        {
            double x0 = uv.X * de.W, x1 = (uv.X + uv.Z) * de.W, y0 = uv.Y * de.H, y1 = (uv.Y + uv.W) * de.H; int l0 = (int)Math.Floor(y0 + 0.001), l1 = Math.Min(de.H, (int)Math.Ceiling(y1 - 0.001)), linhas = Math.Max(1, l1 - l0), lado = (int)Math.Ceiling(w - 0.001);
            if (_eixo == null || _eixo.W < lado || _eixo.H < linhas) { int nw = Math.Max(lado, _eixo?.W ?? 0), nh = Math.Max(linhas, _eixo?.H ?? 0); _eixo?.Dispose(); _eixo = Nova(nw, nh, Format.R16G16B16A16_Float); }
            float tw = _eixo.W, th = _eixo.H;
            Alvo(_eixo.Alvo, _eixo.W, _eixo.H);
            Pintar("PsEixo", new Parametros { Ret = new(0, 0, (float)w / tw, linhas / th), Uv = new(uv.X, l0 / (float)de.H, uv.Z, linhas / (float)de.H), Tam = new((float)w, linhas, de.W, de.H), A = new(1, 0, (float)((x1 - x0) / w), 0), B = new((float)Math.Floor(x0 + 0.001) + 0.5f, (float)Math.Ceiling(x1 - 0.001) - 0.5f, 0, 0) }, de.Le);
            Alvo(alvo, aw, ah);
            Pintar("PsEixo", new Parametros { Ret = ret, Uv = new(0, (float)((y0 - l0) / th), (float)w / tw, (float)((y1 - y0) / th)), Tam = new((float)w, (float)h, tw, th), A = new(0, 1, (float)((y1 - y0) / h), 0), B = new(0.5f, linhas - 0.5f, 0, 0) }, _eixo.Le);
        }

        /// <summary>Leva a imagem inteira para um alvo de outro tamanho, nítida tanto para menos quanto para mais. Sem placa de vídeo vale a conta simples, que é bem mais leve.</summary>
        public void Levar(Textura de, Textura para)
        {
            if (de.W == para.W && de.H == para.H) Ctx.CopyResource(para.Tex, de.Tex);
            else if (de.W > para.W && !PeloProcessador) Reduzir(de, Inteiro, para.Alvo, para.W, para.H, Inteiro, para.W, para.H);
            else Copiar(de, para.Alvo, para.W, para.H);
        }

        public void Dispose()
        {
            _eixo?.Dispose(); foreach (var p in _ps.Values) p.Dispose();
            _cheio.Dispose(); _mistura.Dispose(); _suave.Dispose(); _par.Dispose(); _vs.Dispose();
            Ctx.ClearState(); Ctx.Flush(); Ctx.Dispose(); Disp.Dispose();
        }
    }
}
