using System;
using System.Numerics;
using System.Threading.Tasks;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// A beirada do recorte do fundo. Num fio de cabelo, cada pixel da foto é uma mistura do cabelo com o que está atrás; tirar o fundo só pela
    /// transparência deixa essa cor velha em volta. Aqui ficam, em tamanho pequeno, a cor do assunto e a do fundo perto de cada ponto, e com
    /// as duas a mistura é desfeita. Medida já por cima da censura: nenhuma cor de embaixo dela entra na conta.
    /// </summary>
    sealed class Franja
    {
        public const int Lado = 1024; readonly int _w, _h; readonly Vector4[] _frente, _fundo;

        public Franja(Imagem im, Mapa m, CensorMap censura)
        {
            double k = Math.Min(1, Lado / (double)Math.Max(im.W, im.H)); int w = _w = Math.Max(1, (int)Math.Round(im.W * k)), h = _h = Math.Max(1, (int)Math.Round(im.H * k)); var cor = new Vector3[w * h]; var alfa = new float[w * h]; var am = new Amostra(im, 1 / k, false);
            Parallel.For(0, h, y => { for (int x = 0; x < w; x++) { double u = (x + 0.5) / w, v = (y + 0.5) / h; int i = y * w + x; var c = am.Em((float)(u * im.W), (float)(v * im.H)); if (censura != null && censura.Em(u * im.W, v * im.H, out var esc) != 0) c = new(esc, 1); cor[i] = new(c.X, c.Y, c.Z); alfa[i] = m.Em(u, v); } });
            // longe, para achar as duas cores mesmo dentro de um cabelo cheio; depois perto, para acompanhar a cor de cada lugar
            double longe = Math.Max(4, Math.Max(w, h) / 40.0), perto = Math.Max(1.5, longe / 8); var f1 = Media(cor, alfa, w, h, longe, false); _fundo = Media(cor, alfa, w, h, longe, true); var limpa = new Vector3[w * h];
            Parallel.For(0, w * h, i => limpa[i] = Desfazer(cor[i], alfa[i], f1[i], _fundo[i])); _frente = Media(limpa, alfa, w, h, perto, false); var f = _frente; Parallel.For(0, w * h, i => { float q = Math.Clamp(f[i].W * 8, 0, 1); f[i] = f1[i] + (f[i] - f1[i]) * q; });
        }

        /// <summary>A cor média em volta, pesada pelo assunto (ou pelo resto).</summary>
        static Vector4[] Media(Vector3[] c, float[] a, int w, int h, double sigma, bool resto)
        {
            var p = new float[4][]; for (int k = 0; k < 4; k++) p[k] = new float[w * h];
            Parallel.For(0, w * h, i => { float v = resto ? 1 - a[i] : a[i]; v = v * v + 1e-5f; p[0][i] = c[i].X * v; p[1][i] = c[i].Y * v; p[2][i] = c[i].Z * v; p[3][i] = v; }); Parallel.For(0, 4, k => Planos.Desfocar(p[k], w, h, sigma));
            var r = new Vector4[w * h]; Parallel.For(0, w * h, i => { float s = 1 / Math.Max(1e-6f, p[3][i]); r[i] = new(p[0][i] * s, p[1][i] * s, p[2][i] * s, p[3][i]); }); return r;
        }
        static Vector3 Desfazer(Vector3 c, float a, Vector4 frente, Vector4 fundo) { Vector3 f = new(frente.X, frente.Y, frente.Z), b = new(fundo.X, fundo.Y, fundo.Z); return Vector3.Clamp(f + a * (c - a * f - (1 - a) * b), Vector3.Zero, Vector3.One); }

        /// <summary>A cor do assunto no ponto (u, v), sem a parte do fundo. Bem dentro dele, é a da foto.</summary>
        public Vector3 Limpa(Vector3 c, float a, double u, double v) => a >= 0.999f ? c : Desfazer(c, a, Em(_frente, u, v), Em(_fundo, u, v));
        Vector4 Em(Vector4[] p, double u, double v)
        {
            float x = Math.Clamp((float)(u * _w - 0.5), 0, _w - 1), y = Math.Clamp((float)(v * _h - 0.5), 0, _h - 1); int i = (int)x, j = (int)y, k = Math.Min(i + 1, _w - 1), m = Math.Min(j + 1, _h - 1); float fx = x - i, fy = y - j;
            return Vector4.Lerp(Vector4.Lerp(p[j * _w + i], p[j * _w + k], fx), Vector4.Lerp(p[m * _w + i], p[m * _w + k], fx), fy);
        }

        /// <summary>O mesmo recorte com a beirada mais macia. Ela só cresce para dentro do assunto.</summary>
        public static Mapa Amaciar(Mapa m, double quanto)
        {
            double k = Math.Min(1, 1200.0 / Math.Max(m.W, m.H)); int w = Math.Max(1, (int)Math.Round(m.W * k)), h = Math.Max(1, (int)Math.Round(m.H * k)); var p = new float[w * h]; Parallel.For(0, h, y => { for (int x = 0; x < w; x++) p[y * w + x] = m.Em((x + 0.5) / w, (y + 0.5) / h); });
            // na beirada da foto o recorte continua para fora: ali não há o que amaciar
            Planos.Desfocar(p, w, h, 0.4 + quanto / 100 * 0.009 * Math.Max(w, h)); var b = new Mapa(w, h); Parallel.For(0, w * h, i => b.V[i] = (byte)(Math.Clamp(2 * p[i] - 1, 0, 1) * 255 + 0.5f));
            var r = new Mapa(m.W, m.H); Parallel.For(0, m.H, y => { for (int x = 0, i = y * m.W; x < m.W; x++, i++) if (m.V[i] > 0) r.V[i] = (byte)Math.Min(m.V[i], b.Em((x + 0.5) / m.W, (y + 0.5) / m.H) * 255 + 0.5f); }); return r;
        }
    }
}
