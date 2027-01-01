using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// A partitura do vídeo tutorial: um cartão claro com as duas pautas e até quatro compassos, parado enquanto a faixa azul anda. Cada nota fica no
    /// lugar do instante dela dentro do compasso, então a faixa corre sem pular. Só desenho: roda na linha do <see cref="LessonRenderer"/>.
    /// </summary>
    sealed class LessonScore
    {
        public const int Largura = 1840, Altura = 312;
        const double E = 12, Sol = 74, Fa = 206, Borda = 36, Haste = 1.5, Fio = 1.5;
        const int CimaDoSol = 38, CimaDoFa = 26;      // o fá e o lá das linhas de cima, contando as letras desde o dó mais grave
        public static readonly Color Papel = Color.FromRgb(0xF7, 0xF7, 0xF5), Tinta = Color.FromRgb(0x20, 0x23, 0x27);
        static readonly Brush _tinta = Pincel(Tinta), _fraca = Pincel(Color.FromRgb(0x6B, 0x70, 0x76)), _linha = Pincel(Color.FromRgb(0x8E, 0x93, 0x99));
        static readonly Typeface _letra = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Dictionary<string, Geometry> _sinais = new();
        static readonly int[] Sustenidos = { 38, 35, 39, 36, 33, 37, 34 }, Bemois = { 34, 37, 33, 36, 32, 35, 31 };

        static Brush Pincel(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        readonly Licao _l;
        /// <summary>Onde cada compasso começa, a folga antes da primeira nota e a largura.</summary>
        readonly (double X, double Antes, double L)[] _onde;
        readonly int[] _pagina;

        public LessonScore(Licao l)
        {
            _l = l; _onde = new (double, double, double)[l.Compassos.Count]; _pagina = new int[l.Compassos.Count];
            for (int p = 0; p < l.Paginas.Count; p++)
            {
                var (de, n) = l.Paginas[p]; double x = Cabeca, sobra = Largura - Borda - x; var folga = new double[n]; var peso = new double[n];
                for (int i = 0; i < n; i++)
                {
                    var c = l.Compassos[de + i];
                    folga[i] = 30 + (Muda(de + i) ? 30 : 0); peso[i] = Math.Sqrt(4.0 * c.Em / c.Por);
                    // o começo de uma página incompleta fica do mesmo tamanho dos outros, em vez de esticar
                }
                double todo = Math.Max(peso.Sum(), peso.Average() * Math.Min(4, l.Paginas[0].Quantos)), livre = sobra - folga.Sum();
                for (int i = 0; i < n; i++) { double w = folga[i] + livre * peso[i] / todo; _onde[de + i] = (x, folga[i], w); _pagina[de + i] = p; x += w; }
            }
        }

        double Cabeca => Borda + 58 + Math.Abs(_l.Quintas) * E * 0.95 + 6;
        bool Muda(int i) => i == 0 || _l.Compassos[i].Em != _l.Compassos[i - 1].Em || _l.Compassos[i].Por != _l.Compassos[i - 1].Por;
        public int Pagina(int compasso) => _pagina[compasso];

        /// <summary>Onde cai um instante do compasso (0 a 1). As notas usam até 0,97; a faixa, no fim, alcança o começo do compasso seguinte.</summary>
        double X(int c, double f) { var (x, antes, l) = _onde[c]; return x + antes + f * (l - antes - 14); }

        public double Faixa(int c, double f)
        {
            const double Solta = 0.75; double x = X(c, f);
            if (f <= Solta) return x;
            bool ultimo = c + 1 >= _onde.Length || _pagina[c + 1] != _pagina[c];
            double fim = ultimo ? X(c, 1) : X(c + 1, 0);
            return X(c, Solta) + (fim - X(c, Solta)) * (f - Solta) / (1 - Solta);
        }

        // ---------------- o desenho ----------------

        public void Desenhar(DrawingContext d, int pagina)
        {
            var (de, n) = _l.Paginas[pagina]; var (ux, _, ul) = _onde[de + n - 1]; double fim = ux + ul;
            d.DrawRectangle(Pincel(Papel), null, new Rect(0, 0, Largura, Altura));
            foreach (double y in new[] { Sol, Fa }) for (int i = 0; i < 5; i++) Risco(d, _linha, Borda, y + i * E, fim - Borda, Fio);
            Risca(d, _tinta, Borda, Sol, Fa + 4 * E - Sol, 2);
            // a chave que junta as duas pautas
            d.PushTransform(new TranslateTransform(Borda - 20, Fa + 4 * E)); d.PushTransform(new ScaleTransform(2 * E / 100, (Fa + 4 * E - Sol) / 400)); d.DrawGeometry(_tinta, null, Sinal(MusicGlyphs.Chave)); d.Pop(); d.Pop();
            Por(d, MusicGlyphs.ClaveDeSol, Borda + 12, Sol + 3 * E); Por(d, MusicGlyphs.ClaveDeFa, Borda + 12, Fa + E);
            for (int i = 0; i < Math.Abs(_l.Quintas); i++)
            {
                int passo = _l.Quintas > 0 ? Sustenidos[i] : Bemois[i]; double x = Borda + 56 + i * E * 0.95;
                string s = _l.Quintas > 0 ? MusicGlyphs.Sustenido : MusicGlyphs.Bemol;
                Por(d, s, x, Y(passo, true)); Por(d, s, x, Y(passo - 14, false));
            }
            Nome(d, _l.Tom, Borda, 12, 17, _fraca);
            for (int i = de; i < de + n; i++)
            {
                var (x, antes, l) = _onde[i];
                Risca(d, _tinta, x + l - 1, Sol, Fa + 4 * E - Sol, i == _onde.Length - 1 ? 4 : Fio);
                Texto(d, _l.Compassos[i].Numero.ToString(), x + 4, Sol - 38, 14, _fraca);
                if (Muda(i)) foreach (double y in new[] { Sol, Fa }) { Numero(d, _l.Compassos[i].Em, x + 18, y + E); Numero(d, _l.Compassos[i].Por, x + 18, y + 3 * E); }
                bool dNoFa = Passa(i, true), eNoSol = Passa(i, false) && !dNoFa;
                Mao(d, i, true, !dNoFa, dNoFa ? 1 : eNoSol ? 1 : 0, dNoFa); Mao(d, i, false, eNoSol, eNoSol || dNoFa ? -1 : 0, eNoSol);
                if (dNoFa) Por(d, MusicGlyphs.PausaInteira, x + antes + (l - antes) / 2 - 8, Sol + E);
                if (eNoSol) Por(d, MusicGlyphs.PausaInteira, x + antes + (l - antes) / 2 - 8, Fa + E);
            }
        }

        /// <summary>A mão foi para a região da outra neste compasso: as notas dela vão para a outra pauta, em vez de uma pilha de linhas a mais.</summary>
        bool Passa(int c, bool direita)
        {
            var t = _l.Pauta(c, direita).SelectMany(f => f.Teclas).ToList();
            return t.Count > 0 && (direita ? t.Average() < 55 : t.Average() > 64);
        }

        static double Y(int passo, bool sol) => sol ? Sol + (CimaDoSol - passo) * E / 2 : Fa + (CimaDoFa - passo) * E / 2;
        (int Passo, int Acidente) Lugar(int tecla) { var (l, a) = _l.Grafia(tecla); return (l + 7 * ((tecla - a) / 12 - 1), a); }

        sealed class Nota { public Figura F; public double X; public (int Passo, int Acidente)[] Ns; public int Oitava; public bool Sobe; public double Ponta; public bool Presa; }

        void Mao(DrawingContext d, int c, bool direita, bool sol, int lado, bool visita)
        {
            var figuras = _l.Pauta(c, direita); var comp = _l.Compassos[c]; double dura = Licao.Semibreve * comp.Em / (double)comp.Por;
            var (x0, antes, largo) = _onde[c]; var acidentes = new Dictionary<int, int>(); var l = new List<Nota>();
            foreach (var f in figuras)
            {
                double x = X(c, f.De / dura);
                if (f.Teclas.Length == 0)
                {
                    if (visita) continue;
                    double y = sol ? Sol : Fa;
                    if (f.De == 0 && f.Dura >= dura) Por(d, MusicGlyphs.PausaInteira, x0 + antes + (largo - antes) / 2 - 8, y + E);
                    else Por(d, f.Dura >= 24 ? MusicGlyphs.PausaMeia : f.Dura >= 12 ? MusicGlyphs.Pausa4 : MusicGlyphs.Pausa8, x, y + 2 * E);
                    continue;
                }
                var n = new Nota { F = f, X = x, Ns = f.Teclas.Select(Lugar).OrderBy(p => p.Passo).ToArray() };
                // muito alto ou muito baixo: uma oitava para dentro, com o sinal
                int teto = lado > 0 ? sol ? 42 : 30 : sol ? 49 : 37, chao = sol ? 20 : 10;
                while (n.Ns[^1].Passo - 7 * n.Oitava > teto) n.Oitava++;
                while (n.Ns[0].Passo - 7 * n.Oitava < chao && n.Oitava <= 0) n.Oitava--;
                l.Add(n);
            }
            int meio = sol ? 34 : 22;
            // a direção da haste e as barras: as notas curtas do mesmo tempo andam juntas
            int grupo = comp.Por == 8 && comp.Em % 3 == 0 ? 18 : comp.Por == 8 ? 6 : 12;
            for (int i = 0; i < l.Count;)
            {
                int j = i + 1;
                if (Curta(l[i].F)) while (j < l.Count && Curta(l[j].F) && l[j].F.De / grupo == l[i].F.De / grupo && l[j].F.De == l[j - 1].F.De + l[j - 1].F.Dura) j++;
                var g = l.GetRange(i, j - i);
                int alto = g.Max(n => n.Ns[^1].Passo - 7 * n.Oitava), baixo = g.Min(n => n.Ns[0].Passo - 7 * n.Oitava);
                bool sobe = lado != 0 ? lado > 0 : alto - meio < meio - baixo;
                double ponta = sobe ? Math.Min(Y(alto, sol) - 3.4 * E, Y(meio, sol)) : Math.Max(Y(baixo, sol) + 3.4 * E, Y(meio, sol));
                foreach (var n in g) { n.Sobe = sobe; n.Presa = g.Count > 1; n.Ponta = g.Count > 1 ? ponta : sobe ? Math.Min(Y(n.Ns[^1].Passo - 7 * n.Oitava, sol) - 3.4 * E, Y(meio, sol)) : Math.Max(Y(n.Ns[0].Passo - 7 * n.Oitava, sol) + 3.4 * E, Y(meio, sol)); }
                foreach (var n in g) Cabecas(d, n, sol, acidentes);
                if (g.Count > 1) Barras(d, g, sobe, ponta);
                if (g.Any(n => n.F.Tercina))
                {
                    double m = (g[0].X + g[^1].X) / 2 + 3;
                    if (g.Count > 1 || g[0].F.Dura == 8) Texto(d, "3", m, sobe ? ponta - 18 : ponta + 3, 12, _tinta);
                }
                i = j;
            }
            for (int i = 0; i < l.Count; i++) if (l[i].F.Ligada) Ligar(d, l[i], i > 0 ? l[i - 1].X + 18 : _pagina[c] == (c > 0 ? _pagina[c - 1] : -1) ? Ultima(c - 1, direita) + 18 : l[i].X - 34, sol);
            // a ligadura que continua na outra página
            if (l.Count > 0 && c + 1 < _onde.Length && _pagina[c + 1] != _pagina[c] && _l.Pauta(c + 1, direita).FirstOrDefault() is { Ligada: true }) Ligar(d, l[^1], l[^1].X + 18, sol, x0 + largo - 4);
            foreach (var (n, i) in l.Select((n, i) => (n, i)))
                if (n.Oitava != 0 && (i == 0 || l[i - 1].Oitava != n.Oitava)) Texto(d, (Math.Abs(n.Oitava) == 1 ? "8" : "15") + (n.Oitava > 0 ? "va" : "vb"), n.X - (acidentes.Count > 0 && n.Ns.Any(x => x.Acidente != Tom(x.Passo)) ? 48 : 32), Y(n.Ns[n.Oitava > 0 ? ^1 : 0].Passo - 7 * n.Oitava, sol) - 10, 13, _tinta);
        }

        double Ultima(int c, bool direita)
        {
            var f = _l.Pauta(c, direita).LastOrDefault(); var comp = _l.Compassos[c];
            return f == null ? X(c, 1) - 20 : X(c, f.De / (Licao.Semibreve * comp.Em / (double)comp.Por));
        }

        static bool Curta(Figura f) => f.Dura is 3 or 4 or 6 or 9;

        void Cabecas(DrawingContext d, Nota n, bool sol, Dictionary<int, int> acidentes)
        {
            int dura = n.F.Dura; bool redonda = dura >= 48, vazada = dura is >= 24 and < 48; double w = (redonda ? 1.69 : 1.18) * E, y0 = sol ? Sol : Fa;
            string cabeca = redonda ? MusicGlyphs.Redonda : vazada ? MusicGlyphs.Vazada : MusicGlyphs.Cheia;
            // duas notas vizinhas não cabem uma em cima da outra: uma passa para o outro lado da haste
            var fora = new bool[n.Ns.Length];
            if (n.Sobe) { for (int i = 1; i < fora.Length; i++) fora[i] = n.Ns[i].Passo - n.Ns[i - 1].Passo <= 1 && !fora[i - 1]; }
            else for (int i = fora.Length - 2; i >= 0; i--) fora[i] = n.Ns[i + 1].Passo - n.Ns[i].Passo <= 1 && !fora[i + 1];
            double esquerda = n.X - (!n.Sobe && fora.Any(f => f) ? w : 0); var colunas = new List<double>();
            for (int i = n.Ns.Length - 1; i >= 0; i--)
            {
                int p = n.Ns[i].Passo - 7 * n.Oitava; double y = Y(p, sol), x = n.X + (fora[i] ? n.Sobe ? w - Haste : -w + Haste : 0);
                for (double k = y0 - E; k >= y - 1; k -= E) Risco(d, _tinta, x - 4, k, w + 8, Fio);
                for (double k = y0 + 5 * E; k <= y + 1; k += E) Risco(d, _tinta, x - 4, k, w + 8, Fio);
                Por(d, cabeca, x, y);
                if (dura is 36 or 18 or 9) Por(d, MusicGlyphs.Ponto, n.X + w * (fora.Any(f => f) && n.Sobe ? 2 : 1) + 4, ((y - y0) / E) % 1 == 0 ? y - E / 2 : y);
                int tom = Tom(n.Ns[i].Passo), quer = n.Ns[i].Acidente, agora = acidentes.GetValueOrDefault(n.Ns[i].Passo, tom);
                acidentes[n.Ns[i].Passo] = quer;
                if (quer == agora || n.F.Ligada) continue;
                int col = 0; while (col < colunas.Count && Math.Abs(colunas[col] - y) < 3 * E) col++;
                if (col < colunas.Count) colunas[col] = y; else colunas.Add(y);
                double ax = esquerda - (col + 1) * E * 1.12 - 1;
                if (quer == 0) Por(d, MusicGlyphs.Bequadro, ax + 3, y); else for (int k = 0; k < Math.Abs(quer); k++) Por(d, quer > 0 ? MusicGlyphs.Sustenido : MusicGlyphs.Bemol, ax - k * E * 0.8, y);
            }
            if (redonda) return;
            double hx = n.Sobe ? n.X + w - Haste : n.X, raiz = Y((n.Sobe ? n.Ns[0].Passo : n.Ns[^1].Passo) - 7 * n.Oitava, sol) + (n.Sobe ? -0.168 : 0.168) * E;
            Risca(d, _tinta, hx, Math.Min(raiz, n.Ponta), Math.Abs(raiz - n.Ponta), Haste);
            if (!n.Presa && Curta(n.F)) Por(d, dura == 3 ? n.Sobe ? MusicGlyphs.Bandeira16Cima : MusicGlyphs.Bandeira16Baixo : n.Sobe ? MusicGlyphs.Bandeira8Cima : MusicGlyphs.Bandeira8Baixo, hx, n.Ponta);
        }

        /// <summary>O que o tom já diz desta letra.</summary>
        int Tom(int passo)
        {
            int letra = passo % 7;
            for (int i = 0; i < Math.Abs(_l.Quintas); i++) if ((_l.Quintas > 0 ? Sustenidos[i] : Bemois[i]) % 7 == letra) return Math.Sign(_l.Quintas);
            return 0;
        }

        static void Barras(DrawingContext d, List<Nota> g, bool sobe, double ponta)
        {
            const double Grossa = 0.5 * E; double w = 1.18 * E;
            double Hx(Nota n) => sobe ? n.X + w - Haste : n.X;
            double y = sobe ? ponta : ponta - Grossa;
            d.DrawRectangle(_tinta, null, new Rect(Hx(g[0]), y, Hx(g[^1]) + Haste - Hx(g[0]), Grossa));
            y += sobe ? 0.75 * E : -0.75 * E;
            for (int i = 0; i < g.Count; i++)
            {
                if (g[i].F.Dura != 3) continue;
                if (i + 1 < g.Count && g[i + 1].F.Dura == 3) d.DrawRectangle(_tinta, null, new Rect(Hx(g[i]), y, Hx(g[i + 1]) + Haste - Hx(g[i]), Grossa));
                else if (i == 0 || g[i - 1].F.Dura != 3) d.DrawRectangle(_tinta, null, new Rect(i == 0 ? Hx(g[i]) : Hx(g[i]) - E + Haste, y, E, Grossa));
            }
        }

        static void Ligar(DrawingContext d, Nota n, double de, bool sol, double ate = 0)
        {
            if (ate == 0) ate = n.X - 3;
            if (ate - de < 14) { double m = (de + ate) / 2; de = m - 7; ate = m + 7; }
            foreach (var (p, i) in n.Ns.Select((p, i) => (p, i)))
            {
                bool cima = n.Ns.Length == 1 ? !n.Sobe : i >= n.Ns.Length / 2; double s = cima ? -1 : 1, y = Y(p.Passo - 7 * n.Oitava, sol) + s * 0.55 * E, h = Math.Min(10, 4 + (ate - de) * 0.06);
                var g = new StreamGeometry();
                using (var c = g.Open()) { c.BeginFigure(new(de, y), true, true); c.QuadraticBezierTo(new((de + ate) / 2, y + s * 2 * h), new(ate, y), false, false); c.QuadraticBezierTo(new((de + ate) / 2, y + s * (2 * h - 4)), new(de, y), false, false); }
                g.Freeze(); d.DrawGeometry(_tinta, null, g);
            }
        }

        // ---------------- peças ----------------

        static Geometry Sinal(string s) { if (!_sinais.TryGetValue(s, out var g)) { _sinais[s] = g = Geometry.Parse(s); g.Freeze(); } return g; }

        static void Por(DrawingContext d, string sinal, double x, double y)
        {
            d.PushTransform(new MatrixTransform(E / 100, 0, 0, E / 100, x, y)); d.DrawGeometry(_tinta, null, Sinal(sinal)); d.Pop();
        }

        static readonly string[] _numeros = { MusicGlyphs.Num0, MusicGlyphs.Num1, MusicGlyphs.Num2, MusicGlyphs.Num3, MusicGlyphs.Num4, MusicGlyphs.Num5, MusicGlyphs.Num6, MusicGlyphs.Num7, MusicGlyphs.Num8, MusicGlyphs.Num9 };
        static void Numero(DrawingContext d, int n, double meio, double y) { string s = n.ToString(); double x = meio - s.Length * E * 0.9; foreach (char c in s) { Por(d, _numeros[c - '0'], x, y); x += E * 1.7; } }

        static void Risco(DrawingContext d, Brush b, double x, double y, double l, double g) => d.DrawRectangle(b, null, new Rect(x, y - g / 2, l, g));
        static void Risca(DrawingContext d, Brush b, double x, double y, double a, double g) => d.DrawRectangle(b, null, new Rect(x, y, g, a));
        static FormattedText Escrito(string s, double corpo, Brush b) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _letra, corpo, b, 1);
        static void Texto(DrawingContext d, string s, double x, double y, double corpo, Brush b) => d.DrawText(Escrito(s, corpo, b), new Point(x, y));

        /// <summary>O nome de uma nota ou de um tom. O bemol e o sustenido são os da partitura: nem toda fonte os tem.</summary>
        /// <returns>A largura do que foi escrito. Sem onde escrever (nulo), só mede.</returns>
        public static double Nome(DrawingContext d, string s, double x, double y, double corpo, Brush b)
        {
            double x0 = x;
            foreach (string parte in Regex.Split(s, "([♯♭])"))
            {
                if (parte.Length == 0) continue;
                if (parte is "♯" or "♭")
                {
                    double k = corpo * 0.3 / 100;
                    if (d != null) { d.PushTransform(new MatrixTransform(k, 0, 0, k, x + corpo * 0.06, y + corpo * (parte == "♯" ? 0.62 : 0.76))); d.DrawGeometry(b, null, Sinal(parte == "♯" ? MusicGlyphs.Sustenido : MusicGlyphs.Bemol)); d.Pop(); }
                    x += corpo * 0.38; continue;
                }
                var t = Escrito(parte, corpo, b); d?.DrawText(t, new Point(x, y)); x += t.WidthIncludingTrailingWhitespace;
            }
            return x - x0;
        }
        public static double Alto(double corpo) => Escrito("C", corpo, _tinta).Height;
    }
}
