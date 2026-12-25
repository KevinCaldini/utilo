using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// Põe as palavras do OCR na ordem em que se lê: linha a linha, juntando os pedaços de uma mesma linha que o OCR separou, e coluna por
    /// coluna quando a página é de texto em colunas. Também acerta o texto corrigido à mão de volta com o lugar de cada palavra.
    /// </summary>
    static class TextLayout
    {
        // "proporcao" é a altura dividida pela largura da página: as caixas são frações, e um vão na horizontal só se compara com a
        // altura da letra depois de passar por ela

        /// <summary>Palavras agrupadas em linhas, de cima para baixo; dentro da linha, da esquerda para a direita.</summary>
        public static List<List<Palavra>> EmLinhas(IEnumerable<Palavra> palavras, double proporcao)
        {
            var linhas = new List<(List<Palavra> P, double Cy, double H)>();
            foreach (var p in palavras.OrderBy(p => p.Caixa.Cy))
            {
                int melhor = -1; double perto = double.MaxValue;
                for (int i = Math.Max(0, linhas.Count - 6); i < linhas.Count; i++)
                {
                    double d = Math.Abs(linhas[i].Cy - p.Caixa.Cy);
                    if (d < 0.5 * Math.Max(linhas[i].H, p.Caixa.H) && d < perto) { perto = d; melhor = i; }
                }
                if (melhor < 0) { linhas.Add((new List<Palavra> { p }, p.Caixa.Cy, p.Caixa.H)); continue; }
                var l = linhas[melhor]; l.P.Add(p);
                linhas[melhor] = (l.P, l.P.Average(x => x.Caixa.Cy), l.P.Average(x => x.Caixa.H));
            }
            return linhas.OrderBy(l => l.Cy).Select(l => l.P.OrderBy(p => p.Caixa.X).ToList()).ToList();
        }

        /// <summary>Uma linha partida onde o espaço em branco é grande demais para ser entre palavras.</summary>
        public static List<List<Palavra>> EmPartes(List<Palavra> linha, double proporcao, double vao)
        {
            double alt = linha.Average(p => p.Caixa.H) * proporcao;
            var r = new List<List<Palavra>>();
            foreach (var p in linha)
                if (r.Count > 0 && p.Caixa.X - r[^1].Max(x => x.Caixa.Direita) < vao * alt) r[^1].Add(p); else r.Add(new() { p });
            return r;
        }

        /// <summary>As linhas da página na ordem de leitura.</summary>
        public static List<LinhaLida> Ordenar(IReadOnlyList<Palavra> palavras, IReadOnlyList<Tabela> tabelas, double proporcao)
        {
            var r = new List<LinhaLida>();
            if (palavras.Count == 0) return r;
            // dentro de uma tabela a leitura é sempre por linha: uma linha da tabela, com as células separadas por tabulação
            var fora = palavras.Where(p => !tabelas.Any(t => t.Caixa.Tem(p.Caixa.Cx, p.Caixa.Cy))).ToList();
            var partes = EmLinhas(fora, proporcao).SelectMany(l => EmPartes(l, proporcao, 1.6)).ToList();
            double alt = palavras.Select(p => p.Caixa.H).OrderBy(h => h).ElementAt(palavras.Count / 2);
            var blocos = new List<List<Palavra>>();
            Cortar(partes, proporcao, alt, blocos, 0);
            foreach (var b in blocos) r.AddRange(EmLinhas(b, proporcao).Select(l => new LinhaLida { Palavras = l }));
            // cada tabela entra antes da primeira linha que começa abaixo dela
            foreach (var t in tabelas)
            {
                int i = r.FindIndex(l => l.Caixa.Cy > t.Caixa.Y);
                var dela = new List<LinhaLida>();
                for (int y = 0; y < t.Linhas; y++)
                {
                    var ps = palavras.Where(p => t.Caixa.Tem(p.Caixa.Cx, p.Caixa.Cy) && p.Caixa.Cy >= t.Y[y] && p.Caixa.Cy < t.Y[y + 1]);
                    dela.AddRange(EmLinhas(ps, proporcao).Select(l => new LinhaLida { Palavras = l }));
                }
                r.InsertRange(i < 0 ? r.Count : i, dela);
            }
            return r;
        }

        static void Cortar(List<List<Palavra>> partes, double proporcao, double alt, List<List<Palavra>> saida, int nivel)
        {
            if (partes.Count == 0) return;
            if (nivel < 12)
            {
                if (Corredor(partes, proporcao, alt) is { } x)
                {
                    Cortar(partes.Where(p => Ret.Uniao(p.Select(w => w.Caixa)).Cx < x).ToList(), proporcao, alt, saida, nivel + 1);
                    Cortar(partes.Where(p => Ret.Uniao(p.Select(w => w.Caixa)).Cx >= x).ToList(), proporcao, alt, saida, nivel + 1);
                    return;
                }
                // um título por cima das colunas esconde o corredor: procura o corte de lado a lado que o revela
                double corte = 0; int ganho = 0;
                foreach (var y in Vaos(partes))
                {
                    var cima = partes.Where(p => p[0].Caixa.Cy < y).ToList(); var baixo = partes.Where(p => p[0].Caixa.Cy >= y).ToList();
                    int g = Math.Max(Corredor(cima, proporcao, alt) != null ? cima.Count : 0, Corredor(baixo, proporcao, alt) != null ? baixo.Count : 0);
                    if (g > ganho) { ganho = g; corte = y; }
                }
                if (ganho > 0)
                {
                    Cortar(partes.Where(p => p[0].Caixa.Cy < corte).ToList(), proporcao, alt, saida, nivel + 1);
                    Cortar(partes.Where(p => p[0].Caixa.Cy >= corte).ToList(), proporcao, alt, saida, nivel + 1);
                    return;
                }
            }
            saida.Add(partes.SelectMany(p => p).ToList());
        }

        /// <summary>As alturas em que nenhuma linha passa.</summary>
        static List<double> Vaos(List<List<Palavra>> partes)
        {
            var c = partes.Select(p => Ret.Uniao(p.Select(w => w.Caixa))).OrderBy(r => r.Y).ToList();
            var r = new List<double>(); double fim = c[0].Embaixo;
            foreach (var x in c.Skip(1)) { if (x.Y > fim) r.Add((x.Y + fim) / 2); fim = Math.Max(fim, x.Embaixo); }
            return r;
        }

        /// <summary>O corredor vertical em branco entre duas colunas de texto corrido, ou nulo.</summary>
        static double? Corredor(List<List<Palavra>> partes, double proporcao, double alt)
        {
            if (partes.Count < 8) return null;
            var c = partes.Select(p => Ret.Uniao(p.Select(w => w.Caixa))).OrderBy(r => r.X).ToList();
            double tudo = c.Max(r => r.Direita) - c[0].X, fim = c[0].Direita, melhor = 0; double? onde = null;
            for (int i = 1; i < c.Count; i++)
            {
                double vao = c[i].X - fim;
                if (vao > alt * proporcao * 1.1 && vao > melhor)
                {
                    var e = c.Take(i).ToList(); var d = c.Skip(i).ToList();
                    // as duas colunas têm de ser de linhas largas: rótulo e valor lado a lado são lidos na mesma linha
                    if (e.Count >= 4 && d.Count >= 4 && Meio(e) > tudo * 0.22 && Meio(d) > tudo * 0.22) { melhor = vao; onde = (c[i].X + fim) / 2; }
                }
                fim = Math.Max(fim, c[i].Direita);
            }
            return onde;
            static double Meio(List<Ret> l) => l.Select(r => r.W).OrderBy(w => w).ElementAt(l.Count / 2);
        }

        // ---------------- texto ----------------

        /// <summary>A linha como texto: tabulação onde há um vão largo (colunas de uma tabela, rótulo e valor).</summary>
        public static string Texto(LinhaLida l, double proporcao) =>
            l.Palavras.Count == 0 ? "" : string.Join("\t", EmPartes(l.Palavras, proporcao, 1.6).Select(p => string.Join(" ", p.Select(w => w.Texto))));

        /// <summary>Uma linha de tabela, com uma tabulação entre as colunas também quando a célula está vazia.</summary>
        static string Texto(LinhaLida l, Tabela t)
        {
            // a palavra de uma célula que ocupa várias colunas conta na primeira delas
            int y = Math.Clamp(Array.FindLastIndex(t.Y, v => v <= l.Caixa.Cy), 0, t.Linhas - 1);
            var c = Enumerable.Range(0, t.Colunas).Select(i => string.Join(" ", l.Palavras.Where(p => t.Ocupa[y, i] > 0 && p.Caixa.Cx >= t.X[i] && p.Caixa.Cx < t.X[Math.Min(t.Colunas, i + t.Ocupa[y, i])]).Select(p => p.Texto)));
            return string.Join("\t", c).TrimEnd('\t');
        }

        /// <summary>O texto da página inteira, com uma linha em branco entre blocos afastados.</summary>
        public static string Texto(Leitura r)
        {
            var s = new System.Text.StringBuilder();
            Tabela antes = null;
            for (int i = 0; i < r.Linhas.Count; i++)
            {
                var caixa = r.Linhas[i].Caixa; var tabela = r.Tabelas.FirstOrDefault(t => t.Caixa.Tem(caixa.Cx, caixa.Cy));
                if (i > 0)
                {
                    Ret a = r.Linhas[i - 1].Caixa, b = r.Linhas[i].Caixa;
                    s.Append('\n');
                    // as linhas de uma mesma tabela ficam juntas, por mais altas que sejam
                    if ((tabela == null || tabela != antes) && (b.Y - a.Embaixo > 1.25 * Math.Max(a.H, b.H) || b.Y < a.Y - a.H)) s.Append('\n');
                }
                s.Append(tabela != null ? Texto(r.Linhas[i], tabela) : Texto(r.Linhas[i], r.Proporcao));
                antes = tabela;
            }
            return s.ToString();
        }

        static readonly char[] Branco = { ' ', '\t', '\u00A0' };
        static string[] Palavras(string linha) => linha.Split(Branco, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>
        /// As linhas que valem para exportar: as do OCR, ou o texto corrigido à mão com cada palavra no lugar da que ela substituiu. Palavra
        /// nova fica encostada na vizinha; linha nova, logo abaixo da anterior.
        /// </summary>
        public static List<LinhaLida> Valendo(Leitura r, string editado)
        {
            if (editado == null) return r.Linhas;
            var todas = editado.Replace("\r", "").Split('\n').Select(Palavras).ToList();
            var novas = new List<string[]>(); var quebras = new List<bool>();
            for (int i = 0; i < todas.Count; i++) if (todas[i].Length > 0) { quebras.Add(i > 0 && todas[i - 1].Length == 0); novas.Add(todas[i]); }
            var velhas = r.Linhas;
            var par = Emparelhar(velhas.Select(l => l.Palavras.Select(p => p.Texto).ToArray()).ToList(), novas);
            var saida = new List<LinhaLida>();
            Ret anterior = velhas.Count > 0 ? velhas[0].Caixa with { Y = Math.Max(0, velhas[0].Caixa.Y - 1.4 * velhas[0].Caixa.H) } : new Ret(0.08, 0.05, 0.84, 0.014 / r.Proporcao * 1.4);
            for (int i = 0; i < novas.Count; i++)
            {
                LinhaLida l;
                if (par[i] >= 0) l = Encaixar(velhas[par[i]], novas[i]);
                else
                {
                    double y = Math.Min(1 - anterior.H, anterior.Y + (saida.Count == 0 ? 0 : 1.2 * anterior.H)), largo = Math.Min(1 - anterior.X, novas[i].Sum(t => t.Length + 1) * anterior.H * r.Proporcao * 0.5);
                    l = new LinhaLida { Palavras = Repartir(novas[i], new Ret(anterior.X, y, Math.Max(0.02, largo), anterior.H)) };
                }
                l.Quebra = quebras[i];
                saida.Add(l); anterior = l.Caixa;
            }
            return saida;
        }

        /// <summary>Para cada linha nova, a antiga que ela corrige (-1: nenhuma), sem trocar a ordem.</summary>
        static int[] Emparelhar(List<string[]> velhas, List<string[]> novas)
        {
            int n = velhas.Count, m = novas.Count;
            var r = Enumerable.Repeat(-1, m).ToArray();
            int ini = 0; while (ini < n && ini < m && velhas[ini].SequenceEqual(novas[ini])) { r[ini] = ini; ini++; }
            int fim = 0; while (fim < n - ini && fim < m - ini && velhas[n - 1 - fim].SequenceEqual(novas[m - 1 - fim])) { r[m - 1 - fim] = n - 1 - fim; fim++; }
            int a = n - ini - fim, b = m - ini - fim;
            if (a <= 0 || b <= 0) return r;
            var v = new double[a + 1, b + 1];
            for (int i = a - 1; i >= 0; i--)
                for (int j = b - 1; j >= 0; j--)
                    v[i, j] = Math.Max(Math.Max(v[i + 1, j], v[i, j + 1]), v[i + 1, j + 1] + Parecidas(velhas[ini + i], novas[ini + j]));
            for (int i = 0, j = 0; i < a && j < b;)
            {
                double p = Parecidas(velhas[ini + i], novas[ini + j]);
                if (p > 0 && Math.Abs(v[i, j] - v[i + 1, j + 1] - p) < 1e-9) { r[ini + j] = ini + i; i++; j++; }
                else if (v[i + 1, j] >= v[i, j + 1]) i++; else j++;
            }
            return r;
        }

        /// <summary>De 0 a 1, pelos pares de letras em comum: uma letra corrigida quase não muda a nota.</summary>
        static double Parecidas(string[] a, string[] b)
        {
            static Dictionary<int, int> Pares(string[] l, out int total)
            {
                var d = new Dictionary<int, int>(); total = 0;
                foreach (var p in l) { char ant = ' '; foreach (var ch in p) { int k = ant << 16 | char.ToLowerInvariant(ch); d[k] = d.GetValueOrDefault(k) + 1; ant = char.ToLowerInvariant(ch); total++; } }
                return d;
            }
            var x = Pares(a, out int ta); var y = Pares(b, out int tb);
            int comum = x.Sum(p => Math.Min(p.Value, y.GetValueOrDefault(p.Key)));
            double s = ta + tb == 0 ? 0 : 2.0 * comum / (ta + tb);
            return s < 0.3 ? 0 : s;
        }

        /// <summary>As palavras novas nos lugares das antigas: as iguais ficam onde estavam e as outras dividem o espaço entre elas.</summary>
        static LinhaLida Encaixar(LinhaLida velha, string[] nova)
        {
            var de = velha.Palavras; int n = de.Count, m = nova.Length;
            var v = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--) for (int j = m - 1; j >= 0; j--) v[i, j] = de[i].Texto == nova[j] ? v[i + 1, j + 1] + 1 : Math.Max(v[i + 1, j], v[i, j + 1]);
            var saida = new List<Palavra>();
            int a = 0, b = 0;
            while (a < n || b < m)
            {
                if (a < n && b < m && de[a].Texto == nova[b]) { saida.Add(de[a]); a++; b++; continue; }
                int i0 = a, j0 = b;
                while ((a < n || b < m) && !(a < n && b < m && de[a].Texto == nova[b])) { if (b >= m || (a < n && v[a + 1, b] >= v[a, b + 1])) a++; else b++; }
                if (b == j0) continue;      // palavra apagada
                Ret onde;
                if (a > i0) onde = Ret.Uniao(de.Skip(i0).Take(a - i0).Select(p => p.Caixa));
                else
                {
                    // palavra a mais: no vão até a próxima, ou logo depois da última
                    var c = velha.Caixa; double x0 = i0 > 0 ? de[i0 - 1].Caixa.Direita : c.X, x1 = i0 < n ? de[i0].Caixa.X : Math.Min(1, x0 + c.H);
                    // num vão largo ela fica junto da anterior: a próxima já é de outra coluna
                    if (i0 > 0) x0 = Math.Min(x1, x0 + c.H * 0.2);
                    double vao = x1 - x0; if (vao > c.W * 0.06) vao *= 0.25;
                    onde = new Ret(x0, c.Y, Math.Max(0.002, vao), c.H);
                }
                saida.AddRange(Repartir(nova.Skip(j0).Take(b - j0).ToArray(), onde));
            }
            return new LinhaLida { Palavras = saida };
        }

        static List<Palavra> Repartir(string[] textos, Ret onde)
        {
            double total = textos.Sum(t => t.Length) + (textos.Length - 1) * 0.6, x = onde.X;
            var r = new List<Palavra>();
            foreach (var t in textos) { double w = onde.W * t.Length / total; r.Add(new Palavra { Texto = t, Caixa = new Ret(x, onde.Y, w, onde.H) }); x += w + onde.W * 0.6 / total; }
            return r;
        }

        // ---------------- medida das letras ----------------

        /// <summary>
        /// Tamanho da letra (o "corpo" da fonte) em fração da altura da página, e quanto ele desce da linha de base. A caixa do OCR é
        /// justa: "ano" tem a altura de um "a" e "Ação" vai do acento à cedilha.
        /// </summary>
        public static (double Corpo, double Desce) Corpo(LinhaLida l)
        {
            var t = l.Palavras.SelectMany(p => p.Texto).ToList();
            bool sobe = t.Any(c => char.IsUpper(c) || char.IsDigit(c) || "bdfhklt|()[]/".IndexOf(c) >= 0), acento = t.Any(c => "ÁÀÂÃÉÊÍÓÔÕÚ".IndexOf(c) >= 0), desce = t.Any(c => "gjpqyçÇ,;()[]|Q".IndexOf(c) >= 0);
            double cima = acento ? 0.92 : sobe ? 0.73 : 0.53, baixo = desce ? 0.2 : 0;
            double corpo = l.Caixa.H / (cima + baixo);
            return (corpo, corpo * baixo);
        }
    }
}
