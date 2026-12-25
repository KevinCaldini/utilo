using System;
using System.Linq;
using OpenCvSharp;

namespace Utilo.Addons.Docs
{
    /// <summary>Os filtros de scanner: tiram a sombra e o amarelado do papel e firmam a tinta.</summary>
    static class EnhanceService
    {
        /// <summary>Uma imagem nova, colorida (3 canais) ou em cinza (1 canal, em Cinza e Alto contraste).</summary>
        public static Mat Aplicar(Mat bgr, Filtro filtro, double brilho = 0, double contraste = 0)
        {
            Mat r;
            switch (filtro)
            {
                case Filtro.Documento: r = SemSombra(bgr); Niveis(r, 0.16, 0.87); break;
                case Filtro.Cinza: using (var g = Cinza(bgr)) r = SemSombra(g); Niveis(r, 0.06, 0.94); break;
                case Filtro.AltoContraste: using (var g = Cinza(bgr)) r = SemSombra(g); Niveis(r, 0.50, 0.84); break;
                default: r = bgr.Clone(); break;
            }
            if (brilho != 0 || contraste != 0) Luz(r, brilho, contraste);
            return r;
        }

        static Mat Cinza(Mat m)
        {
            var g = new Mat();
            if (m.Channels() == 1) m.CopyTo(g); else Cv2.CvtColor(m, g, ColorConversionCodes.BGR2GRAY);
            return g;
        }

        /// <summary>
        /// Divide a página pela luz que bate nela. A luz é a própria página sem as letras: numa cópia pequena, o claro em volta cobre cada
        /// traço (dilatação) e o resto é alisado. Papel na sombra ou amarelado vira branco, e a cor da tinta e dos carimbos fica.
        /// </summary>
        static Mat SemSombra(Mat m)
        {
            double k = Math.Min(1, 520.0 / Math.Max(m.Width, m.Height));
            using var luz = new Mat();
            Cv2.Resize(m, luz, new Size(Math.Max(1, Math.Round(m.Width * k)), Math.Max(1, Math.Round(m.Height * k))), 0, 0, InterpolationFlags.Area);
            int n = Math.Max(5, Math.Max(luz.Width, luz.Height) / 22) | 1;
            using (var nucleo = Cv2.GetStructuringElement(MorphShapes.Ellipse, new Size(n, n))) Cv2.Dilate(luz, luz, nucleo, null, 1, BorderTypes.Replicate);
            Cv2.MedianBlur(luz, luz, n);
            Cv2.GaussianBlur(luz, luz, new Size(n, n), 0);
            // foto ou faixa escura maior que as letras: não é sombra. O piso evita que ela seja "clareada" até sumir
            double piso = Alto(luz) * 0.42;
            Cv2.Max(luz, new Scalar(piso, piso, piso), luz);
            using var inteira = new Mat();
            Cv2.Resize(luz, inteira, m.Size(), 0, 0, InterpolationFlags.Linear);
            var r = new Mat();
            Cv2.Divide(m, inteira, r, 255);
            return r;
        }

        /// <summary>O brilho do papel: o valor que 85% da imagem não passa.</summary>
        static double Alto(Mat m)
        {
            using var g = Cinza(m);
            using var h = new Mat();
            Cv2.CalcHist(new[] { g }, new[] { 0 }, null, h, 1, new[] { 256 }, new[] { new Rangef(0, 256) });
            double total = g.Total(), soma = 0;
            for (int i = 0; i < 256; i++) { soma += h.At<float>(i); if (soma >= total * 0.85) return i; }
            return 255;
        }

        static void Tabela(Mat m, Func<double, double> f)
        {
            var t = Enumerable.Range(0, 256).Select(i => (byte)Math.Clamp(Math.Round(f(i)), 0, 255)).ToArray();
            Cv2.LUT(m, t, m);
        }

        /// <summary>O que está abaixo de "preto" vira preto, acima de "branco" vira branco, com uma curva suave no meio.</summary>
        static void Niveis(Mat m, double preto, double branco) => Tabela(m, v =>
        {
            double x = Math.Clamp((v / 255 - preto) / (branco - preto), 0, 1);
            return 255 * (0.65 * x + 0.35 * x * x * (3 - 2 * x));
        });

        /// <summary>Brilho e contraste de -100 a 100.</summary>
        static void Luz(Mat m, double brilho, double contraste)
        {
            double c = contraste >= 0 ? 1 + contraste / 100 * 1.6 : 1 + contraste / 100 * 0.8;
            Tabela(m, v => (v - 128) * c + 128 + brilho * 1.1);
        }

        // ---------------- assinatura a partir de uma foto ----------------

