using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Pdf
{
    /// <summary>A página de origem em imagem. Tudo aqui é fora da linha da interface; o que sai está congelado.</summary>
    static unsafe class PdfRenderService
    {
        /// <param name="w">A página inteira, em pixels.</param>
        /// <param name="parte">Só este pedaço (em pixels da página inteira): é o que o zoom alto pede.</param>
        /// <param name="transparente">Sem o papel branco, quando há um fundo atrás.</param>
        public static BitmapSource Pagina(PdfDocumentSession s, Origem o, int indice, int w, int h, Int32Rect parte, bool transparente, bool imprimir = false)
        {
            var px = Pixels(s, o, indice, w, h, parte, transparente, imprimir);
            if (transparente) Premultiplicar(px);
            var b = BitmapSource.Create(parte.Width, parte.Height, 96, 96, transparente ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, px, parte.Width * 4);
            b.Freeze(); return b;
        }

        public static byte[] Pixels(PdfDocumentSession s, Origem o, int indice, int w, int h, Int32Rect parte, bool transparente, bool imprimir)
        {
            var px = new byte[parte.Width * parte.Height * 4];
            lock (Pdfium.Vez)
            {
                var pg = Pdfium.FPDF_LoadPage(s.Nativo(o), indice);
                // uma página estragada no meio de um documento bom: fica em branco, com o resto funcionando
                if (pg == IntPtr.Zero) { if (!transparente) Array.Fill(px, (byte)255); return px; }
                try
                {
                    fixed (byte* p = px)
                    {
                        var b = Pdfium.FPDFBitmap_CreateEx(parte.Width, parte.Height, transparente ? Pdfium.BGRA : Pdfium.BGRx, p, parte.Width * 4);
                        if (b == IntPtr.Zero) throw new InvalidOperationException("a PDFium recusou a imagem");
                        try
                        {
                            Pdfium.FPDFBitmap_FillRect(b, 0, 0, parte.Width, parte.Height, transparente ? 0u : 0xFFFFFFFF);
                            Pdfium.FPDF_RenderPageBitmap(b, pg, -parte.X, -parte.Y, w, h, 0, Pdfium.ANNOT | (imprimir ? Pdfium.PRINTING : 0));
                        }
                        finally { Pdfium.FPDFBitmap_Destroy(b); }
                    }
                }
                finally { Pdfium.FPDF_ClosePage(pg); }
            }
            return px;
        }

        static void Premultiplicar(byte[] p)
        {
            for (int i = 0; i < p.Length; i += 4)
            {
                int a = p[i + 3]; if (a == 255) continue;
                p[i] = (byte)(p[i] * a / 255); p[i + 1] = (byte)(p[i + 1] * a / 255); p[i + 2] = (byte)(p[i + 2] * a / 255);
            }
        }
    }
}
