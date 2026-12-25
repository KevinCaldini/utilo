using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.Pdf
{
    /// <summary>Papel de fundo e marca d'água: onde cada coisa cai na folha. A prévia, a página na tela e o arquivo usam esta mesma conta.</summary>
    static class PdfWatermarkService
    {
        /// <summary>
        /// O lugar de uma figura na folha, sempre no meio: inteira (sobra dos lados) ou cobrindo tudo (corta o que passa). Girada, a conta é com
        /// ela já de lado: inteira continua sem cortar nenhuma ponta, e cobrindo continua sem deixar canto vazio. O lugar é o de antes do giro.
        /// </summary>
        public static Rect Lugar(double w, double h, Folha f, bool cobrir, double giro = 0)
        {
            double a = giro * Math.PI / 180, c = Math.Abs(Math.Cos(a)), s = Math.Abs(Math.Sin(a));
            double k = cobrir ? Math.Max((f.W * c + f.H * s) / w, (f.W * s + f.H * c) / h) : Math.Min(f.W / (w * c + h * s), f.H / (w * s + h * c));
            return new((f.W - w * k) / 2, (f.H - h * k) / 2, w * k, h * k);
        }

        /// <summary>Os pedaços do fundo, menos os de outro PDF (que cada lado desenha do seu jeito), e o giro deles.</summary>
        public static (IEnumerable<Parte> Partes, Matrix Giro) De(Fundo u, Folha f)
        {
            var m = Matrix.Identity; var cor = Forma.Cor(u.Cor) ?? Colors.Black;
            switch (u.Fonte)
            {
                case FonteDoFundo.Cor: return (new[] { new Caminho(Forma.Reta(new Rect(0, 0, f.W, f.H)), cor) }, m);
                case FonteDoFundo.Imagem:
                    if (Midia.Tela(u.Chave) is not { } b) return (Array.Empty<Parte>(), m);
                    if (u.Giro % 360 != 0) m.RotateAt(u.Giro, f.W / 2, f.H / 2);
                    return (new[] { new Figura(u.Chave, null, Lugar(b.PixelWidth, b.PixelHeight, f, u.Encaixe == Encaixe.Preencher, u.Giro)) }, m);
                case FonteDoFundo.Texto:
                    var l = Linhas.De(u.Texto, new Estilo { Fonte = u.Letra, Negrito = u.Negrito, Corpo = u.Corpo }, double.PositiveInfinity);
                    m.RotateAt(-u.Angulo, f.W / 2, f.H / 2);
                    double x = (f.W - l.Largura) / 2, y = (f.H - l.Altura) / 2;
                    return (Enumerable.Range(0, l.Todas.Count).Where(i => l.Todas[i].Texto.Length > 0).Select(i => (Parte)new Letras(l, i, l.Esquerda(i, Alinhar.Centro, x, l.Largura), l.Base(i, y), cor)).ToArray(), m);
                default: return (Array.Empty<Parte>(), m);
            }
        }

        /// <summary>O maior corpo em que o texto girado ainda cabe na folha, com uma folga.</summary>
        public static double CorpoQueCabe(Fundo u, Folha f)
        {
            var l = Linhas.De(u.Texto, new Estilo { Fonte = u.Letra, Negrito = u.Negrito, Corpo = 100 }, double.PositiveInfinity);
            double a = u.Angulo * Math.PI / 180, c = Math.Abs(Math.Cos(a)), s = Math.Abs(Math.Sin(a));
            double w = l.Largura * c + l.Altura * s, h = l.Largura * s + l.Altura * c;
            return Math.Clamp(Math.Floor(100 * 0.86 * Math.Min(f.W / Math.Max(1, w), f.H / Math.Max(1, h))), 8, 400);
        }

        public static Folha Por(Folha f, Fundo u) => f.EmA4(u is { Encaixe: Encaixe.A4, Fonte: FonteDoFundo.Imagem or FonteDoFundo.Pdf }) with { Fundo = u };
    }
}
