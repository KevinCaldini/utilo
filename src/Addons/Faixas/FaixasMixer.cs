using System;
using SoundTouch;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// O caminho do som: soma as faixas (com cortes, atrasos e volumes), muda tom e velocidade e limita os picos. A música que toca e o
    /// arquivo exportado saem daqui, então são iguais. Depois de criado, não reserva memória nem espera por nada.
    /// </summary>
    sealed unsafe class Mistura
    {
        const int Bloco = 512, Emenda = 240 /* 5 ms */, Beira = 96 /* 2 ms */;
        readonly float[] _a = new float[Bloco * 2], _b = new float[Bloco * 2], _c = new float[Bloco * 2], _d = new float[Bloco * 2];
        readonly SoundTouchProcessor _st = new() { SampleRate = Som.Taxa, Channels = 2 };
        readonly Limitador _lim = new();
        Plano _p;
        volatile Plano _novo;
        long _pos, _cauda = -1;
        int _emenda, _pular, _sobra;
        bool _usaSt, _fechou;

        public Mistura(Plano p, long pos)
        {
            _p = _novo = p;
            // aquece os buffers do SoundTouch aqui, e não no meio da música
            _st.Tempo = 1.5; _st.PitchSemiTones = 6;
            for (int i = 0; i < 40; i++) { _st.PutSamples(_a, Bloco); while (_st.ReceiveSamples(_b, Bloco) > 0) { } }
            Ir(pos);
        }

        /// <summary>O que tocar mudou (qualquer linha pode chamar). Entra no próximo bloco, sem estalo.</summary>
        public Plano Plano { set => _novo = value; }

        public void Ir(long pos)
        {
            _p = _novo;
            _pos = Math.Clamp(pos, 0, _p.Total);
            _cauda = -1; _emenda = 0; _fechou = _deuVolta = false; _antes = null; _sobra = Limitador.Atraso; _pular = Limitador.Atraso;
            _lim.Zerar();
            _usaSt = !_p.Original;
            Ajustar(true);
        }

        void Ajustar(bool limpar)
        {
            if (limpar) _st.Clear();
            if (_p.Original) return;
            if (_st.Tempo != _p.Velocidade) _st.Tempo = _p.Velocidade;
            _st.PitchSemiTones = _p.Tom;
        }

        /// <summary>Em que ponto da linha do tempo está o próximo quadro que vai sair.</summary>
        public long Ponto
        {
            get
            {
                long q = NaFonte(_pos) - (long)((Limitador.Atraso - _pular) * (_usaSt ? _p.Velocidade : 1));
                // logo depois de voltar ao A, o que ainda vai sair é o fim do trecho
                if (_p.Repete && q < _p.A && _pos >= _p.A && _pos < _p.B && _deuVolta) q += _p.B - _p.A;
                return Math.Clamp(q, 0, _p.Total);
            }
        }
        bool _deuVolta;
        long NaFonte(long pos) => _usaSt ? pos - _st.UnprocessedSampleCount - (long)(_st.AvailableSamples * _p.Velocidade) : pos;
        public double Ritmo => _usaSt ? _p.Velocidade : 1;

        /// <summary>Preenche até "quadros" de "saida" (estéreo intercalado). Menos que o pedido: acabou a música.</summary>
        public int Gerar(float[] saida, int inicio, int quadros)
        {
            int feito = 0;
            while (feito < quadros)
            {
                int k = Math.Min(Bloco, quadros - feito + _pular), n = Fonte(_a, k);
                if (n == 0)
                {
                    // acabou: ainda há 5 ms dentro do limitador
                    if ((n = Math.Min(k, _sobra)) == 0) break;
                    _sobra -= n;
                    Array.Clear(_a, 0, n * 2);
                }
                _lim.Processar(_a, n);
                int fora = Math.Min(_pular, n);
                _pular -= fora; n -= fora;
                Array.Copy(_a, fora * 2, saida, (inicio + feito) * 2, n * 2);
                feito += n;
            }
            return feito;
        }

        /// <summary>Um bloco antes do limitador; cuida da passagem entre o som intocado e o que passa pelo SoundTouch.</summary>
        int Fonte(float[] d, int n)
        {
            var novo = _novo;
            if (novo == _p || novo.Original != _usaSt)
            {
                if (novo != _p && _usaSt) { Trocar(novo); Ajustar(false); }
                return _usaSt ? DoSt(d, n) : Direto(d, n);
            }
            // liga ou desliga o SoundTouch: 5 ms do jeito velho somem enquanto 5 ms do novo aparecem
            n = Math.Min(n, Emenda);
            long ponto = Math.Clamp(NaFonte(_pos), 0, _p.Total);
            int velhos = _usaSt ? DoSt(_c, n) : Direto(_c, n);
            Array.Clear(_c, velhos * 2, (n - velhos) * 2);
            _p = novo; _pos = ponto; _cauda = -1; _emenda = 0; _fechou = false;
            _usaSt = !novo.Original;
            Ajustar(true);
            int novos = _usaSt ? DoSt(d, n) : Direto(d, n);
            Array.Clear(d, novos * 2, (n - novos) * 2);
            Cruzar(_c, d, 0, n, n);
            return Math.Max(velhos, novos);
        }

        int DoSt(float[] d, int n)
        {
            while (_st.AvailableSamples < n && !_fechou)
            {
                int k = Direto(_b, Bloco);
                if (k == 0) { _st.Flush(); _fechou = true; break; }
                _st.PutSamples(_b, k);
            }
            return _st.ReceiveSamples(d.AsSpan(0, n * 2), n);
        }

        Plano _antes;
        void Trocar(Plano novo) { _antes ??= _p; _p = novo; }

        /// <summary>As faixas somadas a partir de _pos, com a volta do trecho repetido. Uma mudança de plano cruza o som velho com o novo no bloco.</summary>
        int Direto(float[] d, int n)
        {
            if (_novo != _p) Trocar(_novo);
            int feito = 0;
            while (feito < n)
            {
                long ate = _p.Repete && _pos < _p.B ? Math.Min(_p.B, _p.Total) : _p.Total;
                int k = (int)Math.Min(Math.Min(n - feito, Bloco), ate - _pos);
                if (k <= 0) break;
                if (_emenda > 0) k = Math.Min(k, _emenda);
                Somar(_p, _pos, d, feito, k);
                if (_antes != null)
                {
                    Somar(_antes, _pos, _d, 0, k);
                    for (int i = 0; i < k; i++) { float f = (i + 1f) / k; int j = (feito + i) * 2; d[j] = _d[i * 2] * (1 - f) + d[j] * f; d[j + 1] = _d[i * 2 + 1] * (1 - f) + d[j + 1] * f; }
                    _antes = null;
                }
                if (_emenda > 0)
                {
                    // o que viria depois do B some enquanto o A aparece
                    Somar(_p, _cauda, _d, 0, k);
                    for (int i = 0; i < k; i++) { float f = 1 - (_emenda - i) / (float)Emenda; int j = (feito + i) * 2; d[j] = d[j] * f + _d[i * 2] * (1 - f); d[j + 1] = d[j + 1] * f + _d[i * 2 + 1] * (1 - f); }
                    _emenda -= k; _cauda += k;
                }
                _pos += k; feito += k;
                if (_p.Repete && _pos == ate && ate <= _p.B) { _cauda = _pos; _pos = _p.A; _emenda = Emenda; _deuVolta = true; }
            }
            return feito;
        }

        static void Cruzar(float[] velho, float[] novo, int de, int n, int total)
        {
            for (int i = 0; i < n; i++) { float f = (de + i + 1f) / (total + 1); novo[i * 2] = velho[i * 2] * (1 - f) + novo[i * 2] * f; novo[i * 2 + 1] = velho[i * 2 + 1] * (1 - f) + novo[i * 2 + 1] * f; }
        }

        static void Somar(Plano p, long pos, float[] d, int em, int n)
        {
            Array.Clear(d, em * 2, n * 2);
            foreach (ref readonly var t in p.Partes.AsSpan())
            {
                if (t.Ganho == 0) continue;
                long a = Math.Max(pos, t.De), b = Math.Min(pos + n, t.Ate);
                if (a >= b) continue;
                short* s = t.Som.Dados + (a - t.Inicio) * 2;
                float g = t.Ganho * Gravada.Escala;
                int j = (em + (int)(a - pos)) * 2, m = (int)(b - a);
                bool beira = t.CortouIni && a < t.De + Beira || t.CortouFim && b > t.Ate - Beira;
                if (!beira) { for (int i = 0; i < m * 2; i++) d[j + i] += s[i] * g; continue; }
                for (int i = 0; i < m; i++)
                {
                    // corte no meio de uma onda dá um estalo: 2 ms de subida ou descida bastam
                    float f = 1;
                    if (t.CortouIni) f = Math.Min(f, (a + i - t.De) / (float)Beira);
                    if (t.CortouFim) f = Math.Min(f, (t.Ate - 1 - a - i) / (float)Beira);
                    d[j + i * 2] += s[i * 2] * g * f; d[j + i * 2 + 1] += s[i * 2 + 1] * g * f;
                }
            }
        }
    }

    /// <summary>
    /// Segura os picos da soma um pouco abaixo do máximo: olha 5 ms à frente e abaixa o volume antes de o pico chegar, devolvendo devagar.
    /// Abaixo do teto, o som passa sem mudança nenhuma.
    /// </summary>
    sealed class Limitador
    {
        public const int Atraso = 240;
        public const float Teto = 0.985f;
        readonly float[] _fila = new float[Atraso * 2], _alvo = new float[Atraso];
        int _i; float _g = 1, _suave = 1;
        static readonly float Volta = 1 - MathF.Exp(-1f / (0.12f * Som.Taxa));
        // o menor ganho pedido nos próximos 5 ms: fila de mínimos
        readonly int[] _q = new int[Atraso + 2]; readonly float[] _v = new float[Atraso + 2]; int _qi, _qf; int _n;
        double _soma;

        public void Zerar() { Array.Clear(_fila); Array.Fill(_alvo, 1f); _i = 0; _g = _suave = 1; _qi = _qf = 0; _n = 0; _soma = Atraso; }
        public Limitador() => Zerar();

        public void Processar(float[] b, int quadros)
        {
            int cap = _q.Length;
            for (int k = 0; k < quadros; k++)
            {
                float e = b[k * 2], d = b[k * 2 + 1], pico = MathF.Max(MathF.Abs(e), MathF.Abs(d)), quer = pico > Teto ? Teto / pico : 1;
                while (_qi != _qf && _v[(_qf + cap - 1) % cap] >= quer) _qf = (_qf + cap - 1) % cap;
                if (_qi != _qf && _n - _q[_qi] > Atraso) _qi = (_qi + 1) % cap;
                _q[_qf] = _n; _v[_qf] = quer; _qf = (_qf + 1) % cap; _n++;
                float min = _v[_qi];
                _g = min < _g ? min : _g + (min - _g) * Volta;
                // a média dos últimos 5 ms transforma o degrau em rampa, que chega ao fundo junto com o pico
                _soma += _g - _alvo[_i]; _alvo[_i] = _g;
                _suave = (float)Math.Min(1, _soma / Atraso);
                float ve = _fila[_i * 2], vd = _fila[_i * 2 + 1];
                _fila[_i * 2] = e; _fila[_i * 2 + 1] = d;
                if (++_i == Atraso) _i = 0;
                if (_suave > 0.99999f) { b[k * 2] = ve; b[k * 2 + 1] = vd; }
                else { b[k * 2] = ve * _suave; b[k * 2 + 1] = vd * _suave; }
            }
        }
    }
}
