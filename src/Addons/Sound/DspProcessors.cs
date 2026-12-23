using System;
using System.Threading;

namespace Utilo.Addons.Sound
{
    // Tudo aqui roda dentro das linhas de áudio: sem alocar, sem travas, sem disco e sem tocar na interface.

    public static class Db
    {
        public static float Linear(double db) => (float)Math.Pow(10, db / 20);
        public static float De(float linear) => linear <= 1e-5f ? -100f : 20f * MathF.Log10(linear);
    }

    public enum Situacao { Parado, Ativo, SemFonte, Desconectado, Aguardando, Repetido, Erro }

    /// <summary>
    /// Ponte sem travas entre o áudio e a tela: o áudio guarda o maior valor desde a última leitura e a tela lê e zera.
    /// Uma corrida entre os dois perde no máximo um bloco do medidor (nunca áudio).
    /// </summary>
    public sealed class Medidor
    {
        volatile float _picoE, _picoD, _rms, _gate, _comp, _ruido, _limite;
        volatile int _situacao;
        volatile string _detalhe;

        public Situacao Situacao => (Situacao)_situacao;
        public string Detalhe => _detalhe;

        internal void Nivel(float e, float d, float rms)
        {
            if (e > _picoE) _picoE = e;
            if (d > _picoD) _picoD = d;
            if (rms > _rms) _rms = rms;
        }

        /// <summary>Quanto o efeito está agindo agora, de 0 a 1.</summary>
        internal void Efeitos(float gate, float comp, float ruido) { _gate = gate; _comp = comp; _ruido = ruido; }
        internal void Limite(float reducao) { if (reducao > _limite) _limite = reducao; }
        internal void Mudar(Situacao s, string detalhe = null) { _detalhe = detalhe; _situacao = (int)s; }

        /// <summary>Do arquivo tocando, em segundos.</summary>
        public float Posicao { get => _posicao; internal set => _posicao = value; }
        public float Duracao { get => _duracao; internal set => _duracao = value; }
        volatile float _posicao, _duracao;

        /// <summary>Pede para o arquivo que está tocando ir a este ponto (segundos). Quem decodifica pega o pedido.</summary>
        internal void IrPara(float segundos) { _posicao = segundos; Interlocked.Exchange(ref _pulo, segundos); }
        /// <summary>O pedido de ir a um ponto, uma vez só (negativo: nenhum).</summary>
        internal float PegarPulo() => _pulo < 0 ? -1 : Interlocked.Exchange(ref _pulo, -1);
        internal bool TemPulo => _pulo >= 0;
        volatile float _pulo = -1;

        /// <summary>Taxa em que o aparelho do cartão está aberto agora (0: fechado).</summary>
        public int Taxa { get => _taxa; internal set => _taxa = value; }
        volatile int _taxa;

        internal void Zerar() { _picoE = _picoD = _rms = _gate = _comp = _ruido = _limite = 0; }

        // o que o aparelho está tocando de verdade, venha do Utilo ou de qualquer programa (só cartões de saída, só com a
        // tela aberta): escrito pelo MedidorFisico, separado do pico do motor para um não apagar o outro
        volatile float _fisicoE, _fisicoD;
        internal void Fisico(float e, float d) { _fisicoE = e; _fisicoD = d; }

        public Leitura Ler()
        {
            float fe = _fisicoE, fd = _fisicoD;
            var l = new Leitura { PicoE = Math.Max(_picoE, fe), PicoD = Math.Max(_picoD, fd), Rms = _rms, Gate = _gate, Comp = _comp, Ruido = _ruido, Limite = _limite, Fisico = Math.Max(fe, fd) };
            _picoE = 0; _picoD = 0; _rms = 0; _limite = 0;
            return l;
        }
    }

    public struct Leitura { public float PicoE, PicoD, Rms, Gate, Comp, Ruido, Limite, Fisico; }

    /// <summary>Ganho que vai ao valor novo aos poucos (~10 ms), sem estalo ao girar o dial ou apertar Mudo.</summary>
    public struct GanhoSuave
    {
        float _atual;
        bool _iniciado;

