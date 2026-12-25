using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Pdf
{
    /// <summary>Um pedaço de desenho: um caminho, uma linha de letras ou uma imagem.</summary>
    abstract record Parte;
    sealed record Caminho(Geometry G, Color? Cheio, Color? Risco = null, double Espessura = 0) : Parte;
    sealed record Letras(Linhas L, int I, double X, double Base, Color Cor) : Parte { public Estilo E => L.E; }
    sealed record Figura(string Chave, BitmapSource Pronta, Rect Onde) : Parte;

    /// <summary>
    /// Cada coisa da página em pedaços simples. O <see cref="Pintar"/> passa os pedaços para a tela e o PdfContentWriter, para o arquivo.
    /// </summary>
    static class Desenho
    {
        public static IEnumerable<Parte> De(Item i, Folha f)
        {
            var r = Forma.Caixa(i, f); var e = i.E;
            Color? traco = Forma.Cor(e.Traco), fundo = Forma.Cor(e.Fundo);
            var letra = Forma.Cor(e.Letra) ?? Colors.Black;
            switch (i.Tipo)
            {
                case Tipo.Lapis:
                    if (i.Pontos.Length < 2) yield break;
                    if (e.Pincel == Pincel.Solido) yield return new Caminho(Forma.Suave(Forma.Pontos(i, r)), null, traco, e.Espessura);
                    else if (e.Pincel == Pincel.Caligrafia) yield return new Caminho(Forma.Caligrafia(Forma.Pontos(i, r), e.Espessura * 2), traco);
                    else { var (img, onde) = Tinta.De(i, f); yield return new Figura(null, img, onde); }
                    break;
                case Tipo.Retangulo: yield return new Caminho(Forma.Reta(r), fundo, traco, e.Espessura); break;
                case Tipo.Tarja: yield return new Caminho(Forma.Reta(r), fundo ?? Colors.Black); break;
                case Tipo.Arredondado: yield return new Caminho(Forma.Arredondado(r, e.Raio), fundo, traco, e.Espessura); break;
                case Tipo.Circulo: yield return new Caminho(Forma.Oval(r), fundo, traco, e.Espessura); break;
                case Tipo.Linha:
                    var p = Forma.Pontos(i, r); if (p.Length < 2) yield break;
                    var (linha, ponta) = Forma.Linha(p[0], p[1], e.Espessura, e.Seta);
                    yield return new Caminho(linha, null, traco, e.Espessura);
                    if (ponta != null) yield return new Caminho(ponta, traco);
                    break;
                case Tipo.Texto:
                    var t = Linhas.De(i.Texto, e, i.Livre && r.X + r.Width < f.W - 6 ? double.PositiveInfinity : r.Width + 0.05);
                    foreach (var x in Linhar(t, e.Alinhar, r, r.Y, letra)) yield return x;
                    break;
                case Tipo.Anotacao:
                    yield return new Caminho(Forma.Arredondado(r, e.Raio), fundo, traco, e.Espessura);
                    var d = Forma.Dentro(r, e);
                    foreach (var x in Linhar(Linhas.De(i.Texto, e, d.Width), e.Alinhar, d, d.Y, letra)) yield return x;
                    break;
                case Tipo.Imagem: yield return new Figura(i.Imagem, null, r); break;
                default:
                    foreach (var x in Moldura(i, r)) yield return x;
                    foreach (var x in Conteudo(i, r, i.C?.Marcado == true)) yield return x;
                    break;
            }
        }

        static IEnumerable<Parte> Linhar(Linhas t, Alinhar a, Rect r, double y, Color cor)
        {
            for (int n = 0; n < t.Todas.Count; n++) if (t.Todas[n].Texto.Length > 0) yield return new Letras(t, n, t.Esquerda(n, a, r.X, r.Width), t.Base(n, y), cor);
        }

        // ---------------- campos de formulário (a mesma cara na tela e na aparência gravada no PDF) ----------------

        /// <summary>Fundo e borda. Por dentro da caixa: um leitor de PDF corta o que passa do campo.</summary>
        public static IEnumerable<Parte> Moldura(Item i, Rect r)
        {
            var e = i.E; Color? traco = Forma.Cor(e.Traco), fundo = Forma.Cor(e.Fundo); double m = traco == null ? 0 : e.Espessura / 2;
            var dentro = new Rect(r.X + m, r.Y + m, Math.Max(0.1, r.Width - 2 * m), Math.Max(0.1, r.Height - 2 * m));
            yield return new Caminho(i.Tipo == Tipo.CampoOpcao ? Forma.Oval(Quadrado(dentro)) : Forma.Reta(dentro), fundo, e.Espessura > 0 ? traco : null, e.Espessura);
            if (i.Tipo == Tipo.CampoLista)
            {
                double l = Math.Min(4.5, r.Height * 0.2), cx = r.Right - e.Espessura - 9, cy = r.Y + r.Height / 2;
                var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(new(cx - l, cy - l / 2), false, false); s.LineTo(new(cx, cy + l / 2), true, true); s.LineTo(new(cx + l, cy - l / 2), true, true); }
                g.Freeze();
                yield return new Caminho(g, null, Forma.Cor(e.Letra), 1.2);
            }
        }
        static Rect Quadrado(Rect r) { double l = Math.Min(r.Width, r.Height); return new(r.X + (r.Width - l) / 2, r.Y + (r.Height - l) / 2, l, l); }

        // o que os leitores de PDF (o do Chrome e o Acrobat) usam nas linhas de uma lista: as nossas caem no mesmo lugar, e nada anda ao clicar
        const double LinhaDaLista = 1.117, SubidaDaLista = 0.905;
        /// <summary>
        /// A letra que cabe no campo. Maior que a caixa, o leitor não escreve nada com o campo parado e corta a letra ao meio quando se clica nele: numa
        /// lista têm de caber pelo menos duas linhas; nos outros, uma.
        /// </summary>
        public static double Corpo(Item i, Rect r)
        {
            int n = i.Tipo == Tipo.CampoMultipla ? Math.Clamp(Forma.Itens(i.E.Itens).Length, 1, 2) : 1;
            return Math.Min(i.E.Corpo, Math.Max(4, Math.Floor((r.Height - 2 * i.E.Espessura) / (n * LinhaDaLista) * 100) / 100));
        }

        public static IEnumerable<Parte> Conteudo(Item i, Rect r, bool marcado)
        {
            var e = i.E with { Corpo = Corpo(i, r) }; var cor = Forma.Cor(e.Letra) ?? Colors.Black; double m = e.Espessura + 3;
            if (i.Tipo is Tipo.CampoMarcar or Tipo.CampoOpcao)
            {
                if (!marcado) yield break;
                var (g, risco) = Forma.Marcador(e.Marca, r);
                yield return risco == 0 ? new Caminho(g, cor) : new Caminho(g, null, cor, risco);
                yield break;
            }
            var d = new Rect(r.X + m, r.Y + m, Math.Max(1, r.Width - 2 * m), Math.Max(1, r.Height - 2 * m));
            if (i.Tipo == Tipo.CampoMultipla)
            {
                var todos = Forma.Itens(e.Itens); double passo = e.Corpo * LinhaDaLista, y = r.Y + e.Espessura;
                var escolhidos = Forma.Itens(i.C?.Valor);
                foreach (var item in todos)
                {
                    if (y + passo > r.Bottom - e.Espessura + 0.5) break;
                    bool este = escolhidos.Contains(item);
                    if (este) yield return new Caminho(Forma.Reta(new Rect(r.X + e.Espessura, y, r.Width - 2 * e.Espessura, passo)), Color.FromRgb(0x99, 0xC1, 0xDA));
                    var l = Linhas.De(item, e, double.PositiveInfinity);
                    yield return new Letras(l, 0, r.X + e.Espessura + 2, y + e.Corpo * SubidaDaLista, cor);
                    y += passo;
                }
                yield break;
            }
            var texto = i.Tipo == Tipo.CampoBotao ? string.IsNullOrEmpty(i.Texto) ? "Botão" : i.Texto : i.C?.Valor ?? "";
            if (texto == "") yield break;
            if (i.Tipo == Tipo.CampoArea) { foreach (var x in Linhar(Linhas.De(texto, e, d.Width), e.Alinhar, d, d.Y, cor)) if (((Letras)x).Base <= d.Bottom) yield return x; yield break; }
            var um = Linhas.De(texto.Replace('\n', ' '), e, double.PositiveInfinity);
            yield return new Letras(um, 0, um.Esquerda(0, e.Alinhar, d.X, d.Width), r.Y + r.Height / 2 + e.Corpo * 0.34, cor);
        }

        // ---------------- tela ----------------

        public static void Pintar(DrawingContext c, Parte p)
        {
            switch (p)
            {
                case Caminho x:
                    Pen caneta = null;
                    if (x.Risco is { } rc && x.Espessura > 0) { caneta = new Pen(Tokens.Pincel(rc), x.Espessura) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Miter }; caneta.Freeze(); }
                    c.DrawGeometry(x.Cheio is { } cheio ? Tokens.Pincel(cheio) : null, caneta, x.G); break;
                case Letras l: if (l.L.Desenho(l.I, new(l.X, l.Base)) is { } g) c.DrawGlyphRun(Tokens.Pincel(l.Cor), g); break;
                case Figura f: if ((f.Pronta ?? Midia.Tela(f.Chave)) is { } b) c.DrawImage(b, f.Onde); break;
            }
        }
    }
}
