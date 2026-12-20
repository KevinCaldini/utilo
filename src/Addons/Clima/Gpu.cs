using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.Mathematics;
using FeatureLevel = Vortice.Direct3D.FeatureLevel;
using GradientStop = Vortice.Direct2D1.GradientStop;
using BitmapInterpolationMode = Vortice.Direct2D1.BitmapInterpolationMode;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// O motor de desenho do Clima na Tela, direto na placa de vídeo:
    ///
    /// - Um dispositivo Direct3D 11 e um Direct2D 1.3 para todas as telas e camadas, e um DirectComposition que põe
    ///   o desenho em cada janela transparente (WS_EX_NOREDIRECTIONBITMAP: nada de bitmap intermediário nem cópia
    ///   pelo processador). Cada camada tem a sua swapchain "flip" com transparência pré-multiplicada.
    /// - Uma thread de desenho só dela, no ritmo do compositor do Windows (VSync), que avança a simulação e
    ///   apresenta. A interface (WPF) nunca espera por ela, e abrir painéis ou arrastar janelas não atrasa a neve.
    /// - Todas as imagens de um efeito num atlas só (na memória da placa de vídeo), e todas as partículas de uma
    ///   camada numa única chamada (ID2D1SpriteBatch): posição, giro, escala e opacidade vão como dados de cada
    ///   sprite. Nada é criado por partícula nem por quadro.
    /// - Nada para mostrar (escondido, pausado pelo modo desempenho, desligado): a thread dorme num evento, com 0%
    ///   de processador e nenhum quadro apresentado. Camada sem partícula e sem mudança também não apresenta.
    /// - Placa de vídeo reiniciada ou removida (driver atualizado, suspensão): solta tudo e recria, sem derrubar o Utilo.
    /// </summary>
    static class Motor
    {
        /// <summary>Trava das telas: a interface só mexe nelas (montar, mudar camada, fechar) com ela.</summary>
        public static readonly object Sync = new();

        public static ID3D11Device D3d;
        public static IDXGIFactory2 Fabrica;
        public static ID2D1Factory1 D2;
        public static ID2D1DeviceContext3 Ctx;
        public static IDCompositionDevice Comp;
        public static ID2D1SpriteBatch Batch, BatchMonte;
        /// <summary>Muda a cada dispositivo novo: quem guardou recursos da placa de vídeo recria os seus.</summary>
        public static int Geracao { get; private set; }

        static IDXGIDevice _dxgi;
        static ID2D1Device _d2dev;
        static readonly Dictionary<string, Atlas> _atlas = new();
        static readonly List<string> _atlasOrdem = new();
        static readonly Dictionary<int, ID2D1LinearGradientBrush> _grad = new();
        static ID2D1SolidColorBrush _solido;
        static Thread _thread;
        static readonly AutoResetEvent _acordar = new(false);
        static volatile bool _sair;
        static int _falhas;
        // o ritmo: a swapchain que apresentou primeiro no quadro anterior; esperar por ela é esperar o VSync
        static IntPtr _ritmo;
        static IRitmo _ritmoDono;

        /// <summary>Quem apresentou: o primeiro do quadro marca o ritmo do próximo.</summary>
        public static void Apresentou(IRitmo dono, IntPtr espera)
        {
            if (_ritmo != IntPtr.Zero || espera == IntPtr.Zero) return;
            _ritmo = espera; _ritmoDono = dono;
        }

        /// <summary>Uma camada soltou a swapchain: se era ela que dava o ritmo, esquece.</summary>
        public static void Esquecer(IRitmo dono)
        {
            if (_ritmoDono != dono) return;
            _ritmo = IntPtr.Zero; _ritmoDono = null;
        }

        public static void Ligar()
        {
            if (_thread != null) return;
            _sair = false;
            _thread = new Thread(Laco) { IsBackground = true, Name = "Utilo.Clima.GPU", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        /// <summary>Algo para mostrar (ou para esconder): a thread acorda.</summary>
        public static void Acordar() => _acordar.Set();

        public static void Desligar()
        {
            if (_thread == null) return;
            _sair = true;
            _acordar.Set();
            _thread.Join(3000);
            _thread = null;
            lock (Sync) Liberar();
        }

        static void Laco()
        {
            var relogio = Stopwatch.StartNew();
            double ultimo = 0;
            while (!_sair)
            {
                bool ativo;
                lock (Sync) ativo = Clima.AlgumaMostrando();
                if (!ativo)
                {
                    _acordar.WaitOne();
                    ultimo = relogio.Elapsed.TotalSeconds;
                    continue;
                }
                IntPtr ritmo; IRitmo dono;
                lock (Sync) { ritmo = _ritmo; dono = _ritmoDono; _ritmo = IntPtr.Zero; _ritmoDono = null; }
                EsperarQuadro(ritmo, dono);
                double agora = relogio.Elapsed.TotalSeconds;
                double dt = Math.Clamp(agora - ultimo, 0, 0.05); // depois de travar ou dormir, não dá saltos
                ultimo = agora;
                try
                {
                    lock (Sync)
                    {
                        if (D3d == null) Criar();
                        Clima.Quadro(dt);
                    }
                    _falhas = 0;
                }
                catch (Exception ex)
                {
                    // placa de vídeo perdida (ou qualquer falha da GPU): solta tudo; o próximo quadro recria
                    Falha.Registrar(ex);
                    lock (Sync) Liberar();
                    Thread.Sleep(Math.Min(2000, 100 << Math.Min(_falhas++, 4)));
                }
            }
        }

        /// <summary>
        /// Espera o próximo quadro: a swapchain que apresentou por último (latência de 1 quadro) fica livre quando o
        /// compositor do Windows a usa, no VSync. Nada apresentado no quadro anterior (tudo parado): ~60 por segundo
        /// só para a simulação seguir.
        /// </summary>
        static void EsperarQuadro(IntPtr ritmo, IRitmo dono)
        {
            if (ritmo != IntPtr.Zero)
            {
                uint r = Native.WaitForSingleObjectEx(ritmo, 40, true);
                if (r == 0) { lock (Sync) dono.Pronto = true; return; }
                if (r == 0x102 /*TIMEOUT*/) return;
            }
            Thread.Sleep(15);
        }

        static void Criar()
        {
            var niveis = new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0 };
            if (D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Hardware, DeviceCreationFlags.BgraSupport, niveis, out D3d).Failure)
                D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Warp, DeviceCreationFlags.BgraSupport, niveis, out D3d).CheckError();
            _dxgi = D3d.QueryInterface<IDXGIDevice>();
            Fabrica = DXGI.CreateDXGIFactory2<IDXGIFactory2>(false);
            D2 ??= D2D1.D2D1CreateFactory<ID2D1Factory1>(FactoryType.MultiThreaded);
            _d2dev = D2.CreateDevice(_dxgi);
            using (var c = _d2dev.CreateDeviceContext(DeviceContextOptions.None)) Ctx = c.QueryInterface<ID2D1DeviceContext3>();
            Ctx.UnitMode = UnitMode.Pixels;
            Batch = Ctx.CreateSpriteBatch();
            BatchMonte = Ctx.CreateSpriteBatch();
            Comp = DComp.DCompositionCreateDevice<IDCompositionDevice>(_dxgi);
            Geracao++;
        }

        /// <summary>Solta tudo o que é da placa de vídeo (as camadas soltam o delas ao ver a geração nova).</summary>
        static void Liberar()
        {
            if (D3d == null) return;
            Geracao++;
            _ritmo = IntPtr.Zero; _ritmoDono = null;
            Clima.SoltarGpu();
            foreach (var a in _atlas.Values) a.Dispose();
            _atlas.Clear(); _atlasOrdem.Clear();
            foreach (var g in _grad.Values) g.Dispose();
            _grad.Clear();
            _solido?.Dispose(); _solido = null;
            Batch?.Dispose(); BatchMonte?.Dispose(); Batch = BatchMonte = null;
            Ctx?.Dispose(); Ctx = null;
            _d2dev?.Dispose(); _d2dev = null;
            Comp?.Dispose(); Comp = null;
            Fabrica?.Dispose(); Fabrica = null;
            _dxgi?.Dispose(); _dxgi = null;
            D3d?.Dispose(); D3d = null;
        }

        /// <summary>O atlas dessas imagens (feito uma vez e dividido por todas as telas e camadas; guarda até 4).</summary>
        public static Atlas AtlasDe(string chave, BitmapSource[] imgs)
        {
            if (_atlas.TryGetValue(chave, out var a)) return a;
            a = Atlas.Criar(Ctx, imgs);
            _atlas[chave] = a;
            _atlasOrdem.Add(chave);
            while (_atlasOrdem.Count > 4) { _atlas[_atlasOrdem[0]].Dispose(); _atlas.Remove(_atlasOrdem[0]); _atlasOrdem.RemoveAt(0); }
            return a;
        }

        /// <summary>Degradê vertical (cores sem pré-multiplicar), criado uma vez por id; o começo e o fim mudam à vontade.</summary>
        public static ID2D1LinearGradientBrush Gradiente(int id, float y0, float y1, Color4[] cores, float[] pos)
        {
            if (!_grad.TryGetValue(id, out var b))
            {
                var stops = new GradientStop[cores.Length];
                for (int i = 0; i < cores.Length; i++) stops[i] = new GradientStop { Position = pos[i], Color = cores[i] };
                using var col = Ctx.CreateGradientStopCollection(stops);
                b = Ctx.CreateLinearGradientBrush(new LinearGradientBrushProperties { StartPoint = new Vector2(0, y0), EndPoint = new Vector2(0, y1) }, col);
                _grad[id] = b;
            }
            b.StartPoint = new Vector2(0, y0);
            b.EndPoint = new Vector2(0, y1);
            return b;
        }

        public static ID2D1SolidColorBrush Solido(Color4 c)
        {
            if (_solido == null) _solido = Ctx.CreateSolidColorBrush(c);
            else _solido.Color = c;
            return _solido;
        }

    }

    /// <summary>Uma camada que pode dar o ritmo: Pronto = o buffer dela já foi liberado (não precisa esperar de novo).</summary>
    interface IRitmo { bool Pronto { get; set; } }

    /// <summary>As imagens de um efeito numa textura só (com 1 px de folga entre elas, para o filtro não vazar).</summary>
    sealed class Atlas : IDisposable
    {
        public RawRect[] Ret;
        public ID2D1Bitmap1 Bitmap;

        public static Atlas Criar(ID2D1DeviceContext3 ctx, BitmapSource[] imgs)
        {
            const int Largura = 1024, Folga = 1;
            var a = new Atlas { Ret = new RawRect[imgs.Length] };
            // prateleiras: da esquerda para a direita, linha nova quando não cabe
            int x = Folga, y = Folga, alturaLinha = 0;
            var pos = new (int x, int y, int w, int h)[imgs.Length];
            for (int i = 0; i < imgs.Length; i++)
            {
                int w = imgs[i].PixelWidth, h = imgs[i].PixelHeight;
                if (x + w + Folga > Largura) { x = Folga; y += alturaLinha + Folga; alturaLinha = 0; }
                pos[i] = (x, y, w, h);
                a.Ret[i] = new RawRect(x, y, x + w, y + h);
                x += w + Folga;
                alturaLinha = Math.Max(alturaLinha, h);
            }
            int altura = Math.Max(1, y + alturaLinha + Folga);
            var px = new uint[Largura * altura];
            for (int i = 0; i < imgs.Length; i++)
            {
                var (ix, iy, w, h) = pos[i];
                BitmapSource src = imgs[i];
                if (src.Format != PixelFormats.Pbgra32) { var conv = new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0); conv.Freeze(); src = conv; }
                var buf = new uint[w * h];
                src.CopyPixels(buf, w * 4, 0);
                for (int r = 0; r < h; r++) Array.Copy(buf, r * w, px, (iy + r) * Largura + ix, w);
            }
            var hnd = GCHandle.Alloc(px, GCHandleType.Pinned);
            try
            {
                a.Bitmap = ctx.CreateBitmap(new SizeI(Largura, altura), hnd.AddrOfPinnedObject(), Largura * 4,
                    new BitmapProperties1(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.None));
            }
            finally { hnd.Free(); }
            return a;
        }

        public void Dispose() { Bitmap?.Dispose(); Bitmap = null; }
    }

    /// <summary>
    /// Os sprites de um desenho: vetores planos reaproveitados (crescem só quando não cabe). Cada sprite é um
    /// retângulo do atlas, um retângulo de destino, uma cor (a opacidade) e uma transformação.
    /// </summary>
    sealed class Lote
    {
        public RawRectF[] Dest = new RawRectF[512];
        public RawRect[] Src = new RawRect[512];
        public Color4[] Cor = new Color4[512];
        public Matrix3x2[] M = new Matrix3x2[512];
        public int N;
        public Atlas Atlas;

        public void Limpar() => N = 0;

        int Vaga()
        {
            if (N == Dest.Length)
            {
                int n = Dest.Length * 2;
                Array.Resize(ref Dest, n); Array.Resize(ref Src, n); Array.Resize(ref Cor, n); Array.Resize(ref M, n);
            }
            return N++;
        }

        /// <summary>Sprite alinhado (sem giro), em pixels da tela.</summary>
        public void Ret(int img, float x, float y, float w, float h, float alpha = 1)
        {
            int i = Vaga();
            Dest[i] = new RawRectF(x, y, x + w, y + h);
            Src[i] = Atlas.Ret[img];
            Cor[i] = new Color4(1, 1, 1, alpha);
            M[i] = Matrix3x2.Identity;
        }

        /// <summary>Sprite num retângulo local (em volta da origem) levado à tela pela transformação m.</summary>
        public void Tr(int img, float l, float t, float r, float b, in Matrix3x2 m, float alpha = 1)
        {
            int i = Vaga();
            Dest[i] = new RawRectF(l, t, r, b);
            Src[i] = Atlas.Ret[img];
            Cor[i] = new Color4(1, 1, 1, alpha);
            M[i] = m;
        }

        /// <summary>Escala em X (virar), giro em graus e posição: a mesma ordem do desenho antigo (S, R, T).</summary>
        public static Matrix3x2 Matriz(float sx, float graus, float x, float y)
        {
            float rad = graus * (MathF.PI / 180f), c = MathF.Cos(rad), s = MathF.Sin(rad);
            return new Matrix3x2(sx * c, sx * s, -s, c, x, y);
        }
    }

    /// <summary>O que um efeito usa para desenhar o acúmulo (monte, poça, folhas deitadas).</summary>
    sealed class Pintor
    {
        public float Queda;
        public readonly Lote Monte = new();
        public ID2D1Factory1 Fabrica => Motor.D2;

        public void Sprites(Lote l, bool monte)
        {
            if (l.N == 0 || l.Atlas?.Bitmap == null) return;
            var ctx = Motor.Ctx;
            var b = monte ? Motor.BatchMonte : Motor.Batch;
            b.Clear();
            b.AddSprites((uint)l.N, l.Dest, l.Src, l.Cor, l.M, 16, 16, 16, 24);
            ctx.AntialiasMode = AntialiasMode.Aliased; // exigido pelo SpriteBatch
            if (monte) ctx.Transform = Matrix3x2.CreateTranslation(0, Queda);
            ctx.DrawSpriteBatch(b, 0, (uint)l.N, l.Atlas.Bitmap, BitmapInterpolationMode.Linear, SpriteOptions.ClampToSourceRectangle);
            if (monte) ctx.Transform = Matrix3x2.Identity;
            ctx.AntialiasMode = AntialiasMode.PerPrimitive;
        }

        public void Preencher(ID2D1Geometry g, ID2D1Brush b)
        {
            var ctx = Motor.Ctx;
            ctx.Transform = Matrix3x2.CreateTranslation(0, Queda);
            ctx.FillGeometry(g, b);
            ctx.Transform = Matrix3x2.Identity;
        }

        public void Contorno(ID2D1Geometry g, ID2D1Brush b, float largura)
        {
            var ctx = Motor.Ctx;
            ctx.Transform = Matrix3x2.CreateTranslation(0, Queda);
            ctx.DrawGeometry(g, b, largura);
            ctx.Transform = Matrix3x2.Identity;
        }
    }
}
