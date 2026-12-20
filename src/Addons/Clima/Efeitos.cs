using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// Um efeito de clima, em pixels reais da tela, do topo do monitor até a beira de cima da barra de tarefas.
    /// As partículas são desenhadas pela placa de vídeo a partir de imagens prontas (feitas uma vez só), em posições
    /// com fração de pixel, então andam lisas mesmo bem devagar. O acúmulo (monte de neve ou poça) é uma faixa de
    /// imagem colada na beira de baixo da janela, que só é repintada quando muda.
    /// </summary>
    interface IEfeito
    {
        /// <summary>w x h em pixels da tela; s: pixels da tela por pixel lógico (escala do monitor).</summary>
        void Iniciar(int w, int h, double s, Random rnd);
        /// <summary>Avança a simulação (dt já limitado).</summary>
        void Passo(double dt);
        /// <summary>Desenha as partículas (o contexto já está em pixels da tela).</summary>
        void Desenhar(DrawingContext dc);
        /// <summary>A faixa do acúmulo, colada embaixo; e quanto ela está descida (queda para trás da barra).</summary>
        WriteableBitmap Chao { get; }
        double Queda { get; }
        /// <summary>Repinta a faixa do acúmulo se ela mudou.</summary>
        void AtualizarChao();
        /// <summary>O monte (desenhado como uma forma só, não em colunas) mudou desde o último desenho?</summary>
        bool MonteSujo { get; }
        /// <summary>Desenha o monte (pixels da tela, base na beira de baixo da janela).</summary>
        void DesenharMonte(DrawingContext dc);
        /// <summary>Esvazia o acúmulo com a queda para trás da barra.</summary>
        void Resetar();
    }

    static class Efeitos
    {
        /// <summary>Os efeitos disponíveis (mais efeitos entram aqui depois).</summary>
        public static readonly Dictionary<string, (string Nome, Func<IEfeito> Criar)> Registro = new()
        {
            ["neve"] = ("Neve", () => new Neve()),
            ["chuva"] = ("Chuva", () => new Chuva()),
            ["folhas"] = ("Folhas", () => new Folhas()),
            ["vagalumes"] = ("Vaga-lumes", () => new Vagalumes()),
        };

        /// <summary>Cor pré-multiplicada (BGRA) a partir de RGB e opacidade.</summary>
        public static uint Cor(double r, double g, double b, double a)
        {
            a = Math.Clamp(a, 0, 1);
            uint A = (uint)(a * 255 + 0.5);
            return (A << 24) | ((uint)(r * a + 0.5) << 16) | ((uint)(g * a + 0.5) << 8) | (uint)(b * a + 0.5);
        }

        public static BitmapSource Imagem(int w, int h, uint[] px)
        {
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
            b.Freeze();
            return b;
        }

        /// <summary>Um número "aleatório" fixo por posição (textura que não pisca).</summary>
        public static float Ruido(int x, int y)
        {
            uint n = (uint)(x * 374761393 + y * 668265263);
            n = (n ^ (n >> 13)) * 1274126177;
            return ((n ^ (n >> 16)) & 1023) / 1023f;
        }
    }

    // =========================================================== Flocos

    /// <summary>
    /// As formas dos flocos: bolinhas de neve irregulares (um pouco ovais e com a borda ondulada, como grãos de neve
    /// de verdade), amostradas numa grade fina (16, 32 ou 64 pontos por lado) com borda suavizada e um leve volume.
    /// Feitas uma vez por resolução e guardadas: nada é gerado durante a animação.
    /// </summary>
    static class Flocos
    {
        public const int Variantes = 10, Tons = 3;
        static readonly Dictionary<int, BitmapSource[]> _cache = new();

        /// <summary>[variante * Tons + tom]: tom 0 é o mais transparente (flocos ao fundo), 2 o mais nítido.</summary>
        public static BitmapSource[] De(int res)
        {
            if (_cache.TryGetValue(res, out var s)) return s;
            var rnd = new Random(7);
            s = new BitmapSource[Variantes * Tons];
            for (int v = 0; v < Variantes; v++)
            {
                // contorno: raio em volta do centro com algumas ondas suaves e um achatamento
                var amp = new double[6]; var fase = new double[6];
                for (int k = 2; k < 6; k++) { amp[k] = (0.035 + rnd.NextDouble() * 0.07) * 2.2 / k; fase[k] = rnd.NextDouble() * Math.PI * 2; }
                double oval = 0.86 + rnd.NextDouble() * 0.16, giro = rnd.NextDouble() * Math.PI;
                double luzX = -0.35, luzY = -0.4;
                for (int t = 0; t < Tons; t++)
                {
                    double alpha = t switch { 0 => 0.55, 1 => 0.78, _ => 0.96 };
                    var px = new uint[res * res];
                    double aa = 2.2 / res; // largura da borda suave
                    for (int y = 0; y < res; y++)
                        for (int x = 0; x < res; x++)
                        {
                            double u = (x + 0.5) / res * 2 - 1, w = (y + 0.5) / res * 2 - 1;
                            double ru = u * Math.Cos(giro) + w * Math.Sin(giro), rw = (-u * Math.Sin(giro) + w * Math.Cos(giro)) / oval;
                            double r = Math.Sqrt(ru * ru + rw * rw), th = Math.Atan2(rw, ru);
                            double rho = 0.8;
                            for (int k = 2; k < 6; k++) rho += 0.8 * amp[k] * Math.Cos(k * th + fase[k]);
                            double cov = Math.Clamp((rho - r) / aa + 0.5, 0, 1);
                            if (cov <= 0) continue;
                            // volume: centro claro, borda levemente azulada, um brilho do lado da luz
                            double edge = Math.Clamp(r / rho, 0, 1);
                            double lum = 1 - 0.1 * edge * edge + 0.05 * Math.Max(0, -(u * luzX + w * luzY));
                            double rr = Math.Min(255, 236 * lum + 19 * (1 - edge)), gg = Math.Min(255, 243 * lum + 12 * (1 - edge)), bb = Math.Min(255, 255 * lum);
                            px[y * res + x] = Efeitos.Cor(rr, gg, bb, alpha * cov * (0.92 + 0.08 * (1 - edge)));
                        }
                    s[v * Tons + t] = Efeitos.Imagem(res, res, px);
                }
            }
            _cache[res] = s;
            return s;
        }
    }

    // =========================================================== Neve

    /// <summary>
    /// Neve: flocos irregulares caindo devagar e balançando de leve. Ao tocar o monte, o floco vira altura num mapa
    /// por coluna de pixel, espalhada como um montinho e escorrendo para os vizinhos (ângulo de repouso). Quando o
    /// monte passa da altura escolhida, ele inteiro escorrega para baixo, atrás da barra, e recomeça do zero.
    /// </summary>
    sealed class Neve : IEfeito
    {
        struct Floco { public float X, Y, Vy, Fase, Amp, Freq, Tam; public byte Img; public bool Vivo; }

        Floco[] _f;
        float[] _alt;
        int _w, _h, _vivos;
        double _s, _spawnAcc, _t, _relaxAcc, _limite;
        Random _rnd;
        BitmapSource[] _img;
        bool _caindo, _sujo;
        double _queda, _vQueda;
        Rect _r;
        Brush _neve;
        readonly List<Point> _pts = new();

        public WriteableBitmap Chao => null;
        public double Queda => _queda;
        public bool MonteSujo => _sujo;

        public void Iniciar(int w, int h, double s, Random rnd)
        {
            _w = w; _h = h; _s = s; _rnd = rnd;
            var c = Settings.Current;
            _img = Flocos.De(c.NeveResolucao);
            // cabe a intensidade máxima (100% = o dobro da antiga "Muita")
            _f = new Floco[Math.Clamp((int)(w / s * 3.4), 400, 6000)];
            _alt = new float[w];
            _limite = c.NeveAltura * s;
            // um degradê só no monte inteiro: branco puro em cima, um gelo bem suave embaixo
            var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, h - _limite * 1.15), EndPoint = new Point(0, h) };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(250, 255, 255, 255), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(250, 246, 249, 253), 0.55));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(250, 222, 231, 241), 1));
            g.Freeze();
            _neve = g;
            // começa com a tela já nevando (sem esperar a primeira leva descer)
            for (int i = 0; i < _f.Length / 2; i++) Novo(rnd.NextDouble() * h * 0.92);
        }

        int _livre;

        void Novo(double y)
        {
            if (_vivos >= _f.Length) return;
            for (int n = 0; n < _f.Length; n++)
            {
                int i = _livre; if (++_livre >= _f.Length) _livre = 0;
                if (_f[i].Vivo) continue;
                var c = Settings.Current;
                // três planos: os de trás são menores, mais lentos e mais transparentes
                double plano = _rnd.NextDouble();
                int tom = plano < 0.45 ? 0 : plano < 0.8 ? 1 : 2;
                double tam = (tom switch { 0 => 3.0, 1 => 4.2, _ => 5.6 } + _rnd.NextDouble() * 1.4) * _s;
                double vel = (12 + _rnd.NextDouble() * 10) * (0.8 + tom * 0.22) * _s; // vezes a velocidade escolhida, no passo
                _f[i] = new Floco
                {
                    X = (float)(_rnd.NextDouble() * _w), Y = (float)y, Vy = (float)vel, Tam = (float)tam,
                    Fase = (float)(_rnd.NextDouble() * Math.PI * 2), Amp = (float)((3 + _rnd.NextDouble() * 7) * _s),
                    Freq = (float)(0.18 + _rnd.NextDouble() * 0.3), Img = (byte)(_rnd.Next(Flocos.Variantes) * Flocos.Tons + tom), Vivo = true,
                };
                _vivos++;
                return;
            }
        }

        public void Passo(double dt)
        {
            var c = Settings.Current;
            _t += dt;
            // novos flocos no alto: ~1,6 por segundo a cada 200 pixels lógicos de largura, vezes a intensidade
            // (50% = 2,4, a antiga "Muita"; 100% = 4,8)
            _spawnAcc += dt * _w / _s / 200.0 * 1.6 * Config.Fator(c.NeveQtd, 2.4);
            while (_spawnAcc >= 1) { _spawnAcc -= 1; Novo(-8 * _s); }

            float fdt = (float)dt, fv = (float)(dt * c.NeveVelocidade);
            for (int i = 0; i < _f.Length; i++)
            {
                ref var f = ref _f[i];
                if (!f.Vivo) continue;
                f.Y += f.Vy * fv;
                // balanço: a velocidade de lado é a derivada de um seno (posição contínua, sem trancos)
                f.X += (float)(Math.Cos(_t * f.Freq * Math.PI * 2 + f.Fase) * f.Amp * f.Freq * Math.PI * 2 * dt * 0.5);
                if (f.X < -f.Tam) f.X += _w + f.Tam; else if (f.X >= _w + f.Tam) f.X -= _w + f.Tam;
                int col = Math.Clamp((int)f.X, 0, _w - 1);
                double chao = _caindo ? _h + f.Tam : _h - _alt[col];
                if (f.Y + f.Tam * 0.3 >= chao)
                {
                    f.Vivo = false; _vivos--;
                    if (!_caindo) Depositar(col, f.Tam);
                }
            }

            // de tempos em tempos, a neve toda se acomoda mais um pouco (planície com ondulações leves)
            _relaxAcc += dt;
            if (_relaxAcc > 0.5) { _relaxAcc = 0; Espalhar(0, _w - 1, 3); }

            if (!_caindo)
            {
                // o pico (média de uma janela de ~6 px lógicos) chegou na altura: o monte escorrega para trás da barra
                double pico = 0;
                int r = Math.Max(2, (int)(3 * _s));
                double soma = 0;
                for (int x = 0; x < _w; x++)
                {
                    soma += _alt[x];
                    if (x >= 2 * r + 1) soma -= _alt[x - 2 * r - 1];
                    if (x >= 2 * r) pico = Math.Max(pico, soma / (2 * r + 1));
                }
                if (pico >= _limite) Resetar();
            }
            else
            {
                _vQueda += 40 * _s * dt;           // aceleração suave
                _queda += _vQueda * dt;
                if (_queda > _limite * 1.4 + 8 * _s)
                {
                    Array.Clear(_alt);
                    _caindo = false; _queda = 0; _vQueda = 0;
                    _sujo = true;
                }
            }
        }

        /// <summary>Um floco vira um montinho largo e baixo (cosseno), que logo se espalha.</summary>
        void Depositar(int col, float tam)
        {
            int r = Math.Max(2, (int)(tam * 1.6));
            // ~4 minutos para chegar nos 50 px com a quantidade média
            double area = tam * tam * 1.25, soma = 0;
            for (int k = -r; k <= r; k++) soma += 1 + Math.Cos(Math.PI * k / (r + 1));
            float max = (float)(_limite * 1.4);
            for (int k = -r; k <= r; k++)
            {
                int x = col + k;
                if (x < 0 || x >= _w) continue;
                _alt[x] = Math.Min(max, _alt[x] + (float)(area * (1 + Math.Cos(Math.PI * k / (r + 1))) / soma));
            }
            Espalhar(col - r - 28, col + r + 28, 6);
        }

        /// <summary>
        /// Difusão: cada coluna puxa a média das vizinhas (some com os bicos), e a inclinação fica bem baixa
        /// (~0,3 px por coluna): o monte vira uma planície com ondulações suaves, nunca triângulos.
        /// </summary>
        void Espalhar(int a, int b, int passes)
        {
            a = Math.Max(1, a); b = Math.Min(_w - 2, b);
            if (a >= b) return;
            const float slope = 0.3f, k = 0.24f;
            for (int p = 0; p < passes; p++)
            {
                for (int x = a; x <= b; x++) _alt[x] += k * (_alt[x - 1] + _alt[x + 1] - 2 * _alt[x]);
                for (int x = a - 1; x <= b; x++)
                {
                    float d = _alt[x] - _alt[x + 1];
                    if (d > slope) { float m = (d - slope) * 0.5f; _alt[x] -= m; _alt[x + 1] += m; }
                    else if (d < -slope) { float m = (-d - slope) * 0.5f; _alt[x] += m; _alt[x + 1] -= m; }
                }
            }
            _alt[0] = _alt[1]; _alt[_w - 1] = _alt[_w - 2];
            _sujo = true;
        }

        public void Resetar()
        {
            if (_caindo) return;
            _caindo = true; _queda = 0; _vQueda = 8 * _s;
        }

        public void AtualizarChao() { }

        /// <summary>
        /// O monte como UMA forma fechada: a linha de cima é uma curva suave (bezier pelos pontos médios) sobre a
        /// altura de cada trecho, descendo até a beira da barra; preenchida com um degradê único. Sem colunas, sem listras.
        /// </summary>
        public void DesenharMonte(DrawingContext dc)
        {
            _sujo = false;
            float maior = 0;
            for (int x = 0; x < _w; x += 4) if (_alt[x] > maior) maior = _alt[x];
            if (maior < 0.4f) return;
            int step = Math.Max(2, (int)Math.Round(3 * _s));
            _pts.Clear();
            double Alt(int x0)
            {
                int a = Math.Max(0, x0 - step / 2), b = Math.Min(_w - 1, x0 + step / 2);
                double s = 0; for (int x = a; x <= b; x++) s += _alt[x];
                return s / (b - a + 1);
            }
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                double bottom = _h + 4;
                double y0 = _h - Alt(0);
                ctx.BeginFigure(new Point(0, bottom), true, true);
                ctx.LineTo(new Point(0, y0), false, false);
                Point prev = new(0, y0);
                for (int x = step; x < _w + step; x += step)
                {
                    int xx = Math.Min(x, _w - 1);
                    var p = new Point(xx, _h - Alt(xx));
                    _pts.Add(prev);                                                      // controle
                    _pts.Add(new Point((prev.X + p.X) * 0.5, (prev.Y + p.Y) * 0.5));    // fim no ponto médio
                    prev = p;
                    if (xx == _w - 1) break;
                }
                ctx.PolyQuadraticBezierTo(_pts, true, true);
                ctx.LineTo(prev, true, true);
                ctx.LineTo(new Point(_w, prev.Y), true, true);
                ctx.LineTo(new Point(_w, bottom), false, false);
            }
            geo.Freeze();
            dc.DrawGeometry(_neve, null, geo);
        }

        public void Desenhar(DrawingContext dc)
        {
            for (int i = 0; i < _f.Length; i++)
            {
                ref var f = ref _f[i];
                if (!f.Vivo) continue;
                double t = f.Tam;
                _r.X = f.X - t * 0.5; _r.Y = f.Y - t * 0.5; _r.Width = t; _r.Height = t;
                dc.DrawImage(_img[f.Img], _r);
            }
        }
    }

    // =========================================================== Chuva

    /// <summary>
    /// Chuva: riscos finos e inclinados pelo vento (uma imagem só, girada uma vez para todas as gotas). Na beira,
    /// cada gota espirra de leve. Com a poça ligada, a água sobe aos poucos e a superfície é uma fileira de colunas
    /// presas por molas (equação de onda 1D): cada gota empurra a coluna dela, a onda corre para os dois lados,
    /// bate nas bordas da tela e se acalma com o amortecimento. Passo fixo e valores limitados.
    /// </summary>
    sealed class Chuva : IEfeito
    {
        struct Gota { public float X, Y, Len; public byte Img; public bool Vivo; }
        struct Pingo { public float X, Y, Vx, Vy, Vida, Tam; public bool Vivo; }

        Gota[] _g;
        Pingo[] _p;
        float[] _hgt, _vel, _tmp;
        uint[] _pix, _tons;
        int _w, _h, _hp, _nc, _vivas;
        double _s, _col, _spawnAcc, _nivel, _acc, _queda, _vQueda, _vx, _vy, _ang, _cos, _sin, _parado;
        bool _caindo, _sujo = true;
        Random _rnd;
        BitmapSource[] _risco, _pingo;
        RotateTransform _giro;
        Rect _r;

        public WriteableBitmap Chao { get; private set; }
        public double Queda => _queda;
        public bool MonteSujo => false;
        public void DesenharMonte(DrawingContext dc) { }

        public void Iniciar(int w, int h, double s, Random rnd)
        {
            _w = w; _h = h; _s = s; _rnd = rnd;
            var c = Settings.Current;
            _g = new Gota[Math.Clamp((int)(w / s * 2.2), 600, 8000)];
            _p = new Pingo[700];
            // a onda corre em colunas de ~2 px lógicos e é desenhada interpolada em cada pixel
            _col = 2 * s;
            _nc = Math.Max(8, (int)Math.Ceiling(w / _col) + 1);
            _hgt = new float[_nc]; _vel = new float[_nc]; _tmp = new float[_nc];
            _hp = Math.Max(8, (int)Math.Ceiling((c.ChuvaAltura + 18) * s));
            _pix = new uint[w * _hp];
            Chao = new WriteableBitmap(w, _hp, 96, 96, PixelFormats.Pbgra32, null);
            // azul de vidro, mais denso no fundo
            _tons = new uint[_hp + 1];
            for (int d = 0; d <= _hp; d++)
            {
                double k = Math.Min(1, d / Math.Max(1.0, c.ChuvaAltura * s));
                _tons[d] = Efeitos.Cor(70 + 30 * (1 - k), 150 + 30 * (1 - k), 225, 0.24 + 0.26 * k);
            }
            _risco = Riscos(); _pingo = Pingos();
            _ang = c.ChuvaVento * Math.PI / 180; _cos = Math.Cos(_ang); _sin = Math.Sin(_ang);
            _giro = new RotateTransform(-c.ChuvaVento); _giro.Freeze();
            for (int i = 0; i < _g.Length / 2; i++) Nova(rnd.NextDouble() * h);
        }

        static BitmapSource[] _riscosCache, _pingosCache;

        /// <summary>Risco da gota: fino, mais forte na ponta de baixo e sumindo na cauda. Três opacidades.</summary>
        internal static BitmapSource[] Riscos()
        {
            if (_riscosCache != null) return _riscosCache;
            const int w = 4, h = 64;
            var list = new BitmapSource[3];
            for (int t = 0; t < 3; t++)
            {
                double a = 0.22 + t * 0.14;
                var px = new uint[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        double cx = Math.Abs(x + 0.5 - w / 2.0) / (w / 2.0);
                        double cov = Math.Clamp(1 - cx * cx, 0, 1);
                        double tail = Math.Pow((y + 0.5) / h, 1.6);
                        px[y * w + x] = Efeitos.Cor(205, 228, 255, a * cov * tail);
                    }
                list[t] = Efeitos.Imagem(w, h, px);
            }
            return _riscosCache = list;
        }

        /// <summary>Gotinha do respingo: um ponto redondo e suave. Quatro opacidades (para ir sumindo).</summary>
        static BitmapSource[] Pingos()
        {
            if (_pingosCache != null) return _pingosCache;
            const int n = 12;
            var list = new BitmapSource[4];
            for (int t = 0; t < 4; t++)
            {
                double a = (t + 1) / 4.0 * 0.85;
                var px = new uint[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        double dx = (x + 0.5) / n * 2 - 1, dy = (y + 0.5) / n * 2 - 1;
                        double cov = Math.Clamp((0.85 - Math.Sqrt(dx * dx + dy * dy)) / 0.25 + 0.5, 0, 1);
                        px[y * n + x] = Efeitos.Cor(228, 242, 255, a * cov);
                    }
                list[t] = Efeitos.Imagem(n, n, px);
            }
            return _pingosCache = list;
        }

        int _livre;

        void Nova(double y)
        {
            if (_vivas >= _g.Length) return;
            for (int n = 0; n < _g.Length; n++)
            {
                int i = _livre; if (++_livre >= _g.Length) _livre = 0;
                if (_g[i].Vivo) continue;
                double extra = _h * Math.Abs(Math.Tan(_ang));
                _g[i] = new Gota
                {
                    X = (float)(_rnd.NextDouble() * (_w + extra) - (_ang > 0 ? extra : 0)), Y = (float)y,
                    Len = (float)((10 + _rnd.NextDouble() * 10) * _s), Img = (byte)_rnd.Next(3), Vivo = true,
                };
                _vivas++;
                return;
            }
        }

        void Espirrar(float x, float y, int n)
        {
            for (int k = 0; k < n; k++)
                for (int i = 0; i < _p.Length; i++)
                {
                    if (_p[i].Vivo) continue;
                    _p[i] = new Pingo
                    {
                        X = x, Y = y - (float)_s, Vx = (float)((_rnd.NextDouble() - 0.5) * 70 * _s), Vy = (float)(-(30 + _rnd.NextDouble() * 50) * _s),
                        Vida = (float)(0.25 + _rnd.NextDouble() * 0.25), Tam = (float)((1.4 + _rnd.NextDouble()) * _s), Vivo = true,
                    };
                    break;
                }
        }

        double Onda(double x)
        {
            double u = x / _col;
            int i = Math.Clamp((int)u, 0, _nc - 2);
            double f = Math.Clamp(u - i, 0, 1);
            return _hgt[i] + (_hgt[i + 1] - _hgt[i]) * f;
        }

        /// <summary>A linha da água (ou a beira, sem poça), em pixels da janela.</summary>
        double Superficie(double x) => _h - (Settings.Current.ChuvaPoca && !_caindo ? _nivel + Onda(x) : 0);

        public void Passo(double dt)
        {
            var c = Settings.Current;
            double v = 650 * _s * c.ChuvaVelocidade; // rápida, mas não violenta
            _vx = v * _sin; _vy = v * _cos;
            // ~44 gotas por segundo a cada 200 px lógicos, vezes a intensidade (50% = 1,8, a antiga "Forte")
            _spawnAcc += dt * _w / _s / 200.0 * 44 * Config.Fator(c.ChuvaQtd, 1.8);
            while (_spawnAcc >= 1) { _spawnAcc -= 1; Nova(-_rnd.NextDouble() * 30 * _s); }

            double max = c.ChuvaAltura * _s;
            float fx = (float)(_vx * dt), fy = (float)(_vy * dt);
            for (int i = 0; i < _g.Length; i++)
            {
                ref var g = ref _g[i];
                if (!g.Vivo) continue;
                double vel = 0.85 + (g.Img * 0.1);
                g.X += fx * (float)vel; g.Y += fy * (float)vel;
                if (g.X < -60 * _s || g.X > _w + 60 * _s) { g.Vivo = false; _vivas--; continue; }
                double s = Superficie(Math.Clamp(g.X, 0, _w - 1));
                if (g.Y >= s)
                {
                    g.Vivo = false; _vivas--;
                    if (g.X < 0 || g.X >= _w) continue;
                    Espirrar(g.X, (float)s, 2 + _rnd.Next(3));
                    if (c.ChuvaPoca && !_caindo)
                    {
                        // a gota afunda a coluna (impulso) e a água sobe um pouquinho
                        int col = Math.Clamp((int)(g.X / _col + 0.5), 0, _nc - 1);
                        _vel[col] = Math.Clamp(_vel[col] - (float)(55 * _s), (float)(-400 * _s), (float)(400 * _s));
                        if (_nivel < max) _nivel += 0.0015 * _s;
                        _parado = 0;
                    }
                }
            }

            for (int i = 0; i < _p.Length; i++)
            {
                ref var p = ref _p[i];
                if (!p.Vivo) continue;
                p.Vida -= (float)dt;
                p.Vy += (float)(260 * _s * dt);
                p.X += p.Vx * (float)dt; p.Y += p.Vy * (float)dt;
                if (p.Vida <= 0 || p.Y > _h) p.Vivo = false;
            }

            if (c.ChuvaPoca)
            {
                // ondas: passo fixo de 1/120 s
                _acc += dt;
                while (_acc >= 1 / 120.0) { _acc -= 1 / 120.0; Ondas(1 / 120.0); }
                if (_nivel >= max)
                {
                    // cheia: escorre inteira para trás da barra e recomeça; ou fica cheia, só com as ondas
                    if (c.ChuvaEsvaziar) Resetar();
                    else _nivel = max;
                }
                _parado += dt;
                _sujo |= _parado < 4 || _caindo; // parada há alguns segundos: não precisa repintar
            }
            else if (_nivel > 0 || _caindo) { _nivel = 0; Array.Clear(_hgt); Array.Clear(_vel); _caindo = false; _queda = 0; _sujo = true; }

            if (_caindo)
            {
                _vQueda += 60 * _s * dt;
                _queda += _vQueda * dt;
                if (_queda > _hp + 2)
                {
                    _nivel = 0; Array.Clear(_hgt); Array.Clear(_vel);
                    _caindo = false; _queda = 0; _vQueda = 0; _sujo = true;
                }
            }
        }

        void Ondas(double dt)
        {
            const float k = 42f;       // mola que puxa cada coluna de volta ao nível
            const float spread = 900f; // quanto uma coluna puxa as vizinhas (velocidade da onda)
            const float damp = 2.4f;   // amortecimento
            float fdt = (float)dt;
            for (int i = 0; i < _nc; i++)
            {
                float l = _hgt[i > 0 ? i - 1 : i], r = _hgt[i < _nc - 1 ? i + 1 : i]; // bordas refletem
                float a = -k * _hgt[i] + spread * (l + r - 2 * _hgt[i]) - damp * _vel[i];
                _tmp[i] = Math.Clamp(_vel[i] + a * fdt, (float)(-400 * _s), (float)(400 * _s));
            }
            float lim = (float)(14 * _s);
            for (int i = 0; i < _nc; i++)
            {
                _vel[i] = _tmp[i];
                float h = _hgt[i] + _vel[i] * fdt;
                if (float.IsNaN(h) || float.IsInfinity(h)) { h = 0; _vel[i] = 0; }
                _hgt[i] = Math.Clamp(h, -lim, lim);
            }
        }

        public void Resetar()
        {
            if (_caindo || _nivel <= 0.5) { _nivel = 0; Array.Clear(_hgt); Array.Clear(_vel); _sujo = true; return; }
            _caindo = true; _queda = 0; _vQueda = 10 * _s;
        }

        /// <summary>A poça: azul de vidro translúcido, borda de cima suavizada e um brilho na crista das ondas.</summary>
        public void AtualizarChao()
        {
            if (!_sujo || Chao == null) return;
            _sujo = false;
            bool poca = Settings.Current.ChuvaPoca && (_nivel > 0.3 || _caindo);
            if (!poca) { Array.Clear(_pix); Chao.WritePixels(new Int32Rect(0, 0, _w, _hp), _pix, _w * 4, 0); return; }
            double nivel = _nivel;
            for (int x = 0; x < _w; x++)
            {
                double onda = Onda(x);
                double top = _hp - Math.Clamp(nivel + onda, 0, _hp - 1);
                double incl = Math.Abs(Onda(x + _col) - onda) / _col;
                int y0 = Math.Max(0, (int)Math.Floor(top));
                for (int y = 0; y < y0; y++) _pix[y * _w + x] = 0;
                for (int y = y0; y < _hp; y++)
                {
                    double cov = Math.Clamp(y + 1 - top, 0, 1);
                    double d = y - top;
                    uint col;
                    if (d < 1.2 * _s) col = Efeitos.Cor(235, 248, 255, (0.7 + Math.Min(0.25, incl * 2)) * cov);
                    else if (d < 2.4 * _s) col = Efeitos.Cor(185, 225, 255, 0.5);
                    else col = _tons[Math.Clamp((int)d, 0, _hp)];
                    _pix[y * _w + x] = col;
                }
            }
            Chao.WritePixels(new Int32Rect(0, 0, _w, _hp), _pix, _w * 4, 0);
        }

        public void Desenhar(DrawingContext dc)
        {
            // as gotas: todas com a mesma inclinação, então gira o desenho uma vez e desenha em pé
            dc.PushTransform(_giro);
            for (int i = 0; i < _g.Length; i++)
            {
                ref var g = ref _g[i];
                if (!g.Vivo) continue;
                // posição girada de volta (o giro do desenho leva para o lugar certo)
                double rx = g.X * _cos - g.Y * _sin, ry = g.X * _sin + g.Y * _cos;
                double w = 1.2 * _s;
                _r.X = rx - w * 0.5; _r.Y = ry - g.Len; _r.Width = w; _r.Height = g.Len;
                dc.DrawImage(_risco[g.Img], _r);
            }
            dc.Pop();
            for (int i = 0; i < _p.Length; i++)
            {
                ref var p = ref _p[i];
                if (!p.Vivo) continue;
                int t = Math.Clamp((int)(p.Vida * 10), 0, 3);
                _r.X = p.X - p.Tam * 0.5; _r.Y = p.Y - p.Tam * 0.5; _r.Width = p.Tam; _r.Height = p.Tam;
                dc.DrawImage(_pingo[t], _r);
            }
        }
    }
}
