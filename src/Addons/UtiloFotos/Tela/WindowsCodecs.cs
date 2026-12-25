using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Fotos
{
    /// <summary>O que o SkiaSharp não abre (TIFF, HEIC, RAW) vai para os codecs do Windows. Nada é instalado: sem o codec, a pessoa fica sabendo qual falta.</summary>
    static class WindowsCodecs
    {
        public static Crua Abrir(string caminho, CancellationToken t)
        {
            BitmapFrame q; using var f = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            try { q = BitmapDecoder.Create(f, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0]; }
            // OverflowException e COMException: codecs de terceiros respondem do jeito deles
            catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException or InvalidOperationException) { throw new ErroDeFoto(Falta(caminho), ex); }
            try
            {
                int w = q.PixelWidth, h = q.PixelHeight; ImageCodecs.Conferir(w, h); t.ThrowIfCancellationRequested(); bool fundo = q.Format.BitsPerPixel > 32 || q.Format == PixelFormats.Gray16; var para = fundo ? PixelFormats.Rgba64 : PixelFormats.Bgra32;
                BitmapSource b = null;
                // as cores do arquivo para sRGB; um perfil estragado não impede a foto de abrir
                try { if (q.ColorContexts is { Count: > 0 } c) { b = new ColorConvertedBitmap(q, c[0], new ColorContext(PixelFormats.Bgra32), para); b.CopyPixels(new Int32Rect(0, 0, 1, 1), new byte[8], 8, 0); } }
                catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException) { Falha.Registrar(ex); b = null; }
                b ??= new FormatConvertedBitmap(q, para, null, 0); var r = new Crua { W = w, H = h, Giro = Giro(q) };
                if (fundo) b.CopyPixels(r.B16 = new ushort[(long)w * h * 4], w * 8, 0);
                else { b.CopyPixels(r.B8 = new byte[(long)w * h * 4], w * 4, 0); for (int i = 0; i < r.B8.Length; i += 4) (r.B8[i], r.B8[i + 2]) = (r.B8[i + 2], r.B8[i]); }
                return r;
            }
            catch (Exception ex) when (ex is NotSupportedException or FileFormatException or InvalidOperationException or IOException or System.Runtime.InteropServices.COMException) { throw new ErroDeFoto(ImageCodecs.EhRaw(caminho) ? Falta(caminho) : "A imagem está estragada ou usa um formato que o Windows não consegue ler.", ex); }
        }

        static int Giro(BitmapFrame q)
        {
            // os codecs de HEIC e de RAW já entregam a foto em pé
            if (q.Decoder is not TiffBitmapDecoder) return 1;
            try { return (q.Metadata as BitmapMetadata)?.GetQuery("/ifd/{ushort=274}") is ushort g ? g : 1; } catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException) { return 1; }
        }

        static string Falta(string caminho)
        {
            var e = Path.GetExtension(caminho).TrimStart('.').ToUpperInvariant();
            if (ImageCodecs.EhRaw(caminho)) return $"O Windows não tem o codec para abrir este RAW ({e}). Instale a “Extensão de Imagem Raw” da Microsoft Store ou exporte a foto em TIFF ou JPG no programa da câmera.";
            return e switch
            {
                "HEIC" or "HEIF" => "Para abrir HEIC, o Windows precisa da “Extensão de Imagem HEIF” da Microsoft Store.",
                "AVIF" => "Para abrir AVIF, o Windows precisa da “Extensão de Vídeo AV1” da Microsoft Store.",
                "JXL" => "Para abrir JPEG XL, o Windows precisa da “Extensão de Imagem JPEG XL” da Microsoft Store.",
                _ => "Este arquivo não é uma imagem que o Utilo Fotos consiga abrir.",
            };
        }
    }
}
