using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Utilo.Addons.Fotos
{
    /// <summary>Lê uma foto num ponto qualquer, no tamanho pedido. Um para um e no lugar certo, devolve os mesmos bytes do arquivo.</summary>
    sealed class Amostra
    {
        readonly Imagem _im; readonly Imagem.Nivel _n, _m; readonly float _k, _km, _entre, _largo, _norma; readonly bool _opaca, _fino; readonly int _raio;

        /// <param name="reduz">Quantos pixels da foto cabem num pixel de saída.</param>
        /// <param name="fino">Falso enquanto a pessoa mexe: a leitura barata, com quatro vizinhos.</param>
        public Amostra(Imagem im, double reduz, bool fino)
        {
            _im = im; _opaca = im.Opaca; _fino = fino; double l = Math.Log2(Math.Max(1, reduz)); int ultimo = im.Niveis.Length - 1;
            if (fino) { int i = Math.Min((int)(l + 1e-6), ultimo); _n = im.Niveis[i]; _k = 1f / (1 << i); _largo = (float)Math.Max(1, Math.Min(3, reduz / (1 << i))); if (_largo < 1.002f) _largo = 1; _raio = (int)Math.Ceiling(2 * _largo); }
            else { l = Math.Max(0, l - 0.4); int i = Math.Min((int)l, ultimo); _n = im.Niveis[i]; _m = im.Niveis[Math.Min(i + 1, ultimo)]; _k = 1f / (1 << i); _km = 1f / (1 << Math.Min(i + 1, ultimo)); _entre = (float)(l - i); if (_entre < 0.05f || i == ultimo) _m = null; }
            _norma = 1f / (_n.B8 != null ? 255 : 65535);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector4 Cru(Imagem.Nivel n, int x, int y) { int i = (y * n.W + x) * 4; if (n.B8 is { } b) return new(b[i], b[i + 1], b[i + 2], b[i + 3]); var u = n.B16; return new(u[i], u[i + 1], u[i + 2], u[i + 3]); }
        public static Vector4 Ler(Imagem.Nivel n, int x, int y) => Cru(n, x, y) * (n.B8 != null ? 1f / 255 : 1f / 65535);
        static Vector4 Vezes(Vector4 c) => new Vector4(c.X * c.W, c.Y * c.W, c.Z * c.W, c.W);

        /// <summary>A cor em (x, y), em pixels da foto com a origem no canto. Fora dela, a da beirada. RGB sem a transparência multiplicada.</summary>
        public Vector4 Em(float x, float y)
        {
            if (!_fino) { var a = Quatro(_n, x * _k - 0.5f, y * _k - 0.5f); return Fora(_m == null ? a : a + (Quatro(_m, x * _km - 0.5f, y * _km - 0.5f) - a) * _entre); }
            x = x * _k - 0.5f; y = y * _k - 0.5f; int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y); float fx = x - i, fy = y - j;
            if (_largo == 1)
            {
                // já no lugar (a folga é o erro de arredondamento numa foto grande): o pixel dela mesma
                if (fx > 0.996f) { fx = 0; i++; } else if (fx < 0.004f) fx = 0; if (fy > 0.996f) { fy = 0; j++; } else if (fy < 0.004f) fy = 0;
                if (fx == 0 && fy == 0) return Cru(_n, Math.Clamp(i, 0, _n.W - 1), Math.Clamp(j, 0, _n.H - 1)) * _norma;
            }
            Span<float> px = stackalloc float[2 * _raio], py = stackalloc float[2 * _raio]; Pesos(px, fx); Pesos(py, fy); var s = Vector4.Zero;
            for (int b = 0; b < py.Length; b++)
            {
                int yy = Math.Clamp(j + b - _raio + 1, 0, _n.H - 1); var l = Vector4.Zero;
                for (int a = 0; a < px.Length; a++) { var c = Cru(_n, Math.Clamp(i + a - _raio + 1, 0, _n.W - 1), yy) * _norma; l += (_opaca ? c : Vezes(c)) * px[a]; }
                s += l * py[b];
            }
            return Fora(s);
        }

        void Pesos(Span<float> p, float f)
        {
            float s = 0; for (int i = 0; i < p.Length; i++) s += p[i] = Catmull(Math.Abs(i - _raio + 1 - f) / _largo);
            for (int i = 0; i < p.Length; i++) p[i] /= s;
        }
        static float Catmull(float x) => x < 1 ? (1.5f * x - 2.5f) * x * x + 1 : x < 2 ? ((-0.5f * x + 2.5f) * x - 4) * x + 2 : 0;

        Vector4 Quatro(Imagem.Nivel n, float x, float y)
        {
            int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y); float fx = x - i, fy = y - j; int a = Math.Clamp(i, 0, n.W - 1), b = Math.Clamp(i + 1, 0, n.W - 1), c = Math.Clamp(j, 0, n.H - 1), d = Math.Clamp(j + 1, 0, n.H - 1);
            Vector4 p = Cru(n, a, c) * _norma, q = Cru(n, b, c) * _norma, r = Cru(n, a, d) * _norma, s = Cru(n, b, d) * _norma; if (!_opaca) { p = Vezes(p); q = Vezes(q); r = Vezes(r); s = Vezes(s); }
            p += (q - p) * fx; r += (s - r) * fx; return p + (r - p) * fy;
        }

        Vector4 Fora(Vector4 s)
        {
            if (!_opaca) { if (s.W <= 0.0005f) return Vector4.Zero; s = new(s.X / s.W, s.Y / s.W, s.Z / s.W, s.W); } else s.W = 1;
            return Vector4.Clamp(s, Vector4.Zero, Vector4.One);
        }
    }
}
