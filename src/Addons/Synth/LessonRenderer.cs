using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Os quadros do vídeo tutorial. As peças (teclado, letras, páginas da partitura) são desenhadas uma vez, em vetores, numa linha própria; cada
    /// quadro só as junta. Um quadro depende só do número dele, então vários podem ser feitos ao mesmo tempo. Nada aqui passa pela interface.
    /// </summary>
    sealed class LessonRenderer : IDisposable
    {
        public const int Largura = 1920, Altura = 1080, PorSegundo = 60;
        /// <summary>Um segundo da música tem sempre a mesma altura; a velocidade muda quantos pontos ela anda por quadro.</summary>
        const int PorSegundoDaMusica = 240;
        /// <summary>As notas andam um número inteiro de pontos por quadro: sem isso a queda treme. No editor, um: lá o quadro é só um lugar.</summary>
        readonly int _passo;
        const int CartaoX = (Largura - LessonScore.Largura) / 2, CartaoY = 32, Canto = 12, Toque = 844, Curva = 8;
        /// <summary>As notas nascem atrás do cartão: em cima dele não aparece sobra nenhuma. Sem a partitura, nascem na beirada de cima.</summary>
        int Nasce => _partitura != null ? CartaoY + LessonScore.Altura - Canto : 0;
        /// <summary>A espera antes da primeira nota: o tempo que ela leva para descer até as teclas.</summary>
        public double Antes { get; }
        public const double Depois = 3;
        public static readonly Color Fundo = Cor(0x202327);
        static readonly Color Escura = Cor(0x1A1D20), Separa = Cor(0x2D3136), Compasso = Cor(0x2A2E33), Branca = Cor(0xF2F2F0), Preta = Cor(0x111315), Vao = Cor(0x15171A);
        public static Color CorDa(bool direita) => Mao[direita ? 1 : 0];
        static readonly Color[] Mao = { Cor(0xFFB454), Cor(0x4CC2FF) }, MaoNaPreta = { Cor(0xE29738), Cor(0x2FA6E6) };
        static readonly Color LetraDoBloco = Cor(0x14202A);
        static Color Cor(int c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
        static uint Num(Color c) => 0xFF000000 | (uint)c.R << 16 | (uint)c.G << 8 | c.B;
        static bool EhPreta(int t) => (t % 12) is 1 or 3 or 6 or 8 or 10;

        sealed record Imagem(int L, int A, uint[] P);
        /// <summary>Uma nota já em pontos: de onde a onde, na régua que desce. "De0" e "Ate0" são o tamanho original, que só o editor mostra.</summary>
        readonly record struct Bloco(int De, int Ate, int Tecla, int Mao, int Nota, int De0, int Ate0)
        {
            public int Base => Math.Min(De, De0);
            public int Topo => Math.Max(Ate, Ate0);
        }
        /// <summary>Os blocos pela ordem em que chegam, e as notas que dividem um bloco com outra. Nunca muda: o editor troca a cena inteira.</summary>
        sealed record Cena(Bloco[] Blocos, List<(int Nota, int Dona)> Juntas, int Maior);

        readonly Licao _l; readonly LessonScore _partitura; readonly Dispatcher _d;
        volatile Cena _cena; readonly bool _editor; readonly int[] _linhas;
        readonly int _de, _ate; readonly (int X, int L)[] _tecla = new (int, int)[128];
        Imagem _base; readonly Imagem[] _brancas = new Imagem[2], _pretas = new Imagem[2]; readonly Dictionary<int, Imagem> _letras = new();
        readonly ConcurrentDictionary<int, Lazy<uint[]>> _paginas = new(); readonly byte[] _curva = Quina(Curva), _canto = Quina(Canto);

        /// <summary>Quantos quadros o vídeo tem.</summary>
        public int Quadros { get; }
        /// <summary>O instante da música em que o vídeo começa, em segundos (negativo: há um silêncio antes).</summary>
        public double Zero { get; }

        /// <param name="partitura">O cartão da partitura em cima. Sem ele, as notas ocupam a altura toda.</param>
        /// <param name="editor">Mostra o tamanho original das notas mudadas.</param>
        public LessonRenderer(Licao l, bool partitura = true, bool editor = false)
        {
            _l = l; _editor = editor; Antes = partitura ? 2.4 : 3.7; Zero = l.Comeco - Antes; _passo = editor ? 1 : (int)Math.Round(l.Velocidade * PorSegundoDaMusica / PorSegundo);
            Quadros = (int)Math.Ceiling((l.Fim - Zero) * PorSegundoDaMusica / _passo + Depois * PorSegundo);
            // ---- o teclado: inteiro nas pontas, de cinco oitavas para cima ----
            // no editor uma nota excluída pode voltar: o lugar dela continua lá
            var teclas = l.Notas.Where(n => editor || !n.Fora).Select(n => n.Tecla).Distinct().ToArray(); int menor = teclas.Min(), maior = teclas.Max();
            _de = Math.Max(21, menor / 12 * 12); _ate = Math.Min(108, maior / 12 * 12 + 11);
            if (menor < 21) _de = menor / 12 * 12; if (maior > 108) _ate = Math.Min(127, maior / 12 * 12 + 11);
            for (bool baixo = true; _ate - _de < 59; baixo = !baixo) if (baixo && _de >= 36) _de -= 12; else if (_ate <= 96) _ate += 12; else if (_de >= 33) _de -= 12; else break;
            while (EhPreta(_ate)) _ate++;
            Teclas();

            Montar(l.Notas);
            _linhas = l.Compassos.ConvertAll(c => Pontos(c.Comeca)).ToArray();

            Dispatcher feito = null; using var tem = new ManualResetEventSlim();
            var linha = new Thread(() => { feito = Dispatcher.CurrentDispatcher; tem.Set(); Dispatcher.Run(); }) { IsBackground = true, Name = "Utilo Synth vídeo" };
            linha.SetApartmentState(ApartmentState.STA); linha.Start(); tem.Wait(); _d = feito;
            if (partitura) _partitura = new(l);
            // no editor cabe uma nota nova em qualquer tecla
            if (editor) teclas = Enumerable.Range(_de, _ate - _de + 1).ToArray();
            try { _d.Invoke(() => Pecas(teclas)); } catch { Dispose(); throw; }
        }

        int Pontos(double s) => (int)Math.Round((s - Zero) * PorSegundoDaMusica);
        /// <summary>O quadro em que este instante da música chega às teclas.</summary>
        public int Quadro(double s) => Math.Max(0, (int)Math.Round((s - Zero) * PorSegundoDaMusica / _passo));

        /// <summary>Refaz os blocos com as notas como estão agora. Vale a partir do próximo quadro; a partitura não é refeita.</summary>
        public void Montar(IReadOnlyList<NotaDaLicao> notas)
        {
            const int Curta = 30, MaisCurta = 12;
            var seguinte = new int[128]; Array.Fill(seguinte, int.MaxValue); var b = new List<Bloco>(); var juntas = new List<(int, int)>(); var dona = new int[128];
            foreach (var (n, i) in notas.Select((n, i) => (n, i)).Where(x => !x.n.Fora).OrderByDescending(x => x.n.De))
            {
                var o = _l.Original(i, n); bool mudou = !n.MesmoTamanho(o) || i >= _l.Originais.Length;
                // a mesma tecla de novo: um vão entre as duas, e nenhuma nota some por ser curta
                int de = Pontos(n.De), ate = Math.Min(Math.Max(Pontos(n.Ate), de + (mudou ? MaisCurta : Curta)), seguinte[n.Tecla] - 6);
                // a mesma tecla ao mesmo tempo em duas pistas é um bloco só
                if (ate < de + 4) { juntas.Add((i, dona[n.Tecla])); continue; }
                bool guia = _editor && mudou; int de0 = guia ? Pontos(o.De) : de, ate0 = !guia || n.Ate == o.Ate ? ate : Math.Max(Pontos(o.Ate), de0 + Curta);
                b.Add(new(de, ate, n.Tecla, n.Direita ? 1 : 0, i, de0, ate0)); dona[n.Tecla] = i; seguinte[n.Tecla] = de;
            }
            b.Sort((x, y) => x.Base != y.Base ? x.Base.CompareTo(y.Base) : x.Nota.CompareTo(y.Nota));
            _cena = new(b.ToArray(), juntas, b.Count == 0 ? 0 : b.Max(x => x.Topo - x.Base));
        }

        public void Dispose() => _d.BeginInvokeShutdown(DispatcherPriority.Send);

        void Teclas()
        {
            int brancas = Enumerable.Range(_de, _ate - _de + 1).Count(t => !EhPreta(t)); double w = Largura / (double)brancas, p = w * 0.58; int i = 0;
            for (int t = _de; t <= _ate; t++)
            {
                if (!EhPreta(t)) { int x = (int)Math.Round(i * w), f = (int)Math.Round((i + 1) * w); _tecla[t] = (x, f - x); i++; continue; }
                // as pretas não ficam bem no meio do risco: as de fora de cada grupo abrem um pouco
                double desvio = (t % 12) switch { 1 or 6 => -0.12, 3 or 10 => 0.12, _ => 0 };
                _tecla[t] = ((int)Math.Round(i * w - p / 2 + desvio * p), (int)Math.Round(p));
            }
        }

        // ---------------- as peças, na linha do desenho ----------------

        static Imagem Tirar(int l, int a, Action<DrawingContext> desenha)
        {
            var v = new DrawingVisual(); TextOptions.SetTextRenderingMode(v, TextRenderingMode.Grayscale); TextOptions.SetTextFormattingMode(v, TextFormattingMode.Ideal);
            using (var d = v.RenderOpen()) desenha(d);
            var r = new RenderTargetBitmap(l, a, 96, 96, PixelFormats.Pbgra32); r.Render(v);
            var p = new uint[l * a]; r.CopyPixels(p, l * 4, 0);
            return new(l, a, p);
        }

        static Brush Pincel(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        const int AltoDoTeclado = Altura - Toque;

        void Pecas(int[] teclas)
        {
            _base = Tirar(Largura, Altura, d =>
            {
                d.DrawRectangle(Pincel(Fundo), null, new Rect(0, 0, Largura, Altura));
                for (int t = _de; t <= _ate; t++) if (EhPreta(t)) d.DrawRectangle(Pincel(Escura), null, new Rect(_tecla[t].X, 0, _tecla[t].L, Toque));
                for (int t = _de + 1; t <= _ate; t++) if (t % 12 is 0 or 5) d.DrawRectangle(Pincel(Separa), null, new Rect(_tecla[t].X - (t % 12 == 0 ? 1 : 0), 0, t % 12 == 0 ? 2 : 1, Toque));
                d.PushTransform(new TranslateTransform(0, Toque)); Brancas(d, Branca); Pretas(d, Preta); d.Pop();
            });
            for (int m = 0; m < 2; m++)
            {
                int k = m;
                _brancas[m] = Tirar(Largura, AltoDoTeclado, d => { Brancas(d, Mao[k]); Pretas(d, Preta); });
                _pretas[m] = Tirar(Largura, AltoDoTeclado, d => Pretas(d, MaoNaPreta[k]));
            }
            foreach (int t in teclas)
            {
                int l = _tecla[t].L; string nome = _l.Nome(t); double corpo = Math.Min(20, l * (EhPreta(t) ? 0.6 : 0.44));
                double largo = LessonScore.Nome(null, nome, 0, 0, corpo, null); if (largo > l - 3) { corpo *= (l - 3) / largo; largo = l - 3; }
                _letras[t] = Tirar(l, 26, d => LessonScore.Nome(d, nome, (l - largo) / 2, (26 - LessonScore.Alto(corpo)) / 2, corpo, Pincel(LetraDoBloco)));
            }
        }

        void Brancas(DrawingContext d, Color cor)
        {
            d.DrawRectangle(Pincel(Vao), null, new Rect(0, 0, Largura, AltoDoTeclado));
            for (int t = _de; t <= _ate; t++)
            {
                if (EhPreta(t)) continue;
                var (x, l) = _tecla[t]; d.DrawGeometry(Pincel(cor), null, Embaixo(x + 1, 4, l - 2, AltoDoTeclado - 12, 6));
                if (t % 12 != 0) continue;
                var f = new FormattedText("C" + (t / 12 - 1), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), Math.Min(15, l * 0.36), Pincel(cor == Branca ? Cor(0x8A8F95) : LetraDoBloco), 1);
                d.DrawText(f, new Point(x + (l - f.Width) / 2, AltoDoTeclado - 14 - f.Height));
            }
        }

        void Pretas(DrawingContext d, Color cor)
        {
            double a = AltoDoTeclado * 0.6;
            for (int t = _de; t <= _ate; t++)
            {
                if (!EhPreta(t)) continue;
                var (x, l) = _tecla[t];
                d.DrawGeometry(Pincel(cor == Preta ? Vao : cor), null, Embaixo(x, 4, l, a, 5));
                d.DrawGeometry(Pincel(cor == Preta ? Cor(0x2A2D31) : Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), null, Embaixo(x + 3, 4, l - 6, a - 10, 4));
                if (cor == Preta) d.DrawGeometry(Pincel(Preta), null, Embaixo(x + 3, 4, l - 6, a - 12, 4));
            }
        }

        /// <summary>Um retângulo de cantos redondos só embaixo.</summary>
        static Geometry Embaixo(double x, double y, double l, double a, double r)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new(x, y), true, true); c.LineTo(new(x + l, y), false, false); c.LineTo(new(x + l, y + a - r), false, false);
                c.ArcTo(new(x + l - r, y + a), new(r, r), 0, false, SweepDirection.Clockwise, false, false); c.LineTo(new(x + r, y + a), false, false);
                c.ArcTo(new(x, y + a - r), new(r, r), 0, false, SweepDirection.Clockwise, false, false);
            }
            g.Freeze(); return g;
        }

        uint[] Pagina(int i)
        {
            // só as páginas em uso ficam na memória
            foreach (int k in _paginas.Keys) if (k < i - 3 || k > i + 3) _paginas.TryRemove(k, out _);
            return _paginas.GetOrAdd(i, q => new(() => _d.Invoke(() => Tirar(LessonScore.Largura, LessonScore.Altura, d => _partitura.Desenhar(d, q)).P))).Value;
        }

        /// <summary>Quanto de cada ponto de uma quina redonda é coberto, de 0 a 255.</summary>
        static byte[] Quina(int r)
        {
            var q = new byte[r * r];
            for (int y = 0; y < r; y++)
                for (int x = 0; x < r; x++)
                {
                    int n = 0; for (int j = 0; j < 8; j++) for (int i = 0; i < 8; i++) { double a = r - (x + (i + 0.5) / 8), b = r - (y + (j + 0.5) / 8); if (a * a + b * b <= r * r) n++; }
                    q[y * r + x] = (byte)(n * 255 / 64);
                }
            return q;
        }

        // ---------------- um quadro ----------------

        static uint Mistura(uint de, uint para, int a)
        {
            uint n = (uint)(255 - a), m = (uint)a;
            uint rb = ((de & 0xFF00FF) * n + (para & 0xFF00FF) * m + 0x800080) >> 8 & 0xFF00FF, g = ((de & 0xFF00) * n + (para & 0xFF00) * m + 0x8000) >> 8 & 0xFF00;
            return 0xFF000000 | rb | g;
        }
        /// <summary>Uma imagem com transparência já multiplicada por cima do que há.</summary>
        static uint PorCima(uint fundo, uint p)
        {
            uint a = p >> 24; if (a == 255) return p; if (a == 0) return fundo;
            uint n = 255 - a; return p + ((((fundo & 0xFF00FF) * n + 0x800080) >> 8 & 0xFF00FF) | (((fundo & 0xFF00) * n + 0x8000) >> 8 & 0xFF00)) | 0xFF000000;
        }

        /// <summary>A nota do bloco que aparece neste ponto do quadro, ou a da tecla acesa (-1: nenhuma). A folga ajuda a acertar os estreitos.</summary>
        public int Achar(int quadro, double x, double y)
        {
            const int Folga = 5; int anda = quadro * _passo; var c = _cena;
            for (int volta = 1; volta >= 0; volta--)      // as pretas ficam por cima
                for (int i = Primeiro(c, anda); i < c.Blocos.Length && c.Blocos[i].Base - anda <= Toque; i++)
                {
                    var b = c.Blocos[i]; if (EhPreta(b.Tecla) != (volta == 1)) continue;
                    int cima = Toque - (b.Ate - anda), baixo = Toque - (b.De - anda); if (cima >= Toque) continue;
                    var (bx, bl) = _tecla[b.Tecla]; if (x < bx || x >= bx + bl) continue;
                    if (y < Toque ? y >= cima - Folga && y <= baixo + Folga : baixo >= Toque && (volta == 0 || y < Toque + AltoDoTeclado * 0.6)) return b.Nota;
                }
            return -1;
        }

        /// <summary>As notas da música que o bloco desta nota mostra.</summary>
        public List<int> Notas(int nota) { nota = Dona(nota); var l = new List<int> { nota }; foreach (var (j, d) in _cena.Juntas) if (d == nota) l.Add(j); return l; }
        int Dona(int nota) { foreach (var (j, d) in _cena.Juntas) if (j == nota) return d; return nota; }

        /// <summary>Em que beirada do bloco está este ponto: 1 no fim da nota (em cima), -1 no começo (embaixo), 0 em nenhuma.</summary>
        public int Beirada(int quadro, int nota, double y)
        {
            nota = Dona(nota);
            if (y >= Toque || Array.Find(_cena.Blocos, x => x.Nota == nota) is not { Ate: > 0 } b) return 0;
            int cima = Toque - (b.Ate - quadro * _passo), baixo = Toque - (b.De - quadro * _passo); double perto = Math.Min(10, (baixo - cima) * 0.3);
            return Math.Abs(y - cima) <= Math.Max(5, perto) ? 1 : Math.Abs(y - baixo) <= Math.Max(5, perto) ? -1 : 0;
        }

        /// <summary>O instante da música que está nesta altura do quadro.</summary>
        public double Instante(int quadro, double y) => Zero + (quadro * _passo + Toque - y) / PorSegundoDaMusica;
        /// <summary>A tecla desenhada neste ponto do quadro (-1: nenhuma).</summary>
        public int Tecla(double x, double y)
        {
            if (y < Toque) return -1;
            for (int volta = 1; volta >= 0; volta--) for (int t = _de; t <= _ate; t++) if (EhPreta(t) == (volta == 1) && (volta == 0 || y < Toque + AltoDoTeclado * 0.6) && x >= _tecla[t].X && x < _tecla[t].X + _tecla[t].L) return t;
            return -1;
        }
        /// <summary>O meio da coluna de uma tecla, de 0 (esquerda) a 1.</summary>
        public double Meio(int tecla) => (_tecla[tecla].X + _tecla[tecla].L / 2.0) / Largura;
        /// <summary>Onde as teclas começam, de 0 (em cima) a 1.</summary>
        public static double AltoDasTeclas => Toque / (double)Altura;

        /// <param name="px">O quadro inteiro, em BGRA.</param>
        /// <param name="claro">A nota sob o mouse, um pouco mais clara (-1: nenhuma).</param>
        /// <param name="escolhida">A nota escolhida, com um contorno branco (-1: nenhuma).</param>
        public void Desenhar(int quadro, uint[] px, int claro = -1, int escolhida = -1)
        {
            _base.P.CopyTo(px, 0); escolhida = Dona(escolhida);
            int anda = quadro * _passo;
            foreach (int c in _linhas) { int y = Toque - (c - anda); if (y > Nasce && y < Toque) px.AsSpan(y * Largura, Largura).Fill(Num(Compasso)); }

            // os blocos à vista: o primeiro que ainda pode aparecer é achado pelo começo
            var cena = _cena; var l = cena.Blocos; int i0 = Primeiro(cena, anda); var acesas = new sbyte[128]; Array.Fill(acesas, (sbyte)-1);
            for (int volta = 0; volta < 2; volta++)
                for (int i = i0; i < l.Length && l[i].Base - anda <= Toque; i++)
                {
                    var b = l[i]; if (EhPreta(b.Tecla) != (volta == 1)) continue;
                    int cima = Toque - (b.Ate - anda), baixo = Toque - (b.De - anda);
                    // o tamanho original, em cinza, por baixo do de agora
                    if (b.Ate0 > b.Ate || b.De0 < b.De) Caixa(px, b.Tecla, Toque - (b.Ate0 - anda), Toque - (b.De0 - anda), 0xFF9AA0A6, 88);
                    if (b.Nota == escolhida) Caixa(px, b.Tecla, cima - 3, baixo + 3, 0xFFFFFFFF, 255, 3);
                    if (cima < Toque) Pintar(px, b, cima, baixo, b.Nota == claro);
                    if (b.Ate0 < b.Ate && b.Ate0 > b.De) Tracos(px, b.Tecla, Toque - (b.Ate0 - anda)); if (b.De0 > b.De && b.De0 < b.Ate) Tracos(px, b.Tecla, Toque - (b.De0 - anda));
                    if (cima < Toque && baixo >= Toque) acesas[b.Tecla] = (sbyte)b.Mao;
                }
            if (_partitura != null) Cartao(px, quadro);
            for (int volta = 0; volta < 2; volta++) for (int t = _de; t <= _ate; t++) if (acesas[t] >= 0 && EhPreta(t) == (volta == 1)) Acender(px, t, acesas[t]);
        }

        static int Primeiro(Cena c, int anda) { int a = 0, b = c.Blocos.Length; while (a < b) { int m = (a + b) / 2; if (c.Blocos[m].Base < anda - c.Maior) a = m + 1; else b = m; } return a; }

        /// <summary>Um retângulo de quinas redondas na coluna de uma tecla, cheio ou deixando ver o que há embaixo.</summary>
        void Caixa(uint[] px, int tecla, int cima, int baixo, uint cor, int alfa, int folga = 0)
        {
            var (x, l) = _tecla[tecla]; if (!EhPreta(tecla)) { x += 2; l -= 4; }
            x -= folga; l += 2 * folga; if (x < 0) { l += x; x = 0; } l = Math.Min(l, Largura - x);
            int r = Math.Min(Curva, Math.Min(l, baixo - cima) / 2);
            for (int y = Math.Max(Nasce, cima); y < Math.Min(Toque, baixo); y++)
            {
                int n = Math.Min(y - cima, baixo - 1 - y), linha = y * Largura, q = n >= r ? 0 : r;
                if (alfa == 255) px.AsSpan(linha + x + q, l - 2 * q).Fill(cor); else for (int k = q; k < l - q; k++) px[linha + x + k] = Mistura(px[linha + x + k], cor, alfa);
                for (int k = 0; k < q; k++) { int a = _curva[n * Curva / r * Curva + k * Curva / r] * alfa / 255; px[linha + x + k] = Mistura(px[linha + x + k], cor, a); px[linha + x + l - 1 - k] = Mistura(px[linha + x + l - 1 - k], cor, a); }
            }
        }

        /// <summary>A linha azul tracejada onde a nota acabava (ou começava) antes de ser estendida.</summary>
        void Tracos(uint[] px, int tecla, int y)
        {
            const int Traco = 12, Vazio = 7, Grosso = 6, Sobra = 12; var (x, l) = _tecla[tecla]; int de = Math.Max(0, x - Sobra), ate = Math.Min(Largura, x + l + Sobra);
            for (int j = Math.Max(Nasce, y - Grosso / 2); j < Math.Min(Toque, y + Grosso / 2); j++) for (int k = de; k < ate; k++) if ((k - de) % (Traco + Vazio) < Traco) px[j * Largura + k] = 0xFF1F5FFF;
        }

        void Pintar(uint[] px, Bloco b, int cima, int baixo, bool claro)
        {
            bool preta = EhPreta(b.Tecla); uint cor = Num((preta ? MaoNaPreta : Mao)[b.Mao]); if (claro) cor = Mistura(cor, 0xFFFFFFFF, 90);
            Caixa(px, b.Tecla, cima, baixo, cor, 255);
            if (baixo - cima < 28) return;
            var t = _letras[b.Tecla]; int tx = _tecla[b.Tecla].X, ty = baixo - 28;
            for (int y = Math.Max(Nasce, ty); y < Math.Min(Toque, ty + t.A); y++) for (int k = 0; k < t.L; k++) if (t.P[(y - ty) * t.L + k] is var p && p != 0) px[y * Largura + tx + k] = PorCima(px[y * Largura + tx + k], p);
        }

        void Acender(uint[] px, int t, int mao)
        {
            var (x, l) = _tecla[t]; var de = (EhPreta(t) ? _pretas : _brancas)[mao].P;
            for (int y = 0; y < AltoDoTeclado; y++)
            {
                int o = y * Largura + x, p = (Toque + y) * Largura + x;
                if (!EhPreta(t)) de.AsSpan(o, l).CopyTo(px.AsSpan(p, l)); else for (int k = 0; k < l; k++) px[p + k] = PorCima(px[p + k], de[o + k]);
            }
        }

        void Cartao(uint[] px, int quadro)
        {
            double s = Zero + quadro * _passo / (double)PorSegundoDaMusica; var (c, f) = _l.Onde(s); int pagina = _partitura.Pagina(c);
            var p = Pagina(pagina); uint[] antes = null; int quanto = 255;
            if (pagina > 0) { double ha = s - _l.Compassos[_l.Paginas[pagina].De].Comeca; if (ha < 0.25) { antes = Pagina(pagina - 1); quanto = (int)(255 * Math.Clamp(1 - Math.Pow(1 - ha / 0.25, 3), 0, 1)); } }
            const int L = LessonScore.Largura, A = LessonScore.Altura; const double Meia = 12;
            double meio = _partitura.Faixa(c, f) + 7, de = meio - Meia, ate = meio + Meia;
            for (int y = 0; y < A; y++)
            {
                int o = y * L, d = (CartaoY + y) * Largura + CartaoX, n = Math.Min(y, A - 1 - y), r = n < Canto ? Canto : 0; var linha = p.AsSpan(o, L);
                for (int k = 0; k < r; k++)
                {
                    int a = _canto[n * Canto + k]; px[d + k] = Mistura(px[d + k], linha[k], a); px[d + L - 1 - k] = Mistura(px[d + L - 1 - k], linha[L - 1 - k], a);
                }
                if (antes == null) linha[r..(L - r)].CopyTo(px.AsSpan(d + r)); else for (int k = r; k < L - r; k++) px[d + k] = antes[o + k] == linha[k] ? linha[k] : Mistura(antes[o + k], linha[k], quanto);
                // a faixa azul por baixo da tinta
                if (y is < 40 or > A - 24) continue;
                for (int k = Math.Max(0, (int)de); k <= Math.Min(L - 1, (int)ate); k++)
                {
                    double cobre = Math.Min(k + 1, ate) - Math.Max(k, de); if (cobre <= 0) continue;
                    uint q = px[d + k]; int a = (int)(cobre * 255); uint R = (q >> 16 & 255) * 0xA9 / 255, G = (q >> 8 & 255) * 0xDF / 255, B = q & 255;
                    px[d + k] = Mistura(q, 0xFF000000 | R << 16 | G << 8 | B, a);
                }
            }
        }

        /// <summary>De BGRA para NV12, com as cores da TV de alta definição (BT.709, 16 a 235): é o que os codificadores de H.264 recebem.</summary>
        public static unsafe void ParaNv12(uint[] px, byte* saida)
        {
            byte* c = saida + Largura * Altura;
            fixed (uint* f = px)
                for (int y = 0; y < Altura; y += 2, c += Largura)
                {
                    uint* a = f + y * Largura, b = a + Largura; byte* ya = saida + y * Largura, yb = ya + Largura; uint ultimo = 0; byte luz = 16;
                    for (int x = 0; x < Largura; x += 2)
                    {
                        uint p = a[x], q = a[x + 1], r = b[x], s = b[x + 1];
                        if (p == ultimo && q == p && r == p && s == p && x > 0) { ya[x] = ya[x + 1] = yb[x] = yb[x + 1] = luz; c[x] = c[x - 2]; c[x + 1] = c[x - 1]; continue; }
                        ya[x] = luz = Y(p); ya[x + 1] = Y(q); yb[x] = Y(r); yb[x + 1] = Y(s); ultimo = p;
                        if (!(q == p && r == p && s == p)) ultimo = 0;
                        int R = (int)((p >> 16 & 255) + (q >> 16 & 255) + (r >> 16 & 255) + (s >> 16 & 255)), G = (int)((p >> 8 & 255) + (q >> 8 & 255) + (r >> 8 & 255) + (s >> 8 & 255)), B = (int)((p & 255) + (q & 255) + (r & 255) + (s & 255));
                        c[x] = (byte)((-6596 * R - 22189 * G + 28784 * B + (128 << 18) + (1 << 17)) >> 18); c[x + 1] = (byte)((28784 * R - 26145 * G - 2639 * B + (128 << 18) + (1 << 17)) >> 18);
                    }
                }
            static byte Y(uint p) => (byte)((11966 * (int)(p >> 16 & 255) + 40254 * (int)(p >> 8 & 255) + 4064 * (int)(p & 255) + (16 << 16) + (1 << 15)) >> 16);
        }

        /// <summary>Um quadro parado, um terço do tamanho, para mostrar antes de criar o vídeo. Pode ser usado em qualquer linha.</summary>
        public BitmapSource Foto(int quadro)
        {
            const int M = 3, L = Largura / M, A = Altura / M;
            var px = new uint[Largura * Altura]; Desenhar(Math.Clamp(quadro, 0, Quadros - 1), px); var f = new uint[L * A];
            for (int i = 0; i < f.Length; i++)
            {
                uint r = 0, g = 0, b = 0;
                for (int k = 0; k < M * M; k++) { uint p = px[(i / L * M + k / M) * Largura + i % L * M + k % M]; r += p >> 16 & 255; g += p >> 8 & 255; b += p & 255; }
                f[i] = r / (M * M) << 16 | g / (M * M) << 8 | b / (M * M);
            }
            var s = BitmapSource.Create(L, A, 96, 96, PixelFormats.Bgr32, null, f, L * 4); s.Freeze(); return s;
        }
    }
}