        /// <summary>Só a tinta de uma assinatura no papel: BGRA com fundo transparente, bordas suaves e recortada rente. Nulo se não há tinta.</summary>
        public static Mat SoATinta(Mat bgr)
        {
            using var limpa = SemSombra(bgr);
            using var cinza = Cinza(limpa);
            using var liso = new Mat(); Cv2.GaussianBlur(cinza, liso, new Size(3, 3), 0);
            // o corte separa tinta e papel pelo histograma, sem aceitar a textura do papel como tinta
            using var nada = new Mat();
            double corte = Math.Clamp(Cv2.Threshold(liso, nada, 0, 255, ThresholdTypes.BinaryInv | ThresholdTypes.Otsu), 90, 205);
            using var alfa = liso.Clone();
            double ini = Math.Min(238, corte + 34), fim = Math.Max(30, corte - 34);
            Tabela(alfa, v => { double x = Math.Clamp((ini - v) / (ini - fim), 0, 1); return 255 * x * x * (3 - 2 * x); });
            // pontinhos soltos (poeira, textura) não são assinatura
            using var firme = new Mat(); Cv2.Threshold(alfa, firme, 110, 255, ThresholdTypes.Binary);
            using var marcas = new Mat(); using var dados = new Mat(); using var centros = new Mat();
            int n = Cv2.ConnectedComponentsWithStats(firme, marcas, dados, centros);
            double minima = Math.Max(6, bgr.Total() * 0.000012);
            using var fica = new Mat(alfa.Size(), MatType.CV_8UC1, Scalar.Black);
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = 0, y1 = 0;
            for (int i = 1; i < n; i++)
            {
                if (dados.At<int>(i, 4) < minima) continue;
                int x = dados.At<int>(i, 0), y = dados.At<int>(i, 1), w = dados.At<int>(i, 2), h = dados.At<int>(i, 3);
                x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x + w); y1 = Math.Max(y1, y + h);
                using var esta = new Mat(); Cv2.InRange(marcas, new Scalar(i), new Scalar(i), esta);
                Cv2.BitwiseOr(fica, esta, fica);
                if (i > 4000) break;
            }
            if (x1 <= x0) return null;
            using (var cresce = Cv2.GetStructuringElement(MorphShapes.Ellipse, new Size(5, 5))) Cv2.Dilate(fica, fica, cresce);
            Cv2.BitwiseAnd(alfa, fica, alfa);
            // a cor é a da tinta, um pouco mais firme: o branco misturado nas bordas já virou transparência
            using var tinta = limpa.Clone(); Tabela(tinta, v => v * 0.72);
            using var bgra = new Mat(); Cv2.CvtColor(tinta, bgra, ColorConversionCodes.BGR2BGRA); Cv2.InsertChannel(alfa, bgra, 3);
            x0 = Math.Max(0, x0 - 4); y0 = Math.Max(0, y0 - 4); x1 = Math.Min(bgra.Width, x1 + 4); y1 = Math.Min(bgra.Height, y1 + 4);
            using var parte = bgra[new Rect(x0, y0, x1 - x0, y1 - y0)];
            return parte.Clone();
        }

        /// <summary>Recorta rente ao que não é transparente. Nulo se está vazia.</summary>
        public static Mat Rente(Mat bgra)
        {
            using var a = bgra.ExtractChannel(3);
            using var tem = new Mat(); Cv2.Threshold(a, tem, 8, 255, ThresholdTypes.Binary);
            using var pontos = new Mat(); Cv2.FindNonZero(tem, pontos);
            if (pontos.Empty()) return null;
            var r = Cv2.BoundingRect(pontos);
            r = new Rect(Math.Max(0, r.X - 3), Math.Max(0, r.Y - 3), r.Width + 6, r.Height + 6) & new Rect(0, 0, bgra.Width, bgra.Height);
            using var parte = bgra[r];
            return parte.Clone();
        }

        /// <summary>Grava as assinaturas na imagem da página, no mesmo lugar em que aparecem na tela. Pode trocar a imagem (cinza vira cor).</summary>
        public static Mat Assinar(Mat pagina, System.Collections.Generic.IReadOnlyList<Selo> selos)
        {
            if (selos.Count == 0) return pagina;
            var r = pagina;
            if (pagina.Channels() == 1) { r = new Mat(); Cv2.CvtColor(pagina, r, ColorConversionCodes.GRAY2BGR); pagina.Dispose(); }
            foreach (var s in selos)
            {
                using var png = Cv2.ImDecode(s.Png, ImreadModes.Unchanged);
                if (png.Empty() || png.Channels() != 4) continue;
                var l = s.Lugar((double)r.Height / r.Width);
                var onde = new Rect((int)Math.Round(l.X * r.Width), (int)Math.Round(l.Y * r.Height), Math.Max(1, (int)Math.Round(l.W * r.Width)), Math.Max(1, (int)Math.Round(l.H * r.Height)));
                using var tam = new Mat(); Cv2.Resize(png, tam, onde.Size, 0, 0, onde.Width < png.Width ? InterpolationFlags.Area : InterpolationFlags.Cubic);
                var dentro = onde & new Rect(0, 0, r.Width, r.Height);
                if (dentro.Width <= 0 || dentro.Height <= 0) continue;
                using var de = tam[new Rect(dentro.X - onde.X, dentro.Y - onde.Y, dentro.Width, dentro.Height)];
                using var ate = r[dentro];
                for (int y = 0; y < dentro.Height; y++)
                    for (int x = 0; x < dentro.Width; x++)
                    {
                        var c = de.At<Vec4b>(y, x); int a = c.Item3;
                        if (a == 0) continue;
                        ref var b = ref ate.At<Vec3b>(y, x);
                        b = new Vec3b((byte)((c.Item0 * a + b.Item0 * (255 - a) + 127) / 255), (byte)((c.Item1 * a + b.Item1 * (255 - a) + 127) / 255), (byte)((c.Item2 * a + b.Item2 * (255 - a) + 127) / 255));
                    }
            }
            return r;
        }
    }
}
