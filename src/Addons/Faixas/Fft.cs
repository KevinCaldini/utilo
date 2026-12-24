using System;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Transformada de 6144 pontos (3 × 2048), a que o modelo de duas faixas usa. Os dois canais vão juntos, um na parte real e outro na
    /// imaginária. Uma por linha de trabalho: os rascunhos são dela.
    /// </summary>
    sealed class Fft6144
    {
        public const int N = 6144, T = 2048;
        static readonly float[] _c = new float[N], _s = new float[N];
        static readonly int[] _troca = new int[T];
        static Fft6144()
        {
            for (int i = 0; i < N; i++) { double a = -2 * Math.PI * i / N; _c[i] = (float)Math.Cos(a); _s[i] = (float)Math.Sin(a); }
            for (int i = 0; i < T; i++) { int r = 0; for (int b = 0; b < 11; b++) if ((i & 1 << b) != 0) r |= 1 << 10 - b; _troca[i] = r; }
        }
        readonly float[] _r = new float[N], _i = new float[N];

        /// <summary>No lugar. "Volta": a inversa, já dividida por N.</summary>
        public void Fazer(float[] re, float[] im, bool volta)
        {
            // a inversa é a direta com real e imaginária trocadas
            if (volta) (re, im) = (im, re);
            for (int p = 0; p < 3; p++)
            {
                int b = p * T;
                for (int k = 0; k < T; k++) { int j = _troca[k] * 3 + p; _r[b + k] = re[j]; _i[b + k] = im[j]; }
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
            const float S = 0.8660254f;
            float g = volta ? 1f / N : 1;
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
