using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Os pixels de uma foto, uma vez só na memória, com as reduções pela metade (a prévia lê a que tem o tamanho da tela). 8 bits por canal, ou
    /// 16 quando o arquivo tem mais. RGBA sem a transparência multiplicada, em sRGB.
    /// </summary>
    sealed class Imagem
    {
        public sealed class Nivel { public int W, H; public byte[] B8; public ushort[] B16; }

        public int W => Niveis[0].W;
        public int H => Niveis[0].H;
        public Nivel[] Niveis { get; }
        /// <summary>Nenhum pixel transparente.</summary>
        public bool Opaca { get; }

        public Imagem(int w, int h, byte[] b8, ushort[] b16, CancellationToken t = default)
        {
            var l = new List<Nivel> { new() { W = w, H = h, B8 = b8, B16 = b16 } }; Opaca = SemTransparencia(l[0]);
            while (Math.Max(l[^1].W, l[^1].H) > 48) { t.ThrowIfCancellationRequested(); l.Add(Metade(l[^1], Opaca)); }
            Niveis = l.ToArray();
        }

        public long Bytes { get { long n = 0; foreach (var v in Niveis) n += (v.B8?.LongLength ?? 0) + (v.B16?.LongLength ?? 0) * 2; return n; } }

        static bool SemTransparencia(Nivel n)
        {
            int ha = 0;
            Parallel.For(0, n.H, (y, s) =>
            {
                int i = y * n.W * 4 + 3, f = i + n.W * 4;
                if (n.B8 != null) { for (; i < f; i += 4) if (n.B8[i] != 255) { ha = 1; s.Stop(); return; } }
                else for (; i < f; i += 4) if (n.B16[i] != 65535) { ha = 1; s.Stop(); return; }
            });
            return ha == 0;
        }

        static Nivel Metade(Nivel de, bool opaca)
        {
            int w = Math.Max(1, (de.W + 1) / 2), h = Math.Max(1, (de.H + 1) / 2); var r = new Nivel { W = w, H = h };
            if (de.B8 != null) r.B8 = new byte[w * h * 4]; else r.B16 = new ushort[w * h * 4];
            Parallel.For(0, h, y =>
            {
                int a = Math.Min(2 * y, de.H - 1) * de.W, b = Math.Min(2 * y + 1, de.H - 1) * de.W;
                for (int x = 0; x < w; x++)
                {
                    int e = Math.Min(2 * x, de.W - 1), d = Math.Min(2 * x + 1, de.W - 1), p = (a + e) * 4, q = (a + d) * 4, m = (b + e) * 4, n = (b + d) * 4, o = (y * w + x) * 4;
                    if (de.B8 is { } v)
                    {
                        if (opaca) { for (int c = 0; c < 3; c++) r.B8[o + c] = (byte)((v[p + c] + v[q + c] + v[m + c] + v[n + c] + 2) >> 2); r.B8[o + 3] = 255; continue; }
                        // a cor de um pixel transparente não conta: ela viraria uma franja na beirada
                        int s = v[p + 3] + v[q + 3] + v[m + 3] + v[n + 3]; if (s > 0) for (int c = 0; c < 3; c++) r.B8[o + c] = (byte)((v[p + c] * v[p + 3] + v[q + c] * v[q + 3] + v[m + c] * v[m + 3] + v[n + c] * v[n + 3] + s / 2) / s);
                        r.B8[o + 3] = (byte)((s + 2) >> 2);
                    }
                    else
                    {
                        var u = de.B16; long s = (long)u[p + 3] + u[q + 3] + u[m + 3] + u[n + 3];
                        if (s > 0) for (int c = 0; c < 3; c++) r.B16[o + c] = (ushort)(((long)u[p + c] * u[p + 3] + (long)u[q + c] * u[q + 3] + (long)u[m + c] * u[m + 3] + (long)u[n + c] * u[n + 3] + s / 2) / s);
                        r.B16[o + 3] = (ushort)((s + 2) >> 2);
                    }
                }
            });
            return r;
        }
    }

    /// <summary>Um mapa de 0 a 255 do tamanho que for: o recorte do fundo e o que o pincel cobriu. Lido sempre em frações da foto.</summary>
    sealed class Mapa
    {
        public readonly int W, H; public readonly byte[] V;
        public Mapa(int w, int h, byte[] v = null) { W = w; H = h; V = v ?? new byte[w * h]; }

        /// <summary>De 0 a 1 no ponto (u, v), entre os quatro vizinhos.</summary>
        public float Em(double u, double v)
        {
            float x = (float)(u * W - 0.5), y = (float)(v * H - 0.5); x = Math.Clamp(x, 0, W - 1); y = Math.Clamp(y, 0, H - 1);
            int i = (int)x, j = (int)y, k = Math.Min(i + 1, W - 1), m = Math.Min(j + 1, H - 1); float fx = x - i, fy = y - j;
            float a = V[j * W + i] * (1 - fx) + V[j * W + k] * fx, b = V[m * W + i] * (1 - fx) + V[m * W + k] * fx;
            return (a + (b - a) * fy) * (1f / 255);
        }
    }
}
