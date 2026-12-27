using System;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Transformada de Fourier de 2^k ou 3 × 2^k pontos: 6144 para o modelo de duas faixas e 4096 para os HT-Demucs. Os dois canais vão
    /// juntos, um na parte real e outro na imaginária. Uma por linha de trabalho: os rascunhos são dela, e as tabelas, de todas.
    /// </summary>
    sealed class Fft
    {
        sealed class Tabelas
        {
            public readonly float[] C, S; public readonly int[] Troca;
            public Tabelas(int n, int t)
            {
                C = new float[n]; S = new float[n]; Troca = new int[t];
                for (int i = 0; i < n; i++) { double a = -2 * Math.PI * i / n; C[i] = (float)Math.Cos(a); S[i] = (float)Math.Sin(a); }
                int bits = System.Numerics.BitOperations.Log2((uint)t);
                for (int i = 0; i < t; i++) { int r = 0; for (int b = 0; b < bits; b++) if ((i & 1 << b) != 0) r |= 1 << bits - 1 - b; Troca[i] = r; }
            }
        }
        static readonly System.Collections.Concurrent.ConcurrentDictionary<int, Tabelas> _prontas = new();

        readonly int N, T, _partes;
        readonly float[] _c, _s, _r, _i;
        readonly int[] _troca;

        public Fft(int n)
        {
            N = n; _partes = n % 3 == 0 ? 3 : 1; T = n / _partes;
            if (!System.Numerics.BitOperations.IsPow2(T)) throw new ArgumentOutOfRangeException(nameof(n));
            var t = _prontas.GetOrAdd(n, _ => new Tabelas(n, T));
            _c = t.C; _s = t.S; _troca = t.Troca; _r = new float[n]; _i = new float[n];
        }

        /// <summary>No lugar. "Volta": a inversa, já dividida por N.</summary>
        public void Fazer(float[] re, float[] im, bool volta)
        {
            // a inversa é a direta com real e imaginária trocadas
            if (volta) (re, im) = (im, re);
            for (int p = 0; p < _partes; p++)
            {
                int b = p * T;
                for (int k = 0; k < T; k++) { int j = _troca[k] * _partes + p; _r[b + k] = re[j]; _i[b + k] = im[j]; }
                for (int m = 2; m <= T; m <<= 1)
                {
                    int h = m >> 1, passo = N / m;
                    for (int k = b; k < b + T; k += m)
                        for (int j = 0, t = 0; j < h; j++, t += passo)
                        {
                            float wr = _c[t], wi = _s[t]; int u = k + j, v = u + h;
                            float xr = _r[v] * wr - _i[v] * wi, xi = _r[v] * wi + _i[v] * wr;
                            _r[v] = _r[u] - xr; _i[v] = _i[u] - xi; _r[u] += xr; _i[u] += xi;
                        }
                }
            }
            float g = volta ? 1f / N : 1;
            if (_partes == 1) { for (int k = 0; k < N; k++) { re[k] = _r[k] * g; im[k] = _i[k] * g; } return; }
            const float S = 0.8660254f;
            for (int k = 0; k < T; k++)
            {
                float a = _r[k], ai = _i[k];
                float b0 = _r[T + k], b1 = _i[T + k], w0 = _c[k], w1 = _s[k], br = b0 * w0 - b1 * w1, bi = b0 * w1 + b1 * w0;
                float c0 = _r[2 * T + k], c1 = _i[2 * T + k], z0 = _c[2 * k], z1 = _s[2 * k], cr = c0 * z0 - c1 * z1, ci = c0 * z1 + c1 * z0;
                float sr = br + cr, si = bi + ci, dr = (br - cr) * S, di = (bi - ci) * S, mr = a - sr * 0.5f, mi = ai - si * 0.5f;
                re[k] = (a + sr) * g; im[k] = (ai + si) * g;
                re[T + k] = (mr + di) * g; im[T + k] = (mi - dr) * g;
                re[2 * T + k] = (mr - di) * g; im[2 * T + k] = (mi + dr) * g;
            }
        }
    }
}
