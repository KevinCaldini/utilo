using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// A forma de cada coisa posta na página, em pontos, com o y para baixo e a origem no canto de cima da folha. A tela e o arquivo saem
    /// destas mesmas formas: não há uma conta para ver e outra para gravar.
    /// </summary>
    static class Forma
    {
        public static Rect Caixa(Item i, Folha f) => new(i.X * f.W, i.Y * f.H, Math.Max(0, i.W * f.W), Math.Max(0, i.H * f.H));
        public static Color? Cor(string c) => CorDoBotao.Ler(c);

        /// <summary>
        /// O retângulo arredondado de raio constante: quatro curvas de Bézier de um quarto de círculo, sempre do mesmo tamanho nos dois sentidos.
        /// Esticar a caixa só alonga os lados retos. O raio nunca passa da metade do lado menor.
        /// </summary>
        public static Geometry Arredondado(Rect r, double raio)
        {
            raio = Math.Clamp(raio, 0, Math.Min(r.Width, r.Height) / 2);
            if (raio < 0.01) return Reta(r);
            const double k = 0.5522847498;      // a distância dos pontos de controle que faz da Bézier um quarto de círculo
            double c = raio * (1 - k), x = r.X, y = r.Y, d = r.Right, b = r.Bottom;
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(new(x + raio, y), true, true);
                s.LineTo(new(d - raio, y), true, false); s.BezierTo(new(d - c, y), new(d, y + c), new(d, y + raio), true, true);
                s.LineTo(new(d, b - raio), true, false); s.BezierTo(new(d, b - c), new(d - c, b), new(d - raio, b), true, true);
                s.LineTo(new(x + raio, b), true, false); s.BezierTo(new(x + c, b), new(x, b - c), new(x, b - raio), true, true);
                s.LineTo(new(x, y + raio), true, false); s.BezierTo(new(x, y + c), new(x + c, y), new(x + raio, y), true, true);
            }
            g.Freeze(); return g;
        }

        public static Geometry Reta(Rect r)
        {
            var g = new StreamGeometry();
            using (var s = g.Open()) { s.BeginFigure(r.TopLeft, true, true); s.PolyLineTo(new[] { r.TopRight, r.BottomRight, r.BottomLeft }, true, false); }
            g.Freeze(); return g;
        }

        public static Geometry Oval(Rect r)
        {
            const double k = 0.5522847498;
            double mx = r.X + r.Width / 2, my = r.Y + r.Height / 2, kx = r.Width / 2 * k, ky = r.Height / 2 * k;
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(new(r.Right, my), true, true);
                s.BezierTo(new(r.Right, my + ky), new(mx + kx, r.Bottom), new(mx, r.Bottom), true, true); s.BezierTo(new(mx - kx, r.Bottom), new(r.X, my + ky), new(r.X, my), true, true);
                s.BezierTo(new(r.X, my - ky), new(mx - kx, r.Y), new(mx, r.Y), true, true); s.BezierTo(new(mx + kx, r.Y), new(r.Right, my - ky), new(r.Right, my), true, true);
            }
            g.Freeze(); return g;
        }


        public static Point[] Pontos(Item i, Rect c)
        {
            var p = new Point[i.Pontos.Length / 2];
            for (int n = 0; n < p.Length; n++) p[n] = new(c.X + i.Pontos[2 * n] * c.Width, c.Y + i.Pontos[2 * n + 1] * c.Height);
            return p;
        }

        /// <summary>O traço liso do lápis: passa pelo meio de cada par de pontos, com o ponto como controle da curva.</summary>
        public static Geometry Suave(Point[] p)
        {
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                if (p.Length == 0) { }
                else if (p.Length < 3) { s.BeginFigure(p[0], false, false); s.LineTo(p.Length == 1 ? p[0] + new Vector(0.01, 0) : p[1], true, true); }
                else
                {
                    s.BeginFigure(p[0], false, false);
                    for (int i = 1; i < p.Length - 1; i++) s.QuadraticBezierTo(p[i], i == p.Length - 2 ? p[^1] : p[i] + (p[i + 1] - p[i]) / 2, true, true);
                }
            }
            g.Freeze(); return g;
        }

        /// <summary>Pena chata a 45 graus: grossa num sentido, fina no outro. Cada pedaço do traço é um paralelogramo.</summary>
        public static Geometry Caligrafia(Point[] p, double largura)
        {
            if (p.Length == 1) p = new[] { p[0], p[0] + new Vector(0.01, 0) };
            var pena = new Vector(largura, -largura) * 0.3536; var fina = new Vector(largura, largura) * 0.06;
            var g = new StreamGeometry { FillRule = FillRule.Nonzero };
            var lisos = Densos(p, Math.Max(0.6, largura / 5));
            using (var s = g.Open())
                for (int i = 1; i < lisos.Count; i++)
                {
                    Point a = lisos[i - 1], b = lisos[i];
                    // sempre no mesmo sentido: com sentidos opostos, dois pedaços que se cruzam se apagariam
                    var pts = Casca(new[] { a + pena, a - pena, b + pena, b - pena, a + fina, a - fina, b + fina, b - fina });
                    s.BeginFigure(pts[0], true, true); s.PolyLineTo(pts.Skip(1).ToList(), false, false);
                }
            g.Freeze(); return g;
        }

        static List<Point> Casca(Point[] p)
        {
            Array.Sort(p, (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
            var h = new List<Point>();
            for (int volta = 0; volta < 2; volta++)
            {
                int de = h.Count;
                foreach (var x in volta == 0 ? p : p.Reverse())
                {
                    while (h.Count >= de + 2 && Vector.CrossProduct(h[^1] - h[^2], x - h[^2]) <= 0) h.RemoveAt(h.Count - 1);
                    h.Add(x);
                }
                h.RemoveAt(h.Count - 1);
            }
            return h.Count > 0 ? h : new List<Point> { p[0] };
        }

        /// <summary>O caminho liso em pontos vizinhos a no máximo "passo" um do outro.</summary>
        public static List<Point> Densos(Point[] p, double passo)
        {
            var r = new List<Point> { p[0] };
            void Ate(Point b) { var a = r[^1]; int n = Math.Clamp((int)Math.Ceiling((b - a).Length / passo), 1, 4000); for (int i = 1; i <= n; i++) r.Add(a + (b - a) * i / n); }
            if (p.Length < 3) { for (int i = 1; i < p.Length; i++) Ate(p[i]); return r; }
            var de = p[0];
            for (int i = 1; i < p.Length - 1; i++)
            {
                var ate = i == p.Length - 2 ? p[^1] : p[i] + (p[i + 1] - p[i]) / 2;
                for (int t = 1; t <= 6; t++) { double u = t / 6.0, v = 1 - u; Ate(new(v * v * de.X + 2 * v * u * p[i].X + u * u * ate.X, v * v * de.Y + 2 * v * u * p[i].Y + u * u * ate.Y)); }
                de = ate;
            }
            return r;
        }

        /// <summary>A linha e, se pedida, a ponta de seta cheia.</summary>
        public static (Geometry Traco, Geometry Ponta) Linha(Point a, Point b, double espessura, bool seta)
        {
            var v = b - a; double l = v.Length;
            if (!seta || l < 0.5) return (Trecho(a, b), null);
            v /= l; double t = Math.Min(l, 6 + espessura * 3); var n = new Vector(-v.Y, v.X) * t * 0.42; var pe = b - v * t;
            var g = new StreamGeometry();
            using (var s = g.Open()) { s.BeginFigure(b, true, true); s.PolyLineTo(new[] { pe + n, pe - n }, false, false); }
            g.Freeze();
            return (Trecho(a, b - v * t * 0.8), g);
        }
        static Geometry Trecho(Point a, Point b) { var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(a, false, false); s.LineTo(b, true, false); } g.Freeze(); return g; }

        /// <summary>O visto, o ponto ou o X de um campo de marcar. Vazio: a espessura do risco; cheio: 0.</summary>
        public static (Geometry G, double Risco) Marcador(Marca m, Rect r)
        {
            double l = Math.Min(r.Width, r.Height); var o = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            if (m == Marca.Ponto) return (Oval(new Rect(o.X - l * 0.24, o.Y - l * 0.24, l * 0.48, l * 0.48)), 0);
            Point P(double x, double y) => new(o.X + x * l, o.Y + y * l);
            var g = new StreamGeometry();
            using (var s = g.Open())
                if (m == Marca.Check) { s.BeginFigure(P(-0.27, 0.02), false, false); s.LineTo(P(-0.08, 0.21), true, true); s.LineTo(P(0.28, -0.2), true, true); }
                else { s.BeginFigure(P(-0.23, -0.23), false, false); s.LineTo(P(0.23, 0.23), true, true); s.BeginFigure(P(0.23, -0.23), false, false); s.LineTo(P(-0.23, 0.23), true, true); }
            g.Freeze(); return (g, l * 0.12);
        }

        // ---------------- texto dentro das caixas ----------------

        public const double Recuo = 6;
        /// <summary>A área do texto de uma anotação: a borda e um respiro igual dos quatro lados.</summary>
        public static Rect Dentro(Rect r, Estilo e) { double m = Recuo + e.Espessura / 2; return new(r.X + m, r.Y + m, Math.Max(1, r.Width - 2 * m), Math.Max(1, r.Height - 2 * m)); }

        /// <summary>A caixa que um texto livre ou uma anotação precisa: o texto livre abraça a frase; a outra só cresce para baixo.</summary>
        public static Item Medir(Item i, Folha f)
        {
            if (i.Tipo == Tipo.Texto)
            {
                double max = Math.Max(20, f.W * (1 - i.X) - 4);
                var l = Linhas.De(i.Texto, i.E, i.Livre ? double.PositiveInfinity : i.W * f.W);
                if (i.Livre && l.Largura > max) l = Linhas.De(i.Texto, i.E, max);
                return i with { W = i.Livre ? Math.Max(l.Largura, i.E.Corpo * 0.5) / f.W : i.W, H = l.Altura / f.H };
            }
            if (i.Tipo is Tipo.CampoMultipla or Tipo.CampoLista)
            {
                // menor que isto, nem uma letra pequena caberia: a lista abre com duas linhas à vista, e o dropdown com uma
                double menor = (i.Tipo == Tipo.CampoMultipla ? Math.Clamp(Itens(i.E.Itens).Length, 1, 2) : 1) * Math.Min(i.E.Corpo, 8) * 1.12 + 2 * i.E.Espessura; if (i.H * f.H >= menor - 0.01) return i;
                return i with { H = menor / f.H, Y = Math.Min(i.Y, Math.Max(0, 1 - menor / f.H)) };
            }
            if (i.Tipo != Tipo.Anotacao) return i;
            var c = Caixa(i, f); var d = Dentro(c, i.E);
            double falta = Linhas.De(i.Texto, i.E, d.Width).Altura - d.Height;
            return falta <= 0 ? i : i with { H = (c.Height + falta) / f.H };
        }

        /// <summary>
        /// O mesmo objeto noutra medida, com o canto de cima parado. No texto, a altura é o tamanho da letra; na anotação, a caixa nunca fica menor
        /// que o que está escrito.
        /// </summary>
        public static Item Dimensionar(Item i, Folha f, double w, double h)
        {
            var c = Caixa(i, f); double menor = i.Tipo is Tipo.Linha or Tipo.Lapis ? 0.01 : 4; w = Math.Clamp(w, menor, f.W); h = Math.Clamp(h, menor, f.H);
            if (i.Tipo == Tipo.Texto)
            {
                if (Math.Abs(h - c.Height) > 0.01 && c.Height > 0) { double k = Math.Clamp(i.E.Corpo * h / c.Height, 4, 200) / i.E.Corpo; return Medir(i with { W = i.W * k, E = i.E with { Corpo = i.E.Corpo * k } }, f); }
                return Medir(i with { W = w / f.W, Livre = false }, f);
            }
            var e = i.E; if (!e.RaioFixo && i.Tipo is Tipo.Arredondado or Tipo.Anotacao) e = e with { Raio = Math.Clamp(e.Raio * Math.Min(w, h) / Math.Max(1, Math.Min(c.Width, c.Height)), 0, 400) };
            return Medir(i with { W = w / f.W, H = h / f.H, X = Math.Min(i.X, Math.Max(0, 1 - w / f.W)), Y = Math.Min(i.Y, Math.Max(0, 1 - h / f.H)), E = e }, f);
        }

        public static string[] Itens(string t) => (t ?? "").Split(new[] { ';', '\n' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }
}
