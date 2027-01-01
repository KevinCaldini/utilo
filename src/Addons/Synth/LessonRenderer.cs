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
        /// <summary>As notas andam um número inteiro de pontos por quadro: sem isso a queda treme.</summary>
        const int Passo = 4;
        const int CartaoX = (Largura - LessonScore.Largura) / 2, CartaoY = 32, Canto = 12, Toque = 844, Curva = 8;
        /// <summary>As notas nascem atrás do cartão: em cima dele não aparece sobra nenhuma. Sem a partitura, nascem na beirada de cima.</summary>
        int Nasce => _partitura != null ? CartaoY + LessonScore.Altura - Canto : 0;
        /// <summary>A espera antes da primeira nota: o tempo que ela leva para descer até as teclas.</summary>
        public double Antes { get; }
        public const double Depois = 3;
        static readonly Color Fundo = Cor(0x202327), Escura = Cor(0x1A1D20), Separa = Cor(0x2D3136), Compasso = Cor(0x2A2E33), Branca = Cor(0xF2F2F0), Preta = Cor(0x111315), Vao = Cor(0x15171A);
        public static Color CorDa(bool direita) => Mao[direita ? 1 : 0];
        static readonly Color[] Mao = { Cor(0xFFB454), Cor(0x4CC2FF) }, MaoNaPreta = { Cor(0xE29738), Cor(0x2FA6E6) };
        static readonly Color LetraDoBloco = Cor(0x14202A);
        static Color Cor(int c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
        static uint Num(Color c) => 0xFF000000 | (uint)c.R << 16 | (uint)c.G << 8 | c.B;
        static bool EhPreta(int t) => (t % 12) is 1 or 3 or 6 or 8 or 10;

        sealed record Imagem(int L, int A, uint[] P);
        /// <summary>Uma nota já em pontos: de onde a onde, na régua que desce.</summary>
        readonly record struct Bloco(int De, int Ate, int Tecla, int Mao, int Nota);

        readonly Licao _l; readonly LessonScore _partitura; readonly Dispatcher _d;
        readonly Bloco[] _blocos; readonly List<(int Nota, int Dona)> _juntas = new(); readonly int[] _linhas; readonly int _maior;
        readonly int _de, _ate; readonly (int X, int L)[] _tecla = new (int, int)[128];
        Imagem _base; readonly Imagem[] _brancas = new Imagem[2], _pretas = new Imagem[2]; readonly Dictionary<int, Imagem> _letras = new();
        readonly ConcurrentDictionary<int, Lazy<uint[]>> _paginas = new(); readonly byte[] _curva = Quina(Curva), _canto = Quina(Canto);

        /// <summary>Quantos quadros o vídeo tem.</summary>
        public int Quadros { get; }
        /// <summary>O instante da música em que o vídeo começa, em segundos (negativo: há um silêncio antes).</summary>
        public double Zero { get; }

        /// <param name="partitura">O cartão da partitura em cima. Sem ele, as notas ocupam a altura toda.</param>
        public LessonRenderer(Licao l, bool partitura = true)
        {
            _l = l; Antes = partitura ? 2.4 : 3.7; Zero = l.Comeco - Antes; Quadros = (int)Math.Ceiling((l.Fim - Zero + Depois) * PorSegundo);
            // ---- o teclado: inteiro nas pontas, de cinco oitavas para cima ----
            int menor = l.Notas.Min(n => n.Tecla), maior = l.Notas.Max(n => n.Tecla);
            _de = Math.Max(21, menor / 12 * 12); _ate = Math.Min(108, maior / 12 * 12 + 11);
            if (menor < 21) _de = menor / 12 * 12; if (maior > 108) _ate = Math.Min(127, maior / 12 * 12 + 11);
            for (bool baixo = true; _ate - _de < 59; baixo = !baixo) if (baixo && _de >= 36) _de -= 12; else if (_ate <= 96) _ate += 12; else if (_de >= 33) _de -= 12; else break;
            while (EhPreta(_ate)) _ate++;
            Teclas();

            int Pontos(double s) => (int)Math.Round((s - Zero) * PorSegundo * Passo);
            var seguinte = new int[128]; Array.Fill(seguinte, int.MaxValue); var b = new List<Bloco>();
            var dona = new int[128];
            foreach (var (n, i) in l.Notas.Select((n, i) => (n, i)).OrderByDescending(x => x.n.De))
            {
                // a mesma tecla de novo: um vão entre as duas, e nenhuma nota some por ser curta
                int de = Pontos(n.De), ate = Math.Min(Math.Max(Pontos(n.Ate), de + 30), seguinte[n.Tecla] - 6);
                // a mesma tecla ao mesmo tempo em duas pistas é um bloco só
                if (ate < de + 4) { _juntas.Add((i, dona[n.Tecla])); continue; }
                b.Add(new(de, ate, n.Tecla, n.Direita ? 1 : 0, i)); dona[n.Tecla] = i; seguinte[n.Tecla] = de;
            }
            b.Reverse(); _blocos = b.ToArray(); _maior = b.Max(x => x.Ate - x.De);
            _linhas = l.Compassos.ConvertAll(c => Pontos(c.Comeca)).ToArray();

            Dispatcher feito = null; using var tem = new ManualResetEventSlim();
            var linha = new Thread(() => { feito = Dispatcher.CurrentDispatcher; tem.Set(); Dispatcher.Run(); }) { IsBackground = true, Name = "Utilo Synth vídeo" };
            linha.SetApartmentState(ApartmentState.STA); linha.Start(); tem.Wait(); _d = feito;
            if (partitura) _partitura = new(l);
            try { _d.Invoke(Pecas); } catch { Dispose(); throw; }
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

        void Pecas()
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
            foreach (int t in _blocos.Select(b => b.Tecla).Distinct())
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

        /// <summary>O bloco que aparece neste ponto do quadro, ou o da tecla acesa (-1: nenhum). A folga ajuda a acertar os estreitos.</summary>
        public int Achar(int quadro, double x, double y)
        {
            const int Folga = 3; int anda = quadro * Passo;
            for (int volta = 1; volta >= 0; volta--)      // as pretas ficam por cima
                for (int i = Primeiro(anda - _maior); i < _blocos.Length && _blocos[i].De - anda <= Toque; i++)
                {
                    var b = _blocos[i]; if (EhPreta(b.Tecla) != (volta == 1)) continue;
                    int cima = Toque - (b.Ate - anda), baixo = Toque - (b.De - anda); if (cima >= Toque) continue;
                    var (bx, bl) = _tecla[b.Tecla]; if (x < bx || x >= bx + bl) continue;
                    if (y < Toque ? y >= cima - Folga && y <= baixo + Folga : baixo >= Toque && (volta == 0 || y < Toque + AltoDoTeclado * 0.6)) return i;
                }
            return -1;
        }

        /// <summary>As notas da música que este bloco mostra.</summary>
        public IEnumerable<int> Notas(int bloco) { int n = _blocos[bloco].Nota; yield return n; foreach (var (j, d) in _juntas) if (d == n) yield return j; }
        public bool DaDireita(int bloco) => _blocos[bloco].Mao == 1;
        /// <summary>Troca a mão de um bloco. Vale a partir do próximo quadro; a partitura não é refeita.</summary>
        public void Trocar(int bloco, bool direita) => _blocos[bloco] = _blocos[bloco] with { Mao = direita ? 1 : 0 };
        public int Blocos => _blocos.Length;

        /// <param name="px">O quadro inteiro, em BGRA.</param>
        /// <param name="claro">O bloco sob o mouse, um pouco mais claro (-1: nenhum).</param>
        public void Desenhar(int quadro, uint[] px, int claro = -1)
        {
            _base.P.CopyTo(px, 0);
            int anda = quadro * Passo;
            foreach (int c in _linhas) { int y = Toque - (c - anda); if (y > Nasce && y < Toque) px.AsSpan(y * Largura, Largura).Fill(Num(Compasso)); }

            // os blocos à vista: o primeiro que ainda pode aparecer é achado pelo começo
            int i0 = Primeiro(anda - _maior); var acesas = new sbyte[128]; Array.Fill(acesas, (sbyte)-1);
            for (int volta = 0; volta < 2; volta++)
                for (int i = i0; i < _blocos.Length && _blocos[i].De - anda <= Toque; i++)
                {
                    var b = _blocos[i]; if (EhPreta(b.Tecla) != (volta == 1)) continue;
                    int cima = Toque - (b.Ate - anda), baixo = Toque - (b.De - anda);
                    if (cima >= Toque) continue;
                    if (baixo >= Toque) acesas[b.Tecla] = (sbyte)b.Mao;
                    Pintar(px, b, cima, baixo, i == claro);
                }
            if (_partitura != null) Cartao(px, quadro);
            for (int volta = 0; volta < 2; volta++) for (int t = _de; t <= _ate; t++) if (acesas[t] >= 0 && EhPreta(t) == (volta == 1)) Acender(px, t, acesas[t]);
        }

        int Primeiro(int de) { int a = 0, b = _blocos.Length; while (a < b) { int m = (a + b) / 2; if (_blocos[m].De < de) a = m + 1; else b = m; } return a; }

        void Pintar(uint[] px, Bloco b, int cima, int baixo, bool claro)
        {
            var (x, l) = _tecla[b.Tecla]; bool preta = EhPreta(b.Tecla); if (!preta) { x += 2; l -= 4; }
            uint cor = Num((preta ? MaoNaPreta : Mao)[b.Mao]); if (claro) cor = Mistura(cor, 0xFFFFFFFF, 90); int r = Math.Min(Curva, Math.Min(l, baixo - cima) / 2);
            for (int y = Math.Max(Nasce, cima); y < Math.Min(Toque, baixo); y++)
            {
                int n = Math.Min(y - cima, baixo - 1 - y), linha = y * Largura;
                if (n >= r) { px.AsSpan(linha + x, l).Fill(cor); continue; }
                px.AsSpan(linha + x + r, l - 2 * r).Fill(cor);
                for (int k = 0; k < r; k++) { int a = _curva[n * Curva / r * Curva + k * Curva / r]; px[linha + x + k] = Mistura(px[linha + x + k], cor, a); px[linha + x + l - 1 - k] = Mistura(px[linha + x + l - 1 - k], cor, a); }
            }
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
            double s = Zero + quadro / (double)PorSegundo; var (c, f) = _l.Onde(s); int pagina = _partitura.Pagina(c);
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
