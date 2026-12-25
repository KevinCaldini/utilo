using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;

namespace Utilo.Addons.Fotos
{
    /// <summary>As molduras que não são foto: cor, gradiente, borda e texto. Tudo é conta, em qualquer tamanho sai com a curva lisa.</summary>
    static class Formas
    {
        /// <summary>A distância até a beirada de um retângulo de cantos redondos, em pixels do projeto: negativa por dentro.</summary>
        public static double Distancia(double x, double y, double w, double h, double raio)
        {
            double qx = Math.Abs(x - w / 2) - w / 2 + raio, qy = Math.Abs(y - h / 2) - h / 2 + raio, a = Math.Max(qx, 0), b = Math.Max(qy, 0);
            return (a > 0 && b > 0 ? Math.Sqrt(a * a + b * b) : a + b) + Math.Min(Math.Max(qx, qy), 0) - raio;
        }
        /// <summary>Quanto do pixel está dentro.</summary>
        public static float Cobertura(double x, double y, double w, double h, double raio, double escala)
        {
            // canto reto: cada lado conta por si, senão a beirada que cai no meio de um pixel sai errada nas quinas
            if (raio <= 0) return (float)(Lado(x, w, escala) * Lado(y, h, escala));
            return (float)Math.Clamp(0.5 - Distancia(x, y, w, h, raio) * escala, 0, 1);
        }
        static double Lado(double x, double w, double e) => Math.Clamp(Math.Min((w - x) * e, 0.5) + Math.Min(x * e, 0.5), 0, 1);

        public static Azulejo Pintar(Camada c, Vista vista, int x0, int y0, int w, int h, CancellationToken t)
        {
            if (c.Tipo == TipoDeCamada.Texto) return Texto(c, vista, x0, y0, w, h);
            var para = vista.ParaMundo.Depois(Geometria.ParaCamada(c)); var p = new Vector4[w * h]; double e = vista.Escala, raio = Math.Clamp(c.Raio, 0, Math.Min(c.W, c.H) / 2), g = c.Borda == null ? 0 : Math.Clamp(c.Espessura, 0, Math.Min(c.W, c.H) / 2);
            var borda = new Vector4(Tom.Cor(c.Borda), 1); Vector4? liso = c.Cor == null ? null : new Vector4(Tom.Cor(c.Cor), 1); var rampa = c.Tipo == TipoDeCamada.Gradiente && c.Gradiente != null ? new Rampa(c.Gradiente, c.W, c.H) : null; float op = (float)c.Opacidade;
            Parallel.For(0, h, new ParallelOptions { CancellationToken = t }, j =>
            {
                for (int i = 0; i < w; i++)
                {
                    var l = para.De(x0 + i, y0 + j); float fora = Cobertura(l.X, l.Y, c.W, c.H, raio, e); if (fora <= 0) continue;
                    var v = rampa != null ? rampa.Em(l.X, l.Y, x0 + i, y0 + j) : liso ?? Vector4.Zero;
                    if (g > 0) { float dentro = c.W > 2 * g && c.H > 2 * g ? Cobertura(l.X - g, l.Y - g, c.W - 2 * g, c.H - 2 * g, Math.Max(0, raio - g), e) : 0; v += (borda - v) * (1 - dentro); }
                    p[j * w + i] = v * (fora * op);
                }
            });
            return new Azulejo { X = x0, Y = y0, W = w, H = h, P = p };
        }

        sealed class Rampa
        {
            readonly Vector4[] _v = new Vector4[513]; readonly double _w, _h, _dx, _dy, _meio; readonly bool _radial, _lisa;
            public Rampa(Gradiente g, double w, double h)
            {
                _w = w; _h = h; _radial = g.Radial; var (s, c) = Math.SinCos(g.Angulo * Math.PI / 180); _dx = c; _dy = s; _meio = Math.Max(1e-6, (Math.Abs(c) * w + Math.Abs(s) * h) / 2);
                var p = g.Paradas.OrderBy(x => x.Onde).ToArray(); Vector4 Cor(Parada x) { float a = (float)Math.Clamp(x.Alfa, 0, 1); return new(Tom.Cor(x.Cor) * a, a); }
                for (int i = 0; i <= 512; i++)
                {
                    double t = i / 512.0; if (p.Length == 0) continue; int k = 0; while (k < p.Length - 1 && t > p[k + 1].Onde) k++;
                    if (t <= p[0].Onde || k == p.Length - 1) { _v[i] = Cor(t <= p[0].Onde ? p[0] : p[^1]); continue; }
                    _v[i] = Vector4.Lerp(Cor(p[k]), Cor(p[k + 1]), (float)((t - p[k].Onde) / Math.Max(1e-6, p[k + 1].Onde - p[k].Onde)));
                }
                _lisa = p.All(x => x.Cor == p[0].Cor && x.Alfa == p[0].Alfa);
            }
            public Vector4 Em(double x, double y, int px, int py)
            {
                double t = _radial ? Math.Sqrt(Math.Pow((x - _w / 2) / (_w / 2), 2) + Math.Pow((y - _h / 2) / (_h / 2), 2)) / Math.Sqrt(2) : ((x - _w / 2) * _dx + (y - _h / 2) * _dy) / _meio / 2 + 0.5;
                float f = (float)Math.Clamp(t, 0, 1) * 512; int i = Math.Min(511, (int)f); var v = Vector4.Lerp(_v[i], _v[i + 1], f - i); if (_lisa || v.W <= 0) return v;
                // meio degrau de ruído fixo: sem ele uma passagem longa sai em faixas nos 8 bits do arquivo
                uint n = (uint)px * 0x9E3779B1u ^ (uint)py * 0x85EBCA77u; n ^= n >> 15; n *= 0x2C1B3C6Du; n ^= n >> 13; float r = ((n & 0xFFFF) / 65535f - 0.5f) * 0.98f / 255; var q = v + new Vector4(r);
                q.W = Math.Clamp(q.W, 0, 1); return new(Math.Clamp(q.X, 0, q.W), Math.Clamp(q.Y, 0, q.W), Math.Clamp(q.Z, 0, q.W), q.W);
            }
        }

        static Azulejo Texto(Camada c, Vista vista, int x0, int y0, int w, int h)
        {
            var z = new Azulejo { X = x0, Y = y0, W = w, H = h, P = new Vector4[w * h] };
            using var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul)); using (var tela = new SKCanvas(b))
            {
                tela.Clear(SKColors.Transparent); tela.Translate(-x0, -y0); tela.Scale((float)vista.Escala); tela.Translate((float)-vista.X, (float)-vista.Y);
                tela.Translate((float)(c.X + c.W / 2), (float)(c.Y + c.H / 2)); tela.RotateDegrees((float)c.Giro); tela.Translate((float)(-c.W / 2), (float)(-c.H / 2)); TextLayout.Desenhar(tela, c.Letra ?? new Letra(), c.W, c.H);
            }
            float k = (float)c.Opacidade / 255; int linha = b.RowBytes; IntPtr onde = b.GetPixels();
            unsafe { byte* s = (byte*)onde; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { byte* q = s + y * linha + x * 4; if (q[3] != 0) z.P[y * w + x] = new Vector4(q[0], q[1], q[2], q[3]) * k; } }
            return z;
        }
    }
}
