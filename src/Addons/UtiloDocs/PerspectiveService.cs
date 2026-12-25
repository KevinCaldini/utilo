using System;
using System.Collections.Generic;
using System.Linq;
using OpenCvSharp;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// Acha as quatro bordas do papel e endireita a página. Só contas com imagem: nada de tela aqui, e as imagens que entram nunca mudam.
    /// </summary>
    static class PerspectiveService
    {
        // ---------------- achar o papel ----------------

        const int LadoDaBusca = 800, LadoDoAcerto = 1600;
        const double AreaMinima = 0.12;

        /// <summary>Os quatro cantos do papel, em frações da foto, ou nulo se nenhuma folha se destaca do fundo.</summary>
        public static Ponto[] Detectar(Mat foto)
        {
            using var menor = Reduzir(foto, LadoDaBusca);
            if (JaEhPagina(menor)) return null;
            using var lab = new Mat(); Cv2.CvtColor(menor, lab, ColorConversionCodes.BGR2Lab);
            using var liso = new Mat(); Cv2.GaussianBlur(lab, liso, new Size(5, 5), 0);

            Point2f[] melhor = null; double nota = 0;
            foreach (var mapa in Mapas(menor, liso))
                using (mapa)
                {
                    Cv2.FindContours(mapa, out Point[][] contornos, out _, RetrievalModes.List, ContourApproximationModes.ApproxSimple);
                    foreach (var c in contornos)
                    {
                        if (c.Length < 4) continue;
                        var casco = Cv2.ConvexHull(c);
                        if (Cv2.ContourArea(casco) < AreaMinima * menor.Width * menor.Height) continue;
                        if (Quatro(casco) is not { } q) continue;
                        double n = Nota(q, liso);
                        if (n > nota) { nota = n; melhor = q; }
                    }
                }
            if (melhor == null) return null;

            // os cantos finais saem da foto maior, onde a borda tem mais detalhe
            using var maior = Reduzir(foto, LadoDoAcerto);
            double k = (double)maior.Width / menor.Width;
            var fino = Acertar(melhor.Select(p => new Point2f((float)(p.X * k), (float)(p.Y * k))).ToArray(), maior);
            // um fio para dentro (uns 4 px numa foto de 12 MP): a beirada da mesa não vira um risco escuro na página
            double cx = fino.Average(p => p.X), cy = fino.Average(p => p.Y);
            fino = fino.Select(p => new Point2f((float)(p.X + Math.Sign(cx - p.X) * 1.6), (float)(p.Y + Math.Sign(cy - p.Y) * 1.6))).ToArray();
            var r = fino.Select(p => new Ponto(Math.Clamp(p.X / maior.Width, 0, 1), Math.Clamp(p.Y / maior.Height, 0, 1))).ToArray();
            // tomou a foto quase inteira: já é a página
            return r.Zip(Pagina.Inteira, (a, b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y))).Max() < 0.012 ? null : r;
        }

        /// <summary>
        /// A beirada inteira é branca e lisa: veio de um scanner ou de um programa, e não há mesa em volta. Sem isto, um quadro colorido
        /// impresso na página passaria por papel.
        /// </summary>
        static bool JaEhPagina(Mat bgr)
        {
            using var g = new Mat(); Cv2.CvtColor(bgr, g, ColorConversionCodes.BGR2GRAY);
            int b = Math.Max(3, Math.Min(g.Width, g.Height) / 90);
            var valores = new List<byte>();
            foreach (var r in new[] { new Rect(0, 0, g.Width, b), new Rect(0, g.Height - b, g.Width, b), new Rect(0, 0, b, g.Height), new Rect(g.Width - b, 0, b, g.Height) })
            {
                using var p = g[r]; using var c = p.Clone();
                c.GetArray(out byte[] v); valores.AddRange(v);
            }
            valores.Sort();
            return valores[valores.Count / 20] > 238;
        }

        static Mat Reduzir(Mat m, int lado)
        {
            double k = Math.Min(1, (double)lado / Math.Max(m.Width, m.Height));
            if (k == 1) return m.Clone();
            var r = new Mat(); Cv2.Resize(m, r, new Size(Math.Max(1, Math.Round(m.Width * k)), Math.Max(1, Math.Round(m.Height * k))), 0, 0, InterpolationFlags.Area);
            return r;
        }

        /// <summary>Desenhos em preto e branco em que o contorno do papel pode aparecer: bordas com três sensibilidades e o papel mais claro que a mesa.</summary>
        static IEnumerable<Mat> Mapas(Mat bgr, Mat lab)
        {
            using var luz = lab.ExtractChannel(0);
            using var tinta = new Mat();
            using (var a = lab.ExtractChannel(1)) using (var b = lab.ExtractChannel(2)) Cv2.AddWeighted(a, 0.5, b, 0.5, 0, tinta);
            using var nucleo = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(5, 5));
            foreach (var (fonte, baixo, alto) in new[] { (luz, 20, 60), (luz, 45, 130), (luz, 80, 210), (tinta, 12, 36) })
            {
                var e = new Mat();
                Cv2.Canny(fonte, e, baixo, alto);
                Cv2.MorphologyEx(e, e, MorphTypes.Close, nucleo);
                yield return e;
            }
            var claro = new Mat();
            Cv2.Threshold(luz, claro, 0, 255, ThresholdTypes.Binary | ThresholdTypes.Otsu);
            // tira letras e furos de dentro do papel
            using var grande = Cv2.GetStructuringElement(MorphShapes.Ellipse, new Size(11, 11));
            Cv2.MorphologyEx(claro, claro, MorphTypes.Close, grande); Cv2.MorphologyEx(claro, claro, MorphTypes.Open, grande);
            yield return claro;
            using var hsv = new Mat(); Cv2.CvtColor(bgr, hsv, ColorConversionCodes.BGR2HSV);
            var pouca = hsv.ExtractChannel(1);
            Cv2.Threshold(pouca, pouca, 0, 255, ThresholdTypes.BinaryInv | ThresholdTypes.Otsu);
            Cv2.MorphologyEx(pouca, pouca, MorphTypes.Close, grande); Cv2.MorphologyEx(pouca, pouca, MorphTypes.Open, grande);
            yield return pouca;
        }

        static Point2f[] Quatro(Point[] casco)
        {
            double volta = Cv2.ArcLength(casco, true);
            for (double e = 0.015; e <= 0.09; e += 0.0075)
            {
                var q = Cv2.ApproxPolyDP(casco, e * volta, true);
                if (q.Length < 4) return null;
                if (q.Length > 4) continue;
                if (!Cv2.IsContourConvex(q)) return null;
                var o = Ordenar(q.Select(p => new Point2f(p.X, p.Y)).ToArray());
                for (int i = 0; i < 4; i++)
                {
                    double ang = Angulo(o[(i + 3) % 4], o[i], o[(i + 1) % 4]);
                    if (ang is < 40 or > 140) return null;
                }
                return o;
            }
            return null;
        }

        static double Angulo(Point2f a, Point2f v, Point2f b)
        {
            double x1 = a.X - v.X, y1 = a.Y - v.Y, x2 = b.X - v.X, y2 = b.Y - v.Y;
            double c = (x1 * x2 + y1 * y2) / (Math.Sqrt((x1 * x1 + y1 * y1) * (x2 * x2 + y2 * y2)) + 1e-9);
            return Math.Acos(Math.Clamp(c, -1, 1)) * 180 / Math.PI;
        }

        /// <summary>Em volta do centro, começando pelo canto de cima à esquerda.</summary>
        static Point2f[] Ordenar(Point2f[] q)
        {
            double cx = q.Average(p => p.X), cy = q.Average(p => p.Y);
            var o = q.OrderBy(p => Math.Atan2(p.Y - cy, p.X - cx)).ToArray();
            int i = Enumerable.Range(0, 4).OrderBy(k => o[k].X + o[k].Y).First();
            return Enumerable.Range(0, 4).Select(k => o[(i + k) % 4]).ToArray();
        }

        /// <summary>
        /// Quanto parece uma folha: a cor de dentro difere da de fora ao longo dos lados. É o que separa o papel de uma tabela impressa
        /// nele, que tem branco dos dois lados do risco. Lado encostado na beira da foto (papel cortado) conta pela metade.
        /// </summary>
        static double Nota(Point2f[] q, Mat lab)
        {
            const int N = 32;
            int w = lab.Width, h = lab.Height;
            double beira = Math.Max(w, h) * 0.012, soma = 0; int bons = 0, naBeira = 0; double claro = 0; int n = 0;
            for (int i = 0; i < 4; i++)
            {
                Point2f a = q[i], b = q[(i + 1) % 4];
                double dx = b.X - a.X, dy = b.Y - a.Y, t = Math.Sqrt(dx * dx + dy * dy);
                if (t < Math.Max(w, h) * 0.08) return 0;
                double nx = -dy / t, ny = dx / t;       // para dentro: os cantos estão no sentido do relógio
                if ((a.X < beira && b.X < beira) || (a.Y < beira && b.Y < beira) || (a.X > w - 1 - beira && b.X > w - 1 - beira) || (a.Y > h - 1 - beira && b.Y > h - 1 - beira)) { naBeira++; soma += 0.5; continue; }
                int difere = 0, olhou = 0;
                for (int k = 1; k < N; k++)
                {
                    double px = a.X + dx * k / N, py = a.Y + dy * k / N;
                    int ix = (int)(px + nx * 7), iy = (int)(py + ny * 7), fx = (int)(px - nx * 7), fy = (int)(py - ny * 7);
                    if (ix < 0 || iy < 0 || ix >= w || iy >= h || fx < 0 || fy < 0 || fx >= w || fy >= h) continue;
                    var d = lab.At<Vec3b>(iy, ix); var f = lab.At<Vec3b>(fy, fx);
                    double dif = Math.Abs(d.Item0 - f.Item0) + 1.5 * (Math.Abs(d.Item1 - f.Item1) + Math.Abs(d.Item2 - f.Item2));
                    olhou++; if (dif > 16) difere++;
                    claro += d.Item0 - f.Item0; n++;
                }
                double parte = olhou == 0 ? 0 : (double)difere / olhou;
                if (parte > 0.55) bons++;
                soma += parte;
            }
            if (bons < 2 || bons + naBeira < 3) return 0;
            double area = Cv2.ContourArea(q) / (w * (double)h);
            // mais escuro que o fundo e pequeno: uma foto ou faixa impressa na página, não a página
            if (n > 0 && claro / n < 0 && area < 0.35) return 0;
            return Math.Sqrt(area) * soma / 4;
        }

        /// <summary>Leva cada lado para onde a imagem muda mais, perto dele, e cruza os lados de novo.</summary>
        static Point2f[] Acertar(Point2f[] q, Mat bgr)
        {
            using var g = new Mat(); Cv2.CvtColor(bgr, g, ColorConversionCodes.BGR2GRAY); Cv2.GaussianBlur(g, g, new Size(5, 5), 0);
            int largo = g.Width, alto = g.Height, alcance = Math.Max(6, Math.Max(largo, alto) / 110);
            var retas = new (double A, double B, double C)[4];
            for (int i = 0; i < 4; i++)
            {
                Point2f a = q[i], b = q[(i + 1) % 4];
                double dx = b.X - a.X, dy = b.Y - a.Y, t = Math.Sqrt(dx * dx + dy * dy), nx = -dy / t, ny = dx / t;
                var pontos = new List<(double S, double D)>();
                for (int k = 3; k <= 57; k++)
                {
                    double px = a.X + dx * k / 60, py = a.Y + dy * k / 60, forte = 0, onde = 0;
                    for (int d = -alcance; d <= alcance; d++)
                    {
                        int x1 = (int)Math.Round(px + nx * (d + 2)), y1 = (int)Math.Round(py + ny * (d + 2)), x2 = (int)Math.Round(px + nx * (d - 2)), y2 = (int)Math.Round(py + ny * (d - 2));
                        if (Math.Min(x1, x2) < 0 || Math.Min(y1, y2) < 0 || Math.Max(x1, x2) >= largo || Math.Max(y1, y2) >= alto) continue;
                        double v = Math.Abs(g.At<byte>(y1, x1) - g.At<byte>(y2, x2)) * (1 - 0.35 * Math.Abs(d) / alcance);
                        if (v > forte) { forte = v; onde = d; }
                    }
                    if (forte > 12) pontos.Add((t * k / 60, onde));
                }
                double inc = 0, des = 0;
                if (pontos.Count >= 15)
                {
                    // reta pelos pontos, duas vezes: na segunda sem os que destoam
                    for (int vez = 0; vez < 3; vez++)
                    {
                        double ms = pontos.Average(p => p.S), md = pontos.Average(p => p.D);
                        inc = pontos.Sum(p => (p.S - ms) * (p.D - md)) / Math.Max(1e-9, pontos.Sum(p => (p.S - ms) * (p.S - ms))); des = md - inc * ms;
                        var perto = pontos.Where(p => Math.Abs(p.D - inc * p.S - des) < (vez == 0 ? 4 : 2)).ToList();
                        if (perto.Count < 12) break;
                        pontos = perto;
                    }
                    if (Math.Abs(inc) > 0.05) inc = des = 0;
                }
                double ax = a.X + nx * des, ay = a.Y + ny * des, bx = b.X + nx * (des + inc * t), by = b.Y + ny * (des + inc * t);
                retas[i] = (by - ay, ax - bx, (by - ay) * ax + (ax - bx) * ay);
            }
            var r = new Point2f[4];
            for (int i = 0; i < 4; i++)
            {
                var u = retas[(i + 3) % 4]; var v = retas[i];
                double det = u.A * v.B - v.A * u.B;
                if (Math.Abs(det) < 1e-6) return q;
                r[i] = new Point2f((float)((u.C * v.B - v.C * u.B) / det), (float)((u.A * v.C - v.A * u.C) / det));
                if (Math.Abs(r[i].X - q[i].X) + Math.Abs(r[i].Y - q[i].Y) > alcance * 4) return q;
            }
            return r;
        }

        // ---------------- endireitar ----------------

        /// <summary>Os quatro cantos ainda formam uma página (nenhum cruzado nem quase em linha).</summary>
        public static bool Valido(Ponto[] c)
        {
            for (int i = 0; i < 4; i++)
            {
                Ponto a = c[i], b = c[(i + 1) % 4], d = c[(i + 2) % 4];
                if ((b.X - a.X) * (d.Y - b.Y) - (b.Y - a.Y) * (d.X - b.X) < 0.002) return false;
            }
            return true;
        }

        /// <summary>O tamanho da página endireitada, antes do giro, na resolução da foto.</summary>
        static (double W, double H) Medida(double w, double h, Ponto[] c)
        {
            var p = c.Select(x => (X: x.X * w, Y: x.Y * h)).ToArray();
            double D(int a, int b) => Math.Sqrt(Math.Pow(p[a].X - p[b].X, 2) + Math.Pow(p[a].Y - p[b].Y, 2));
            double cima = D(0, 1), baixo = D(3, 2), esq = D(0, 3), dir = D(1, 2);
            double lw = Math.Max(cima, baixo), lh = Math.Max(esq, dir);
            double lados = (cima + baixo) / (esq + dir), r = Proporcao(p, w, h) ?? lados;
            // longe demais do que os lados mostram: a foto foi recortada e a conta da câmera não vale
            if (r < lados * 0.72 || r > lados / 0.72) r = lados;
            // nenhum lado perde resolução
            return lw / lh < r ? (lh * r, lh) : (lw, lw / r);
        }

        /// <summary>
        /// Largura sobre altura do papel de verdade. Numa foto inclinada o lado de longe encolhe, e medir os lados daria uma folha achatada:
        /// a conta (Zhang e He) usa os pontos de fuga e a distância focal da própria foto, com o centro da foto como centro da lente.
        /// </summary>
        static double? Proporcao((double X, double Y)[] p, double w, double h)
        {
            double[] M(int i) => new[] { p[i].X - w / 2, p[i].Y - h / 2, 1.0 };
            static double[] X(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
            static double E(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
            double[] m1 = M(0), m2 = M(1), m4 = M(2), m3 = M(3), x14 = X(m1, m4);
            double d2 = E(X(m2, m4), m3), d3 = E(X(m3, m4), m2);
            if (Math.Abs(d2) < 1e-6 || Math.Abs(d3) < 1e-6) return null;
            double k2 = E(x14, m3) / d2, k3 = E(x14, m2) / d3;
            double[] n2 = { k2 * m2[0] - m1[0], k2 * m2[1] - m1[1], k2 - 1 }, n3 = { k3 * m3[0] - m1[0], k3 * m3[1] - m1[1], k3 - 1 };
            double lado = Math.Max(w, h), f2 = 0;
            if (Math.Abs(n2[2] * n3[2]) > 1e-4) f2 = -(n2[0] * n3[0] + n2[1] * n3[1]) / (n2[2] * n3[2]);
            // sem inclinação nos dois sentidos a foto não revela a lente: vale a de um celular comum
            if (!(f2 > Math.Pow(lado * 0.5, 2) && f2 < Math.Pow(lado * 3, 2))) f2 = Math.Pow(lado * 0.78, 2);
            double a2 = (n2[0] * n2[0] + n2[1] * n2[1]) / f2 + n2[2] * n2[2], b2 = (n3[0] * n3[0] + n3[1] * n3[1]) / f2 + n3[2] * n3[2];
            return b2 <= 0 ? null : Math.Sqrt(a2 / b2);
        }

        /// <summary>O tamanho final da página, já girada, na resolução da foto.</summary>
        public static (int W, int H) Tamanho(int w, int h, Ponto[] cantos, int giro)
        {
            var (a, b) = Medida(w, h, cantos);
            int x = Math.Max(1, (int)Math.Round(a)), y = Math.Max(1, (int)Math.Round(b));
            return giro % 2 == 0 ? (x, y) : (y, x);
        }

        /// <summary>A página de frente. "Lado" maior que 0 limita o lado maior.</summary>
        public static Mat Endireitar(Mat foto, Ponto[] cantos, int giro, int lado = 0)
        {
            Mat r;
            double x0 = cantos[0].X, y0 = cantos[0].Y, x1 = cantos[2].X, y1 = cantos[2].Y;
            if (cantos[1] == new Ponto(x1, y0) && cantos[3] == new Ponto(x0, y1))
            {
                // sem inclinação é só um recorte: nenhum pixel é refeito
                int a = (int)Math.Round(x0 * foto.Width), b = (int)Math.Round(y0 * foto.Height);
                using var parte = foto[new Rect(Math.Clamp(a, 0, foto.Width - 1), Math.Clamp(b, 0, foto.Height - 1), Math.Clamp((int)Math.Round((x1 - x0) * foto.Width), 1, foto.Width - Math.Clamp(a, 0, foto.Width - 1)), Math.Clamp((int)Math.Round((y1 - y0) * foto.Height), 1, foto.Height - Math.Clamp(b, 0, foto.Height - 1)))];
                r = lado > 0 && Math.Max(parte.Width, parte.Height) > lado ? Reduzir(parte, lado) : parte.Clone();
            }
            else
            {
                var (w, h) = Medida(foto.Width, foto.Height, cantos);
                double k = lado > 0 ? Math.Min(1, lado / Math.Max(w, h)) : 1;
                // a transformação sozinha não faz média ao encolher: a foto encolhe antes
                using var menor = k < 0.7 ? Reduzir(foto, (int)Math.Max(1, Math.Max(foto.Width, foto.Height) * Math.Min(1, k * 1.25))) : null;
                var de = menor ?? foto;
                int fw = Math.Max(1, (int)Math.Round(w * k)), fh = Math.Max(1, (int)Math.Round(h * k));
                var origem = cantos.Select(c => new Point2f((float)(c.X * de.Width), (float)(c.Y * de.Height)));
                using var t = Cv2.GetPerspectiveTransform(origem, new[] { new Point2f(0, 0), new Point2f(fw, 0), new Point2f(fw, fh), new Point2f(0, fh) });
                r = new Mat();
                Cv2.WarpPerspective(de, r, t, new Size(fw, fh), lado > 0 ? InterpolationFlags.Linear : InterpolationFlags.Cubic, BorderTypes.Replicate);
            }
            return Girar(r, giro);
        }

        /// <summary>Gira em quartos de volta. Devolve a mesma imagem se não há giro; senão solta a que entrou.</summary>
        public static Mat Girar(Mat m, int giro)
        {
            if (giro % 4 == 0) return m;
            var g = new Mat();
            Cv2.Rotate(m, g, giro switch { 1 => RotateFlags.Rotate90Clockwise, 2 => RotateFlags.Rotate180, _ => RotateFlags.Rotate90Counterclockwise });
            m.Dispose();
            return g;
        }
    }
}
