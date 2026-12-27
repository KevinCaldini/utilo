using System;
using System.Numerics;
using System.Threading.Tasks;

namespace Utilo.Addons.Fotos
{
    /// <summary>Desfoques e filtros que olham os vizinhos. Todos custam o mesmo com qualquer raio, e o raio pode ter fração.</summary>
    static class Planos
    {
        /// <summary>Três médias seguidas, quase uma gaussiana. O sigma é o raio visual em pixels.</summary>
        public static void Desfocar(float[] v, int w, int h, double sigma)
        {
            if (sigma < 0.2 || w == 0 || h == 0) return; float r = (float)(Math.Sqrt(4 * sigma * sigma + 1) - 1) / 2; var t = new float[v.Length];
            for (int i = 0; i < 3; i++) { Deitado(v, t, w, h, r); EmPe(t, v, w, h, r); }
        }
        /// <summary>Uma média só, de lado 2r+1.</summary>
        public static void Media(float[] v, float[] temp, int w, int h, float r) { Deitado(v, temp, w, h, r); EmPe(temp, v, w, h, r); }

        static void Deitado(float[] de, float[] para, int w, int h, float r)
        {
            int n = (int)r; float f = r - n, k = 1 / (2 * r + 1);
            Parallel.For(0, h, y =>
            {
                int o = y * w; float P(int x) => de[o + Math.Clamp(x, 0, w - 1)]; double s = 0; for (int i = -n; i <= n; i++) s += P(i);
                for (int x = 0; x < w; x++) { para[o + x] = (float)(s + f * (P(x - n - 1) + P(x + n + 1))) * k; s += P(x + n + 1) - P(x - n); }
            });
        }
        static void EmPe(float[] de, float[] para, int w, int h, float r)
        {
            int n = (int)r; float f = r - n, k = 1 / (2 * r + 1); const int Faixa = 64;
            Parallel.For(0, (w + Faixa - 1) / Faixa, b =>
            {
                int x0 = b * Faixa, x1 = Math.Min(w, x0 + Faixa); Span<double> s = stackalloc double[Faixa]; s.Clear();
                int L(int y) => Math.Clamp(y, 0, h - 1) * w;
                for (int i = -n; i <= n; i++) { int o = L(i); for (int x = x0; x < x1; x++) s[x - x0] += de[o + x]; }
                for (int y = 0; y < h; y++)
                {
                    int a = L(y - n - 1), d = L(y + n + 1), sai = L(y - n), o = y * w;
                    for (int x = x0; x < x1; x++) { para[o + x] = (float)(s[x - x0] + f * (de[a + x] + de[d + x])) * k; s[x - x0] += de[d + x] - de[sai + x]; }
                }
            });
        }

        /// <summary>
        /// O filtro guiado: alisa <paramref name="p"/> sem atravessar as bordas de <paramref name="g"/>. O <paramref name="eps"/> é o tamanho da
        /// diferença que ainda conta como textura, ao quadrado.
        /// </summary>
        public static float[] Guiado(float[] g, float[] p, int w, int h, float r, float eps)
        {
            int n = w * h; var t = new float[n]; float[] mg = (float[])g.Clone(), mp = (float[])p.Clone(), gg = new float[n], gp = new float[n];
            Parallel.For(0, h, y => { for (int i = y * w, f = i + w; i < f; i++) { gg[i] = g[i] * g[i]; gp[i] = g[i] * p[i]; } });
            Media(mg, t, w, h, r); Media(mp, t, w, h, r); Media(gg, t, w, h, r); Media(gp, t, w, h, r);
            Parallel.For(0, h, y => { for (int i = y * w, f = i + w; i < f; i++) { float a = (gp[i] - mg[i] * mp[i]) / (Math.Max(0, gg[i] - mg[i] * mg[i]) + eps); gg[i] = a; gp[i] = mp[i] - a * mg[i]; } });
            Media(gg, t, w, h, r); Media(gp, t, w, h, r); var q = new float[n];
            Parallel.For(0, h, y => { for (int i = y * w, f = i + w; i < f; i++) q[i] = gg[i] * g[i] + gp[i]; });
            return q;
        }

