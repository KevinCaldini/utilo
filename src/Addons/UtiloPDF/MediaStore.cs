using System;
using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// As imagens usadas pelas páginas (assinaturas, papel timbrado), uma vez só cada uma. O documento guarda apenas a chave, então desfazer e os
    /// rascunhos não repetem nenhum byte. Só na memória.
    /// </summary>
    static class Midia
    {
        static readonly ConcurrentDictionary<string, byte[]> _bytes = new();
        static readonly ConcurrentDictionary<string, BitmapSource> _telas = new();

        public static string Guardar(byte[] b)
        {
            var k = Convert.ToHexString(SHA256.HashData(b))[..24];
            _bytes.TryAdd(k, b);
            return k;
        }
        public static byte[] Bytes(string chave) => chave != null && _bytes.TryGetValue(chave, out var b) ? b : null;
        public static BitmapSource Tela(string chave) => Bytes(chave) is { } b ? _telas.GetOrAdd(chave, _ => Abrir(b, 2400)) : null;
        public static void SoltarTelas() => _telas.Clear();
        public static void Esvaziar() { _telas.Clear(); _bytes.Clear(); }

        public static BitmapSource Abrir(byte[] b, int maior = 0)
        {
            var f = BitmapDecoder.Create(new MemoryStream(b), BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
            return Pronta(Menor(f, maior));
        }
        static BitmapSource Menor(BitmapSource f, int maior)
        {
            double k = maior <= 0 ? 1 : (double)maior / Math.Max(f.PixelWidth, f.PixelHeight);
            return k >= 1 ? f : new TransformedBitmap(f, new ScaleTransform(k, k));
        }
        /// <summary>Copiada para a memória e congelada: vale em qualquer linha e solta o arquivo.</summary>
        public static BitmapSource Pronta(BitmapSource s, PixelFormat? formato = null)
        {
            var f = formato ?? PixelFormats.Bgra32;
            if (s.Format != f) s = new FormatConvertedBitmap(s, f, null, 0);
            int passo = (s.PixelWidth * f.BitsPerPixel + 7) / 8; var p = new byte[passo * s.PixelHeight];
            s.CopyPixels(p, passo, 0);
            var r = BitmapSource.Create(s.PixelWidth, s.PixelHeight, 96, 96, f, null, p, passo); r.Freeze();
            return r;
        }

        /// <summary>Uma foto ou imagem do disco, já em pé (a câmera grava a rotação à parte) e no máximo com 3500 px, que passa de 300 por polegada numa folha A4.</summary>
        public static byte[] DeArquivo(string arquivo)
        {
            using var s = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var d = BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapSource f = d.Frames[0];
            int giro = 1;
            try { if (d.Frames[0].Metadata is BitmapMetadata m && m.GetQuery("System.Photo.Orientation") is ushort o) giro = o; }
            catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException) { Falha.Registrar(ex); }
            var g = new TransformGroup();
            if (giro is 2 or 4 or 5 or 7) g.Children.Add(new ScaleTransform(-1, 1));
            int graus = giro switch { 3 or 4 => 180, 5 or 8 => 270, 6 or 7 => 90, _ => 0 };
            if (graus != 0) g.Children.Add(new RotateTransform(graus));
            f = Menor(f, 3500);
            if (g.Children.Count > 0) f = new TransformedBitmap(f, new MatrixTransform(g.Value));
            f = Pronta(f);
            return Transparente(f) ? Png(f) : Jpeg(f, 92);
        }

        static bool Transparente(BitmapSource b)
        {
            var p = Pixels(b); for (int i = 3; i < p.Length; i += 4) if (p[i] < 250) return true;
            return false;
        }
        public static byte[] Pixels(BitmapSource b) { if (b.Format != PixelFormats.Bgra32) b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); var p = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(p, b.PixelWidth * 4, 0); return p; }

        public static byte[] Png(BitmapSource b) { var e = new PngBitmapEncoder(); return Gravar(e, b); }
        public static byte[] Jpeg(BitmapSource b, int qualidade)
        {
            if (b.Format != PixelFormats.Gray8 && b.Format != PixelFormats.Bgr24) b = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0);
            return Gravar(new JpegBitmapEncoder { QualityLevel = qualidade }, b);
        }
        static byte[] Gravar(BitmapEncoder e, BitmapSource b) { e.Frames.Add(BitmapFrame.Create(b, null, null, null)); using var m = new MemoryStream(); e.Save(m); return m.ToArray(); }

    }
}