        /// <summary>Aplica em um bloco intercalado, andando em linha reta do valor atual até o alvo.</summary>
        public void Aplicar(float[] b, int quadros, int canais, float alvo, int taxa)
        {
            if (!_iniciado) { _atual = alvo; _iniciado = true; }
            int n = quadros * canais;
            if (Math.Abs(_atual - alvo) < 1e-6f)
            {
                _atual = alvo;
                if (alvo == 1f) return;
                for (int i = 0; i < n; i++) b[i] *= alvo;
                return;
            }
            int rampa = Math.Min(quadros, Math.Max(1, taxa / 100));
            float passo = (alvo - _atual) / rampa, g = _atual;
            int k = 0;
            for (int q = 0; q < quadros; q++)
            {
                if (q < rampa) g += passo; else g = alvo;
                for (int c = 0; c < canais; c++) b[k++] *= g;
            }
            _atual = alvo;
        }
    }

    /// <summary>Filtro de segunda ordem (RBJ), um por banda e por canal.</summary>
    struct Biquad
    {
        float _b0, _b1, _b2, _a1, _a2, _z1, _z2;

        public void Zerar() { _z1 = _z2 = 0; }

        public float Passar(float x)
        {
            float y = _b0 * x + _z1;
            _z1 = _b1 * x - _a1 * y + _z2;
            _z2 = _b2 * x - _a2 * y;
            // números minúsculos demais deixam o processador lento
            if (MathF.Abs(_z1) < 1e-20f) _z1 = 0;
            if (MathF.Abs(_z2) < 1e-20f) _z2 = 0;
            return y;
        }

        void Guardar(double b0, double b1, double b2, double a0, double a1, double a2)
        {
            _b0 = (float)(b0 / a0); _b1 = (float)(b1 / a0); _b2 = (float)(b2 / a0);
            _a1 = (float)(a1 / a0); _a2 = (float)(a2 / a0);
        }

        public void Graves(double f, double db, int taxa) => Prateleira(f, db, taxa, false);
        public void Agudos(double f, double db, int taxa) => Prateleira(f, db, taxa, true);

        void Prateleira(double f, double db, int taxa, bool alta)
        {
            f = Math.Min(f, taxa * 0.45);
            double a = Math.Pow(10, db / 40), w = 2 * Math.PI * f / taxa, cos = Math.Cos(w), sin = Math.Sin(w);
            double alfa = sin / 2 * Math.Sqrt(2), r = 2 * Math.Sqrt(a) * alfa;
            double s = alta ? -1 : 1;
            Guardar(a * ((a + 1) - s * (a - 1) * cos + r),
                    s * 2 * a * ((a - 1) - s * (a + 1) * cos),
                    a * ((a + 1) - s * (a - 1) * cos - r),
                    (a + 1) + s * (a - 1) * cos + r,
                    -s * 2 * ((a - 1) + s * (a + 1) * cos),
                    (a + 1) + s * (a - 1) * cos - r);
        }

        public void Sino(double f, double q, double db, int taxa)
        {
            f = Math.Min(f, taxa * 0.45);
            double a = Math.Pow(10, db / 40), w = 2 * Math.PI * f / taxa, cos = Math.Cos(w), alfa = Math.Sin(w) / (2 * q);
            Guardar(1 + alfa * a, -2 * cos, 1 - alfa * a, 1 + alfa / a, -2 * cos, 1 - alfa / a);
        }
    }

    /// <summary>Equalizador de 3 bandas: Graves (110 Hz), Médios (1 kHz) e Agudos (7 kHz).</summary>
    public sealed class Eq3
    {
        readonly int _canais, _taxa;
        readonly Biquad[] _g, _m, _a;
        double _dg = double.NaN, _dm = double.NaN, _da = double.NaN;

        public Eq3(int canais, int taxa) { _canais = canais; _taxa = taxa; _g = new Biquad[canais]; _m = new Biquad[canais]; _a = new Biquad[canais]; }

        public void Processar(float[] b, int quadros, double graves, double medios, double agudos)
        {
            if (graves != _dg) { _dg = graves; for (int c = 0; c < _canais; c++) _g[c].Graves(110, graves, _taxa); }
            if (medios != _dm) { _dm = medios; for (int c = 0; c < _canais; c++) _m[c].Sino(1000, 0.8, medios, _taxa); }
            if (agudos != _da) { _da = agudos; for (int c = 0; c < _canais; c++) _a[c].Agudos(7000, agudos, _taxa); }
            Banda(_g, b, quadros, graves);
            Banda(_m, b, quadros, medios);
            Banda(_a, b, quadros, agudos);
        }

