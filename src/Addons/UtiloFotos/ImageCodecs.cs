using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;

namespace Utilo.Addons.Fotos
{
    /// <summary>Uma falha que se explica à pessoa, na língua dela.</summary>
    sealed class ErroDeFoto : Exception { public ErroDeFoto(string m, Exception de = null) : base(m, de) { } }

    enum Formato { Png, Webp, Jpg }

    /// <summary>Pixels crus de um arquivo, antes de virarem uma <see cref="Imagem"/>. RGBA sem multiplicar, em sRGB.</summary>
    sealed class Crua
    {
        public int W, H, Giro = 1; public byte[] B8; public ushort[] B16;

        /// <summary>Em pé, como a câmera pediu (os oito giros do EXIF).</summary>
        public Crua EmPe()
        {
            if (Giro <= 1 || Giro > 8) return this; bool troca = Giro >= 5; int w = troca ? H : W, h = troca ? W : H; var r = new Crua { W = w, H = h };
            if (B8 != null) { r.B8 = new byte[B8.Length]; Girar(MemoryMarshal.Cast<byte, uint>(B8).ToArray(), r.B8, w, h); } else { r.B16 = new ushort[B16.Length]; Girar(MemoryMarshal.Cast<ushort, ulong>(B16).ToArray(), r.B16, w, h); }
            return r;
        }
        void Girar<T, B>(T[] de, B[] para, int w, int h) where T : struct where B : struct => Parallel.For(0, h, y =>
        {
            var p = MemoryMarshal.Cast<B, T>(para.AsSpan());
            for (int x = 0; x < w; x++) { var (a, b) = Giro switch { 2 => (W - 1 - x, y), 3 => (W - 1 - x, H - 1 - y), 4 => (x, H - 1 - y), 5 => (y, x), 6 => (y, H - 1 - x), 7 => (W - 1 - y, H - 1 - x), _ => (W - 1 - y, x) }; p[y * w + x] = de[b * W + a]; }
        });
    }

    /// <summary>Abre e grava fotos com o SkiaSharp. O que ele não conhece (TIFF, HEIC, RAW) vai para o codec do Windows.</summary>
    static class ImageCodecs
    {
        public const long MaximoDePixels = 250_000_000;
        public static readonly string[] Comuns = { ".jpg", ".jpeg", ".jfif", ".png", ".webp", ".bmp", ".gif", ".tif", ".tiff" };
        public static readonly string[] DoWindows = { ".heic", ".heif", ".avif", ".jxl" };
        public static readonly string[] Raw = { ".dng", ".cr2", ".cr3", ".nef", ".nrw", ".arw", ".srf", ".sr2", ".raf", ".orf", ".rw2", ".pef", ".srw", ".raw", ".rwl", ".erf", ".kdc", ".mrw", ".x3f" };
        /// <summary>O codec do Windows (ligado pela tela; o motor não conhece o WPF).</summary>
        public static Func<string, CancellationToken, Crua> PeloWindows { get; set; }

        static string Ext(string c) => Path.GetExtension(c).ToLowerInvariant();
        public static bool EhRaw(string c) => Raw.Contains(Ext(c));
        public static bool Aceita(string c) => Comuns.Contains(Ext(c)) || DoWindows.Contains(Ext(c)) || EhRaw(c);

        public static Imagem Abrir(string caminho, CancellationToken t)
        {
            Crua c = null;
            if (!EhRaw(caminho)) c = PeloSkia(caminho, t);
            c ??= PeloWindows?.Invoke(caminho, t) ?? throw new ErroDeFoto("Este arquivo não é uma imagem que o Utilo Fotos consiga abrir."); t.ThrowIfCancellationRequested(); c = c.EmPe();
            return new Imagem(c.W, c.H, c.B8, c.B16, t);
        }
        public static void Conferir(long w, long h) { if (w <= 0 || h <= 0) throw new ErroDeFoto("A imagem está vazia ou estragada."); if (w * h > MaximoDePixels) throw new ErroDeFoto($"A imagem tem {w * h / 1_000_000} megapixels, e o limite é {MaximoDePixels / 1_000_000}."); }

        static Crua PeloSkia(string caminho, CancellationToken t)
        {
            // pelo fluxo aberto aqui: o Skia não entende todo caminho do Windows, e o arquivo continua livre para os outros
            using var f = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var dados = SKData.Create(f); if (dados == null || dados.Size == 0) throw new ErroDeFoto("O arquivo está vazio."); using var c = SKCodec.Create(dados); if (c == null) return null;
            int w = c.Info.Width, h = c.Info.Height; Conferir(w, h); bool fundo = c.Info.BytesPerPixel >= 8; var r = new Crua { W = w, H = h, Giro = (int)c.EncodedOrigin };
            var info = new SKImageInfo(w, h, fundo ? SKColorType.Rgba16161616 : SKColorType.Rgba8888, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb()); Array v = fundo ? r.B16 = new ushort[(long)w * h * 4] : r.B8 = new byte[(long)w * h * 4]; t.ThrowIfCancellationRequested();
            var p = GCHandle.Alloc(v, GCHandleType.Pinned); SKCodecResult q; try { q = c.GetPixels(info, p.AddrOfPinnedObject()); } finally { p.Free(); }
            // um JPG cortado no fim ainda mostra o que tem; o resto é erro
            if (q is not (SKCodecResult.Success or SKCodecResult.IncompleteInput or SKCodecResult.ErrorInInput)) throw new ErroDeFoto("A imagem está estragada ou usa um formato que não dá para ler."); return r;
        }

        /// <param name="qualidade">De 1 a 100; no WebP, 101 é sem perda.</param>
        public static byte[] Gravar(byte[] rgba, int w, int h, Formato f, int qualidade, bool opaca)
        {
            if (f == Formato.Webp && Math.Max(w, h) > 16383) throw new ErroDeFoto("O WebP só vai até 16383 pixels de lado. Escolha PNG ou JPG."); if (f == Formato.Jpg && Math.Max(w, h) > 65500) throw new ErroDeFoto("O JPG só vai até 65500 pixels de lado. Escolha PNG.");
            var info = new SKImageInfo(w, h, f == Formato.Jpg || opaca ? SKColorType.Rgb888x : SKColorType.Rgba8888, f == Formato.Jpg || opaca ? SKAlphaType.Opaque : SKAlphaType.Unpremul, SKColorSpace.CreateSrgb()); var p = GCHandle.Alloc(rgba, GCHandleType.Pinned);
            try
            {
                using var m = new SKPixmap(info, p.AddrOfPinnedObject(), w * 4);
                using var d = f switch
                {
                    Formato.Png => m.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.AllFilters, 6)),
                    Formato.Webp => m.Encode(new SKWebpEncoderOptions(qualidade > 100 ? SKWebpEncoderCompression.Lossless : SKWebpEncoderCompression.Lossy, qualidade > 100 ? 75 : Math.Clamp(qualidade, 1, 100))),
                    _ => m.Encode(new SKJpegEncoderOptions(Math.Clamp(qualidade, 1, 100), SKJpegEncoderDownsample.Downsample444, SKJpegEncoderAlphaOption.Ignore)),
                };
                return d?.ToArray() ?? throw new ErroDeFoto("Não deu para montar o arquivo da imagem.");
            }
            finally { p.Free(); }
        }
        public static string Extensao(Formato f) => f switch { Formato.Png => ".png", Formato.Webp => ".webp", _ => ".jpg" };
    }
}
