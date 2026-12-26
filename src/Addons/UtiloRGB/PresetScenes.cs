using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using static Utilo.Addons.Rgb.SceneKit;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// A cena de cada efeito do Utilo nos cartões: o mesmo ritmo e as mesmas cores que vão para as luzes, desenhados como paisagem. Cada uma é uma
    /// conta do instante, sem nada guardado entre um quadro e outro: parar de desenhar é parar de gastar.
    /// </summary>
    static class PresetScenes
    {
        /// <summary>O que uma cena recebe. "U" é a medida dos traços: 1 num cartão de 190 de altura.</summary>
        readonly record struct Quadro(DrawingContext D, double W, double H, double U, double T, Color[] C)
        {
            public long Volta => (long)Math.Floor(T);
            public double F => Resto(T);
            public void Fundo(Brush b) => D.DrawRectangle(b, null, new Rect(0, 0, W, H));
        }

        /// <param name="t">As voltas do efeito desde o começo.</param>
        public static void Desenhar(string id, DrawingContext d, double w, double h, double t, Color[] cores)
        {
            var q = new Quadro(d, w, h, Math.Clamp(h / 190, 0.5, 1.5), t, cores);
            switch (id)
            {
                case "aurora": Aurora(q); break;
                case "mare" or "correnteza": Mare(q); break;
                case "nevoa" or "neblina": Nevoa(q); break;
                case "chuva" or "gota": Gotas(q); break;
                case "brasa": Brasa(q); break;
                case "pordosol": PorDoSol(q); break;
                case "neon": Neon(q); break;
                case "cometa": Cometa(q); break;
                case "estrelas": Estrelas(q); break;
                case "tempestade": Tempestade(q); break;
                case "vagalumes": Vagalumes(q); break;
                case "coracao": Coracao(q); break;
            }
        }

        /// <summary>O instante que mostra bem o efeito parado, em voltas.</summary>
        public static double Parada(string id) => id switch { "coracao" => 0.08, "cometa" => 0.62, "tempestade" => 5.33, "gota" or "chuva" => 7.45, "neon" => 3.3, _ => 2.35 };

        static void Ceu(in Quadro q, int quantas, int semente, double ate, double forca = 1)
        {
            for (int i = 0; i < quantas; i++)
            {
                double r = Acaso(i, semente + 2), pisca = 0.5 + 0.5 * Sen(q.T * (0.25 + 0.5 * Acaso(i, semente + 3)) + Acaso(i, semente + 4));
                Bola(q.D, q.W * Acaso(i, semente), q.H * ate * Acaso(i, semente + 1), q.U * (0.45 + 0.55 * r * r), Colors.White, forca * (0.25 + 0.6 * pisca));
            }
        }

        // cortinas feitas de muitos raios altos e finos, mais fortes embaixo; o alto delas puxa para o violeta
        static void Aurora(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H, t = q.T;
            q.Fundo(Degrade(false, (Escuro(Da(c, 2), 0.13), 0), (Escuro(Da(c, 1), 0.17), 0.6), (Escuro(Da(c, 0), 0.20), 1)));
            Ceu(q, (int)(w / 11), 31, 0.6, 0.8);
            int n = (int)Math.Clamp(w / (7 * q.U), 24, 90);
            for (int k = 0; k < 3; k++)
            {
                double lado = k == 1 ? -1 : 1;
                for (int i = 0; i <= n; i++)
                {
                    double u = (double)i / n, x = w * (u * 1.1 - 0.05) + w * 0.02 * Sen(u * 2 + t * 0.3 + k * 0.2);
                    double pe = h * (0.50 + 0.12 * k) + h * 0.11 * Sen(u * w / h * 0.42 - lado * t * 0.42 + k * 0.37) + h * 0.045 * Sen(u * w / h * 1.1 + t * 0.27 + k * 0.6);
                    double onda = 0.5 + 0.5 * Sen(u * w / h * 0.5 + lado * t * 0.36 + k * 0.41), raio = 0.78 + 0.22 * Sen(u * w / h * 5.3 + t * 0.7 * lado + k * 0.3), a = (0.10 + 0.90 * onda * onda) * raio * (1 - k * 0.16);
                    double alto = h * (0.40 + 0.20 * onda), rx = w / n * 2.1; var baixo = Meio(Da(c, 0), Da(c, 1), 0.5 + 0.5 * Sen(u * 0.7 + t * 0.21 + k * 0.33)); var topo = Meio(Da(c, 2), Da(c, 3), 0.5 + 0.5 * Sen(u * 0.9 - t * 0.17 + k * 0.4));
                    Halo(q.D, x, pe - alto * 0.62, rx, alto * 0.62, topo, a * 0.40);
                    Halo(q.D, x, pe - alto * 0.16, rx, alto * 0.42, baixo, a * 0.62);
                }
            }
            Serra(q, 0.86, 0.07, 5, Color.FromRgb(3, 7, 14));
        }

        static void Serra(in Quadro q, double onde, double alta, int semente, Color cor)
        {
            var p = new List<Point> { new(0, q.H) }; int n = (int)Math.Clamp(q.W / 14, 12, 60);
            for (int i = 0; i <= n; i++) { double x = (double)i / n * q.W / q.H; p.Add(new(q.W * i / n, q.H * (onde + alta * (0.62 * Sen(x * 0.31 + semente * 0.13) + 0.3 * Sen(x * 0.83 + semente * 0.37) + 0.14 * Sen(x * 2.3))))); }
            p.Add(new(q.W, q.H)); q.D.DrawGeometry(Liso(cor), null, Forma(true, p, true));
        }

        // cinco ondas uma na frente da outra, em sentidos alternados, com a espuma na crista
        static void Mare(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H; var fim = Da(c, c.Length - 1);
            q.Fundo(Degrade(false, (Escuro(c[0], 0.16), 0), (Meio(Escuro(c[0], 0.42), Escuro(Da(c, 1), 0.5), 0.5), 0.62), (Escuro(c[0], 0.3), 1)));
            Ceu(q, (int)(w / 16), 77, 0.3, 0.6);
            double lx = w * 0.74, ly = h * 0.24; Halo(q.D, lx, ly, h * 0.62, h * 0.62, Da(c, 1), 0.42); Halo(q.D, lx, ly, h * 0.24, h * 0.24, Claro(fim, 0.55), 0.7); Bola(q.D, lx, ly, h * 0.062, Claro(fim, 0.88));
            int n = (int)Math.Clamp(w / 5, 30, 140);
            for (int k = 0; k < 5; k++)
            {
                double pe = h * (0.36 + 0.105 * k), alta = h * (0.036 + 0.011 * k), larga = 0.62 - 0.07 * k, anda = q.T * (0.22 + 0.05 * k) * (k % 2 == 0 ? 1 : -1), sobe = h * 0.014 * Sen(q.T * 0.5 + k * 0.23);
                var crista = new Point[n + 1];
                for (int i = 0; i <= n; i++) { double x = (double)i / n * w / h; crista[i] = new(w * i / n, pe + sobe + alta * Sen(x * larga - anda + k * 0.31) + alta * 0.38 * Sen(x * larga * 2.3 + anda * 1.4 + k * 0.17)); }
                var corpo = new List<Point>(n + 3) { new(0, h + 2) }; corpo.AddRange(crista); corpo.Add(new(w, h + 2));
                var cor = Reta(c, 0.12 + 0.22 * k);
                q.D.DrawGeometry(Degrade(false, (Escuro(cor, 0.92), 0), (Escuro(cor, 0.50), 0.32), (Escuro(Meio(cor, c[0], 0.5), 0.26), 1)), null, Forma(true, corpo, true));
                var linha = Forma(false, crista, true); q.D.DrawGeometry(null, Pena(Claro(cor, 0.35), 0.16, 5 * q.U), linha); q.D.DrawGeometry(null, Pena(Claro(cor, 0.62), 0.75, 1.3 * q.U), linha);
            }
        }

        // nuvens de luz grandes que se cruzam devagar, e fiapos claros por cima
        static void Nevoa(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H, t = q.T * 0.42;
            q.Fundo(Degrade(false, (Escuro(c[0], 0.16), 0), (Escuro(Da(c, 2), 0.20), 1)));
            for (int i = 0; i < 12; i++)
            {
                double a = Acaso(i, 41), b = Acaso(i, 42), v = 0.10 + 0.16 * Acaso(i, 43), r = h * (0.46 + 0.34 * Acaso(i, 44));
                Halo(q.D, w * (0.5 + 0.60 * Sen(t * v + a)), h * (0.48 + 0.42 * Sen(t * v * 1.3 + b)), r * (1.2 + 0.12 * w / h), r, Da(c, i), 0.40 + 0.16 * Sen(t * 0.4 + a * 3));
            }
            for (int i = 0; i < 9; i++)
            {
                double y = h * (0.12 + 0.68 * Acaso(i, 45)), v = 0.05 + 0.06 * Acaso(i, 46), x = w * (Resto(t * v * (i % 2 == 0 ? 1 : -1) + Acaso(i, 47)) * 1.8 - 0.4);
                Halo(q.D, x, y + h * 0.05 * Sen(t * 0.3 + i * 0.3), h * (0.75 + 0.5 * Acaso(i, 48)), h * (0.07 + 0.07 * Acaso(i, 49)), Claro(Da(c, i + 1), 0.45), 0.26 + 0.10 * Sen(t * 0.5 + i * 0.21));
            }
        }

        // a gota cai, brilha ao tocar a água e abre os anéis, vistos um pouco de lado
        static void Gotas(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H; var fundo = c[0];
            q.Fundo(Degrade(false, (Escuro(fundo, 0.08), 0), (Escuro(fundo, 0.19), 0.45), (Escuro(fundo, 0.36), 1)));
            Halo(q.D, w * 0.5, h * 0.95, w * 0.7, h * 0.55, c[0], 0.20);
            Point Onde(long n) => new(w * (0.10 + 0.80 * Resto(0.17 + n * 0.382)), h * (0.36 + 0.36 * Acaso(n, 2)));
            for (int g = 5; g >= 0; g--)
            {
                long n = q.Volta - g; double idade = (g + q.F) / 4.6; if (idade >= 1) continue;
                var p = Onde(n); var cor = Da(c, n); double some = Math.Pow(1 - idade, 1.6), abre = 1 - Math.Pow(1 - idade, 2.1);
                Halo(q.D, p.X, p.Y, h * (0.16 + 0.80 * abre), h * (0.07 + 0.34 * abre), cor, 0.44 * some);
                for (int j = 0; j < 4; j++)
                {
                    double r = h * 0.82 * (abre - j * 0.13); if (r <= h * 0.012) continue;
                    double a = some * (1 - j * 0.22);
                    foreach (var pena in new[] { Pena(cor, a * 0.16, 8 * q.U), Pena(cor, a * 0.45, 3.4 * q.U), Pena(Claro(cor, 0.55), a, 1.3 * q.U) }) q.D.DrawEllipse(null, pena, p, r, r * 0.40);
                }
                double bate = Math.Max(0, 1 - idade * 9); Halo(q.D, p.X, p.Y, h * 0.20, h * 0.12, Claro(cor, 0.6), bate);
            }
            // a próxima, ainda no ar
            double cai = (q.F - 0.55) / 0.45;
            if (cai > 0)
            {
                var p = Onde(q.Volta + 1); var cor = Da(c, q.Volta + 1); double y = p.Y - h * 0.95 * (1 - cai * cai), cauda = h * (0.05 + 0.13 * cai);
                q.D.DrawRoundedRectangle(Degrade(false, (Color.FromArgb(0, cor.R, cor.G, cor.B), 0), (Claro(cor, 0.5), 1)), null, new Rect(p.X - 1.2 * q.U, y - cauda, 2.4 * q.U, cauda), 1.2 * q.U, 1.2 * q.U);
                Halo(q.D, p.X, y, 8 * q.U, 8 * q.U, cor, 0.6); Bola(q.D, p.X, y, 2 * q.U, Claro(cor, 0.8));
            }
        }

        // o calor por baixo, as pedras escuras com a brasa acesa nas frestas e as fagulhas que sobem
        static void Brasa(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H, t = q.T, respira = 0.5 + 0.5 * Sen(t * 0.5); var quente = Da(c, c.Length - 1); var meio = Da(c, 1);
            q.Fundo(Degrade(false, (Color.FromRgb(10, 3, 4), 0), (Escuro(c[0], 0.42), 0.55), (Escuro(meio, 0.42), 1)));
            Halo(q.D, w * 0.5, h * 0.92, w * 0.72, h * (0.80 + 0.06 * respira), meio, 0.62 + 0.14 * respira);
            for (int i = 0; i < 16; i++)
            {
                double v = Resto(t * (0.16 + 0.12 * Acaso(i, 51)) + Acaso(i, 52)), x = w * ((i + 0.5) / 16 + 0.05 * Sen(t * 0.2 + i * 0.37)), a = Math.Sin(Math.PI * v);
                Halo(q.D, x + h * 0.05 * Sen(v * 1.2 + i * 0.4), h * (0.80 - 0.50 * v), h * (0.17 - 0.07 * v), h * (0.30 - 0.06 * v), Meio(quente, c[0], v * 1.1), a * 0.34);
            }
            int n = (int)Math.Clamp(w / (h * 0.21), 6, 22);
            for (int linha = 0; linha < 3; linha++)
                for (int i = -1; i <= n; i++)
                {
                    long k = linha * 100 + i; double r = h * (0.095 + 0.075 * Acaso(k, 53)), x = w * (i + 0.5 * (linha % 2) + 0.5 * Acaso(k, 54)) / n, y = h * (0.70 + 0.125 * linha + 0.06 * Acaso(k, 55)), calor = Math.Pow(0.5 + 0.5 * Sen(t * (0.22 + 0.25 * Acaso(k, 56)) + Acaso(k, 57)), 1.6);
                    Halo(q.D, x, y - r * 0.15, r * 1.75, r * 1.5, Meio(meio, quente, calor), 0.35 + 0.65 * calor);
                    var pedra = Pedra(x, y, r, k);
                    q.D.DrawGeometry(Degrade(false, (Meio(Color.FromRgb(30, 9, 7), meio, 0.05 + 0.40 * calor), 0), (Color.FromRgb(20, 7, 7), 0.42), (Meio(Color.FromRgb(16, 5, 5), c[0], 0.6 * calor), 1)), Pena(Meio(meio, quente, calor), 0.25 + 0.65 * calor, 1.1 * q.U), pedra);
                }
            for (int i = 0; i < 34; i++)
            {
                double v = Resto(t * (0.13 + 0.17 * Acaso(i, 61)) + Acaso(i, 62)), x = w * Acaso(i, 63) + h * (0.10 * Sen(v * 1.4 + Acaso(i, 64)) + 0.10 * v), y = h * (0.74 - 0.82 * v), a = Math.Min(1, v * 8) * (1 - v * v), r = q.U * (0.7 + 1.0 * Acaso(i, 65)) * (1 - v * 0.5);
                Halo(q.D, x, y, r * 6, r * 6, meio, a * 0.5); Bola(q.D, x, y, r, Meio(Claro(quente, 0.45), meio, v), a);
            }
        }

        /// <summary>Um pedaço de carvão: oito lados tortos com os cantos gastos, sempre o mesmo para o mesmo número.</summary>
        static Geometry Pedra(double x, double y, double r, long k)
        {
            const int Lados = 8; Point P(int i) { i %= Lados; double a = (i + 0.55 * (Acaso(k * 17 + i, 58) - 0.5)) / Lados * Math.PI * 2, l = r * (0.80 + 0.34 * Acaso(k * 17 + i, 59)); return new(x + l * 1.12 * Math.Cos(a), y + l * 0.80 * Math.Sin(a)); }
            static Point Entre(Point a, Point b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
            var g = new StreamGeometry();
            using (var o = g.Open()) { o.BeginFigure(Entre(P(0), P(1), 0.25), true, true); for (int i = 1; i <= Lados; i++) { o.LineTo(Entre(P(i - 1), P(i), 0.75), true, true); o.QuadraticBezierTo(P(i), Entre(P(i), P(i + 1), 0.25), true, true); } }
            g.Freeze(); return g;
        }

        // o sol encostado na água, as faixas de nuvem passando e o reflexo tremendo
        static void PorDoSol(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H, t = q.T, mar = h * 0.64, v = 0.035 * Sen(t * 0.20), v2 = 0.03 * Sen(t * 0.27 + 0.3); var roxo = Da(c, 2); var rosa = Da(c, 1); var laranja = c[0]; var ouro = Claro(Da(c, 3), 0.25);
            q.D.DrawRectangle(Degrade(false, (Escuro(roxo, 0.34), 0), (Escuro(Meio(roxo, rosa, 0.25 + v2 * 3), 0.72), 0.28 + v), (Meio(rosa, roxo, 0.12), 0.54 + v2), (Meio(laranja, rosa, 0.25), 0.78 + v), (ouro, 1)), null, new Rect(0, 0, w, mar + 1));
            double sx = w * 0.5, sy = mar - h * 0.10 + h * 0.012 * Sen(t * 0.25), r = h * 0.165;
            Halo(q.D, sx, sy, h * 1.05, h * 0.62, laranja, 0.55); Halo(q.D, sx, sy, h * 0.42, h * 0.42, ouro, 0.75);
            q.D.PushClip(new RectangleGeometry(new Rect(0, 0, w, mar)));
            q.D.DrawEllipse(Degrade(false, (Claro(ouro, 0.72), 0), (Claro(laranja, 0.38), 0.62), (Meio(laranja, rosa, 0.35), 1)), null, new Point(sx, sy), r, r);
            for (int i = 0; i < 13; i++)
            {
                double alto = Acaso(i, 71), y = mar * (0.12 + 0.80 * alto), larga = h * (0.45 + 0.75 * Acaso(i, 72)), x = (w + larga * 2) * Resto(t * (0.010 + 0.018 * Acaso(i, 73)) + Acaso(i, 74)) - larga;
                Halo(q.D, x, y, larga, h * (0.020 + 0.022 * Acaso(i, 75)), i % 3 == 0 ? Escuro(roxo, 0.62) : Meio(rosa, ouro, alto), i % 3 == 0 ? 0.55 : 0.60);
            }
            q.D.Pop();
            q.D.DrawRectangle(Degrade(false, (Meio(laranja, rosa, 0.4), 0), (Escuro(Meio(rosa, roxo, 0.55), 0.62), 0.35), (Escuro(roxo, 0.28), 1)), null, new Rect(0, mar, w, h - mar));
            for (int i = 0; i < 15; i++)
            {
                double p = (i + 0.5) / 15, y = mar + (h - mar) * Math.Pow(p, 1.35), larga = r * (0.75 + 0.9 * p) * (0.62 + 0.38 * Sen(t * 0.6 + i * 0.37)), x = sx + r * 0.16 * Sen(t * 0.4 + i * 0.61);
                Halo(q.D, x, y, larga * 1.5, h * (0.010 + 0.014 * p), Meio(ouro, laranja, p), 0.95 - 0.55 * p);
            }
            for (int i = 0; i < 26; i++) { double p = Acaso(i, 76), x = w * Resto(Acaso(i, 77) + t * 0.006 * (i % 2 == 0 ? 1 : -1)); Halo(q.D, x, mar + (h - mar) * (0.06 + 0.9 * p), h * (0.05 + 0.10 * p), h * 0.007, Claro(rosa, 0.35), 0.34 * (0.5 + 0.5 * Sen(t * 0.5 + p * 7))); }
        }

        // anéis de néon que nascem no centro, cada volta de uma cor
        static void Neon(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H, x = w / 2, y = h * 0.46, longe = Math.Sqrt(w * w + h * h) * 0.5; var d = q.D;
            q.Fundo(Degrade(false, (Color.FromRgb(9, 6, 20), 0), (Color.FromRgb(14, 7, 28), 1)));
            const int Aneis = 5; double anda = q.T * 0.55, passo = 1.0 / Aneis;
            double ini = Resto(anda * Aneis) * passo; long nasceu = (long)Math.Floor(anda * Aneis);
            for (int i = Aneis - 1; i >= 0; i--)
            {
                double p = ini + i * passo, r = longe * Math.Pow(p, 1.25), a = Math.Min(1, p * 7) * Math.Pow(1 - p, 0.7); if (a <= 0.01) continue;
                var cor = Da(c, nasceu - i);
                Halo(d, x, y, r + h * 0.30, r + h * 0.30, cor, a * 0.20);
                SceneKit.Neon(cor, a, q.U * (0.8 + 0.5 * p), pena => d.DrawEllipse(null, pena, new Point(x, y), r, r), 1.9);
            }
            double pulsa = Math.Pow(1 - Resto(anda * Aneis), 1.6); var nova = Da(c, nasceu);
            Halo(d, x, y, h * (0.24 + 0.10 * pulsa), h * (0.24 + 0.10 * pulsa), nova, 0.45 + 0.45 * pulsa); Bola(d, x, y, h * (0.018 + 0.010 * pulsa), Claro(nova, 0.8));
        }

        // a cabeça branca, a cauda que afina e as faíscas que ficam para trás
        static void Cometa(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H, u = q.U; var frio = Da(c, 1);
            q.Fundo(Degrade(false, (Color.FromRgb(5, 7, 20), 0), (Escuro(frio, 0.20), 1)));
            Halo(q.D, w * 0.2, h * 0.9, w * 0.6, h * 0.6, frio, 0.16); Halo(q.D, w * 0.9, h * 0.1, w * 0.5, h * 0.6, Da(c, 2), 0.10);
            Ceu(q, (int)(w / 7), 91, 1, 0.75);
            for (int g = 0; g < 2; g++)
            {
                double p = q.T * 0.5 + g * 0.5; long n = (long)Math.Floor(p) * 2 + g; double f = p - Math.Floor(p), anda = f * 1.7 - 0.30, caida = h * (0.10 + 0.12 * Acaso(n, 92));
                // o primeiro passa no alto, o seguinte mais embaixo
                var cor = Da(c, n + 1); double x0 = -0.1 * w, y0 = h * (g == 0 ? 0.50 : 0.74), dx = w * 1.2, dy = -h * 0.34 - caida, graus = Math.Atan2(dy, dx) * 180 / Math.PI, x = x0 + dx * anda, y = y0 + dy * anda, cauda = Math.Max(h * 1.3, w * 0.55);
                if (x - cauda > w * 1.05 || x < -h * 0.3) continue;
                q.D.PushTransform(new MatrixTransform(Virar(x, y, graus)));
                Halo(q.D, -cauda * 0.30, 0, cauda * 0.50, 26 * u, cor, 0.20);
                foreach (var (meia, a, claro, comp) in new[] { (16.0, 0.24, 0.0, 1.0), (9.5, 0.45, 0.15, 0.86), (4.6, 0.95, 0.65, 0.62) })
                {
                    double m = meia * u, l = cauda * comp; var k = Claro(cor, claro);
                    var forma = new StreamGeometry(); using (var o = forma.Open()) { o.BeginFigure(new(-l, 0), true, true); o.BezierTo(new(-l * 0.5, -m * 0.30), new(-m * 2.2, -m), new(0, -m), true, true); o.ArcTo(new(0, m), new(m, m), 0, false, SweepDirection.Clockwise, true, true); o.BezierTo(new(-m * 2.2, m), new(-l * 0.5, m * 0.30), new(-l, 0), true, true); }
                    forma.Freeze();
                    Color A(double x) => Color.FromArgb((byte)(x * a * 255), k.R, k.G, k.B);
                    q.D.DrawGeometry(Degrade(true, (A(0), 0), (A(0.10), 0.35), (A(0.42), 0.72), (A(1), 1)), null, forma);
                }
                for (int i = 0; i < 20; i++)
                {
                    double v = Resto(q.T * (0.5 + 0.5 * Acaso(i, 94)) + Acaso(i, 95)), px = -cauda * (0.05 + 0.85 * v), py = (Acaso(i, 96) - 0.5) * (6 + 22 * v) * u;
                    Bola(q.D, px, py, u * (0.5 + 0.7 * Acaso(i, 97)), Claro(cor, 0.6), (1 - v) * 0.85);
                }
                Halo(q.D, 0, 0, 52 * u, 52 * u, cor, 0.60); Halo(q.D, 0, 0, 19 * u, 19 * u, Claro(cor, 0.7), 0.95); Bola(q.D, 0, 0, 4.8 * u, Colors.White);
                q.D.Pop();
            }
        }
        static Matrix Virar(double x, double y, double graus) { var m = Matrix.Identity; m.Rotate(graus); m.Translate(x, y); return m; }

        // a via láctea ao fundo, estrelas de muitos tamanhos, algumas com raios, e de vez em quando uma cadente
        static void Estrelas(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H, u = q.U; var azul = c[0];
            q.Fundo(Degrade(false, (Color.FromRgb(4, 6, 22), 0), (Escuro(azul, 0.42), 0.62), (Meio(Escuro(azul, 0.62), Color.FromRgb(58, 28, 96), 0.45), 1)));
            for (int i = 0; i < 13; i++)
            {
                double p = (i + 0.5) / 13, x = w * (p * 1.2 - 0.1), y = h * (0.86 - 0.72 * p + 0.07 * Sen(p * 2.1 + q.T * 0.02)), r = h * (0.20 + 0.14 * Acaso(i, 101));
                Halo(q.D, x, y, r * 1.7, r, i % 3 == 0 ? Color.FromRgb(150, 96, 214) : Da(c, 2), 0.15 + 0.05 * Sen(q.T * 0.12 + i * 0.2));
            }
            int n = (int)Math.Clamp(w * h / (330 * u * u), 60, 330);
            for (int i = 0; i < n; i++)
            {
                // metade se junta na faixa clara
                double a = Acaso(i, 102), x = w * a, y = h * (i % 2 == 0 ? Acaso(i, 103) : 0.80 - 0.66 * a + 0.30 * (Acaso(i, 103) - 0.5)), r = Acaso(i, 104), pisca = 0.5 + 0.5 * Sen(q.T * (0.22 + 0.55 * Acaso(i, 105)) + Acaso(i, 106));
                Bola(q.D, x, y, u * (0.42 + 0.85 * r * r * r), i % 5 == 0 ? Da(c, 3) : i % 3 == 0 ? Da(c, 2) : Colors.White, (0.30 + 0.70 * pisca * pisca) * (0.55 + 0.45 * r));
            }
            int grandes = (int)Math.Clamp(w / (h * 0.21), 5, 15);
            for (int i = 0; i < grandes; i++)
            {
                double x = w * (i + 0.15 + 0.7 * Acaso(i, 111)) / grandes, y = h * (0.10 + 0.56 * Acaso(i, 112)), pisca = Math.Pow(0.5 + 0.5 * Sen(q.T * (0.30 + 0.25 * Acaso(i, 113)) + Acaso(i, 114)), 2), r = u * (4.5 + 5.5 * Acaso(i, 115)) * (0.45 + 0.55 * pisca); var cor = Da(c, 1 + i % 3);
                Halo(q.D, x, y, r * 2.1, r * 2.1, cor, 0.16 + 0.44 * pisca); Raios(q.D, x, y, r, Claro(cor, 0.5), 0.35 + 0.65 * pisca); Bola(q.D, x, y, u * 1.15, Colors.White);
            }
            double vez = q.T / 2.6; long k = (long)Math.Floor(vez); double f = (vez - k) / 0.34;
            if (f < 1)
            {
                double x = w * (0.12 + 0.5 * Acaso(k, 121)) + w * 0.42 * Suave(f), y = h * (0.08 + 0.18 * Acaso(k, 122)) + h * 0.34 * Suave(f), a = Math.Sin(Math.PI * f), l = h * 0.55 * a;
                q.D.PushTransform(new MatrixTransform(Virar(x, y, Math.Atan2(h * 0.34, w * 0.42) * 180 / Math.PI)));
                q.D.DrawRoundedRectangle(Degrade(true, (Color.FromArgb(0, 255, 255, 255), 0), (Color.FromArgb((byte)(a * 240), 255, 255, 255), 1)), null, new Rect(-l, -0.75 * u, l, 1.5 * u), 0.75 * u, 0.75 * u); Halo(q.D, 0, 0, 7 * u, 7 * u, Da(c, 2), a * 0.8); q.D.Pop();
            }
        }

        /// <summary>Uma estrela de quatro pontas finas.</summary>
        static void Raios(DrawingContext d, double x, double y, double r, Color c, double a)
        {
            double m = r * 0.11; d.DrawGeometry(Liso(c, a), null, Forma(true, [new(x, y - r), new(x + m, y - m), new(x + r, y), new(x + m, y + m), new(x, y + r), new(x - m, y + m), new(x - r, y), new(x - m, y - m)]));
        }

        // nuvens carregadas que passam, a chuva fina e o raio, com o clarão por dentro das nuvens
        static void Tempestade(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H, u = q.U, t = q.T; var luz = Da(c, c.Length - 1); var roxo = Da(c, 1); long volta = q.Volta;
            double raio = 0, onde = w * (0.18 + 0.64 * Acaso(volta, 21)), a0 = q.F - 0.12 - 0.35 * Acaso(volta, 23);
            if (Acaso(volta, 22) < 0.85) { double b0 = a0 - 0.07; raio = Math.Min(1, (a0 >= 0 ? Math.Exp(-a0 * 17) : 0) + (b0 >= 0 ? 0.85 * Math.Exp(-b0 * 9) : 0)); }
            q.Fundo(Degrade(false, (Escuro(c[0], 0.45), 0), (Meio(Escuro(c[0], 0.8), Escuro(roxo, 0.55), 0.5), 0.55), (Escuro(roxo, 0.34), 1)));
            if (raio > 0.02) { q.Fundo(Liso(luz, raio * 0.08)); Halo(q.D, onde, h * 0.34, h * 1.4, h * 0.95, Meio(luz, roxo, 0.55), raio * 0.55); }
            for (int i = 0; i < 46; i++) { double x = (w + h * 0.2) * Acaso(i, 131), v = Resto(t * (1.5 + 0.8 * Acaso(i, 132)) + Acaso(i, 133)), y = h * (0.25 + 0.95 * v), l = h * (0.06 + 0.05 * Acaso(i, 134)); q.D.DrawLine(Pena(Claro(roxo, 0.55), 0.20 + 0.14 * raio, 0.9 * u), new(x - y * 0.16, y), new(x - (y + l) * 0.16, y + l)); }
            if (raio > 0.04) Raio(q, volta, onde, raio, luz, roxo);
            int n = (int)Math.Clamp(w / (h * 0.115), 12, 40);
            for (int linha = 0; linha < 3; linha++)
                for (int i = 0; i < n; i++)
                {
                    long k = linha * 100 + i; double r = h * (0.15 + 0.12 * Acaso(k, 141)), x = (w + r * 4) * Resto((double)i / n + t * (0.012 + 0.012 * linha) + 0.06 * Acaso(k, 142)) - r * 2, y = h * (0.30 - 0.125 * linha + 0.05 * Acaso(k, 143) + 0.012 * Sen(t * 0.2 + Acaso(k, 144)));
                    double perto = Math.Exp(-Math.Pow((x - onde) / (h * 0.75), 2)) * raio; var cor = Meio(Meio(Escuro(c[0], 0.75), Claro(roxo, 0.22), 0.16 + 0.20 * linha), luz, 0.55 * perto);
                    Halo(q.D, x, y, r * 1.55, r, cor, 0.62);
                }
        }

        static void Raio(in Quadro q, long volta, double x, double a, Color luz, Color roxo)
        {
            var d = q.D; double h = q.H, u = q.U;
            List<Point> Traco(Point de, Point ate, int semente, double solto)
            {
                var l = new List<Point> { de, ate };
                for (int nivel = 0; nivel < 5; nivel++, solto *= 0.52)
                    for (int i = l.Count - 2; i >= 0; i--) l.Insert(i + 1, new((l[i].X + l[i + 1].X) / 2 + (Acaso(volta * 131 + nivel * 37 + i, semente) - 0.5) * solto * 2, (l[i].Y + l[i + 1].Y) / 2 + (Acaso(volta * 97 + nivel * 41 + i, semente + 1) - 0.5) * solto * 0.5));
                return l;
            }
            void Riscar(List<Point> l, double k) { var g = Forma(false, l, true); SceneKit.Neon(Meio(roxo, luz, 0.6), a * k, u * k, p => d.DrawGeometry(null, p, g), 2.1); }
            var tronco = Traco(new(x, h * 0.26), new(x + h * (Acaso(volta, 151) - 0.5) * 0.5, h * 0.97), 152, h * 0.13); Riscar(tronco, 1);
            for (int r = 0; r < 3; r++) { var de = tronco[6 + r * 6]; double lado = r % 2 == 0 ? 1 : -1; Riscar(Traco(de, new(de.X + lado * h * (0.16 + 0.16 * Acaso(volta, 161 + r)), de.Y + h * (0.14 + 0.12 * Acaso(volta, 165 + r))), 170 + r * 2, h * 0.05), 0.55); }
        }

        // o mato no escuro e as luzinhas que passeiam, acendem e se apagam
        static void Vagalumes(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H, u = q.U;
            q.Fundo(Degrade(false, (Escuro(c[0], 0.14), 0), (Escuro(c[0], 0.42), 1))); Halo(q.D, w * 0.5, h, w * 0.6, h * 0.8, c[0], 0.30);
            for (int i = 0; i < 24; i++)
            {
                double x = w * (Acaso(i, 181) + 0.05 * Sen(q.T * 0.23 + Acaso(i, 182))), y = h * (0.10 + 0.74 * Acaso(i, 183) + 0.09 * Sen(q.T * 0.31 + Acaso(i, 184))), a = Math.Pow(0.5 + 0.5 * Sen(q.T * (0.4 + 0.35 * Acaso(i, 185)) + Acaso(i, 186)), 2), r = u * (1.3 + 1.2 * Acaso(i, 187)); var cor = Da(c, 1 + i % Math.Max(1, c.Length - 1));
                Halo(q.D, x, y, r * 7, r * 7, cor, a * 0.62); Bola(q.D, x, y, r, Claro(cor, 0.45), 0.10 + 0.9 * a);
            }
        }

        // o coração bate duas vezes e descansa; cada batida solta uma onda
        static void Coracao(in Quadro q)
        {
            var c = q.C; double w = q.W, h = q.H, u = q.U, f = q.F, x = w / 2, y = h * 0.5; var cor = Da(c, q.Volta); var d = q.D;
            static double Bate(double f, double quando) { double k = f - quando; return k < -0.05 ? 0 : k < 0 ? 1 + k * 20 : Math.Exp(-k * 9); }
            double b = Math.Min(1, Bate(f, 0.06) + 0.7 * Bate(f, 0.30));
            q.Fundo(Degrade(false, (Escuro(cor, 0.12), 0), (Escuro(cor, 0.30), 1))); Halo(d, x, y, h * (1.0 + 0.5 * b), h * (0.75 + 0.35 * b), cor, 0.30 + 0.45 * b);
            for (int i = 0; i < 2; i++) { double k = Resto(f - (i == 0 ? 0.06 : 0.30)) / 0.75; if (k < 1) d.DrawGeometry(null, Pena(Claro(cor, 0.35), (1 - k) * (1 - k) * 0.7, 1.6 * u), Figura(x, y, h * (0.30 + 0.95 * k))); }
            d.DrawGeometry(Degrade(false, (Claro(cor, 0.30 + 0.25 * b), 0), (cor, 0.6), (Escuro(cor, 0.72), 1)), null, Figura(x, y, h * (0.27 + 0.05 * b)));
        }
        static Geometry Figura(double x, double y, double r)
        {
            var g = new StreamGeometry();
            using (var o = g.Open()) { o.BeginFigure(new(x, y + r * 0.95), true, true); o.BezierTo(new(x - r * 1.5, y - r * 0.05), new(x - r * 0.95, y - r * 1.15), new(x, y - r * 0.38), true, true); o.BezierTo(new(x + r * 0.95, y - r * 1.15), new(x + r * 1.5, y - r * 0.05), new(x, y + r * 0.95), true, true); }
            g.Freeze(); return g;
        }
    }
}
