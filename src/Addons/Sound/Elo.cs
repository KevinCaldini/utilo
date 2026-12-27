using System;
using System.Collections.Concurrent;
using System.Threading;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Ligação de uma fonte com um destino: fila circular sem travas (um lado só escreve, o outro só lê) com conversão de
    /// taxa na leitura. Cada aparelho tem o próprio relógio, então 48000 Hz de um nunca são os 48000 Hz do outro: a leitura
    /// anda um tiquinho mais rápido ou mais devagar (no máximo 0,4%) para a fila ficar sempre do mesmo tamanho, sem falhas
    /// nem atraso crescendo com as horas.
    /// </summary>
    public sealed class Elo
    {
        const int Quadros = 1 << 15, Mascara = Quadros - 1;
        readonly float[] _b = new float[Quadros * 2];
        long _escrito, _lido;                 // em quadros, só crescem
        volatile int _pacote;                 // maior bloco que a fonte escreve
        volatile bool _fechar;

        // só de quem lê
        readonly Nucleo _n;
        readonly int _origem, _destino;
        readonly double _passo;
        double _frac, _media, _extra;           // _extra: folga em segundos além do bloco de cada lado
        bool _tocando, _entrada, _secou;
        long _silencio;                       // quadros de saída em silêncio desde que a fila secou

        /// <param name="folga">Segundos de sobra na fila: pouco para ouvir ao vivo, bastante para gravar sem falha.</param>
        public Elo(int taxaOrigem, int taxaDestino, int ordem, double folga = 0.007)
        {
            _origem = taxaOrigem; _destino = taxaDestino; Ordem = ordem; _extra = folga;
            _passo = (double)taxaOrigem / taxaDestino;
            _n = Nucleo.Para(taxaOrigem, taxaDestino);
            _lido = _escrito = _n.Metade;     // sobra espaço atrás para o filtro
        }

        /// <summary>Posição da fonte na lista do destino (qual canal ela ocupa no modo Composite).</summary>
        public int Ordem { get; }
        /// <summary>Já se calou depois de <see cref="Fechar"/>: pode sair da lista do destino.</summary>
        public bool Morto { get; private set; }

        /// <summary>Pede para o som sumir suavemente em vez de cortar no meio.</summary>
        public void Fechar() => _fechar = true;
        public bool Fechando => _fechar;

        // ---------------- lado da fonte ----------------

        public void Escrever(float[] b, int quadros)
        {
            if (_fechar) return;
            if (quadros > _pacote) _pacote = quadros;
            long w = _escrito;
            int livre = Quadros - (int)(w - Volatile.Read(ref _lido)) - _n.Metade - 1;
            if (quadros > livre) return;      // ninguém está lendo: descarta (o destino recomeça alinhado)
            int p = (int)(w & Mascara), n = Math.Min(quadros, Quadros - p);
            Array.Copy(b, 0, _b, p * 2, n * 2);
            if (n < quadros) Array.Copy(b, n * 2, _b, 0, (quadros - n) * 2);
            Volatile.Write(ref _escrito, w + quadros);
        }

        // ---------------- lado do destino ----------------

        /// <summary>Preenche "saida" (estéreo) com o próximo bloco. Falso: silêncio, nada foi escrito.</summary>
        public bool Ler(float[] saida, int quadros)
        {
            if (Morto) return false;
            long w = Volatile.Read(ref _escrito);
            double tem = w - _lido - _frac;
            // o bastante para um pacote da fonte atrasar enquanto o destino pede o próximo bloco
            double pacote = _pacote, bloco = quadros * _passo;
            double alvo = pacote + bloco + _n.Metade + _origem * _extra;

            if (!_tocando)
            {
                if (_fechar) { Morto = true; return false; }
                _silencio += quadros;
                if (pacote == 0 || tem < alvo) return false;
                // faltou som por menos de 1/4 de segundo: foi atraso, não pausa; guarda um pouco mais daqui em diante
                if (_secou && _silencio < _destino / 4) _extra = Math.Max(_extra, Math.Min(0.045, _extra + 0.004));
                _secou = false;
                _tocando = _entrada = true;
                Pular(w, alvo); tem = w - _lido - _frac;
                _media = tem;
            }
            else if (tem > alvo + _origem * 0.08)
            {
                // o destino ficou parado e a fila encheu: volta ao tamanho certo em vez de tocar atrasado para sempre
                Pular(w, alvo); tem = w - _lido - _frac; _media = tem; _entrada = true;
            }

            _media += (tem - _media) * Math.Min(1, (double)quadros / _destino);
            double erro = (_media - (alvo - pacote * 0.5)) / _origem;
            double passo = _passo * (1 + Math.Clamp(erro * 0.2, -0.004, 0.004));

            int da = quadros;
            bool seca = tem - _n.Metade - 1 < quadros * passo;
            if (seca) da = Math.Clamp((int)((tem - _n.Metade - 1) / passo), 0, quadros);

            _n.Converter(_b, Mascara, _lido, _frac, passo, saida, da);
            double anda = _frac + da * passo;
            long inteiro = (long)anda;
            _frac = anda - inteiro;
            Volatile.Write(ref _lido, _lido + inteiro);

            if (_entrada) { _entrada = false; Rampa(saida, Math.Min(da, _destino / 200), true); }
            if (seca || _fechar)
            {
                Rampa(saida, da, false);
                Array.Clear(saida, da * 2, (quadros - da) * 2);
                if (_fechar) { Morto = true; return true; }
                _tocando = false; _secou = true; _silencio = 0; _frac = 0;
                Volatile.Write(ref _lido, w);
            }
            return true;
        }

        void Pular(long w, double alvo)
        {
            long r = w - (long)alvo;
            if (r > _lido) { _frac = 0; Volatile.Write(ref _lido, r); }
        }

        static void Rampa(float[] b, int n, bool sobe)
        {
            for (int i = 0; i < n; i++)
            {
                float g = (i + 1f) / (n + 1);
                if (!sobe) g = 1 - g;
                b[i * 2] *= g; b[i * 2 + 1] *= g;
            }
        }

        /// <summary>
        /// Filtro de interpolação (seno cardinal com janela de Kaiser) pronto em tabela: 256 posições entre duas amostras.
        /// Um por par de taxas, dividido por todas as ligações.
        /// </summary>
        sealed class Nucleo
        {
            const int Fases = 256;
            static readonly ConcurrentDictionary<(int, int), Nucleo> _prontos = new();
            readonly float[] _t;
            readonly int _pontos;
            public int Metade => _pontos / 2;

            public static Nucleo Para(int origem, int destino)
            {
                // quem sobe a taxa usa sempre o mesmo filtro
                var k = origem <= destino ? (1, 1) : (origem, destino);
                return _prontos.GetOrAdd(k, static c => new Nucleo(Math.Min(1.0, (double)c.Item2 / c.Item1)));
            }

            Nucleo(double razao)
            {
                _pontos = Math.Min(128, (int)Math.Ceiling(32 / razao / 4) * 4);
                double corte = 0.93 * razao, beta = 7.5, i0 = Bessel(beta);
                _t = new float[(Fases + 1) * _pontos];
                for (int f = 0; f <= Fases; f++)
                {
                    double soma = 0;
                    for (int k = 0; k < _pontos; k++)
                    {
                        double x = k - (Metade - 1) - (double)f / Fases, u = x / Metade;
                        double jan = Math.Abs(u) >= 1 ? 0 : Bessel(beta * Math.Sqrt(1 - u * u)) / i0;
                        double s = x == 0 ? corte : Math.Sin(Math.PI * corte * x) / (Math.PI * x);
                        _t[f * _pontos + k] = (float)(s * jan);
                        soma += s * jan;
                    }
                    for (int k = 0; k < _pontos; k++) _t[f * _pontos + k] /= (float)soma;
                }
            }

            static double Bessel(double x)
            {
                double s = 1, t = 1;
                for (int k = 1; k < 40; k++) { t *= x / (2 * k) * (x / (2 * k)); s += t; if (t < s * 1e-12) break; }
                return s;
            }

            public void Converter(float[] b, int mascara, long lido, double frac, double passo, float[] saida, int quadros)
            {
                int n = _pontos;
                double pos = frac;
                for (int q = 0; q < quadros; q++, pos += passo)
                {
                    long ip = (long)pos;
                    double f = (pos - ip) * Fases;
                    int fi = (int)f;
                    float m = (float)(f - fi);
                    int t0 = fi * n, t1 = t0 + n;
                    int p = (int)((lido + ip - (Metade - 1)) & mascara);
                    float e = 0, d = 0;
                    for (int k = 0; k < n; k++)
                    {
                        float c = _t[t0 + k];
                        c += (_t[t1 + k] - c) * m;
                        e += b[p * 2] * c; d += b[p * 2 + 1] * c;
                        p = (p + 1) & mascara;
                    }
                    saida[q * 2] = e; saida[q * 2 + 1] = d;
                }
            }
        }
    }

    /// <summary>Fila circular simples de números (uma linha escreve, outra lê), sem travas.</summary>
    public sealed class Fila
    {
        readonly float[] _b;
        readonly int _m;
        long _w, _r;

        public Fila(int potencia) { _b = new float[1 << potencia]; _m = _b.Length - 1; }

        public int Tem => (int)(Volatile.Read(ref _w) - Volatile.Read(ref _r));
        public int Livre => _b.Length - Tem;

        public int Escrever(ReadOnlySpan<float> x)
        {
            int n = Math.Min(x.Length, Livre), p = (int)(_w & _m), a = Math.Min(n, _b.Length - p);
            x[..a].CopyTo(_b.AsSpan(p));
            x[a..n].CopyTo(_b);
            Volatile.Write(ref _w, _w + n);
            return n;
        }

        /// <summary>Joga fora o que está guardado (só quem lê pode chamar).</summary>
        public void Esvaziar() => Volatile.Write(ref _r, Volatile.Read(ref _w));

        public int Ler(Span<float> x)
        {
            int n = Math.Min(x.Length, Tem), p = (int)(_r & _m), a = Math.Min(n, _b.Length - p);
            _b.AsSpan(p, a).CopyTo(x);
            _b.AsSpan(0, n - a).CopyTo(x[a..]);
            Volatile.Write(ref _r, _r + n);
            return n;
        }
    }
}
