using System;
using System.Text;

namespace Utilo.Addons.Pdf
{
    /// <summary>O que "Capturar fonte" achou debaixo do clique.</summary>
    sealed record FonteAchada(string Nome, string Familia, double Corpo, bool Negrito, bool Italico, string Cor);

    /// <summary>Lê a fonte, o tamanho e a cor do texto que já está na página. Não reconhece letras em imagem: isso é trabalho do Utilo Docs.</summary>
    static unsafe class PdfFontInspectorService
    {
        /// <returns>A fonte achada, ou nulo; e se a página tem algum texto (falso: é só imagem).</returns>
        public static (FonteAchada Fonte, bool TemTexto) Em(PdfDocumentSession s, Origem o, int indice, double x, double y)
        {
            lock (Pdfium.Vez)
            {
                var pg = Pdfium.FPDF_LoadPage(s.Nativo(o), indice); if (pg == IntPtr.Zero) return (null, false);
                var t = Pdfium.FPDFText_LoadPage(pg);
                try
                {
                    if (t == IntPtr.Zero || Pdfium.Letras(t) == 0) return (null, false);
                    // a tela diz a fração da página já girada; a pdfium converte para o sistema de dentro do arquivo
                    int w = (int)(Pdfium.FPDF_GetPageWidthF(pg) * 10), h = (int)(Pdfium.FPDF_GetPageHeightF(pg) * 10); double px, py;
                    if (Pdfium.FPDF_DeviceToPage(pg, 0, 0, w, h, 0, (int)(x * w), (int)(y * h), &px, &py) == 0) return (null, true);
                    int i = -1;
                    for (double folga = 1; folga <= 9 && i < 0; folga += 4) i = Pdfium.FPDFText_GetCharIndexAtPos(t, px, py, folga, folga);
                    if (i < 0) return (null, true);
                    if (Pdfium.FPDFText_GetUnicode(t, i) <= 32 && i > 0) i--;
                    var nome = new byte[256]; int op = 0; uint n = Pdfium.FPDFText_GetFontInfo(t, i, nome, 256, &op);
                    var texto = n > 1 ? Encoding.UTF8.GetString(nome, 0, (int)Math.Min(n, 256) - 1) : "";
                    // o tamanho de verdade é o da fonte vezes a escala do texto (muitos programas gravam corpo 1 e ampliam)
                    float* m = stackalloc float[6]; double corpo = Pdfium.FPDFText_GetFontSize(t, i), inclina = 0;
                    if (Pdfium.FPDFText_GetMatrix(t, i, m) != 0) { double e = Math.Sqrt(m[2] * m[2] + m[3] * m[3]); if (e > 0.01) corpo *= e; if (Math.Abs(m[1]) < 0.01 && m[3] > 0.01) inclina = m[2] / m[3]; }
                    int peso = Pdfium.FPDFText_GetFontWeight(t, i);
                    var (familia, negrito, italico) = Base14.Parecida(texto, peso, (op & 64) != 0 || inclina > 0.1 ? 1 : 0, (op & 2) != 0, (op & 1) != 0);
                    uint r = 0, g = 0, b = 0, a = 0; Pdfium.FPDFText_GetFillColor(t, i, &r, &g, &b, &a);
                    int mais = texto.IndexOf('+'); if (mais == 6) texto = texto[7..];
                    return (new FonteAchada(texto, familia, Math.Round(Math.Clamp(corpo, 4, 200) * 2) / 2, negrito || (op & (1 << 18)) != 0, italico, $"#{r:X2}{g:X2}{b:X2}"), true);
                }
                finally { if (t != IntPtr.Zero) Pdfium.FPDFText_ClosePage(t); Pdfium.FPDF_ClosePage(pg); }
            }
        }
    }
}
