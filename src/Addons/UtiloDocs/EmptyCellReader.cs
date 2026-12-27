using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenCvSharp;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// O OCR do Windows pula um número sozinho no meio do branco, que é o que há numa coluna de quantidade. Aqui, cada célula de tabela que
    /// ficou sem texto mas tem tinta é lida de novo, junto de palavras da mesma linha: acompanhado, o número é reconhecido.
    /// </summary>
    static class EmptyCellReader
    {
        /// <summary>Uma célula por ler: onde está a tinta, na página, e as palavras vizinhas que a acompanham.</summary>
        internal sealed record Falta(Rect Tinta, Rect? Antes, Rect? Depois, bool Traco);
        internal enum Jeito { Acompanhada, Repetida }

        // medido no OCR do Windows 11 com 31 células que ele tinha pulado: acompanhada lê todas, repetida umas 13, sozinha 1
        const int Vezes = 5, Letra = 44, Teto = 400;

        /// <param name="letras">A página em cinza, já sem os riscos das tabelas.</param>
        /// <returns>As palavras que faltavam, no lugar delas na página.</returns>
        public static async Task<List<Palavra>> Ler(IOcrProvider motor, Mat letras, IReadOnlyList<Tabela> tabelas, IReadOnlyList<Palavra> palavras, string idioma, CancellationToken fim)
        {
            var achadas = new List<Palavra>();
            var faltam = Procurar(letras, tabelas, palavras);
            achadas.AddRange(faltam.Where(f => f.Traco).Select(f => new Palavra { Texto = "-", Caixa = Fracao(f.Tinta, letras) }));
            faltam.RemoveAll(f => f.Traco);
            foreach (var jeito in new[] { Jeito.Acompanhada, Jeito.Repetida })
            {
                if (faltam.Count == 0) break;
                fim.ThrowIfCancellationRequested();
                var textos = await Tentar(motor, letras, faltam, jeito, idioma, fim).ConfigureAwait(false);
                for (int i = 0; i < faltam.Count; i++)
                    if (textos[i] != null) achadas.Add(new Palavra { Texto = textos[i], Caixa = Fracao(faltam[i].Tinta, letras) });
                faltam = faltam.Where((_, i) => textos[i] == null).ToList();
            }
            return achadas;
        }

        static Ret Fracao(Rect r, Mat m) => new((double)r.X / m.Width, (double)r.Y / m.Height, (double)r.Width / m.Width, (double)r.Height / m.Height);
        static Rect Pontos(Ret r, Mat m) => new Rect((int)(r.X * m.Width), (int)(r.Y * m.Height), (int)Math.Ceiling(r.W * m.Width), (int)Math.Ceiling(r.H * m.Height)) & new Rect(0, 0, m.Width, m.Height);

        internal static List<Falta> Procurar(Mat letras, IReadOnlyList<Tabela> tabelas, IReadOnlyList<Palavra> palavras)
        {
            var r = new List<Falta>();
            if (palavras.Count == 0) return r;
            double alt = palavras.Select(p => p.Caixa.H).OrderBy(h => h).ElementAt(palavras.Count / 2) * letras.Height;
            foreach (var t in tabelas)
                for (int l = 0; l < t.Linhas; l++)
                {
                    var linha = palavras.Where(p => t.Caixa.Tem(p.Caixa.Cx, p.Caixa.Cy) && p.Caixa.Cy >= t.Y[l] && p.Caixa.Cy < t.Y[l + 1]).ToList();
                    for (int c = 0; c < t.Colunas && r.Count < Teto; c++)
                    {
                        if (t.Ocupa[l, c] == 0) continue;
                        var cel = t.Celula(l, c);
                        // uma palavra que só encosta na célula já leu a tinta dela
                        if (palavras.Any(p => cel.Tem(p.Caixa.Cx, p.Caixa.Cy))) continue;
                        if (Tinta(letras, Pontos(cel, letras), alt, out bool traco) is not { } tinta) continue;
                        double cx = (tinta.X + tinta.Width / 2.0) / letras.Width;
                        var com = linha.Where(p => p.Texto.Length >= 2).ToList();
                        r.Add(new Falta(tinta, Perto(com.Where(p => p.Caixa.Cx < cx).MaxBy(p => p.Caixa.Direita)), Perto(com.Where(p => p.Caixa.Cx > cx).MinBy(p => p.Caixa.X)), traco));
                    }
                }
            return r;
            Rect? Perto(Palavra p) => p == null ? null : Pontos(p.Caixa, letras);
        }

        /// <summary>A caixa da tinta de uma célula, ou nulo se só há papel, sujeira ou o resto de um risco.</summary>
        static Rect? Tinta(Mat letras, Rect cel, double alt, out bool traco)
        {
            traco = false;
            int dx = (int)Math.Max(3, alt * 0.15), dy = (int)Math.Max(2, alt * 0.08);
            cel = new Rect(cel.X + dx, cel.Y + dy, cel.Width - 2 * dx, cel.Height - 2 * dy);
            if (cel.Width < 4 || cel.Height < alt * 0.4) return null;
            using var g = letras[cel]; using var b = new Mat();
            Cv2.MinMaxLoc(g, out double escuro, out double claro);
            if (claro - escuro < 60) return null;
            Cv2.Threshold(g, b, (claro + escuro) / 2, 255, ThresholdTypes.BinaryInv);
            using var marcas = new Mat(); using var dados = new Mat(); using var centros = new Mat();
            int n = Cv2.ConnectedComponentsWithStats(b, marcas, dados, centros);
            Rect? r = null; bool letra = false;
            for (int i = 1; i < n; i++)
            {
                var q = new Rect(dados.At<int>(i, 0), dados.At<int>(i, 1), dados.At<int>(i, 2), dados.At<int>(i, 3));
                if (dados.At<int>(i, 4) < alt * alt * 0.008) continue;
                bool naBeira = q.X == 0 || q.Y == 0 || q.Right == cel.Width || q.Bottom == cel.Height;
                if (naBeira && (q.Width < alt * 0.2 || q.Height < alt * 0.2)) continue;
                if (q.Height >= alt * 0.45) letra = true;
                r = r is { } u ? u | q : q;
            }
            if (r is not { } t) return null;
            // um risquinho deitado, no meio da altura, é o traço de "não tem"
            double meio = (t.Y + t.Height / 2.0) / cel.Height;
            traco = !letra && t.Height <= alt * 0.22 && t.Width >= Math.Max(alt * 0.2, t.Height * 1.6) && t.Width <= alt * 1.3 && meio is > 0.3 and < 0.7;
            return letra || traco ? new Rect(t.X + cel.X, t.Y + cel.Y, t.Width, t.Height) : null;
        }

        /// <summary>Monta uma imagem com uma linha por célula, lê e devolve o texto de cada uma (nulo: continua sem ler).</summary>
        internal static async Task<string[]> Tentar(IOcrProvider motor, Mat letras, IReadOnlyList<Falta> faltam, Jeito jeito, string idioma, CancellationToken fim)
        {
            var r = new string[faltam.Count];
            const int PorVez = 24;
            for (int de = 0; de < faltam.Count; de += PorVez)
            {
                var parte = faltam.Skip(de).Take(PorVez).ToList();
                using var folha = Montar(letras, parte, jeito, out var lugares);
                var lidas = await motor.Ler(folha, idioma, fim).ConfigureAwait(false);
                for (int i = 0; i < parte.Count; i++)
                {
                    // o motor às vezes junta as cópias numa palavra só ("11" por "1 1"): uma palavra mais larga que o lugar não vale
                    var textos = lugares[i].Select(q => string.Join(" ", lidas.Where(p => p.Caixa.W * folha.Width <= q.Width && q.Contains(new Point((int)(p.Caixa.Cx * folha.Width), (int)(p.Caixa.Cy * folha.Height)))).OrderBy(p => p.Caixa.X).Select(p => p.Texto))).Where(t => t != "").ToList();
                    var voto = textos.GroupBy(t => t).OrderByDescending(g => g.Count()).FirstOrDefault();
                    r[de + i] = voto != null && (jeito == Jeito.Acompanhada || voto.Count() >= 2) ? voto.Key : null;
                }
            }
            return r;
        }

        static Mat Montar(Mat letras, List<Falta> faltam, Jeito jeito, out List<List<Rect>> lugares)
        {
            int margem = Letra * 2, vao = (int)(Letra * (jeito == Jeito.Repetida ? 1.1 : 0.55)), passo = (int)(Letra * 2.4);
            var tiras = new List<(Mat Pedaco, Point Onde)>(); lugares = new();
            int y = margem, largura = 0;
            foreach (var f in faltam)
            {
                double k = Math.Clamp((double)Letra / f.Tinta.Height, 0.2, 6);
                int x = margem, fundo = y + (int)(f.Tinta.Height * k); var dela = new List<Rect>();
                void Por(Rect de, bool alvo)
                {
                    int folga = Math.Max(1, de.Height / 12);
                    var q = new Rect(de.X - folga, de.Y - folga, de.Width + 2 * folga, de.Height + 2 * folga) & new Rect(0, 0, letras.Width, letras.Height);
                    using var c = letras[q]; var m = new Mat();
                    Cv2.Resize(c, m, new Size(Math.Max(2, q.Width * k), Math.Max(2, q.Height * k)), 0, 0, k < 1 ? InterpolationFlags.Area : InterpolationFlags.Cubic);
                    // cada pedaço na altura que tem na página, em relação ao número: a linha de base continua a mesma
                    int em = y + (int)((q.Y - f.Tinta.Y) * k);
                    var lugar = new Rect(x, Math.Max(0, em), m.Width, m.Height);
                    tiras.Add((m, lugar.Location));
                    if (alvo) dela.Add(new Rect(lugar.X - vao / 2, lugar.Y - Letra / 2, lugar.Width + vao, lugar.Height + Letra));
                    x += m.Width + vao; fundo = Math.Max(fundo, lugar.Bottom);
                }
                bool com = jeito == Jeito.Acompanhada;
                if (com && f.Antes is { } a) Por(a, false);
                for (int i = 0; i < (jeito == Jeito.Repetida ? Vezes : 1); i++) Por(f.Tinta, true);
                if (com && f.Depois is { } d) Por(d, false);
                lugares.Add(dela); largura = Math.Max(largura, x + margem); y = Math.Max(y + passo, fundo + Letra);
            }
            var folha = new Mat(y + margem, Math.Max(largura, 12 * Letra), MatType.CV_8UC1, Scalar.White);
            foreach (var (m, p) in tiras)
                using (m)
                {
                    var r = new Rect(p, m.Size()) & new Rect(0, 0, folha.Width, folha.Height);
                    using var de = m[new Rect(0, 0, r.Width, r.Height)]; using var ate = folha[r];
                    Cv2.Min(de, ate, ate);
                }
            return folha;
        }
    }
}