        void Banda(Biquad[] f, float[] b, int quadros, double db)
        {
            if (db == 0) { for (int c = 0; c < _canais; c++) f[c].Zerar(); return; }
            for (int c = 0; c < _canais; c++)
                for (int i = c, n = quadros * _canais; i < n; i += _canais) b[i] = f[c].Passar(b[i]);
        }
    }

    /// <summary>
    /// Noise Gate: fecha o microfone quando o som fica abaixo do limiar. Abre em ~2 ms, espera 120 ms antes de fechar e
    /// fecha em ~100 ms; precisa subir 4 dB acima do ponto de fechar para reabrir (não fica picotando).
    /// </summary>
    public sealed class NoiseGate
    {
        readonly float _abre, _fecha, _solta;
        readonly int _espera;
        float _env, _ganho = 1;
        int _resta;
        bool _aberto = true;

        public NoiseGate(int taxa)
        {
            _abre = Coef(0.002f, taxa); _fecha = Coef(0.1f, taxa); _solta = Coef(0.03f, taxa);
            _espera = (int)(taxa * 0.12f);
        }

        internal static float Coef(float segundos, int taxa) => 1 - MathF.Exp(-1f / (segundos * taxa));

        /// <summary>Limiar em dB para a posição do dial (0: desligado; 1 a 10: de -65 a -20 dB).</summary>
        public static double Limiar(double v) => -70 + v * 5;

        /// <summary>Devolve quanto está fechado (0 a 1).</summary>
        public float Processar(float[] b, int quadros, double valor)
        {
            if (valor <= 0) { _ganho = 1; _aberto = true; return 0; }
            float abrir = Db.Linear(Limiar(valor)), fechar = abrir * 0.63f;
            float menor = 1;
            for (int i = 0, n = quadros * 2; i < n; i += 2)
            {
                float x = MathF.Max(MathF.Abs(b[i]), MathF.Abs(b[i + 1]));
                _env = x > _env ? x : _env + (x - _env) * _solta;
                if (_env >= abrir) { _aberto = true; _resta = _espera; }
                else if (_env < fechar && _aberto && --_resta <= 0) _aberto = false;
                _ganho += ((_aberto ? 1f : 0f) - _ganho) * (_aberto ? _abre : _fecha);
                b[i] *= _ganho; b[i + 1] *= _ganho;
                if (_ganho < menor) menor = _ganho;
            }
            return 1 - menor;
        }
    }

    /// <summary>
    /// Compressor de um botão só: girar baixa o limiar, aumenta a proporção (1:1 a 8:1) e compensa parte do volume, para
    /// a voz baixa aparecer sem a alta estourar.
    /// </summary>
    public sealed class Compressor
    {
        readonly float _ataque, _solta;
        float _env, _reducao;

        public Compressor(int taxa) { _ataque = NoiseGate.Coef(0.005f, taxa); _solta = NoiseGate.Coef(0.14f, taxa); }

        public static double Proporcao(double v) => 1 + v * 0.7;
        public static double Limiar(double v) => -12 - v * 1.6;

        /// <summary>Devolve a redução agora, de 0 a 1 (1: 18 dB ou mais).</summary>
        public float Processar(float[] b, int quadros, double valor)
        {
            if (valor <= 0) { _env = 0; _reducao = 0; return 0; }
            float limiar = (float)Limiar(valor), inclina = 1f - 1f / (float)Proporcao(valor);
            float compensa = -limiar * inclina * 0.4f;
            float maior = 0, ganho = 1;
            for (int i = 0, n = quadros * 2; i < n; i += 2)
            {
                float x = MathF.Max(MathF.Abs(b[i]), MathF.Abs(b[i + 1]));
                _env += (x - _env) * (x > _env ? _ataque : _solta);
                // o logaritmo é caro: refaz a cada 8 amostras (0,17 ms), muito abaixo do tempo de ataque
                if ((i & 15) == 0)
                {
                    float acima = Db.De(_env) - limiar;
                    // joelho suave de 6 dB
                    float red = acima <= -3 ? 0 : acima >= 3 ? acima * inclina : (acima + 3) * (acima + 3) / 12f * inclina;
                    _reducao = red;
                    if (red > maior) maior = red;
                    ganho = MathF.Pow(10, (compensa - red) / 20f);
                }
                b[i] *= ganho; b[i + 1] *= ganho;
            }
            return MathF.Min(1, maior / 18f);
        }
    }

