using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.Synth
{
    /// <summary>Uma nota do vídeo tutorial, em segundos, com a mão que a toca e a força dela, de 1 a 127. "Fora": a pessoa a excluiu.</summary>
    readonly record struct NotaDaLicao(double De, double Ate, int Tecla, bool Direita, int Forca, bool Fora = false)
    {
        public double Dura => Ate - De;
        public bool MesmoTamanho(NotaDaLicao o) => De == o.De && Ate == o.Ate;
    }

    /// <summary>Um compasso: onde começa e acaba, em segundos e em passos do arquivo.</summary>
    sealed record Compasso(int Numero, long De, long Ate, double Comeca, double Acaba, int Em, int Por);

    /// <summary>Um pedaço da pauta de uma mão. O tempo é contado em doze avos de semínima: cabem nele o quarto e o terço.</summary>
    /// <param name="Teclas">Vazia: é uma pausa.</param>
    sealed record Figura(int De, int Dura, int[] Teclas, bool Ligada, bool Tercina);

    /// <summary>
    /// Uma música pronta para virar vídeo tutorial: quem toca cada nota, os compassos, o tom e a partitura simplificada das duas mãos. A partitura
    /// arredonda para semicolcheias e tercinas, com uma voz por mão: é para acompanhar, não para editar.
    /// </summary>
    sealed class Licao
    {
        public const int Semibreve = 48, Seminima = 12, Colcheia = 6, Semicolcheia = 3;
        const int Bateria = 9, DoCentral = 60;

        /// <summary>Todas as notas da música, com o que a pessoa mudou nelas, e depois as que ela criou. As excluídas continuam aqui: o lugar na lista é o nome de cada uma.</summary>
        public List<NotaDaLicao> Notas { get; } = new();
        /// <summary>As mesmas notas como vieram do arquivo, na mão que teriam sem a pessoa dizer nada.</summary>
        public NotaDaLicao[] Originais { get; }
        /// <summary>O respiro entre duas notas da mesma tecla, em segundos.</summary>
        public const double Vao = 0.02;

        /// <summary>
        /// O começo mais perto do pedido em que uma nota desta duração cabe sem encostar em outra da mesma tecla: a de antes sempre solta antes de a seguinte
        /// bater.
        /// </summary>
        /// <param name="dela">As que não contam: a própria nota.</param>
        /// <param name="emCima">Só serve dali para cima.</param>
        public static double Livre(IReadOnlyList<NotaDaLicao> notas, int tecla, double quer, double dura, List<int> dela, bool emCima)
        {
            double livre = 0, melhor = double.NaN;
            void Vale(double v) { if ((!emCima || v >= quer - 1e-9) && (double.IsNaN(melhor) || Math.Abs(v - quer) < Math.Abs(melhor - quer))) melhor = v; }
            foreach (var n in notas.Where((n, i) => !n.Fora && n.Tecla == tecla && dela?.Contains(i) != true).OrderBy(n => n.De))
            {
                // um lugar justo, entre duas que já vinham coladas, vale com o vão que tiver
                double cabe = n.De - livre - dura, vao = Math.Clamp(cabe / 2, 0, Vao), menor = livre == 0 ? 0 : livre + vao; if (cabe >= -1e-9) Vale(Math.Clamp(quer, menor, Math.Max(menor, n.De - vao - dura)));
                livre = Math.Max(livre, n.Ate);
            }
            Vale(Math.Max(quer, livre == 0 ? 0 : livre + Vao));
            return melhor;
        }

        /// <summary>A nota como veio do arquivo; a que a pessoa criou não tem outra além dela mesma.</summary>
        public NotaDaLicao Original(int i, NotaDaLicao agora) => i < Originais.Length ? Originais[i] : agora;
        /// <summary>A velocidade da prévia e do vídeo: 1 é a da música.</summary>
        public double Velocidade { get; } = 1;
        readonly (Escrita.Nota Nota, double De, double Ate)[] _doArquivo;
        public List<Compasso> Compassos { get; } = new();
        public int Quintas { get; private set; }
        public bool Menor { get; private set; }
        /// <summary>A última nota soltou aqui, em segundos.</summary>
        public double Fim { get; private set; }
        public double Comeco { get; }
        /// <summary>Os compassos de cada página: quatro, ou menos quando são compridos.</summary>
        public List<(int De, int Quantos)> Paginas { get; } = new();
        readonly List<Figura>[] _direita, _esquerda;
        readonly Func<double, double> _segundos;

        public IReadOnlyList<Figura> Pauta(int compasso, bool direita) => (direita ? _direita : _esquerda)[compasso];

        /// <summary>Nulo: o arquivo não tem nenhuma nota de tecla (só bateria, por exemplo).</summary>
        /// <param name="escolhidas">Recebe quantas notas há e diz o que a pessoa mudou nelas (<see cref="HandOverrides"/>). Nulo: nada.</param>
        public static Licao De(Escrita e, Func<int, Edicoes> escolhidas = null) => e.Notas.Any(n => n.Canal != Bateria) ? new Licao(e, escolhidas) : null;

        Licao(Escrita e, Func<int, Edicoes> escolhidas)
        {
            var notas = e.Notas.Where(n => n.Canal != Bateria).OrderBy(n => n.De).ThenBy(n => n.Tecla).ToList();
            _doArquivo = notas.ConvertAll(n => (n, e.Segundos(n.De), e.Segundos(n.Ate))).ToArray();
            // sem andamento de verdade (tocado à vontade, ou contado em quadros de vídeo) os tempos são os que se ouvem nas notas
            int porTempo = e.PorTempo; Func<long, long> passo = p => p; _segundos = e.Segundos;
            if (e.Livre || porTempo <= 0)
            {
                var t = Pulsacao.Achar(notas.ConvertAll(n => (e.Segundos(n.De), n.Forca)));
                porTempo = Pulsacao.PorTempo; passo = p => t.Passo(e.Segundos(p)); _segundos = t.Segundos;
                notas = notas.ConvertAll(n => n with { De = passo(n.De), Ate = passo(n.Ate) });
            }
            var mao = Maos(notas);
            Originais = notas.Select(n => new NotaDaLicao(_segundos(n.De), Math.Max(_segundos(n.Ate), _segundos(n.De) + 0.04), n.Tecla, mao(n), n.Forca)).ToArray();
            Notas.AddRange(Originais); if (escolhidas?.Invoke(notas.Count) is { } mudancas) { mudancas.Por(Notas); Velocidade = mudancas.Velocidade; }
            // daqui em diante, a música é a que a pessoa deixou
            var direita = new List<bool>(); var vivas = new List<Escrita.Nota>();
            foreach (var (n, i) in Notas.Select((n, i) => (n, i)).Where(x => !x.n.Fora).OrderBy(x => x.n.De))
            {
                direita.Add(n.Direita);
                if (i >= Originais.Length) { long p = Passo(n.De); vivas.Add(new(p, Math.Max(p + 1, Passo(n.Ate)), n.Tecla, n.Forca, 0, 0)); continue; }
                var o = notas[i];
                long de = n.De == Originais[i].De ? o.De : Passo(n.De);
                vivas.Add(n.MesmoTamanho(Originais[i]) ? o : o with { De = de, Ate = Math.Max(de + 1, n.Ate == Originais[i].Ate ? o.Ate : Passo(n.Ate)) });
            }
            notas = vivas; Comeco = Notas.Where(n => !n.Fora).Min(n => n.De); Fim = Notas.Where(n => !n.Fora).Max(n => n.Ate);
            Contar(e, porTempo, notas[0].De, notas.Max(n => n.Ate), passo);
            for (int i = 0; i < Compassos.Count;)
            {
                int n = 0; double tempos = 0;
                for (; i + n < Compassos.Count && n < 4; n++) { tempos += 4.0 * Compassos[i + n].Em / Compassos[i + n].Por; if (n > 0 && tempos > 16) break; }
                Paginas.Add((i, n)); i += n;
            }
            var tom = e.Tons.FirstOrDefault();
            if (e.Tons.Count > 0 && (tom.Quintas != 0 || tom.Menor)) (Quintas, Menor) = (tom.Quintas, tom.Menor); else (Quintas, Menor) = Tonalidade(notas);
            _direita = Escrever(notas.Where((_, i) => direita[i]).ToList(), porTempo); _esquerda = Escrever(notas.Where((_, i) => !direita[i]).ToList(), porTempo);
        }

        /// <summary>O passo do arquivo que cai neste instante.</summary>
        long Passo(double s)
        {
            double a = 0, b = 1; while (b < 1e12 && _segundos(b) < s) b *= 2;
            for (int i = 0; i < 60; i++) { double m = (a + b) / 2; if (_segundos(m) <= s) a = m; else b = m; }
            return (long)Math.Round(a);
        }

        /// <summary>
        /// A música como ela soa com as notas mudadas: sem as excluídas, com as criadas e com o começo, o fim e a força novos. A encurtada e a criada
        /// levam uma marca no soltar, para acabar ali também com o pedal apertado. Sem nada mudado, é a do arquivo, mensagem por mensagem.
        /// </summary>
        /// <param name="notas">As do editor, ainda não guardadas. Nulo: as desta lição.</param>
        public Musica Soar(Musica m, IReadOnlyList<NotaDaLicao> notas = null)
        {
            notas ??= Notas;
            if (!notas.Where((n, i) => i >= Originais.Length ? !n.Fora : n.Fora || !n.MesmoTamanho(Originais[i]) || n.Forca != Originais[i].Forca).Any()) return m;
            // no mesmo instante: o pedal, depois quem solta, depois quem aperta
            var l = m.Notas.Where(t => !Mensagem.Aperta(t.Msg) && !Mensagem.Solta(t.Msg)).Select(t => (t.Quadro, Vez: 0, t.Msg)).ToList(); double fim = m.Segundos;
            for (int i = 0; i < notas.Count; i++)
            {
                var n = notas[i]; if (n.Fora) continue;
                bool nova = i >= Originais.Length, curta = nova; var o = Original(i, n); uint tecla = (uint)n.Tecla << 8; double de = n.De, ate = n.Ate;
                if (!nova) { (var x, de, ate) = _doArquivo[i]; tecla |= (uint)x.Canal; de += n.De - o.De; ate += n.Ate - o.Ate; curta = n.Dura < o.Dura - 1e-6 && n.Ate != o.Ate; }
                de = Math.Max(0, de); ate = Math.Max(de + 0.01, ate); fim = Math.Max(fim, ate);
                l.Add(((long)(de * 1e6), 2, 0x90 | tecla | (uint)n.Forca << 16)); l.Add(((long)(ate * 1e6), 1, 0x80 | tecla | 64 << 16 | (curta ? Mensagem.DeVez : 0)));
            }
            return new Musica(l.OrderBy(t => t.Quadro).ThenBy(t => t.Vez).Select(t => new Tecla(t.Quadro, t.Msg)).ToList(), fim);
        }

        // ---------------- as mãos ----------------

        /// <summary>
        /// Duas pistas, ou dois canais numa pista só, são as duas mãos: a mais aguda é a direita. Com mais de duas, cada uma vai para o lado do seu
        /// meio. Sem separação no arquivo, o dó central divide.
        /// </summary>
        static Func<Escrita.Nota, bool> Maos(List<Escrita.Nota> notas)
        {
            Func<Escrita.Nota, bool> peloDo = n => n.Tecla >= DoCentral;
            Func<Escrita.Nota, int> por = notas.Select(n => n.Pista).Distinct().Count() > 1 ? n => n.Pista : n => n.Canal;
            var g = notas.GroupBy(por).Select(x => (Qual: x.Key, Meio: x.Average(n => n.Tecla))).OrderByDescending(x => x.Meio).ToList();
            if (g.Count < 2) return peloDo;
            HashSet<int> da;
            if (g.Count == 2) { if (g[0].Meio - g[1].Meio < 3) return peloDo; da = new() { g[0].Qual }; }
            else { da = g.Where(x => x.Meio >= DoCentral).Select(x => x.Qual).ToHashSet(); if (da.Count == 0 || da.Count == g.Count) return peloDo; }
            return n => da.Contains(por(n));
        }

        // ---------------- compassos ----------------

        void Contar(Escrita e, int porTempo, long primeira, long ultima, Func<long, long> passo)
        {
            var mudas = e.Compassos.Select(c => (Passo: passo(c.Passo), c.Em, c.Por)).OrderBy(c => c.Passo).ToList();
            int em = 4, por = 4, i = 0, numero = 1; long p = 0;
            while (p < ultima && numero < 100000)
            {
                while (i < mudas.Count && mudas[i].Passo <= p) { em = mudas[i].Em; por = mudas[i].Por; i++; }
                long fim = p + Math.Max(1, porTempo * 4L * em / por);
                if (fim > primeira) Compassos.Add(new(numero, p, fim, _segundos(p), _segundos(fim), em, por));
                p = fim; numero++;
            }
        }

        /// <summary>Em que compasso está um instante e quanto dele já passou (0 a 1).</summary>
        public (int Qual, double Quanto) Onde(double t)
        {
            int a = 0, b = Compassos.Count - 1;
            while (a < b) { int m = (a + b + 1) / 2; if (Compassos[m].Comeca <= t) a = m; else b = m - 1; }
            var c = Compassos[a];
            if (t <= c.Comeca) return (a, 0);
            if (t >= c.Acaba) return (a, 1);
            // o andamento pode mudar no meio do compasso: procura o passo que cai neste instante
            double de = c.De, ate = c.Ate;
            for (int i = 0; i < 24; i++) { double m = (de + ate) / 2; if (_segundos(m) <= t) de = m; else ate = m; }
            return (a, (de - c.De) / (c.Ate - c.De));
        }

        // ---------------- tom e nomes ----------------

        static readonly double[] _maior = { 6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88 }, _menor = { 6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17 };

        /// <summary>O arquivo não diz o tom, ou diz o de fábrica: vale o que mais combina com as notas (perfis de Krumhansl).</summary>
        static (int, bool) Tonalidade(List<Escrita.Nota> notas)
        {
            var soa = new double[12]; foreach (var n in notas) soa[n.Tecla % 12] += Math.Sqrt(n.Ate - n.De);
            double melhor = double.MinValue; int tonica = 0; bool menor = false;
            for (int t = 0; t < 12; t++)
                foreach (bool m in new[] { false, true })
                {
                    var p = m ? _menor : _maior; double mp = p.Average(), ms = soa.Average(), a = 0, b = 0;
                    for (int k = 0; k < 12; k++) { double x = p[k] - mp; a += x * (soa[(k + t) % 12] - ms); b += x * x; }
                    double nota = a / Math.Sqrt(b);
                    if (nota > melhor + 1e-9) { melhor = nota; tonica = t; menor = m; }
                }
            int q = (menor ? tonica + 3 : tonica) * 7 % 12;
            return (q > 6 ? q - 12 : q, menor);
        }

        /// <summary>A letra (0: dó… 6: si) e o acidente (-1 bemol, 1 sustenido) com que uma tecla se escreve neste tom.</summary>
        public (int Letra, int Acidente) Grafia(int tecla)
        {
            int de = Quintas - (Menor ? 2 : 4), k = de;
            while (((k * 7) % 12 + 12) % 12 != tecla % 12) k++;
            // fora do tom, mi e si em vez de fá bemol e dó bemol, e fá e dó em vez de mi e si sustenidos
            if (k <= -7 && k < Quintas - 1) k += 12; else if (k >= 11 && k > Quintas + 5) k -= 12;
            int i = k + 1, letra = "3041526"[((i % 7) + 7) % 7] - '0';
            return (letra, (int)Math.Floor(i / 7.0));
        }

        const string Letras = "CDEFGAB";
        static string Sinal(int a) => a switch { 1 => "♯", -1 => "♭", 2 => "♯♯", -2 => "♭♭", _ => "" };
        public string Nome(int tecla) { var (l, a) = Grafia(tecla); return Letras[l] + Sinal(a); }
        static readonly string[] Faladas = { "Dó", "Ré", "Mi", "Fá", "Sol", "Lá", "Si" };
        /// <summary>O nome por extenso, com a oitava: o dó central é "Dó4".</summary>
        public string Falado(int tecla) { var (l, a) = Grafia(tecla); return Faladas[l] + Sinal(a) + ((tecla - a) / 12 - 1); }
        public string Tom { get { int k = Quintas + (Menor ? 3 : 0), i = k + 1; return Letras["3041526"[((i % 7) + 7) % 7] - '0'] + Sinal((int)Math.Floor(i / 7.0)) + (Menor ? " menor" : " maior"); } }

        // ---------------- a pauta ----------------

        List<Figura>[] Escrever(List<Escrita.Nota> notas, int porTempo)
        {
            var r = new List<Figura>[Compassos.Count];
            for (int i = 0; i < r.Length; i++) r[i] = new();
            // uma régua só para a música, em doze avos, contada do primeiro compasso
            long zero = Compassos[0].De; double um = porTempo / 12.0;
            var tercos = Tercinas(notas, zero, porTempo);
            int Regua(long p, out bool terco)
            {
                double v = (p - zero) / um; int tempo = (int)Math.Floor(v / Seminima);
                terco = tercos.Contains(tempo);
                int passo = terco ? 4 : Semicolcheia, x = (int)Math.Round((v - tempo * Seminima) / passo) * passo;
                if (x == Seminima) terco = false;
                return tempo * Seminima + x;
            }
            var acordes = new SortedDictionary<int, (HashSet<int> Teclas, int Ate, bool Terco)>();
            foreach (var n in notas)
            {
                int de = Regua(n.De, out bool terco), ate = Math.Max(de + 1, (int)Math.Round((n.Ate - zero) / um));
                if (acordes.TryGetValue(de, out var a)) { a.Teclas.Add(n.Tecla); acordes[de] = (a.Teclas, Math.Max(a.Ate, ate), a.Terco); }
                else acordes[de] = (new() { n.Tecla }, ate, terco);
            }
            var l = acordes.ToList(); int c = 0;
            int[] de0 = Array.ConvertAll(Compassos.ToArray(), x => (int)Math.Round((x.De - zero) / um)), ate0 = Array.ConvertAll(Compassos.ToArray(), x => (int)Math.Round((x.Ate - zero) / um));
            int livre = 0;       // até onde a pauta já está escrita
            for (int i = 0; i < l.Count; i++)
            {
                int de = l[i].Key, seguinte = i + 1 < l.Count ? l[i + 1].Key : int.MaxValue, vao = seguinte - de; var (teclas, ate, terco) = l[i].Value;
                // quem toca solta antes: a figura vai até a próxima nota se ela durou boa parte do caminho
                int dura = Math.Min(vao, ate - de);
                if (dura < vao && (vao <= Seminima && dura >= vao * 0.55 || dura >= vao * 0.75)) dura = vao;
                // sobrou pausa: vale a figura mais parecida com o que durou
                else if (dura < vao && !terco) dura = Figuras.Where(f => f <= vao).OrderBy(f => Math.Abs(Math.Log(f / (double)dura))).FirstOrDefault(Semicolcheia);
                bool cheia = dura == vao;
                dura = Math.Min(Math.Max(dura, terco ? 4 : Semicolcheia), vao);
                for (bool ligada = false; dura > 0;)
                {
                    while (c < Compassos.Count - 1 && de >= ate0[c]) { Pausas(r[c], livre - de0[c], ate0[c] - de0[c], true); c++; livre = de0[c]; }
                    Pausas(r[c], livre - de0[c], de - de0[c]);
                    int cabe = Math.Min(dura, ate0[c] - de); if (cabe <= 0) break;
                    int figura = Cabe(cabe, terco);
                    r[c].Add(new(de - de0[c], figura, teclas.Order().ToArray(), ligada, terco && figura is 4 or 8));
                    // um resto curto não vira pausa: o lugar de cada nota já conta o tempo
                    livre = de + (cabe - figura < Colcheia ? cabe : figura);
                    bool passa = dura > cabe && cabe - figura < Colcheia;
                    dura = passa ? dura - cabe : 0; de += cabe; ligada = true;
                    if (dura < (cheia ? Semicolcheia : Colcheia) && dura > 0) { livre = de; dura = 0; }
                }
            }
            for (; c < Compassos.Count; c++) { Pausas(r[c], livre - de0[c], ate0[c] - de0[c], true); if (c + 1 < Compassos.Count) livre = Math.Max(livre, de0[c + 1]); }
            return r;
        }

        static readonly int[] Figuras = { 48, 36, 24, 18, 12, 6, 3 };

        static int Cabe(int dura, bool terco)
        {
            if (terco) return dura >= Seminima ? Seminima : dura >= 8 ? 8 : 4;
            foreach (int f in new[] { 48, 36, 24, 18, 12, 9, 6 }) if (dura >= f) return f;
            return Semicolcheia;
        }

        static void Pausas(List<Figura> l, int de, int ate, bool inteiro = false)
        {
            if (inteiro && de <= 0 && l.Count == 0) { l.Add(new(0, Math.Max(ate, 1), Array.Empty<int>(), false, false)); return; }    
            for (; ate - de >= Colcheia;)
            {
                int f = Colcheia; foreach (int x in new[] { 24, 12 }) if (de % x == 0 && ate - de >= x) { f = x; break; }
                if (de % Colcheia != 0) { de += Colcheia - de % Colcheia; continue; }
                l.Add(new(de, f, Array.Empty<int>(), false, false)); de += f;
            }
        }

        /// <summary>Os tempos em que as notas caem melhor em terços que em quartos.</summary>
        static HashSet<int> Tercinas(List<Escrita.Nota> notas, long zero, int porTempo)
        {
            var r = new HashSet<int>();
            foreach (var g in notas.GroupBy(n => (int)((n.De - zero) / porTempo)))
            {
                double tres = 0, quatro = 0; int dentro = 0;
                foreach (long de in g.Select(n => n.De).Distinct())
                {
                    double f = (de - zero) / (double)porTempo - g.Key;
                    tres += Math.Abs(f * 3 - Math.Round(f * 3)) / 3; quatro += Math.Abs(f * 4 - Math.Round(f * 4)) / 4;
                    if (f is > 0.2 and < 0.8) dentro++;
                }
                if (dentro >= 2 && tres < quatro * 0.5) r.Add(g.Key);
            }
            return r;
        }
    }

    /// <summary>
    /// Acha os tempos de uma música tocada à vontade, sem metrônomo: primeiro o andamento que mais se repete entre as notas, depois a sequência de
    /// batidas que melhor segue as notas, podendo correr e atrasar com elas (Ellis, 2007). O compasso começa na primeira nota.
    /// </summary>
    sealed class Pulsacao
    {
        public const int PorTempo = 480;
        const double Passada = 0.01;
        readonly List<double> _tempos;
        Pulsacao(List<double> t) => _tempos = t;

        public static Pulsacao Achar(List<(double Quando, int Forca)> notas)
        {
            double zero = notas[0].Quando, fim = notas[^1].Quando;
            int n = (int)((fim - zero) / Passada) + 1; var forte = new double[n + 8];
            foreach (var (q, f) in notas)
                for (int i = -4, c = (int)Math.Round((q - zero) / Passada); i <= 4; i++) if (c + i >= 0 && c + i < forte.Length) forte[c + i] += Math.Sqrt(f / 127.0) * Math.Exp(-i * i / 4.5);
            for (int i = 0; i < forte.Length; i++) forte[i] = Math.Sqrt(forte[i]);

            // de 50 a 170 por minuto, com preferência pelo meio
            int de = 35, ate = 120, melhor = 60; double nota = -1;
            for (int p = de; p <= ate; p++)
            {
                double s = 0; for (int i = 0; i + p < forte.Length; i++) s += forte[i] * (forte[i + p] + (i + 2 * p < forte.Length ? 0.5 * forte[i + 2 * p] : 0));
                double l = Math.Log2(p / 62.0); s *= Math.Exp(-0.5 * l * l / 0.36);
                if (s > nota) { nota = s; melhor = p; }
            }
            var t = new List<double>();
            if (n > melhor * 2)
            {
                var soma = new double[forte.Length]; var antes = new int[forte.Length];
                for (int i = 0; i < soma.Length; i++)
                {
                    double m = 0; int de1 = -1;
                    for (int k = i - 2 * melhor; k <= i - melhor / 2; k++) if (k >= 0) { double l = Math.Log((i - k) / (double)melhor), v = soma[k] - 60 * l * l * 0.5; if (v > m) { m = v; de1 = k; } }
                    soma[i] = forte[i] + m; antes[i] = de1;
                }
                int ultimo = Math.Max(0, soma.Length - melhor); for (int i = ultimo; i < soma.Length; i++) if (soma[i] > soma[ultimo]) ultimo = i;
                for (int i = ultimo; i >= 0; i = antes[i]) t.Add(zero + i * Passada);
                t.Reverse();
            }
            // a primeira nota é o começo do primeiro compasso
            double passo = melhor * Passada;
            while (t.Count > 0 && t[0] < zero + passo * 0.5) t.RemoveAt(0);
            t.Insert(0, zero);
            if (t.Count == 1) t.Add(zero + passo);
            return new(t);
        }

        /// <summary>Antes da primeira batida e depois da última, o andamento continua o mesmo.</summary>
        public long Passo(double s)
        {
            int i = _tempos.BinarySearch(s); if (i < 0) i = ~i - 1;
            i = Math.Clamp(i, 0, _tempos.Count - 2);
            return (long)Math.Round((i + (s - _tempos[i]) / (_tempos[i + 1] - _tempos[i])) * PorTempo);
        }

        public double Segundos(double passo)
        {
            double b = passo / PorTempo; int i = Math.Clamp((int)Math.Floor(b), 0, _tempos.Count - 2);
            return _tempos[i] + (b - i) * (_tempos[i + 1] - _tempos[i]);
        }
    }
}
