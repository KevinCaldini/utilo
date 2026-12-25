using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Utilo.Addons.Fotos
{
    /// <summary>Uma foto crua em RGBA, de 8 bits: largura, altura e os pixels, sem compressão. É o que passa entre os dois processos.</summary>
    sealed class Quadro
    {
        public readonly int W, H; public readonly byte[] V; public Quadro(int w, int h, byte[] v) { W = w; H = h; V = v; }
        public static Quadro Ler(string a, int canais) { using var f = File.OpenRead(a); var c = new byte[8]; f.ReadExactly(c); int w = BitConverter.ToInt32(c, 0), h = BitConverter.ToInt32(c, 4); var v = new byte[(long)w * h * canais]; f.ReadExactly(v); return new(w, h, v); }
        public void Gravar(string a) { using var f = File.Create(a); f.Write(BitConverter.GetBytes(W)); f.Write(BitConverter.GetBytes(H)); f.Write(V); }

        /// <summary>Um pedaço em outro tamanho, em três planos de 0 a 1. Diminuindo, cada ponto é a média da área que ele cobre.</summary>
        public float[] Planos(double x0, double y0, double lw, double lh, int w, int h)
        {
            var r = new float[3 * w * h]; double kx = lw / w, ky = lh / h;
            Parallel.For(0, h, y =>
            {
                double cy = y0 + (y + 0.5) * ky - 0.5; int ny = Math.Max(1, (int)Math.Ceiling(ky)), nx = Math.Max(1, (int)Math.Ceiling(kx));
                for (int x = 0; x < w; x++)
                {
                    double cx = x0 + (x + 0.5) * kx - 0.5; float a = 0, b = 0, c = 0;
                    for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++)
                    {
                        double sx = cx + (nx == 1 ? 0 : ((i + 0.5) / nx - 0.5) * kx), sy = cy + (ny == 1 ? 0 : ((j + 0.5) / ny - 0.5) * ky); int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy); float fx = (float)(sx - ix), fy = (float)(sy - iy);
                        int l = Math.Clamp(ix, 0, W - 1), d = Math.Clamp(ix + 1, 0, W - 1), t = Math.Clamp(iy, 0, H - 1) * W, e = Math.Clamp(iy + 1, 0, H - 1) * W;
                        float M(int k) => (V[(t + l) * 4 + k] * (1 - fx) + V[(t + d) * 4 + k] * fx) * (1 - fy) + (V[(e + l) * 4 + k] * (1 - fx) + V[(e + d) * 4 + k] * fx) * fy; a += M(0); b += M(1); c += M(2);
                    }
                    float q = 1f / (255 * nx * ny); int o = y * w + x; r[o] = a * q; r[w * h + o] = b * q; r[2 * w * h + o] = c * q;
                }
            });
            return r;
        }
    }

    static class Trabalhos
    {
        public static void Fazer(string qual, byte[] modelo, string motor, string entrada, string mascara, string saida, int fator)
        {
            var q = Quadro.Ler(entrada, 4); using var r = new Rede(modelo, motor); GC.Collect();
            switch (qual)
            {
                case "Fundo": Fundo(q, r).Gravar(saida); break;
                case "Apagador": Apagar(q, Quadro.Ler(mascara, 1), r); q.Gravar(saida); break;
                case "Nitidez": Ampliar(q, r, fator).Gravar(saida); break;
                default: throw new ArgumentException(qual);
            }
        }

        // ------------------------------------------------ fundo ------------------------------------------------

        /// <summary>O modelo vê a foto em 1024 x 1024; a beirada é refeita depois no tamanho da foto, seguindo os contornos dela.</summary>
        static Quadro Fundo(Quadro q, Rede r)
        {
            const int L = 1024; Program.Andar(0.1); var e = q.Planos(0, 0, q.W, q.H, L, L); for (int i = 0; i < e.Length; i++) e[i] -= 0.5f; var m = r.Rodar(v => v.Min() > -0.1 && v.Max() < 1.1, ("input", e, new[] { 1, 3, L, L })); Program.Andar(0.8);
            float min = m.Min(), max = m.Max(); if (max - min > 0.05f) for (int i = 0; i < m.Length; i++) m[i] = (m[i] - min) / (max - min);
            // filtro guiado na proporção da foto: a máscara vira uma reta da luz de cada lugar, e os fios de cabelo voltam
            double k = Math.Min(1, 1024.0 / Math.Max(q.W, q.H)); int w = Math.Max(1, (int)Math.Round(q.W * k)), h = Math.Max(1, (int)Math.Round(q.H * k)); var g = Luz(q.Planos(0, 0, q.W, q.H, w, h), w * h); var p = Esticar(m, L, L, w, h); int raio = Math.Max(2, Math.Max(w, h) / 170); const float eps = 4e-4f;
            var mg = Caixa(g, w, h, raio); var mp = Caixa(p, w, h, raio); var gg = Caixa(Vezes(g, g), w, h, raio); var gp = Caixa(Vezes(g, p), w, h, raio); var a = new float[w * h]; var b = new float[w * h]; for (int i = 0; i < a.Length; i++) { a[i] = (gp[i] - mg[i] * mp[i]) / (gg[i] - mg[i] * mg[i] + eps); b[i] = mp[i] - a[i] * mg[i]; } a = Caixa(a, w, h, raio); b = Caixa(b, w, h, raio);
            var fina = Luz(q.Planos(0, 0, q.W, q.H, q.W, q.H), q.W * q.H); var ag = Esticar(a, w, h, q.W, q.H); var bg = Esticar(b, w, h, q.W, q.H); var bruta = Esticar(m, L, L, q.W, q.H); var s = new byte[q.W * q.H];
            Parallel.For(0, s.Length, i =>
            {
                float v = ag[i] * fina[i] + bg[i], o = bruta[i];
                // longe da beirada vale o modelo: um reflexo no meio do rosto não abre um buraco
                float perto = 1 - Math.Abs(2 * o - 1), t = Math.Clamp(perto * 6 + 0.15f, 0, 1); v = o + (v - o) * t; v = Math.Clamp((v - 0.04f) / 0.92f, 0, 1); s[i] = (byte)(v * 255 + 0.5f);
            });
            Program.Andar(1); return new(q.W, q.H, s);
        }
        static float[] Luz(float[] p, int n) { var l = new float[n]; for (int i = 0; i < n; i++) l[i] = 0.299f * p[i] + 0.587f * p[n + i] + 0.114f * p[2 * n + i]; return l; }
        static float[] Vezes(float[] a, float[] b) { var r = new float[a.Length]; for (int i = 0; i < r.Length; i++) r[i] = a[i] * b[i]; return r; }
        static float[] Esticar(float[] v, int w, int h, int nw, int nh)
        {
            var r = new float[nw * nh]; Parallel.For(0, nh, y => { float sy = Math.Clamp((y + 0.5f) * h / nh - 0.5f, 0, h - 1); int y0 = (int)sy, y1 = Math.Min(h - 1, y0 + 1); float fy = sy - y0; for (int x = 0; x < nw; x++) { float sx = Math.Clamp((x + 0.5f) * w / nw - 0.5f, 0, w - 1); int x0 = (int)sx, x1 = Math.Min(w - 1, x0 + 1); float fx = sx - x0; r[y * nw + x] = (v[y0 * w + x0] * (1 - fx) + v[y0 * w + x1] * fx) * (1 - fy) + (v[y1 * w + x0] * (1 - fx) + v[y1 * w + x1] * fx) * fy; } }); return r;
        }
        static float[] Caixa(float[] v, int w, int h, int raio)
        {
            var t = new float[v.Length]; var r = new float[v.Length];
            Parallel.For(0, h, y => { double s = 0; int n = 0, o = y * w; for (int x = 0; x < Math.Min(raio, w); x++) { s += v[o + x]; n++; } for (int x = 0; x < w; x++) { if (x + raio < w) { s += v[o + x + raio]; n++; } if (x - raio - 1 >= 0) { s -= v[o + x - raio - 1]; n--; } t[o + x] = (float)(s / n); } });
            Parallel.For(0, w, x => { double s = 0; int n = 0; for (int y = 0; y < Math.Min(raio, h); y++) { s += t[y * w + x]; n++; } for (int y = 0; y < h; y++) { if (y + raio < h) { s += t[(y + raio) * w + x]; n++; } if (y - raio - 1 >= 0) { s -= t[(y - raio - 1) * w + x]; n--; } r[y * w + x] = (float)(s / n); } }); return r;
        }

        // ------------------------------------------------ apagador ------------------------------------------------

        /// <summary>Cada mancha pintada é refeita à parte, com o que há em volta: uma pequena numa foto grande sai no tamanho dela, sem borrar.</summary>
        static void Apagar(Quadro q, Quadro m, Rede r)
        {
            const int L = 512; var manchas = Manchas(m); if (manchas.Count == 0) throw new ArgumentException("nada marcado"); int feitas = 0;
            foreach (var (x0, y0, x1, y1) in manchas)
            {
                // um quadrado com folga em volta; nunca menor que o do modelo, a não ser que a foto seja
                int bw = x1 - x0, bh = y1 - y0, lado = Math.Max(L, (int)(Math.Max(bw, bh) * 1.7)); int w = Math.Min(lado, q.W), h = Math.Min(lado, q.H), x = Math.Clamp((x0 + x1 - w) / 2, 0, q.W - w), y = Math.Clamp((y0 + y1 - h) / 2, 0, q.H - h); int lw = Math.Min(w, L), lh = Math.Min(h, L);
                double k = Math.Min((double)L / w, (double)L / h); lw = Math.Min(L, Math.Max(1, (int)Math.Round(w * k))); lh = Math.Min(L, Math.Max(1, (int)Math.Round(h * k)));
                var p = q.Planos(x, y, w, h, lw, lh); var i = new float[3 * L * L]; var mk = new float[L * L]; var marca = new bool[lw * lh];
                for (int v = 0; v < lh; v++) for (int u = 0; u < lw; u++) { int sx0 = x + u * w / lw, sx1 = Math.Max(sx0 + 1, x + (u + 1) * w / lw), sy0 = y + v * h / lh, sy1 = Math.Max(sy0 + 1, y + (v + 1) * h / lh); for (int b = sy0; b < sy1 && !marca[v * lw + u]; b++) for (int a = sx0; a < sx1; a++) if (m.V[b * m.W + a] > 24) { marca[v * lw + u] = true; break; } }
                marca = Engordar(marca, lw, lh, 5);
                // o que falta para o quadrado é o espelho da foto, e não preto
                for (int v = 0; v < L; v++) for (int u = 0; u < L; u++) { int a = Espelho(u, lw), b = Espelho(v, lh), o = v * L + u, d = b * lw + a; bool s = marca[d]; mk[o] = s ? 1 : 0; for (int c = 0; c < 3; c++) i[c * L * L + o] = p[c * lw * lh + d]; }
                var f = r.Rodar(z => z.Min() > -30 && z.Max() < 300 && z.Max() - z.Min() > 0.5, ("image", i, new[] { 1, 3, L, L }), ("mask", mk, new[] { 1, 1, L, L })); var novo = new float[3 * lw * lh]; for (int c = 0; c < 3; c++) for (int v = 0; v < lh; v++) Array.Copy(f, c * L * L + v * L, novo, (c * lh + v) * lw, lw);
                var alfa = new float[lw * lh]; for (int o = 0; o < alfa.Length; o++) alfa[o] = marca[o] ? 1 : 0; alfa = Caixa(alfa, lw, lh, 2); var grande = Esticar(alfa, lw, lh, w, h); var tres = new float[3][]; for (int c = 0; c < 3; c++) tres[c] = Esticar(novo.AsSpan(c * lw * lh, lw * lh).ToArray(), lw, lh, w, h);
                Parallel.For(0, h, v => { for (int u = 0; u < w; u++) { float a = grande[v * w + u]; if (a <= 0) continue; int o = ((y + v) * q.W + x + u) * 4; for (int c = 0; c < 3; c++) q.V[o + c] = (byte)Math.Clamp(q.V[o + c] + (tres[c][v * w + u] - q.V[o + c]) * a + 0.5f, 0, 255); if (m.V[(y + v) * m.W + x + u] > 128) q.V[o + 3] = 255; } });
                Program.Andar((double)++feitas / manchas.Count);
            }
        }
        static int Espelho(int i, int n) { if (n == 1) return 0; int p = 2 * n - 2; i %= p; return i < n ? i : p - i; }
        static bool[] Engordar(bool[] m, int w, int h, int n) { var t = new bool[m.Length]; var r = new bool[m.Length]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (m[y * w + x]) for (int d = Math.Max(0, x - n); d <= Math.Min(w - 1, x + n); d++) t[y * w + d] = true; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (t[y * w + x]) for (int d = Math.Max(0, y - n); d <= Math.Min(h - 1, y + n); d++) r[d * w + x] = true; return r; }

        /// <summary>As manchas separadas, numa grade grossa: as que quase se tocam contam como uma.</summary>
        static List<(int X0, int Y0, int X1, int Y1)> Manchas(Quadro m)
        {
            int g = Math.Max(8, Math.Max(m.W, m.H) / 96), w = (m.W + g - 1) / g, h = (m.H + g - 1) / g; var c = new bool[w * h]; Parallel.For(0, h, y => { for (int j = y * g; j < Math.Min(m.H, (y + 1) * g); j++) for (int i = 0; i < m.W; i++) if (m.V[j * m.W + i] > 24) c[y * w + i / g] = true; });
            var r = new List<(int, int, int, int)>(); var vez = new Queue<int>();
            for (int s = 0; s < c.Length; s++)
            {
                if (!c[s]) continue; c[s] = false; vez.Enqueue(s); int x0 = w, y0 = h, x1 = 0, y1 = 0; while (vez.TryDequeue(out var o)) { int x = o % w, y = o / w; x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); for (int b = Math.Max(0, y - 1); b <= Math.Min(h - 1, y + 1); b++) for (int a = Math.Max(0, x - 1); a <= Math.Min(w - 1, x + 1); a++) if (c[b * w + a]) { c[b * w + a] = false; vez.Enqueue(b * w + a); } }
                r.Add((x0 * g, y0 * g, Math.Min(m.W, (x1 + 1) * g), Math.Min(m.H, (y1 + 1) * g)));
            }
            return r;
        }

        // ------------------------------------------------ nitidez ------------------------------------------------

        /// <summary>Em azulejos com sobra dos lados, para caber na memória da placa. O modelo sempre quadruplica; 2x é a média dele.</summary>
        static Quadro Ampliar(Quadro q, Rede r, int fator)
        {
            const int N = 224, S = 16, T = N + 2 * S; int div = 4 / fator, w = q.W * fator, h = q.H * fator; var v = new byte[(long)w * h * 4]; int nx = (q.W + N - 1) / N, ny = (q.H + N - 1) / N, feitos = 0;
            for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++)
            {
                int x0 = i * N, y0 = j * N; var e = new float[3 * T * T]; for (int y = 0; y < T; y++) for (int x = 0; x < T; x++) { int o = (Dentro(y0 + y - S, q.H) * q.W + Dentro(x0 + x - S, q.W)) * 4; for (int c = 0; c < 3; c++) e[c * T * T + y * T + x] = q.V[o + c] / 255f; }
                var s = r.Rodar(f => Parecido(f, e, T), ("input", e, new[] { 1, 3, T, T })); int pw = Math.Min(N, q.W - x0) * fator, ph = Math.Min(N, q.H - y0) * fator;
                Parallel.For(0, ph, y =>
                {
                    for (int x = 0; x < pw; x++)
                    {
                        int o = ((y0 * fator + y) * w + x0 * fator + x) * 4;
                        for (int c = 0; c < 3; c++) { float t = 0; for (int b = 0; b < div; b++) for (int a = 0; a < div; a++) t += s[c * 16 * T * T + ((S * 4 + y * div + b) * 4 * T) + S * 4 + x * div + a]; v[o + c] = (byte)Math.Clamp(t / (div * div) * 255 + 0.5f, 0, 255); }
                    }
                });
                Program.Andar((double)++feitos / (nx * ny));
            }
            // a transparência é só esticada
            Parallel.For(0, h, y => { float sy = Math.Clamp((y + 0.5f) / fator - 0.5f, 0, q.H - 1); int a = (int)sy, b = Math.Min(q.H - 1, a + 1); float fy = sy - a; for (int x = 0; x < w; x++) { float sx = Math.Clamp((x + 0.5f) / fator - 0.5f, 0, q.W - 1); int l = (int)sx, d = Math.Min(q.W - 1, l + 1); float fx = sx - l; float A(int yy, int xx) => q.V[(yy * q.W + xx) * 4 + 3]; v[(y * w + x) * 4 + 3] = (byte)((A(a, l) * (1 - fx) + A(a, d) * fx) * (1 - fy) + (A(b, l) * (1 - fx) + A(b, d) * fx) * fy + 0.5f); } }); return new(w, h, v);
        }
        static int Dentro(int i, int n) { if (n == 1) return 0; int p = 2 * n - 2; i = ((i % p) + p) % p; return i < n ? i : p - i; }
        /// <summary>De longe, o azulejo ampliado é o mesmo que entrou.</summary>
        static bool Parecido(float[] s, float[] e, int t) { double d = 0; int n = 0; for (int c = 0; c < 3; c++) for (int y = 4; y < t - 4; y += 8) for (int x = 4; x < t - 4; x += 8) { float a = 0, b = 0; for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) { a += e[c * t * t + (y + j) * t + x + i]; b += s[c * 16 * t * t + ((y + j) * 4 + 2) * 4 * t + (x + i) * 4 + 2]; } d += Math.Abs(a - b) / 16; n++; } return d / n < 0.09; }
    }
}
