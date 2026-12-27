using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// A tarja de verdade: a página inteira vira uma imagem a 250 pontos por polegada, com os retângulos queimados nos pixels, e nada da página
    /// original (texto, desenhos, anotações, campos) entra no arquivo. Não sobra nada embaixo para copiar, buscar ou recuperar.
    /// </summary>
    static class PdfRedactionService
    {
        public const double Resolucao = 250;
        const double MaisPixels = 40e6;

        public static bool Tem(Folha f) => f.Itens.Any(i => i.Tipo == Tipo.Tarja);
        public static bool Cobre(Folha f, Item i) { var r = Forma.Caixa(i, f); return f.Itens.Any(t => t.Tipo == Tipo.Tarja && Forma.Caixa(t, f).IntersectsWith(r)); }

        /// <param name="pagina">A página já montada, sozinha num PDF, com tudo o que foi posto nela.</param>
        /// <returns>O JPEG da página tarjada.</returns>
        public static byte[] Queimar(byte[] pagina, Folha f, CancellationToken t)
        {
            double k = Math.Min(Resolucao / 72, Math.Sqrt(MaisPixels / (f.W * f.H)));
            int w = Math.Max(1, (int)Math.Round(f.W * k)), h = Math.Max(1, (int)Math.Round(f.H * k));
            byte[] px;
            using (var s = new PdfDocumentSession()) { var o = s.DeBytes(pagina, "pagina.pdf"); t.ThrowIfCancellationRequested(); px = PdfRenderService.Pixels(s, o, 0, w, h, new Int32Rect(0, 0, w, h), false, false); }
            foreach (var i in f.Itens.Where(i => i.Tipo == Tipo.Tarja))
            {
                var r = Forma.Caixa(i, f); var c = Forma.Cor(i.E.Fundo) ?? Colors.Black;
                // sempre para fora, com um pixel de sobra: a borda macia da letra embaixo não escapa
                int x0 = Math.Clamp((int)Math.Floor(r.X * k) - 1, 0, w), x1 = Math.Clamp((int)Math.Ceiling(r.Right * k) + 1, 0, w), y0 = Math.Clamp((int)Math.Floor(r.Y * k) - 1, 0, h), y1 = Math.Clamp((int)Math.Ceiling(r.Bottom * k) + 1, 0, h);
                for (int y = y0; y < y1; y++) for (int x = x0, p = (y * w + x0) * 4; x < x1; x++, p += 4) { px[p] = c.B; px[p + 1] = c.G; px[p + 2] = c.R; }
            }
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4); b.Freeze();
            t.ThrowIfCancellationRequested();
            return Midia.Jpeg(b, 90);
        }
    }
}