    /// <summary>
    /// Limitador da saída: olha 1,5 ms à frente e abaixa o conjunto antes do pico passar de -0,5 dB. Sem pico, não mexe
    /// em nada (só atrasa 1,5 ms). Todos os canais recebem o mesmo ganho, para a imagem estéreo não balançar.
    /// </summary>
    public sealed class Limitador
    {
        /// <summary>−0,5 dB: o teto de quem não passa pelo ajuste de um cartão de saída.</summary>
        public const float TetoPadrao = 0.944f;
        readonly int _canais, _atraso;
        readonly float[] _linha;       // áudio atrasado
        readonly float[] _pedido;      // ganho pedido por cada quadro ainda dentro da janela
        readonly float _solta;
        int _pos;
        float _env = 1, _suave = 1;

        public Limitador(int canais, int taxa)
        {
            _canais = canais;
            _atraso = Math.Max(16, taxa * 15 / 10000);
            _linha = new float[_atraso * canais];
            _pedido = new float[_atraso];
            Array.Fill(_pedido, 1f);
            _solta = NoiseGate.Coef(0.08f, taxa);
        }

        public int Atraso => _atraso;

        /// <summary>
        /// Devolve a maior redução do bloco, de 0 a 1. Com o teto acima de 1 (0 dB), o som passa inteiro até ele: o Windows mistura em
        /// ponto flutuante e segura o que sobra na saída do aparelho.
        /// </summary>
        public float Processar(float[] b, int quadros, float teto = TetoPadrao)
        {
            if (!(teto > 0) || !float.IsFinite(teto)) teto = TetoPadrao;
            float maior = 0, passo = 6f / _atraso, cerca = MathF.Max(0.999f, teto);
            for (int q = 0; q < quadros; q++)
            {
                int k = q * _canais;
                float pico = 0;
                for (int c = 0; c < _canais; c++)
                {
                    float v = b[k + c];
                    if (!float.IsFinite(v)) { v = 0; b[k + c] = 0; }
                    float x = MathF.Abs(v);
                    if (x > pico) pico = x;
                }
                float pede = pico > teto ? teto / pico : 1f;
                float saindo = _pedido[_pos];
                _pedido[_pos] = pede;
                // menor ganho pedido na janela: só procura de novo quando o que mandava saiu dela
                if (pede <= _env) _env = pede;
                else if (saindo <= _env + 1e-6f && _env < 1f)
                {
                    float min = 1;
                    for (int i = 0; i < _atraso; i++) if (_pedido[i] < min) min = _pedido[i];
                    _env = min;
                }
                if (_env < _suave) _suave += (_env - _suave) * passo;
                else _suave += (_env - _suave) * _solta;
                int l = _pos * _canais;
                for (int c = 0; c < _canais; c++)
                {
                    float v = _linha[l + c] * _suave;
                    _linha[l + c] = b[k + c];
                    b[k + c] = v > cerca ? cerca : v < -cerca ? -cerca : v;
                }
                if (++_pos == _atraso) _pos = 0;
                if (1 - _suave > maior) maior = 1 - _suave;
            }
            return maior < 0.004f ? 0 : maior;
        }
    }

    /// <summary>Soma os níveis de um bloco (os dois primeiros canais) e manda para o medidor.</summary>
    static class Niveis
    {
        public static void Medir(float[] b, int quadros, int canais, Medidor m)
        {
            float e = 0, d = 0; double soma = 0;
            for (int i = 0, n = quadros * canais; i < n; i += canais)
            {
                float a = MathF.Abs(b[i]), z = canais > 1 ? MathF.Abs(b[i + 1]) : a;
                if (a > e) e = a;
                if (z > d) d = z;
                soma += (a * a + z * z) * 0.5;
            }
            if (quadros > 0) m.Nivel(e, d, (float)Math.Sqrt(soma / quadros));
        }
    }
}
