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
            var q = Quadro.Ler(entrada, 4); using var r = new Rede(qual == "Apagador" ? LamaModel.De(modelo) : modelo, motor, qual == "Fundo"); GC.Collect();
            switch (qual)
            {
                case "Fundo": case "FundoLeve": Fundo(q, r, qual == "FundoLeve").Gravar(saida); break;
                case "Apagador": Apagar(q, Quadro.Ler(mascara, 1), r); q.Gravar(saida); break;
                case "Nitidez": Ampliar(q, r, fator).Gravar(saida); break;
                default: throw new ArgumentException(qual);
            }
        }

        // ------------------------------------------------ fundo ------------------------------------------------

        /// <summary>
        /// O modelo vê a foto em 1024 x 1024. No preciso, uma segunda leitura olha só o pedaço em que está o que interessa, com mais pixels para o
        /// cabelo e as beiradas. A beirada é refeita depois no tamanho da foto, seguindo os contornos dela.
        /// </summary>
        static Quadro Fundo(Quadro q, Rede r, bool leve)
        {
            Program.Andar(0.08); var m = Esticar(Recortar(q, r, leve, 0, 0, q.W, q.H), L, L, q.W, q.H); Program.Andar(leve ? 0.85 : 0.5);
            if (!leve && Pedaco(m, q.W, q.H) is var (x, y, w, h) && w > 0)
            {
                var d = Esticar(Recortar(q, r, leve, x, y, w, h), L, L, w, h); double dif = 0; for (int i = 0; i < d.Length; i += 7) dif += Math.Abs(d[i] - m[(y + i / w) * q.W + x + i % w]); dif /= Math.Max(1, d.Length / 7);
                // de perto o modelo pode mudar de ideia sobre o que é o assunto: aí vale a primeira leitura
                if (dif < 0.06) { int f = Math.Max(1, Math.Min(w, h) / 40); Parallel.For(0, h, v => { for (int u = 0; u < w; u++) { int o = (y + v) * q.W + x + u; float t = Math.Min(1, Math.Min(Math.Min(x == 0 ? f : u, y == 0 ? f : v), Math.Min(x + w == q.W ? f : w - 1 - u, y + h == q.H ? f : h - 1 - v)) / (float)f); m[o] += (d[v * w + u] - m[o]) * t; } }); }
                Program.Registro($"segunda leitura: {w} x {h} de {q.W} x {q.H}, diferença {dif:0.000}{(dif < 0.06 ? "" : ", descartada")}");
            }
            Program.Andar(0.88); return Beirada(q, m, leve);
        }
        const int L = 1024;

        /// <summary>Um pedaço da foto pelo modelo: 1 no que fica e 0 no fundo.</summary>
        static float[] Recortar(Quadro q, Rede r, bool leve, int x, int y, int w, int h)
        {
            var e = q.Planos(x, y, w, h, L, L); int n = L * L; if (leve) for (int i = 0; i < e.Length; i++) e[i] -= 0.5f; else for (int c = 0; c < 3; c++) { float media = c == 0 ? 0.485f : c == 1 ? 0.456f : 0.406f, desvio = c == 0 ? 0.229f : c == 1 ? 0.224f : 0.225f; for (int i = c * n; i < (c + 1) * n; i++) e[i] = (e[i] - media) / desvio; }
            // uma máscara de verdade tem dois lados: quase tudo é bem dentro ou bem fora
            var m = r.Rodar(v => v.Length == n && (leve ? v.Min() > -0.1 && v.Max() < 1.1 : v.Min() > -300 && v.Max() < 300) && Firme(v, leve), (leve ? "input" : "input_image", e, new[] { 1, 3, L, L }));
            if (!leve) for (int i = 0; i < n; i++) m[i] = 1 / (1 + MathF.Exp(-m[i])); else { float min = m.Min(), max = m.Max(); if (max - min > 0.05f) for (int i = 0; i < n; i++) m[i] = (m[i] - min) / (max - min); }
            return m;
        }
        static bool Firme(float[] v, bool leve) { int meio = 0, n = 0; for (int i = 0; i < v.Length; i += 13, n++) { float x = leve ? v[i] : 1 / (1 + MathF.Exp(-v[i])); if (x > 0.12f && x < 0.88f) meio++; } return meio < n * 0.6; }

        /// <summary>O pedaço da foto em que está o assunto, com folga; largura zero: ele já ocupa quase tudo.</summary>
        static (int X, int Y, int W, int H) Pedaco(float[] m, int w, int h)
        {
            int x0 = w, y0 = h, x1 = -1, y1 = -1; for (int y = 0; y < h; y += 2) for (int x = 0; x < w; x += 2) if (m[y * w + x] > 0.3f) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            if (x1 < 0 || Math.Max(w, h) < 700) return default; int f = (int)(Math.Max(x1 - x0, y1 - y0) * 0.12) + 24; x0 = Math.Max(0, x0 - f); y0 = Math.Max(0, y0 - f); x1 = Math.Min(w, x1 + f); y1 = Math.Min(h, y1 + f); int l = x1 - x0, a = y1 - y0;
            return l < 64 || a < 64 || (double)l * a > 0.72 * w * h ? default : (x0, y0, l, a);
        }

        /// <summary>
        /// Um filtro guiado pela foto, só na faixa da beirada: a máscara vira uma reta da luz de cada lugar, e os fios que o modelo borrou voltam.
        /// O miolo é sempre o do modelo: um reflexo no meio do rosto não abre um buraco.
        /// </summary>
        static Quadro Beirada(Quadro q, float[] bruta, bool leve)
        {
            int n = q.W * q.H; var s = new byte[n]; double k = Math.Min(1, 1600.0 / Math.Max(q.W, q.H)); int w = Math.Max(1, (int)Math.Round(q.W * k)), h = Math.Max(1, (int)Math.Round(q.H * k)); var cor = q.Planos(0, 0, q.W, q.H, w, h); var p = Esticar(bruta, q.W, q.H, w, h); int raio = Math.Max(2, Math.Max(w, h) / (leve ? 170 : 260)); float eps = leve ? 4e-4f : 1e-4f;
            float[] a = new float[w * h], b = new float[w * h]; var g = Luz(cor, w * h); var mg = Caixa(g, w, h, raio); var mp = Caixa(p, w, h, raio); var gg = Caixa(Vezes(g, g), w, h, raio); var gp = Caixa(Vezes(g, p), w, h, raio); for (int i = 0; i < a.Length; i++) { a[i] = (gp[i] - mg[i] * mp[i]) / (Math.Max(0, gg[i] - mg[i] * mg[i]) + eps); b[i] = mp[i] - a[i] * mg[i]; } a = Caixa(a, w, h, raio); b = Caixa(b, w, h, raio);
            // a faixa: onde a média em volta não é nem tudo nem nada
            var faixa = Esticar(Caixa(p, w, h, raio * 2), w, h, q.W, q.H); var ag = Esticar(a, w, h, q.W, q.H); var bg = Esticar(b, w, h, q.W, q.H); float forca = leve ? 1 : 0.6f, corte = leve ? 0.04f : 0.03f;
            Parallel.For(0, n, i =>
            {
                float o = bruta[i], luz = (0.299f * q.V[i * 4] + 0.587f * q.V[i * 4 + 1] + 0.114f * q.V[i * 4 + 2]) / 255, v = Math.Clamp(ag[i] * luz + bg[i], 0, 1), t = Math.Clamp((1 - Math.Abs(2 * faixa[i] - 1)) * 4, 0, 1) * Math.Clamp((1 - Math.Abs(2 * o - 1)) * 6 + 0.15f, 0, 1) * forca;
                v = o + (v - o) * t; s[i] = (byte)(Math.Clamp((v - corte) / (1 - 2 * corte), 0, 1) * 255 + 0.5f);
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

        /// <summary>
        /// Cada mancha pintada é refeita à parte, com o que há em volta. O modelo trabalha em 512 x 512: um fio comprido numa foto grande vai em
        /// janelas, uma depois da outra, cada uma vendo o que a anterior já completou, e sai no tamanho da foto em vez de borrado.
        /// </summary>
        static void Apagar(Quadro q, Quadro m, Rede r)
        {
            var manchas = Manchas(m); if (manchas.Count == 0) throw new ArgumentException("nada marcado"); int total = 0, feitas = 0; var falta = new bool[(long)m.W * m.H]; for (int i = 0; i < falta.Length; i++) falta[i] = m.V[i] > 24; var janelas = new List<(int X, int Y, int Lado, int De, int Ate, int Cima, int Baixo)>();
            foreach (var (x0, y0, x1, y1) in manchas)
            {
                int bw = x1 - x0, bh = y1 - y0, lado = Math.Max(512, (int)(Math.Max(bw, bh) * 1.7)), grossa = Grossura(m, x0, y0, x1, y1), janela = Math.Max(512, (int)(grossa * 3.2));
                if (lado <= janela * 1.35) { janelas.Add(((x0 + x1 - lado) / 2, (y0 + y1 - lado) / 2, lado, x0, x1, y0, y1)); continue; }
                int passo = janela / 2, nx = Math.Max(1, (int)Math.Ceiling(bw / (double)passo)), ny = Math.Max(1, (int)Math.Ceiling(bh / (double)passo));
                for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++)
                {
                    int a = x0 + bw * i / nx, b = x0 + bw * (i + 1) / nx, c = y0 + bh * j / ny, d = y0 + bh * (j + 1) / ny; bool tem = false; for (int y = c; y < d && !tem; y++) for (int x = a; x < b; x++) if (falta[y * m.W + x]) { tem = true; break; }
                    if (tem) janelas.Add(((a + b - janela) / 2, (c + d - janela) / 2, janela, a, b, c, d));
                }
            }
            total = janelas.Count; Program.Registro($"apagador: {manchas.Count} mancha(s) em {total} janela(s)"); foreach (var j in janelas) { Janela(q, falta, r, j.X, j.Y, j.Lado, j.De, j.Ate, j.Cima, j.Baixo); Program.Andar((double)++feitas / total); }
        }

        /// <summary>A grossura do traço mais grosso de uma mancha, em pixels: o maior quadrado que cabe nela.</summary>
        static int Grossura(Quadro m, int x0, int y0, int x1, int y1)
        {
            int k = Math.Max(1, Math.Max(x1 - x0, y1 - y0) / 512), w = (x1 - x0) / k, h = (y1 - y0) / k, maior = 0; var antes = new int[w + 1]; for (int y = 0; y < h; y++) { var agora = new int[w + 1]; for (int x = 0; x < w; x++) if (m.V[(y0 + y * k) * m.W + x0 + x * k] > 24) maior = Math.Max(maior, agora[x + 1] = 1 + Math.Min(antes[x], Math.Min(antes[x + 1], agora[x]))); antes = agora; } return Math.Max(1, maior) * k;
        }

        /// <summary>Uma janela: tudo o que ainda falta nela é buraco para o modelo, mas só o pedaço dela (de, ate, cima, baixo) é gravado.</summary>
        static void Janela(Quadro q, bool[] falta, Rede r, int x, int y, int lado, int de, int ate, int cima, int baixo)
        {
            const int L = 512; int w = Math.Min(lado, q.W), h = Math.Min(lado, q.H); x = Math.Clamp(x, 0, q.W - w); y = Math.Clamp(y, 0, q.H - h); double k = Math.Min((double)L / w, (double)L / h); int lw = Math.Min(L, Math.Max(1, (int)Math.Round(w * k))), lh = Math.Min(L, Math.Max(1, (int)Math.Round(h * k)));
            var p = q.Planos(x, y, w, h, lw, lh); var i = new float[3 * L * L]; var mk = new float[L * L]; var marca = new bool[lw * lh];
            for (int v = 0; v < lh; v++) for (int u = 0; u < lw; u++) { int sx0 = x + u * w / lw, sx1 = Math.Min(q.W, Math.Max(sx0 + 1, x + (u + 1) * w / lw)), sy0 = y + v * h / lh, sy1 = Math.Min(q.H, Math.Max(sy0 + 1, y + (v + 1) * h / lh)); for (int b = sy0; b < sy1 && !marca[v * lw + u]; b++) for (int a = sx0; a < sx1; a++) if (falta[b * q.W + a]) { marca[v * lw + u] = true; break; } }
            // uma folga em volta: a sombra e a beirada do que sai não servem de pista
            var gorda = Engordar(marca, lw, lh, 5);
            // o que falta para o quadrado é o espelho da foto, e não preto
            for (int v = 0; v < L; v++) for (int u = 0; u < L; u++) { int a = Espelho(u, lw), b = Espelho(v, lh), o = v * L + u, d = b * lw + a; bool s = gorda[d]; mk[o] = s ? 1 : 0; for (int c = 0; c < 3; c++) i[c * L * L + o] = p[c * lw * lh + d]; }
            var f = r.Rodar(z => z.Min() > -30 && z.Max() < 300 && z.Max() - z.Min() > 0.5, ("image", i, new[] { 1, 3, L, L }), ("mask", mk, new[] { 1, 1, L, L })); var novo = new float[3 * lw * lh]; for (int c = 0; c < 3; c++) for (int v = 0; v < lh; v++) Array.Copy(f, c * L * L + v * L, novo, (c * lh + v) * lw, lw);
            var alfa = new float[lw * lh]; for (int o = 0; o < alfa.Length; o++) alfa[o] = gorda[o] ? 1 : 0; alfa = Caixa(alfa, lw, lh, 2); var grande = Esticar(alfa, lw, lh, w, h); var tres = new float[3][]; for (int c = 0; c < 3; c++) tres[c] = Esticar(novo.AsSpan(c * lw * lh, lw * lh).ToArray(), lw, lh, w, h);
            // ampliado, o que o modelo fez sai liso demais: ganha o mesmo grão da foto em volta
            float grao = k < 0.9 ? Grao(q, falta, x, y, w, h) : 0; int folga = (int)Math.Ceiling(8 / k);
            Parallel.For(0, h, v =>
            {
                int yy = y + v; if (yy < cima - folga || yy >= baixo + folga) return; var sorte = new Random(yy * 7919 + 13);
                for (int u = 0; u < w; u++)
                {
                    int xx = x + u; float a = grande[v * w + u]; if (a <= 0 || xx < de - folga || xx >= ate + folga) continue; int o = yy * q.W + xx; bool minha = xx >= de && xx < ate && yy >= cima && yy < baixo;
                    // a vizinha ainda vai cuidar do que é dela; o que já estava completo não muda
                    if (!minha && falta[o]) continue; float ruido = grao <= 0 ? 0 : (float)((sorte.NextDouble() + sorte.NextDouble() + sorte.NextDouble() - 1.5) * 2 * grao); o *= 4;
                    for (int c = 0; c < 3; c++) q.V[o + c] = (byte)Math.Clamp(q.V[o + c] + (tres[c][v * w + u] + ruido - q.V[o + c]) * a + 0.5f, 0, 255); if (minha && falta[o / 4]) q.V[o + 3] = 255;
                }
            });
            for (int v = Math.Max(cima, 0); v < Math.Min(baixo, q.H); v++) for (int u = Math.Max(de, 0); u < Math.Min(ate, q.W); u++) falta[v * q.W + u] = false;
        }

        /// <summary>O grão da foto em volta (desvio médio em níveis de 0 a 255), medido onde ela é mais lisa.</summary>
        static float Grao(Quadro q, bool[] falta, int x, int y, int w, int h)
        {
            var l = new List<float>(); for (int b = y + 1; b < y + h - 1; b += 3) for (int a = x + 1; a < x + w - 1; a += 3) { int o = b * q.W + a; if (falta[o]) continue; float V(int i) => 0.299f * q.V[i * 4] + 0.587f * q.V[i * 4 + 1] + 0.114f * q.V[i * 4 + 2]; l.Add(Math.Abs(V(o) - (V(o - 1) + V(o + 1) + V(o - q.W) + V(o + q.W)) / 4)); }
            if (l.Count < 50) return 0; l.Sort(); return Math.Min(6, l[l.Count / 3] * 1.6f);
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
