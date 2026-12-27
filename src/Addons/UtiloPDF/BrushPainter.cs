using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// Spray e Óleo: a tinta é uma imagem transparente feita uma vez, a 220 pontos por polegada, com o sorteio preso ao Id do traço. A tela e o
    /// arquivo usam a mesma imagem, então o que se vê é o que sai.
    /// </summary>
    static class Tinta
    {
        const double PorPonto = 220 / 72.0;
        sealed class Feita { public BitmapSource Imagem; public Rect Onde; public double W, H; }
        static readonly ConditionalWeakTable<Item, Feita> _feitas = new();

        /// <summary>A imagem e o lugar dela na folha, em pontos.</summary>
        public static (BitmapSource Imagem, Rect Onde) De(Item i, Folha f)
        {
            if (_feitas.TryGetValue(i, out var p) && p.W == f.W && p.H == f.H) return (p.Imagem, p.Onde);
            var c = Forma.Caixa(i, f); double folga = i.E.Espessura * (i.E.Pincel == Pincel.Spray ? 1.9 : 0.8) + 2;
            var onde = Rect.Inflate(c, folga, folga);
            double k = Math.Min(PorPonto, Math.Sqrt(24e6 / Math.Max(1, onde.Width * onde.Height)));
            int w = Math.Max(1, (int)Math.Ceiling(onde.Width * k)), h = Math.Max(1, (int)Math.Ceiling(onde.Height * k));
            onde = new Rect(onde.X, onde.Y, w / k, h / k);
            var t = new Tela(w, h);
            var cor = Forma.Cor(i.E.Traco) ?? Colors.Black;
            var pts = Forma.Densos(Forma.Pontos(i, c), Math.Max(0.4, i.E.Espessura * (i.E.Pincel == Pincel.Spray ? 0.22 : 0.08)));
            int semente = 17; foreach (char x in i.Id) semente = semente * 31 + x;
            var r = new Random(semente); double e = i.E.Espessura;
            if (i.E.Pincel == Pincel.Spray)
                foreach (var q in pts)
                    for (int n = 0, ate = (int)Math.Clamp(10 + e * 1.6, 10, 60); n < ate; n++)
                    {
                        // mais denso no meio, ralo na borda
                        double a = r.NextDouble() * Math.PI * 2, d = Math.Sqrt(-2 * Math.Log(1 - r.NextDouble() * 0.985)) * e * 0.55;
                        t.Disco((q.X + Math.Cos(a) * d - onde.X) * k, (q.Y + Math.Sin(a) * d - onde.Y) * k, (0.28 + r.NextDouble() * 0.34) * Math.Clamp(e / 10, 0.7, 1.6) * k, cor, 0.35 + r.NextDouble() * 0.5);
                    }
            else
            {
                int cerdas = (int)Math.Clamp(e * 2.2, 6, 46);
                var lado = new double[cerdas]; var tom = new Color[cerdas]; var fase = new double[cerdas];
                for (int n = 0; n < cerdas; n++)
                {
                    lado[n] = ((n + 0.5) / cerdas - 0.5 + (r.NextDouble() - 0.5) / cerdas) * e; fase[n] = r.NextDouble() * 40;
                    double m = (r.NextDouble() - 0.5) * 0.36; byte C(byte v) => (byte)Math.Clamp(m > 0 ? v + (255 - v) * m : v * (1 + m), 0, 255);
                    tom[n] = Color.FromRgb(C(cor.R), C(cor.G), C(cor.B));
                }
                var dir = new Vector(1, 0); double anda = 0;
                for (int p2 = 0; p2 < pts.Count; p2++)
                {
                    var v = pts[Math.Min(p2 + 3, pts.Count - 1)] - pts[Math.Max(0, p2 - 3)]; if (v.Length > 0.01) { v.Normalize(); dir = v; }
                    if (p2 > 0) anda += (pts[p2] - pts[p2 - 1]).Length;
                    var nn = new Vector(-dir.Y, dir.X);
                    for (int n = 0; n < cerdas; n++)
                    {
                        // cada cerda perde e pega tinta de novo ao longo do caminho
                        double seco = 0.55 + 0.45 * Math.Sin((anda + fase[n]) / (e * 0.9 + 6)) * Math.Sin(fase[n] + anda / (e + 19));
                        var q = pts[p2] + nn * lado[n];
                        t.Disco((q.X - onde.X) * k, (q.Y - onde.Y) * k, e / cerdas * 0.95 * k, tom[n], 0.55 * seco + 0.2);
                    }
                }
            }
            var feita = new Feita { Imagem = t.Pronta(), Onde = onde, W = f.W, H = f.H };
            _feitas.AddOrUpdate(i, feita);
            return (feita.Imagem, onde);
        }

        /// <summary>Uma folha transparente em que se pingam discos de borda macia.</summary>
        sealed class Tela
        {
            readonly int _w, _h; readonly float[] _p;       // B, G, R e A já multiplicados
            public Tela(int w, int h) { _w = w; _h = h; _p = new float[w * h * 4]; }

            public void Disco(double cx, double cy, double raio, Color c, double forca)
            {
                int x0 = Math.Max(0, (int)Math.Floor(cx - raio - 1)), x1 = Math.Min(_w - 1, (int)Math.Ceiling(cx + raio + 1)), y0 = Math.Max(0, (int)Math.Floor(cy - raio - 1)), y1 = Math.Min(_h - 1, (int)Math.Ceiling(cy + raio + 1));
                float b = c.B / 255f, g = c.G / 255f, r = c.R / 255f;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        double dx = x + 0.5 - cx, dy = y + 0.5 - cy, d = raio + 0.5 - Math.Sqrt(dx * dx + dy * dy);
                        if (d <= 0) continue;
                        float a = (float)(Math.Min(1, d) * forca), f = 1 - a; int i = (y * _w + x) * 4;
                        _p[i] = _p[i] * f + b * a; _p[i + 1] = _p[i + 1] * f + g * a; _p[i + 2] = _p[i + 2] * f + r * a; _p[i + 3] = _p[i + 3] * f + a;
                    }
            }

            public BitmapSource Pronta()
            {
                var q = new byte[_p.Length];
                for (int i = 0; i < _p.Length; i += 4)
                {
                    float a = _p[i + 3]; if (a <= 0.002f) continue;
                    for (int n = 0; n < 3; n++) q[i + n] = (byte)Math.Clamp(_p[i + n] / a * 255 + 0.5f, 0, 255);
                    q[i + 3] = (byte)Math.Clamp(a * 255 + 0.5f, 0, 255);
                }
                var s = BitmapSource.Create(_w, _h, 96, 96, PixelFormats.Bgra32, null, q, _w * 4); s.Freeze();
                return s;
            }
        }
    }
}