        public static float[] Canal(Vector4[] p, Func<Vector4, float> f, int w, int h) { var r = new float[w * h]; Parallel.For(0, h, y => { for (int i = y * w, e = i + w; i < e; i++) r[i] = f(p[i]); }); return r; }
    }

    /// <summary>
    /// O que os ajustes regionais precisam saber da foto inteira, medido uma vez numa redução de tamanho fixo: a luz de cada lugar (sem a
    /// textura) e a névoa. Tamanho fixo de propósito: a prévia e o arquivo leem o mesmo mapa e ficam iguais.
    /// </summary>
    sealed class Guia
    {
        public const int Lado = 512;
        readonly int _w, _h; readonly float[] _luz, _nevoa; readonly Vector3 _ar;

        public Guia(Vector4[] foto, int w, int h)
        {
            _w = w; _h = h; float menor = Math.Min(w, h); var l = Planos.Canal(foto, c => Tom.Luz(new Vector3(c.X, c.Y, c.Z)), w, h); _luz = Planos.Guiado(l, l, w, h, Math.Max(2, menor * 0.05f), 0.012f);
            // névoa: num lugar limpo sempre há um canal escuro por perto; onde não há, é o ar que clareia tudo
            var e = Planos.Canal(foto, c => Math.Min(c.X, Math.Min(c.Y, c.Z)), w, h); e = Minimo(e, w, h, Math.Max(1, (int)(menor * 0.02f)));
            var ordem = (float[])e.Clone(); Array.Sort(ordem); float corte = ordem[(int)((ordem.Length - 1) * 0.995)]; double sx = 0, sy = 0, sz = 0; int n = 0;
            for (int i = 0; i < e.Length; i++) if (e[i] >= corte) { sx += foto[i].X; sy += foto[i].Y; sz += foto[i].Z; n++; }
            _ar = Vector3.Clamp(new Vector3((float)(sx / n), (float)(sy / n), (float)(sz / n)), new Vector3(0.35f), Vector3.One);
            float ar = Math.Max(0.35f, Tom.Luz(_ar)); for (int i = 0; i < e.Length; i++) e[i] = Math.Min(1, e[i] / ar);
            _nevoa = Planos.Guiado(l, e, w, h, Math.Max(2, menor * 0.06f), 0.001f);
        }

        static float[] Minimo(float[] v, int w, int h, int r)
        {
            var t = new float[v.Length]; var s = new float[v.Length];
            Parallel.For(0, h, y => { for (int x = 0; x < w; x++) { float m = 1; for (int i = Math.Max(0, x - r); i <= Math.Min(w - 1, x + r); i++) m = Math.Min(m, v[y * w + i]); t[y * w + x] = m; } });
            Parallel.For(0, h, y => { for (int x = 0; x < w; x++) { float m = 1; for (int i = Math.Max(0, y - r); i <= Math.Min(h - 1, y + r); i++) m = Math.Min(m, t[i * w + x]); s[y * w + x] = m; } });
            return s;
        }

        public void Em(float u, float v, out float luz, out Vector4 ar)
        {
            float x = Math.Clamp(u * _w - 0.5f, 0, _w - 1), y = Math.Clamp(v * _h - 0.5f, 0, _h - 1); int i = (int)x, j = (int)y, d = i + 1 < _w ? 1 : 0, b = j + 1 < _h ? _w : 0, o = j * _w + i; x -= i; y -= j;
            float p = (1 - x) * (1 - y), q = x * (1 - y), r = (1 - x) * y, s = x * y;
            luz = Math.Clamp(_luz[o] * p + _luz[o + d] * q + _luz[o + b] * r + _luz[o + b + d] * s, 0.004f, 1);
            ar = new(_ar, Math.Clamp(_nevoa[o] * p + _nevoa[o + d] * q + _nevoa[o + b] * r + _nevoa[o + b + d] * s, 0, 1));
        }
    }
}
