using System;
using System.Collections.Generic;
using System.Linq;
using OpenCvSharp;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// Acha tabelas numa página endireitada. Primeiro pelos riscos (as linhas horizontais e verticais que se cruzam); no resto da página,
    /// pelo alinhamento das palavras, para as tabelas sem borda.
    /// </summary>
    static class TableDetectionService
    {
        const int Lado = 2000;

        public static List<Tabela> Detectar(Mat pagina, IReadOnlyList<Palavra> palavras, double proporcao)
        {
            var r = ComRiscos(pagina);
            // uma moldura vazia (foto, formulário) não é tabela: ela precisa de texto em pelo menos três células
            r = r.Where(t => Cheias(t, palavras) >= 3).ToList();
            var livres = palavras.Where(p => !r.Any(t => t.Caixa.Tem(p.Caixa.Cx, p.Caixa.Cy))).ToList();
            r.AddRange(SemRiscos(livres, proporcao));
            return r.OrderBy(t => t.Caixa.Y).ThenBy(t => t.Caixa.X).ToList();
        }

        /// <summary>
        /// Apaga os riscos das tabelas numa imagem em cinza, para o OCR ver só as letras: com eles, uma célula estreita vira "|" ou some.
        /// </summary>
        public static void ApagarRiscos(Mat cinza)
        {
            double k = Math.Min(1, (double)Lado / Math.Max(cinza.Width, cinza.Height));
            using var g = new Mat();
            if (k < 1) Cv2.Resize(cinza, g, new Size(Math.Round(cinza.Width * k), Math.Round(cinza.Height * k)), 0, 0, InterpolationFlags.Area); else cinza.CopyTo(g);
            var tabelas = ComRiscos(g);
            if (tabelas.Count == 0) return;
            int passo = Math.Max(24, Math.Max(g.Width, g.Height) / 42);
            using var tinta = Tinta(g);
            // sem emendar falhas: emendadas, as letras de uma linha de texto também viram um traço comprido
            using var hor = new Mat(); using var ver = new Mat(); Riscos(tinta, hor, new Size(passo, 1), null); Riscos(tinta, ver, new Size(1, passo), null);
            using var malha = new Mat(); Cv2.BitwiseOr(hor, ver, malha);
            using (var n = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(5, 5))) Cv2.Dilate(malha, malha, n);
            using var so = new Mat(malha.Size(), MatType.CV_8UC1, Scalar.Black);
            foreach (var t in tabelas)
            {
                var c = t.Caixa;
                var r = new Rect((int)(c.X * g.Width) - 8, (int)(c.Y * g.Height) - 8, (int)(c.W * g.Width) + 16, (int)(c.H * g.Height) + 16) & new Rect(0, 0, g.Width, g.Height);
                using var de = malha[r]; using var ate = so[r]; de.CopyTo(ate);
            }
            if (k < 1) Cv2.Resize(so, so, cinza.Size(), 0, 0, InterpolationFlags.Nearest);
            Cv2.MinMaxLoc(g, out _, out double claro);
            cinza.SetTo(new Scalar(Math.Max(200, claro - 5)), so);
        }

        static Mat Tinta(Mat g)
        {
            var t = new Mat();
            Cv2.AdaptiveThreshold(g, t, 255, AdaptiveThresholdTypes.MeanC, ThresholdTypes.BinaryInv, 25, 9);
            return t;
        }

        static void Malha(Mat g, Mat hor, Mat ver)
        {
            int passo = Math.Max(24, Math.Max(g.Width, g.Height) / 42);
            using var tinta = Tinta(g);
            Riscos(tinta, hor, new Size(passo, 1), new Size(9, 3));
            Riscos(tinta, ver, new Size(1, passo), new Size(3, 9));
        }

        static int Cheias(Tabela t, IReadOnlyList<Palavra> palavras)
        {
            int n = 0;
            for (int l = 0; l < t.Linhas; l++)
                for (int c = 0; c < t.Colunas; c++)
                    if (t.Ocupa[l, c] > 0 && palavras.Any(p => t.Celula(l, c).Tem(p.Caixa.Cx, p.Caixa.Cy))) n++;
            return n;
        }

        // ---------------- com riscos ----------------

        static List<Tabela> ComRiscos(Mat pagina)
        {
            double k = Math.Min(1, (double)Lado / Math.Max(pagina.Width, pagina.Height));
            using var g = new Mat();
            if (pagina.Channels() == 1) pagina.CopyTo(g); else Cv2.CvtColor(pagina, g, ColorConversionCodes.BGR2GRAY);
            if (k < 1) Cv2.Resize(g, g, new Size(Math.Round(g.Width * k), Math.Round(g.Height * k)), 0, 0, InterpolationFlags.Area);
            int w = g.Width, h = g.Height;
            using var hor = new Mat(); using var ver = new Mat(); Malha(g, hor, ver);
            using var malha = new Mat(); Cv2.BitwiseOr(hor, ver, malha);
            using (var junta = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(5, 5))) Cv2.Dilate(malha, malha, junta);
            Cv2.FindContours(malha, out Point[][] contornos, out _, RetrievalModes.External, ContourApproximationModes.ApproxSimple);

            var r = new List<Tabela>();
            foreach (var c in contornos)
            {
                var b = Cv2.BoundingRect(c);
                if (b.Width < w * 0.12 || b.Height < h * 0.02) continue;
                using var bh = hor[b]; using var bv = ver[b];
                // um risco só conta como divisa se atravessa uma boa parte da tabela
                var ys = Divisas(bh, true, 0.3); var xs = Divisas(bv, false, 0.3);
                if (xs.Count < 3 || ys.Count < 3) continue;
                var t = new Tabela { ComRiscos = true, X = xs.Select(x => (b.X + x) / w).ToArray(), Y = ys.Select(y => (b.Y + y) / h).ToArray() };
                t.Ocupa = new int[t.Linhas, t.Colunas];
                for (int l = 0; l < t.Linhas; l++)
                    for (int col = 0; col < t.Colunas;)
                    {
                        int n = 1;
                        // sem risco entre esta e a próxima: é uma célula só, mais larga
                        while (col + n < t.Colunas && Risco(bv, xs[col + n], ys[l], ys[l + 1]) < 0.4) n++;
                        t.Ocupa[l, col] = n;
                        col += n;
                    }
                r.Add(t);
            }
            return r;
        }

        static void Riscos(Mat tinta, Mat r, Size nucleo, Size? une)
        {
            // um risco com falhas de impressão ou de foto é emendado antes de ser medido
            if (une is { } u) { using var e = Cv2.GetStructuringElement(MorphShapes.Rect, u); Cv2.MorphologyEx(tinta, r, MorphTypes.Close, e); } else tinta.CopyTo(r);
            using (var n = Cv2.GetStructuringElement(MorphShapes.Rect, nucleo)) Cv2.MorphologyEx(r, r, MorphTypes.Open, n);
        }

        /// <summary>As posições dos riscos num sentido, juntando os que são o mesmo traço (grosso, duplo ou levemente torto).</summary>
        static List<double> Divisas(Mat m, bool deitados, double minimo)
        {
            using var marcas = new Mat(); using var dados = new Mat(); using var centros = new Mat();
            int n = Cv2.ConnectedComponentsWithStats(m, marcas, dados, centros);
            double total = deitados ? m.Width : m.Height;
            var achados = new List<(double Onde, double Tamanho, double De, double Ate)>();
            for (int i = 1; i < n; i++)
            {
                double tam = dados.At<int>(i, deitados ? 2 : 3), grosso = dados.At<int>(i, deitados ? 3 : 2), de = dados.At<int>(i, deitados ? 0 : 1);
                if (tam < total * 0.06 || grosso > tam * 0.35) continue;
                achados.Add((dados.At<int>(i, deitados ? 1 : 0) + grosso / 2, tam, de, de + tam));
            }
            achados.Sort((a, b) => a.Onde.CompareTo(b.Onde));
            double perto = Math.Max(7, (deitados ? m.Height : m.Width) * 0.006);
            var grupos = new List<List<(double Onde, double Tamanho, double De, double Ate)>>();
            foreach (var a in achados)
                if (grupos.Count > 0 && a.Onde - grupos[^1][^1].Onde < perto) grupos[^1].Add(a); else grupos.Add(new() { a });
            return grupos.Where(EhRisco).Select(x => x.Sum(a => a.Onde * a.Tamanho) / x.Sum(a => a.Tamanho)).ToList();

            // palavras de letra grossa também viram traços, um em cima do outro (o pé, o meio e o alto das letras): conta só o comprimento
            // coberto, e uma pilha de traços curtos não é um risco
            bool EhRisco(List<(double Onde, double Tamanho, double De, double Ate)> x)
            {
                double coberto = 0, fim = double.MinValue;
                foreach (var a in x.OrderBy(a => a.De)) { coberto += Math.Max(0, a.Ate - Math.Max(fim, a.De)); fim = Math.Max(fim, a.Ate); }
                return coberto >= total * minimo && (x.Max(a => a.Tamanho) >= total * 0.5 || x.Sum(a => a.Tamanho) < 1.5 * coberto);
            }
        }

        /// <summary>Quanto do trecho entre duas linhas tem um risco vertical em x (0 a 1).</summary>
        static double Risco(Mat ver, double x, double y0, double y1)
        {
            int a = (int)y0 + 3, b = (int)y1 - 3, cheias = 0, olhou = 0;
            int alto = Math.Min(ver.Height, b), largo = ver.Width;
            for (int y = Math.Max(0, a); y < alto; y++)
            {
                olhou++;
                for (int d = -6; d <= 6; d++) { int c = (int)x + d; if (c >= 0 && c < largo && ver.At<byte>(y, c) > 0) { cheias++; break; } }
            }
            return olhou == 0 ? 1 : (double)cheias / olhou;
        }

        // ---------------- sem riscos ----------------

        static readonly System.Text.RegularExpressions.Regex Valor = new(@"^[\s\-–+(R$€US%]*\d[\d.,:/\-\s]*[%)]?$", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>Linhas seguidas em que o texto se parte sempre nas mesmas colunas.</summary>
        static List<Tabela> SemRiscos(List<Palavra> palavras, double proporcao)
        {
            var r = new List<Tabela>();
            if (palavras.Count < 6) return r;
            var linhas = TextLayout.EmLinhas(palavras, proporcao);
            var grupo = new List<List<List<Palavra>>>();
            double anterior = 0, alturaAnterior = 0;
            void Fechar() { if (grupo.Count >= 3 && Montar(grupo, proporcao) is { } t) r.Add(t); grupo.Clear(); }
            foreach (var l in linhas)
            {
                double alt = l.Average(p => p.Caixa.H), topo = l.Min(p => p.Caixa.Y);
                var partes = TextLayout.EmPartes(l, proporcao, 1.3);
                if (partes.Count < 2 || (grupo.Count > 0 && (topo - anterior > 2.6 * Math.Max(alt, alturaAnterior) || Math.Abs(alt - alturaAnterior) > 0.7 * Math.Max(alt, alturaAnterior)))) Fechar();
                if (partes.Count >= 2) grupo.Add(partes);
                anterior = l.Max(p => p.Caixa.Embaixo); alturaAnterior = alt;
            }
            Fechar();
            return r;
        }

        static Tabela Montar(List<List<List<Palavra>>> linhas, double proporcao)
        {
            // os corredores verticais em branco que quase todas as linhas respeitam são as divisas das colunas
            const int N = 1000;
            var ocupado = new int[N];
            foreach (var l in linhas)
                foreach (var p in l)
                {
                    var c = Ret.Uniao(p.Select(x => x.Caixa));
                    for (int i = Math.Clamp((int)(c.X * N), 0, N - 1); i <= Math.Clamp((int)(c.Direita * N), 0, N - 1); i++) ocupado[i]++;
                }
            int tolera = linhas.Count >= 6 ? 1 : 0;
            double alt = linhas.SelectMany(l => l).SelectMany(p => p).Average(p => p.Caixa.H) * proporcao;
            int ini = Array.FindIndex(ocupado, v => v > tolera), fim = Array.FindLastIndex(ocupado, v => v > tolera);
            if (ini < 0) return null;
            var divisas = new List<double> { ini / (double)N };
            for (int i = ini; i <= fim; i++)
            {
                if (ocupado[i] > tolera) continue;
                int j = i; while (ocupado[j] <= tolera) j++;
                if ((j - i) / (double)N > alt * 0.7) divisas.Add((i + j) / 2.0 / N);
                i = j;
            }
            divisas.Add(fim / (double)N);
            int colunas = divisas.Count - 1;
            if (colunas < 2) return null;

            string Texto(int l, int c) => string.Join(" ", linhas[l].SelectMany(p => p).Where(p => p.Caixa.Cx >= divisas[c] && p.Caixa.Cx <= divisas[c + 1]).Select(p => p.Texto));
            int valores = 0, curtas = 0, cheias = 0, bemCheias = 0;
            for (int c = 0; c < colunas; c++)
            {
                var ts = Enumerable.Range(0, linhas.Count).Select(l => Texto(l, c)).Where(t => t != "").ToList();
                cheias += ts.Count; if (ts.Count >= linhas.Count * 0.5) bemCheias++;
                if (ts.Count > 0 && ts.Count(t => Valor.IsMatch(t)) >= ts.Count * 0.5) valores++;
                if (ts.Count > 0 && ts.Average(t => t.Split(' ').Length) <= 4) curtas++;
            }
            if (bemCheias < 2 || cheias < linhas.Count * colunas * 0.55) return null;
            // duas colunas de texto corrido (jornal, artigo) não são uma tabela: uma tabela tem valores ou textos curtos
            if (colunas == 2 ? valores == 0 && curtas < 2 : curtas < colunas - 1 && valores == 0) return null;

            var caixas = linhas.Select(l => Ret.Uniao(l.SelectMany(p => p).Select(p => p.Caixa))).ToList();
            double folga = alt / 2.2, folgaY = folga / proporcao;
            var t = new Tabela
            {
                X = divisas.Select((x, i) => i == 0 ? Math.Max(0, x - folga) : i == colunas ? Math.Min(1, x + folga) : x).ToArray(),
                Y = Enumerable.Range(0, linhas.Count + 1).Select(i => i == 0 ? Math.Max(0, caixas[0].Y - folgaY) : i == linhas.Count ? Math.Min(1, caixas[^1].Embaixo + folgaY) : (caixas[i - 1].Embaixo + caixas[i].Y) / 2).ToArray(),
            };
            t.Ocupa = new int[t.Linhas, t.Colunas];
            for (int l = 0; l < t.Linhas; l++) for (int c = 0; c < t.Colunas; c++) t.Ocupa[l, c] = 1;
            return t;
        }
    }
}
