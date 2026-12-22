using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct2D1;
using Vortice.Mathematics;
using V2 = System.Numerics.Vector2;
using QuadraticBezierSegment = Vortice.Direct2D1.QuadraticBezierSegment;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// Um efeito de clima, em pixels reais da tela, do topo do monitor até a beira de cima da barra de tarefas.
    ///
    /// Partículas: guardadas em vetores de structs alocados uma vez (nada de objeto por floco/gota/folha), avançadas
    /// em passos com dt limitado e desenhadas a partir de imagens prontas e congeladas (feitas uma vez), numa única
    /// gravação de desenho por camada e por quadro. Cada partícula tem a sua camada: atrás (0) ou na frente (1) da
    /// janela de trabalho (veja <see cref="Recorte"/>).
    ///
    /// Acúmulo (monte de neve, poça, folhas deitadas): uma forma desenhada à parte só quando muda.
    /// </summary>
    interface IEfeito
    {
        /// <summary>w x h em pixels da tela; s: pixels da tela por pixel lógico (escala do monitor).</summary>
        void Iniciar(int w, int h, double s, Random rnd);
        /// <summary>A janela de trabalho (posição e foco), atualizada pela tela antes de cada passo.</summary>
        Recorte Foco { get; set; }
        /// <summary>Avança a simulação (dt já limitado).</summary>
        void Passo(double dt);
        /// <summary>Põe as partículas de uma camada no lote de sprites (pixels da tela), na ordem de desenho.</summary>
        void Desenhar(Lote lote, int camada);
        /// <summary>As imagens do efeito (os índices que Desenhar usa) e uma chave: mesma chave, mesmo atlas.</summary>
        BitmapSource[] Imagens(out string chave);
        /// <summary>Quantas partículas estão nessa camada agora (zero: a camada nem é redesenhada).</summary>
        int Quantos(int camada);
        /// <summary>Quanto o acúmulo está descido (queda para trás da barra).</summary>
        double Queda { get; }
        /// <summary>O acúmulo mudou desde o último desenho?</summary>
        bool MonteSujo { get; }
        /// <summary>Há acúmulo para desenhar?</summary>
        bool TemMonte { get; }
        /// <summary>Desenha o acúmulo (pixels da tela, base na beira de baixo da janela). refazer: refaz a forma.</summary>
        void DesenharMonte(Pintor p, bool refazer);
        /// <summary>Solta o que é da placa de vídeo ou do Direct2D (formas do acúmulo).</summary>
        void SoltarGpu();
        /// <summary>Esvazia o acúmulo com uma animação (queda ou escoamento para trás da barra).</summary>
        void Resetar();
    }

    /// <summary>
    /// A janela de trabalho vista por uma tela (pixels da janela do efeito) e a regra de atravessar:
    ///
    /// Cada partícula guarda a camada (0 = atrás da janela, 1 = na frente) e se está dentro do retângulo dela. A
    /// camada só é decidida no instante em que a partícula ENTRA no retângulo (pela beira de cima, de lado, ou
    /// nascendo dentro): janela em foco, entra por trás; sem foco (clicou no Iniciar, na barra, na Área de
    /// Trabalho), entra pela frente. Dentro, ela nunca troca: o que já estava atrás termina o caminho atrás, o que
    /// já estava na frente termina na frente. Nada "pula" de um plano para o outro.
    /// </summary>
    sealed class Recorte
    {
        public bool Tem, Focado, SoFundo;
        public float L, T, R, B;

        /// <summary>A camada de quem nasce agora (fora da janela).</summary>
        public byte Nova => SoFundo ? (byte)0 : !Tem ? (byte)1 : Focado ? (byte)0 : (byte)1;

        public byte Atravessa(float x, float y, ref bool dentro, byte camada)
        {
            if (SoFundo) { dentro = true; return 0; }
            // sem janela de trabalho: as duas camadas ficam na frente de tudo; conta como "já dentro" para que, quando
            // uma janela ganhar o foco, quem já está em cima dela continue na frente
            if (!Tem) { dentro = true; return camada; }
            bool d = x >= L && x < R && y >= T && y < B;
            if (d && !dentro) camada = Focado ? (byte)0 : (byte)1;
            dentro = d;
            return camada;
        }
    }

    static class Efeitos
    {
        /// <summary>Os efeitos disponíveis.</summary>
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

        public static double Suave(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    }

    // =========================================================== Flocos

    /// <summary>
    /// As formas dos flocos: grãos de neve irregulares (um pouco ovais, borda ondulada), amostrados numa grade de 1 a
    /// 128 pontos por lado ("Detalhe dos flocos") com borda suavizada e um leve volume. A imagem guardada tem no
    /// máximo 16 px (os flocos aparecem com 3 a 11 px): acima disso a forma é amostrada no detalhe pedido e reduzida
    /// por média (supersampling), então mais detalhe deixa a borda mais fiel sem pesar na placa de vídeo.
    ///
    /// Trocar o detalhe não trava a tela: a nova série é feita numa thread de fundo, só depois que o valor fica
    /// parado por ~150 ms; enquanto isso a série anterior continua sendo usada. Guarda no máximo 3 séries.
    /// </summary>
    static class Flocos
    {
        public const int Variantes = 10, Tons = 3, MaxTextura = 16;
        static readonly object _lock = new();
        static readonly Dictionary<int, BitmapSource[]> _cache = new();
        static readonly List<int> _ordem = new();
        static int _pedido = -1, _construindo = -1;
        static DateTime _desde;
        static BitmapSource[] _ultimo;
        static int _ultimoRes = 32;

        /// <summary>A série para esse detalhe, feita na hora (bloqueia: só na primeira vez de um efeito).</summary>
        public static BitmapSource[] De(int res)
        {
            res = Math.Clamp(res, 1, 128);
            lock (_lock) if (_cache.TryGetValue(res, out var s)) { _ultimoRes = res; return _ultimo = s; }
            var nova = Gerar(res);
            Guardar(res, nova);
            lock (_lock) _ultimoRes = res;
            return _ultimo = nova;
        }

        /// <summary>A melhor série disponível agora; se o detalhe mudou, pede a nova em segundo plano (com espera).</summary>
        public static BitmapSource[] Atual(int res) => Atual(res, out _);

        /// <summary>Como Atual(res), dizendo também de qual detalhe é a série devolvida.</summary>
        public static BitmapSource[] Atual(int res, out int de)
        {
            res = Math.Clamp(res, 1, 128);
            lock (_lock)
            {
                if (_cache.TryGetValue(res, out var s)) { de = res; _ultimoRes = res; return _ultimo = s; }
                if (res != _pedido) { _pedido = res; _desde = DateTime.UtcNow; }
                if (_construindo < 0 && (DateTime.UtcNow - _desde).TotalMilliseconds >= 150)
                {
                    _construindo = res;
                    Task.Run(() =>
                    {
                        BitmapSource[] nova = null;
                        try { nova = Gerar(res); } catch (Exception ex) { Shell.Log("flocos: " + ex.Message); }
                        if (nova != null) Guardar(res, nova);
                        lock (_lock) _construindo = -1;
                    });
                }
                if (_ultimo == null) { de = 32; _ultimoRes = 32; return De(32); }
                de = _ultimoRes;
                return _ultimo;
            }
        }

        static void Guardar(int res, BitmapSource[] s)
        {
            lock (_lock)
            {
                _cache[res] = s;
                _ordem.Remove(res); _ordem.Add(res);
                while (_ordem.Count > 3) { _cache.Remove(_ordem[0]); _ordem.RemoveAt(0); }
            }
        }

        /// <summary>[variante * Tons + tom]: tom 0 é o mais transparente (flocos ao fundo), 2 o mais nítido.</summary>
        static BitmapSource[] Gerar(int res)
        {
            var rnd = new Random(7);
            int outRes = Math.Min(res, MaxTextura), k = res / outRes; // redução por média (k x k) acima de 16
            if (k < 1) k = 1;
            int amostra = outRes * k;
            var s = new BitmapSource[Variantes * Tons];
            var acc = new double[outRes * outRes * 4];
            for (int v = 0; v < Variantes; v++)
            {
                var amp = new double[6]; var fase = new double[6];
                for (int q = 2; q < 6; q++) { amp[q] = (0.035 + rnd.NextDouble() * 0.07) * 2.2 / q; fase[q] = rnd.NextDouble() * Math.PI * 2; }
                double oval = 0.86 + rnd.NextDouble() * 0.16, giro = rnd.NextDouble() * Math.PI;
                double cg = Math.Cos(giro), sg = Math.Sin(giro);
                for (int t = 0; t < Tons; t++)
                {
                    double alpha = t switch { 0 => 0.55, 1 => 0.78, _ => 0.96 };
                    Array.Clear(acc);
                    double aa = Math.Max(2.2 / amostra, 0.02);
                    for (int y = 0; y < amostra; y++)
                        for (int x = 0; x < amostra; x++)
                        {
                            double u = (x + 0.5) / amostra * 2 - 1, w = (y + 0.5) / amostra * 2 - 1;
                            double ru = u * cg + w * sg, rw = (-u * sg + w * cg) / oval;
                            double r = Math.Sqrt(ru * ru + rw * rw), th = Math.Atan2(rw, ru);
                            double rho = 0.8;
                            for (int q = 2; q < 6; q++) rho += 0.8 * amp[q] * Math.Cos(q * th + fase[q]);
                            double cov = Math.Clamp((rho - r) / aa + 0.5, 0, 1);
                            if (cov <= 0) continue;
                            double edge = Math.Clamp(r / rho, 0, 1);
                            double lum = 1 - 0.1 * edge * edge + 0.05 * Math.Max(0, -(u * -0.35 + w * -0.4));
                            double a = alpha * cov * (0.92 + 0.08 * (1 - edge));
                            int o = ((y / k) * outRes + x / k) * 4;
                            acc[o] += Math.Min(255, 236 * lum + 19 * (1 - edge)) * a;
                            acc[o + 1] += Math.Min(255, 243 * lum + 12 * (1 - edge)) * a;
                            acc[o + 2] += Math.Min(255, 255 * lum) * a;
                            acc[o + 3] += a;
                        }
                    var px = new uint[outRes * outRes];
                    double n = k * k;
                    for (int i = 0; i < px.Length; i++)
                    {
                        double a = acc[i * 4 + 3] / n;
                        if (a <= 0) continue;
                        // já pré-multiplicado: soma de (cor x alfa) / n
                        uint A = (uint)Math.Min(255, a * 255 + 0.5);
                        uint R = (uint)Math.Min(A, acc[i * 4] / n + 0.5), G = (uint)Math.Min(A, acc[i * 4 + 1] / n + 0.5), B = (uint)Math.Min(A, acc[i * 4 + 2] / n + 0.5);
                        px[i] = (A << 24) | (R << 16) | (G << 8) | B;
                    }
                    s[v * Tons + t] = Efeitos.Imagem(outRes, outRes, px);
                }
            }
            return s;
        }
    }

    // =========================================================== Neve

    /// <summary>
    /// Neve: flocos irregulares caindo devagar e balançando de leve. Ao tocar o monte, o floco vira altura num mapa
    /// por coluna de pixel, espalhada como um montinho e escorrendo para os vizinhos. Quando o monte passa da altura
    /// escolhida, ele inteiro escorrega para trás da barra e recomeça do zero.
    /// </summary>
    sealed class Neve : IEfeito
    {
        struct Floco { public float X, Y, Vy, Fase, Amp, Freq, Tam; public byte Img, Cam; public bool Vivo, Dentro; }

        Floco[] _f;
        float[] _alt;
        ID2D1PathGeometry _geo, _tras, _crista;
        int _w, _h, _vivos, _livre, _n0, _n1;
        double _s, _spawnAcc, _t, _relaxAcc, _limite;
        Random _rnd;
        BitmapSource[] _img;
        bool _caindo, _sujo, _temMonte, _cheio;
        // monte da frente: crista branca, sombra fria azul-acinzentada nos vales e lavanda-ardósia na base (fosco, quase opaco)
        static readonly Color4[] CoresNeve =
        {
            new(1f, 1f, 1f, 252 / 255f), new(243 / 255f, 247 / 255f, 253 / 255f, 250 / 255f),
            new(214 / 255f, 224 / 255f, 238 / 255f, 248 / 255f), new(186 / 255f, 194 / 255f, 220 / 255f, 248 / 255f),
        };
        static readonly float[] PosNeve = { 0, 0.28f, 0.68f, 1 };
        // monte de trás: mais frio e mais apagado, um pouco mais alto (profundidade)
        static readonly Color4[] CoresTras = { new(222 / 255f, 231 / 255f, 248 / 255f, 190 / 255f), new(168 / 255f, 180 / 255f, 214 / 255f, 170 / 255f) };
        static readonly float[] PosTras = { 0, 1 };
        static readonly Color4 Brilho = new(1f, 1f, 1f, 235 / 255f);

        public Recorte Foco { get; set; } = new();
        public double Queda => 0; // o monte derrete no lugar (ver Passo), não escorrega
        public bool MonteSujo => _sujo;
        public int Quantos(int camada) => camada == 0 ? _n0 : _n1;

        public void Iniciar(int w, int h, double s, Random rnd)
        {
            _w = w; _h = h; _s = s; _rnd = rnd;
            var c = Settings.Current;
            _img = Flocos.De(c.NeveResolucao);
            // cabe a intensidade máxima (100% = o dobro da antiga "Muita")
            _f = new Floco[Math.Clamp((int)(w / s * 3.4), 400, 6000)];
            _alt = new float[w];
            Limite(c.NeveAltura * s);
            // começa com a tela já nevando (sem esperar a primeira leva descer)
            int n = (int)(_f.Length * Math.Min(0.5, Config.Fator(c.NeveQtd, 2.4) / 4.8 * 0.5));
            for (int i = 0; i < n; i++) Novo(rnd.NextDouble() * h * 0.92);
        }

        /// <summary>A altura do monte (muda na hora, sem recomeçar; o degradê acompanha).</summary>
        void Limite(double lim)
        {
            _limite = lim;
            _sujo = true;
        }

        void Novo(double y)
        {
            if (_vivos >= _f.Length) return;
            for (int n = 0; n < _f.Length; n++)
            {
                int i = _livre; if (++_livre >= _f.Length) _livre = 0;
                if (_f[i].Vivo) continue;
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
                    Cam = Foco.Nova,
                };
                _vivos++;
                return;
            }
        }

        public void Passo(double dt)
        {
            var c = Settings.Current;
            _t += dt;
            if (Math.Abs(c.NeveAltura * _s - _limite) > 0.01) Limite(c.NeveAltura * _s);
            // novos flocos no alto: ~1,6 por segundo a cada 200 pixels lógicos de largura, vezes a intensidade
            // (50% = 2,4, a antiga "Muita"; 100% = 4,8)
            _spawnAcc += dt * _w / _s / 200.0 * 1.6 * Config.Fator(c.NeveQtd, 2.4);
            while (_spawnAcc >= 1) { _spawnAcc -= 1; Novo(-8 * _s); }

            float fv = (float)(dt * c.NeveVelocidade);
            bool acumula = c.NeveAcumular;
            // desligou o acúmulo: o monte que havia escorrega para trás da barra
            if (!acumula && !_caindo && _temMonte) Resetar();
            double w2 = _t * Math.PI * 2, dtv = dt * c.NeveVelocidade * Math.PI;
            var foco = Foco;
            int n0 = 0, n1 = 0;
            for (int i = 0; i < _f.Length; i++)
            {
                ref var f = ref _f[i];
                if (!f.Vivo) continue;
                f.Y += f.Vy * fv;
                // balanço: a velocidade de lado é a derivada de um seno (posição contínua, sem trancos)
                f.X += (float)(Math.Cos(w2 * f.Freq + f.Fase) * f.Amp * f.Freq * dtv);
                if (f.X < -f.Tam) f.X += _w + f.Tam; else if (f.X >= _w + f.Tam) f.X -= _w + f.Tam;
                int col = Math.Clamp((int)f.X, 0, _w - 1);
                double chao = _caindo || !acumula ? _h + f.Tam : _h - _alt[col];
                if (f.Y + f.Tam * 0.3 >= chao)
                {
                    f.Vivo = false; _vivos--;
                    if (!_caindo && acumula && !_cheio) Depositar(col, f.Tam);
                    continue;
                }
                f.Cam = foco.Atravessa(f.X, f.Y, ref f.Dentro, f.Cam);
                if (f.Cam == 0) n0++; else n1++;
            }
            _n0 = n0; _n1 = n1;

            // de tempos em tempos, a neve toda se acomoda mais um pouco (planície com ondulações leves)
            _relaxAcc += dt;
            if (_relaxAcc > 0.5 && _temMonte && !_caindo) { _relaxAcc = 0; Espalhar(0, _w - 1, 3); }

            if (!_caindo && acumula)
            {
                // o pico (média de uma janela de ~6 px lógicos) chegou na altura: o monte escorrega para trás da barra
                double pico = 0, soma = 0;
                int r = Math.Max(2, (int)(3 * _s));
                for (int x = 0; x < _w; x++)
                {
                    soma += _alt[x];
                    if (x >= 2 * r + 1) soma -= _alt[x - 2 * r - 1];
                    if (x >= 2 * r) pico = Math.Max(pico, soma / (2 * r + 1));
                }
                _temMonte = pico > 0.5;
                // cheio: escorrega para trás da barra; ou fica cheio (os flocos só somem ao tocar nele)
                if (pico >= _limite) { if (c.NeveEsvaziar) Resetar(); else _cheio = true; }
                else _cheio = false;
            }
            if (_caindo)
            {
                // esvaziando: o monte inteiro derrete e afunda junto (a forma é refeita a cada quadro, sem pular),
                // começa devagar, acelera e freia no fim; só depois de vazio a neve volta a acumular
                _derrete = Math.Min(1, _derrete + dt / Derretimento);
                double e = _derrete * _derrete * (3 - 2 * _derrete); // suave nas duas pontas
                float k = (float)(1 - e);
                for (int x = 0; x < _w; x++) _alt[x] = _alt0[x] * k;
                _sujo = true;
                if (_derrete >= 1)
                {
                    Array.Clear(_alt);
                    _caindo = false; _derrete = 0; _temMonte = false; _cheio = false;
                }
            }
        }

        /// <summary>Um floco vira um montinho largo e baixo (cosseno), que logo se espalha.</summary>
        void Depositar(int col, float tam)
        {
            int r = Math.Max(2, (int)(tam * 1.6));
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

        /// <summary>Difusão com inclinação máxima baixa: planície com ondulações suaves, nunca bicos.</summary>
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
            // guarda o monte de agora: o derretimento parte dele até zero (nunca some de um quadro para o outro)
            if (_alt0 == null || _alt0.Length != _alt.Length) _alt0 = new float[_alt.Length];
            Array.Copy(_alt, _alt0, _alt.Length);
            _caindo = true; _derrete = 0;
        }

        const double Derretimento = 1.8; // segundos para o monte cheio derreter até sumir
        float[] _alt0;
        double _derrete;

        public bool TemMonte => _geo != null || _sujo;

        /// <summary>
        /// O monte como UMA forma fechada (curva suave pelos pontos médios), com um degradê único. A forma é refeita
        /// só quando o monte mudou (no máximo ~40 vezes por segundo); nos outros quadros a mesma forma é pintada.
        /// </summary>
        public void DesenharMonte(Pintor p, bool refazer)
        {
            if (refazer || (_sujo && _geo == null)) Forma(p.Fabrica);
            if (_geo == null) return;
            float topo = (float)(_h - _limite * 1.15);
            // 2,5D suave: o monte de trás (mais frio), o da frente com sombra nos vales, o granulado fosco por cima
            // (uma textura pequena feita uma vez, repetida pela placa de vídeo) e a crista clara
            if (_tras != null) p.Preencher(_tras, Motor.Gradiente(2, topo - (float)(6 * _s), _h, CoresTras, PosTras));
            p.Preencher(_geo, Motor.Gradiente(1, topo, _h, CoresNeve, PosNeve));
            var grao = Motor.Grao();
            if (grao != null) p.Preencher(_geo, grao);
            if (_crista != null) p.Contorno(_crista, Motor.Solido(Brilho), (float)(1.1 * _s));
        }

        void Forma(ID2D1Factory1 fab)
        {
            _sujo = false;
            _geo?.Dispose(); _geo = null;
            _tras?.Dispose(); _tras = null;
            _crista?.Dispose(); _crista = null;
            float maior = 0;
            for (int x = 0; x < _w; x += 4) if (_alt[x] > maior) maior = _alt[x];
            if (maior < 0.4f) return;
            int step = Math.Max(2, (int)Math.Round(3 * _s));
            float Alt(int x0)
            {
                int a = Math.Max(0, x0 - step / 2), b = Math.Min(_w - 1, x0 + step / 2);
                float s = 0; for (int x = a; x <= b; x++) s += _alt[x];
                return s / (b - a + 1);
            }
            _geo = fab.CreatePathGeometry();
            using var sink = _geo.Open();
            float bottom = _h + 4;
            float y0 = _h - Alt(0);
            sink.BeginFigure(new V2(0, bottom), FigureBegin.Filled);
            sink.AddLine(new V2(0, y0));
            var prev = new V2(0, y0);
            for (int x = step; x < _w + step; x += step)
            {
                int xx = Math.Min(x, _w - 1);
                var pt = new V2(xx, _h - Alt(xx));
                sink.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = prev, Point2 = (prev + pt) * 0.5f });
                prev = pt;
                if (xx == _w - 1) break;
            }
            sink.AddLine(prev);
            sink.AddLine(new V2(_w, prev.Y));
            sink.AddLine(new V2(_w, bottom));
            sink.EndFigure(FigureEnd.Closed);
            sink.Close();

            // crista: a mesma curva de cima, aberta, para o brilho fino
            _crista = fab.CreatePathGeometry();
            using (var sc = _crista.Open())
            {
                var c0 = new V2(0, _h - Alt(0));
                sc.BeginFigure(c0, FigureBegin.Hollow);
                var cp = c0;
                for (int x = step; x < _w + step; x += step)
                {
                    int xx = Math.Min(x, _w - 1);
                    var pt = new V2(xx, _h - Alt(xx));
                    sc.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = cp, Point2 = (cp + pt) * 0.5f });
                    cp = pt;
                    if (xx == _w - 1) break;
                }
                sc.AddLine(cp);
                sc.EndFigure(FigureEnd.Open);
                sc.Close();
            }

            // monte de trás: a mesma neve, mais lisa (janela maior), deslocada para o lado e um pouco mais alta;
            // aparece nos vales do da frente, como montes em camadas
            int larga = step * 5, desloca = (int)Math.Round(22 * _s);
            float AltTras(int x0)
            {
                int xc = Math.Clamp(x0 + desloca, 0, _w - 1);
                int a = Math.Max(0, xc - larga), b = Math.Min(_w - 1, xc + larga);
                float s = 0; for (int x = a; x <= b; x += 2) s += _alt[x];
                float m = s / ((b - a) / 2 + 1);
                return m < 0.4f ? 0 : m * 1.12f + (float)(2.5 * _s);
            }
            _tras = fab.CreatePathGeometry();
            using (var st = _tras.Open())
            {
                float t0 = _h - AltTras(0);
                st.BeginFigure(new V2(0, bottom), FigureBegin.Filled);
                st.AddLine(new V2(0, t0));
                var tp = new V2(0, t0);
                for (int x = step * 2; x < _w + step * 2; x += step * 2)
                {
                    int xx = Math.Min(x, _w - 1);
                    var pt = new V2(xx, _h - AltTras(xx));
                    st.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = tp, Point2 = (tp + pt) * 0.5f });
                    tp = pt;
                    if (xx == _w - 1) break;
                }
                st.AddLine(tp);
                st.AddLine(new V2(_w, tp.Y));
                st.AddLine(new V2(_w, bottom));
                st.EndFigure(FigureEnd.Closed);
                st.Close();
            }
        }

        public void SoltarGpu() { _geo?.Dispose(); _tras?.Dispose(); _crista?.Dispose(); _geo = _tras = _crista = null; _sujo = true; }

        int _chaveDe = -1;
        string _chave;

        public BitmapSource[] Imagens(out string chave)
        {
            // GPU integrada ou modo leve: o detalhe dos flocos fica em até 32 pontos por lado
            int res = Settings.Current.NeveResolucao;
            if (Motor.Perfil.Integrada) res = Math.Min(res, 32);
            _img = Flocos.Atual(res, out int de);
            if (de != _chaveDe) { _chaveDe = de; _chave = "neve/" + de; } // a chave só muda com o detalhe
            chave = _chave;
            return _img;
        }

        public void Desenhar(Lote lote, int camada)
        {
            float k = Config.Escala(Settings.Current.NeveTamanho), min = (float)_s;
            for (int i = 0; i < _f.Length; i++)
            {
                ref var f = ref _f[i];
                if (!f.Vivo || f.Cam != camada) continue;
                float t = Math.Max(f.Tam * k, min);
                lote.Ret(f.Img, f.X - t * 0.5f, f.Y - t * 0.5f, t, t);
            }
        }
    }

    // =========================================================== Chuva

    /// <summary>
    /// Chuva: riscos finos inclinados pelo vento (uma imagem só, o desenho todo girado uma vez). Na beira, cada gota
    /// espirra. Com a poça ligada, a água sobe aos poucos; a superfície é uma fileira de colunas presas por molas
    /// (onda 1D): cada gota afunda a coluna dela e a onda corre para os lados.
    ///
    /// Esvaziar: a água não some de uma vez. O nível desce suave (~1,1 s, acelera e freia), com o meio afundando um
    /// pouco antes das beiras, como se escoasse por trás da barra; as gotas continuam batendo e fazendo ondas na água
    /// que desce. Só quando a superfície passa inteira abaixo da beira o nível volta a zero e a poça recomeça.
    /// </summary>
    sealed class Chuva : IEfeito
    {
        struct Gota { public float X, Y, Len; public byte Img, Cam; public bool Vivo, Dentro; }
        struct Pingo { public float X, Y, Vx, Vy, Vida, Tam; public byte Cam; public bool Vivo; }

        const double Dreno = 1.1;
        Gota[] _g;
        Pingo[] _p;
        float[] _hgt, _vel, _tmp;
        ID2D1PathGeometry _geo, _linha;
        int _w, _h, _nc, _vivas, _livre, _n0, _n1, _vento = int.MinValue;
        double _s, _col, _spawnAcc, _nivel, _acc, _vx, _vy, _ang, _cos, _sin, _parado, _drenoT, _nivel0;
        bool _drenando, _sujo = true;
        Random _rnd;
        static BitmapSource[] _imagens;
        static readonly Color4[] CoresAgua = { new(120 / 255f, 190 / 255f, 240 / 255f, 125 / 255f), new(90 / 255f, 165 / 255f, 230 / 255f, 135 / 255f), new(60 / 255f, 135 / 255f, 215 / 255f, 150 / 255f) };
        static readonly float[] PosAgua = { 0, 0.4f, 1 };
        static readonly Color4 Crista = new(225 / 255f, 244 / 255f, 1f, 200 / 255f);

        public Recorte Foco { get; set; } = new();
        public double Queda => 0;
        public bool MonteSujo => _sujo;
        public int Quantos(int camada) => camada == 0 ? _n0 : _n1;

        public void Iniciar(int w, int h, double s, Random rnd)
        {
            _w = w; _h = h; _s = s; _rnd = rnd;
            _g = new Gota[Math.Clamp((int)(w / s * 2.2), 600, 8000)];
            _p = new Pingo[900];
            // a onda corre em colunas de ~2 px lógicos e é desenhada interpolada
            _col = 2 * s;
            _nc = Math.Max(8, (int)Math.Ceiling(w / _col) + 1);
            _hgt = new float[_nc]; _vel = new float[_nc]; _tmp = new float[_nc];
            if (_imagens == null) { var r = Riscos(); var p = Pingos(); _imagens = new[] { r[0], r[1], r[2], p[0], p[1], p[2], p[3] }; }
            Vento();
            int n = (int)(_g.Length * Math.Min(0.5, Config.Fator(Settings.Current.ChuvaQtd, 1.8) / 3.6 * 0.5));
            for (int i = 0; i < n; i++) Nova(rnd.NextDouble() * h);
        }

        /// <summary>A inclinação pelo vento (muda na hora, sem recomeçar).</summary>
        void Vento()
        {
            int v = Settings.Current.ChuvaVento;
            if (v == _vento) return;
            _vento = v;
            _ang = v * Math.PI / 180; _cos = Math.Cos(_ang); _sin = Math.Sin(_ang);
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
                    Len = (float)((10 + _rnd.NextDouble() * 10) * _s), Img = (byte)_rnd.Next(3), Vivo = true, Cam = Foco.Nova,
                };
                _vivas++;
                return;
            }
        }

        void Espirrar(float x, float y, int n, byte cam)
        {
            for (int k = 0; k < n; k++)
                for (int i = 0; i < _p.Length; i++)
                {
                    if (_p[i].Vivo) continue;
                    _p[i] = new Pingo
                    {
                        X = x, Y = y - (float)_s, Vx = (float)((_rnd.NextDouble() - 0.5) * 70 * _s), Vy = (float)(-(30 + _rnd.NextDouble() * 50) * _s),
                        Vida = (float)(0.25 + _rnd.NextDouble() * 0.25), Tam = (float)((1.4 + _rnd.NextDouble()) * _s), Cam = cam, Vivo = true,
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

        /// <summary>Quanto o escoamento já andou (0 a 1, acelerando e freando).</summary>
        double Escoado => _drenando ? Efeitos.Suave(_drenoT / Dreno) : 0;

        /// <summary>Altura da água em x (nível, o meio afundando no escoamento e as ondas), em pixels.</summary>
        double AlturaEm(double x)
        {
            double e = Escoado;
            double sag = _drenando ? 4 * e * (1 - e) * 0.35 * _nivel0 * Math.Sin(Math.PI * Math.Clamp(x / _w, 0, 1)) : 0;
            return _nivel - sag + Onda(x) * (1 - e);
        }

        /// <summary>A linha da água (ou a beira, sem poça), em pixels da janela.</summary>
        double Superficie(double x) => _h - (Settings.Current.ChuvaPoca ? Math.Max(0, AlturaEm(x)) : 0);

        public void Passo(double dt)
        {
            var c = Settings.Current;
            Vento();
            double v = 650 * _s * c.ChuvaVelocidade; // rápida, mas não violenta
            _vx = v * _sin; _vy = v * _cos;
            // ~44 gotas por segundo a cada 200 px lógicos, vezes a intensidade (50% = 1,8, a antiga "Forte")
            _spawnAcc += dt * _w / _s / 200.0 * 44 * Config.Fator(c.ChuvaQtd, 1.8);
            while (_spawnAcc >= 1) { _spawnAcc -= 1; Nova(-_rnd.NextDouble() * 30 * _s); }

            double max = c.ChuvaAltura * _s;
            float fx = (float)(_vx * dt), fy = (float)(_vy * dt);
            var foco = Foco;
            int n0 = 0, n1 = 0;
            for (int i = 0; i < _g.Length; i++)
            {
                ref var g = ref _g[i];
                if (!g.Vivo) continue;
                float vel = 0.85f + g.Img * 0.1f;
                g.X += fx * vel; g.Y += fy * vel;
                if (g.X < -60 * _s || g.X > _w + 60 * _s) { g.Vivo = false; _vivas--; continue; }
                double s = Superficie(Math.Clamp(g.X, 0, _w - 1));
                if (g.Y >= s)
                {
                    g.Vivo = false; _vivas--;
                    if (g.X < 0 || g.X >= _w) continue;
                    Espirrar(g.X, (float)s, 2 + _rnd.Next(3), g.Cam);
                    if (c.ChuvaPoca)
                    {
                        // a gota afunda a coluna (impulso); a água sobe um pouquinho (não enquanto escoa)
                        int col = Math.Clamp((int)(g.X / _col + 0.5), 0, _nc - 1);
                        _vel[col] = Math.Clamp(_vel[col] - (float)(55 * _s), (float)(-400 * _s), (float)(400 * _s));
                        if (!_drenando && _nivel < max) _nivel += 0.0015 * _s;
                        _parado = 0;
                    }
                    continue;
                }
                g.Cam = foco.Atravessa(g.X, g.Y, ref g.Dentro, g.Cam);
                if (g.Cam == 0) n0++; else n1++;
            }

            for (int i = 0; i < _p.Length; i++)
            {
                ref var p = ref _p[i];
                if (!p.Vivo) continue;
                p.Vida -= (float)dt;
                p.Vy += (float)(260 * _s * dt);
                p.X += p.Vx * (float)dt; p.Y += p.Vy * (float)dt;
                if (p.Vida <= 0 || p.Y > _h) { p.Vivo = false; continue; }
                if (p.Cam == 0) n0++; else n1++;
            }
            _n0 = n0; _n1 = n1;

            if (c.ChuvaPoca)
            {
                // ondas: passo fixo de 1/120 s
                _acc += dt;
                while (_acc >= 1 / 120.0) { _acc -= 1 / 120.0; Ondas(1 / 120.0); }
                if (_drenando)
                {
                    _drenoT += dt;
                    _nivel = _nivel0 * (1 - Escoado);
                    if (_drenoT >= Dreno)
                    {
                        // a superfície já passou toda abaixo da beira: zera e volta a encher
                        _nivel = 0; Array.Clear(_hgt); Array.Clear(_vel);
                        _drenando = false;
                    }
                    _sujo = true;
                }
                else if (_nivel >= max)
                {
                    // cheia: escoa para trás da barra e recomeça; ou fica cheia, só com as ondas
                    if (c.ChuvaEsvaziar) Resetar();
                    else _nivel = max;
                }
                _parado += dt;
                if (_nivel > 0.3 && _parado < 4) _sujo = true; // parada há alguns segundos: não precisa redesenhar
            }
            else if (_nivel > 0 || _drenando) { _nivel = 0; Array.Clear(_hgt); Array.Clear(_vel); _drenando = false; _sujo = true; }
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

        /// <summary>Esvazia com o escoamento suave (também o "Testar queda").</summary>
        public void Resetar()
        {
            if (_drenando) return;
            if (_nivel <= 0.5) { _nivel = 0; Array.Clear(_hgt); Array.Clear(_vel); _sujo = true; return; }
            _drenando = true; _drenoT = 0; _nivel0 = _nivel;
        }

        public bool TemMonte => Settings.Current.ChuvaPoca && (_nivel > 0.3 || _drenando || _geo != null);

        /// <summary>A poça como UMA forma: superfície ondulada, azul de vidro em degradê e um brilho na crista.</summary>
        public void DesenharMonte(Pintor p, bool refazer)
        {
            if (refazer || (_sujo && _geo == null)) Forma(p.Fabrica);
            if (_geo == null) return;
            float a = (float)Math.Max(4, Settings.Current.ChuvaAltura * _s);
            p.Preencher(_geo, Motor.Gradiente(2, _h - a, _h, CoresAgua, PosAgua));
            p.Contorno(_linha, Motor.Solido(Crista), (float)(1.3 * _s));
        }

        void Forma(ID2D1Factory1 fab)
        {
            _sujo = false;
            SoltarGpu();
            bool poca = Settings.Current.ChuvaPoca && (_nivel > 0.3 || _drenando);
            if (!poca) return;
            int step = Math.Max(2, (int)Math.Round(3 * _s));
            float bottom = _h + 6;
            _geo = fab.CreatePathGeometry();
            _linha = fab.CreatePathGeometry();
            using var sf = _geo.Open();
            using var sl = _linha.Open();
            sf.BeginFigure(new V2(-3, bottom), FigureBegin.Filled);
            bool primeiro = true;
            for (int x = -3; x <= _w + 3 + step; x += step)
            {
                int xx = Math.Min(x, _w + 3);
                var pt = new V2(xx, (float)(_h - Math.Clamp(AlturaEm(Math.Clamp(xx, 0, _w - 1)), -4 * _s, _h)));
                sf.AddLine(pt);
                if (primeiro) { sl.BeginFigure(pt, FigureBegin.Hollow); primeiro = false; }
                else sl.AddLine(pt);
                if (xx >= _w + 3) break;
            }
            sf.AddLine(new V2(_w + 3, bottom));
            sf.EndFigure(FigureEnd.Closed);
            sf.Close();
            sl.EndFigure(FigureEnd.Open);
            sl.Close();
        }

        public void SoltarGpu() { _geo?.Dispose(); _linha?.Dispose(); _geo = _linha = null; }

        public BitmapSource[] Imagens(out string chave) { chave = "chuva"; return _imagens; }

        public void Desenhar(Lote lote, int camada)
        {
            // as gotas: todas com a mesma inclinação (o vento), em pé no próprio eixo e giradas na placa de vídeo
            float k = Config.Escala(Settings.Current.ChuvaEspessura), min = (float)_s;
            float w = Math.Max((float)(1.2 * _s) * k, min), meio = w * 0.5f;
            float alonga = 1 + (k - 1) * 0.35f; // o comprimento acompanha de leve
            var m = Lote.Matriz(1, -_vento, 0, 0); // o giro é o mesmo para todas: só a posição muda
            for (int i = 0; i < _g.Length; i++)
            {
                ref var g = ref _g[i];
                if (!g.Vivo || g.Cam != camada) continue;
                m.M31 = g.X; m.M32 = g.Y;
                lote.Tr(g.Img, -meio, -g.Len * alonga, meio, 0, m);
            }
            for (int i = 0; i < _p.Length; i++)
            {
                ref var p = ref _p[i];
                if (!p.Vivo || p.Cam != camada) continue;
                int t = Math.Clamp((int)(p.Vida * 10), 0, 3);
                float tam = Math.Max(p.Tam * k, min);
                lote.Ret(3 + t, p.X - tam * 0.5f, p.Y - tam * 0.5f, tam, tam);
            }
        }
    }
}
