using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Cursores
{
    /// <summary>
    /// Grava os cursores no formato do Windows: .cur (várias resoluções num arquivo só, cada uma com o ponto quente) e
    /// .ani (a animação: um .cur por quadro). As imagens vão como bitmap de 32 bits com transparência.
    /// </summary>
    static class Arquivos
    {
        // 32 é o tamanho padrão; 48 e 64 para telas com escala maior; 96 e 128 para o "tamanho do ponteiro" grande
        public static readonly int[] Sizes = { 32, 48, 64, 96, 128 };
        public static readonly int[] AnimSizes = { 32, 48, 64, 96 };

        public static byte[] Cur(IList<(BitmapSource img, Point hot)> images)
        {
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write((ushort)0); w.Write((ushort)2); w.Write((ushort)images.Count);
            var blobs = new List<byte[]>();
            foreach (var (img, _) in images) blobs.Add(Dib(img));
            int offset = 6 + 16 * images.Count;
            for (int i = 0; i < images.Count; i++)
            {
                var (img, hot) = images[i];
                int n = img.PixelWidth;
                w.Write((byte)(n >= 256 ? 0 : n)); w.Write((byte)(n >= 256 ? 0 : n));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((ushort)Math.Clamp((int)Math.Round(hot.X), 0, n - 1));
                w.Write((ushort)Math.Clamp((int)Math.Round(hot.Y), 0, n - 1));
                w.Write(blobs[i].Length);
                w.Write(offset);
                offset += blobs[i].Length;
            }
            foreach (var b in blobs) w.Write(b);
            w.Flush();
            return ms.ToArray();
        }

        /// <summary>Imagem no formato de ícone: cabeçalho, pixels de baixo para cima (cor sem pré-multiplicar) e máscara.</summary>
        static byte[] Dib(BitmapSource img)
        {
            int n = img.PixelWidth;
            var px = new byte[n * n * 4];
            img.CopyPixels(px, n * 4, 0);
            int maskStride = (n + 31) / 32 * 4;
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write(40); w.Write(n); w.Write(n * 2); w.Write((ushort)1); w.Write((ushort)32);
            w.Write(0); w.Write(n * n * 4 + maskStride * n); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
            for (int y = n - 1; y >= 0; y--)
            {
                for (int x = 0; x < n; x++)
                {
                    int i = (y * n + x) * 4;
                    byte b = px[i], g = px[i + 1], r = px[i + 2], a = px[i + 3];
                    if (a > 0 && a < 255)
                    {
                        b = (byte)Math.Min(255, b * 255 / a);
                        g = (byte)Math.Min(255, g * 255 / a);
                        r = (byte)Math.Min(255, r * 255 / a);
                    }
                    w.Write(b); w.Write(g); w.Write(r); w.Write(a);
                }
            }
            w.Write(new byte[maskStride * n]); // a transparência vem do canal alfa
            w.Flush();
            return ms.ToArray();
        }

        /// <summary>Cursor animado: um .cur por quadro, todos com o mesmo tempo (em 1/60 s).</summary>
        public static byte[] Ani(IList<byte[]> frames, int jiffies)
        {
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(0); // tamanho, acertado no fim
            w.Write(Encoding.ASCII.GetBytes("ACON"));
            w.Write(Encoding.ASCII.GetBytes("anih"));
            w.Write(36);
            w.Write(36); w.Write(frames.Count); w.Write(frames.Count);
            w.Write(0); w.Write(0); w.Write(0); w.Write(0);
            w.Write(jiffies);
            w.Write(1); // AF_ICON: os quadros são cursores completos
            using var list = new MemoryStream();
            using (var lw = new BinaryWriter(list, Encoding.ASCII, true))
            {
                lw.Write(Encoding.ASCII.GetBytes("fram"));
                foreach (var f in frames)
                {
                    lw.Write(Encoding.ASCII.GetBytes("icon"));
                    lw.Write(f.Length);
                    lw.Write(f);
                    if (f.Length % 2 == 1) lw.Write((byte)0);
                }
            }
            w.Write(Encoding.ASCII.GetBytes("LIST"));
            w.Write((int)list.Length);
            w.Write(list.ToArray());
            w.Flush();
            var bytes = ms.ToArray();
            BitConverter.GetBytes(bytes.Length - 8).CopyTo(bytes, 4);
            return bytes;
        }

        /// <summary>Gera o conjunto inteiro numa pasta. Devolve o caminho de cada estado.</summary>
        public static Dictionary<string, string> Build(string dir, string style, Palette p, double shrink = 1, double outline = 0)
        {
            Directory.CreateDirectory(dir);
            var paths = new Dictionary<string, string>();
            foreach (var role in Roles.All)
            {
                var hot = Painter.Hotspot(role, style);
                string file;
                if (Roles.Animated(role))
                {
                    var frames = new List<byte[]>();
                    for (int f = 0; f < Painter.Frames; f++)
                    {
                        var imgs = new List<(BitmapSource, Point)>();
                        foreach (var n in AnimSizes)
                            imgs.Add((Painter.Render(role, style, p, n, f / (double)Painter.Frames, shrink, outline), new Point(hot.X * n / 32, hot.Y * n / 32)));
                        frames.Add(Cur(imgs));
                    }
                    file = Path.Combine(dir, role + ".ani");
                    File.WriteAllBytes(file, Ani(frames, 3));
                }
                else
                {
                    var imgs = new List<(BitmapSource, Point)>();
                    foreach (var n in Sizes)
                        imgs.Add((Painter.Render(role, style, p, n, 0, shrink, outline), new Point(hot.X * n / 32, hot.Y * n / 32)));
                    file = Path.Combine(dir, role + ".cur");
                    File.WriteAllBytes(file, Cur(imgs));
                }
                paths[role] = file;
            }
            return paths;
        }
    }
}
