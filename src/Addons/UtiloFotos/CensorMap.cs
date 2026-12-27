using System;
using System.Collections.Generic;
using System.Numerics;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// O que esconde partes de uma foto. A troca acontece na leitura do pixel, antes de qualquer ajuste: nada do que está embaixo chega à
    /// nitidez, ao desfoque ou às guias, e por isso nada sobra nas beiradas. O desfoque e os quadrados saem de uma redução minúscula da área,
    /// então o arquivo não tem mais do que aquelas poucas cores. A tarja é uma cor só, posta de novo no fim para sair exata.
    /// </summary>
    sealed class CensorMap
    {
        sealed class Uma { public Censura C; public double X0, Y0, X1, Y1, Celula; public int Cols, Lins; public Vector3[] Cores; public Mapa Pincel; public Vector3 Lisa; }
        readonly List<Uma> _v = new();
        readonly double _w, _h;

        /// <param name="folga">Quantos pixels da foto a mais em volta: numa redução, o pixel de fora também lê um pouco do de dentro.</param>
        public CensorMap(Serie<Censura> cs, Imagem im, double folga)
        {
            _w = im.W; _h = im.H;
            foreach (var c in cs)
            {
                var u = new Uma { C = c, Lisa = Tom.Cor(c.Cor) }; double x = c.X * _w, y = c.Y * _h, w = c.W * _w, h = c.H * _h;
                if (c.Traco is { } t)
                {
                    if (t.Pontos.Count == 0) continue;
                    double r = t.Raio * Math.Min(_w, _h) + 1, a = double.MaxValue, b = a, d = double.MinValue, e = d; foreach (var p in t.Pontos) { a = Math.Min(a, p.X * _w); b = Math.Min(b, p.Y * _h); d = Math.Max(d, p.X * _w); e = Math.Max(e, p.Y * _h); }
                    x = a - r; y = b - r; w = d - a + 2 * r; h = e - b + 2 * r; u.Pincel = BrushRaster.De(new Serie<Traco>(t with { Raio = t.Raio + folga / Math.Min(_w, _h) }), _w, _h, 0);
                }
                u.X0 = x - folga; u.Y0 = y - folga; u.X1 = x + w + folga; u.Y1 = y + h + folga; if (u.X1 <= u.X0 || u.Y1 <= u.Y0) continue;
                if (c.Tipo != TipoDeCensura.Tarja)
                {
                    // de 9 a 3 quadros no lado menor; nunca menos que 1,2 % da foto, para uma caixa pequena não deixar ler
                    double lado = c.Traco is { } k ? 2 * k.Raio * Math.Min(_w, _h) : Math.Min(w, h), partes = 9 - 6 * Math.Clamp(c.Forca, 0, 100) / 100;
                    u.Celula = Math.Max(Math.Max(lado / partes, 0.012 * Math.Min(_w, _h)), 4); u.Cols = (int)Math.Ceiling((u.X1 - u.X0) / u.Celula); u.Lins = (int)Math.Ceiling((u.Y1 - u.Y0) / u.Celula);
                    u.Cores = new Vector3[u.Cols * u.Lins]; for (int j = 0; j < u.Lins; j++) for (int i = 0; i < u.Cols; i++) u.Cores[j * u.Cols + i] = Media(im, u.X0 + i * u.Celula, u.Y0 + j * u.Celula, u.Celula);
                }
                _v.Add(u);
            }
        }
        public bool Nenhuma => _v.Count == 0;

        /// <summary>A cor média de um quadrado da foto.</summary>
        static Vector3 Media(Imagem im, double x, double y, double lado)
        {
            int l = 0; while (l + 1 < im.Niveis.Length && lado / (1 << (l + 1)) >= 6) l++;
            var n = im.Niveis[l]; double k = 1.0 / (1 << l); var s = Vector4.Zero; int q = 0;
            for (int j = (int)Math.Floor(y * k); j < Math.Max((y + lado) * k, Math.Floor(y * k) + 1); j++) for (int i = (int)Math.Floor(x * k); i < Math.Max((x + lado) * k, Math.Floor(x * k) + 1); i++)
            { var p = Amostra.Ler(n, Math.Clamp(i, 0, n.W - 1), Math.Clamp(j, 0, n.H - 1)); s += new Vector4(p.X * p.W, p.Y * p.W, p.Z * p.W, p.W); q++; }
            return s.W <= 0 ? Vector3.Zero : new Vector3(s.X, s.Y, s.Z) / s.W;
        }

        /// <summary>O ponto (x, y), em pixels da foto, está escondido? Devolve 0 (não), 1 (desfoque ou quadrados) ou 2 (tarja).</summary>
        public int Em(double x, double y, out Vector3 cor)
        {
            cor = default;
            for (int i = _v.Count - 1; i >= 0; i--)
            {
                var u = _v[i]; if (x < u.X0 || y < u.Y0 || x >= u.X1 || y >= u.Y1 || u.Pincel != null && u.Pincel.Em(x / _w, y / _h) < 0.02f) continue;
                switch (u.C.Tipo)
                {
                    case TipoDeCensura.Tarja: cor = u.Lisa; return 2;
                    case TipoDeCensura.Pixelar: cor = u.Cores[Math.Min(u.Lins - 1, (int)((y - u.Y0) / u.Celula)) * u.Cols + Math.Min(u.Cols - 1, (int)((x - u.X0) / u.Celula))]; return 1;
                    default: cor = Macio(u, (x - u.X0) / u.Celula - 0.5, (y - u.Y0) / u.Celula - 0.5); return 1;
                }
            }
            return 0;
        }

        /// <summary>Entre os quadros, por uma B-spline: sem nenhuma aresta deles à vista.</summary>
        static Vector3 Macio(Uma u, double x, double y)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y); float fx = (float)(x - i), fy = (float)(y - j); Span<float> a = stackalloc float[4], b = stackalloc float[4]; Pesos(fx, a); Pesos(fy, b); var s = Vector3.Zero;
            for (int m = 0; m < 4; m++) for (int n = 0; n < 4; n++) s += u.Cores[Math.Clamp(j + m - 1, 0, u.Lins - 1) * u.Cols + Math.Clamp(i + n - 1, 0, u.Cols - 1)] * (a[n] * b[m]);
            return s;
        }
        static void Pesos(float t, Span<float> p) { float t2 = t * t, t3 = t2 * t; p[0] = (1 - 3 * t + 3 * t2 - t3) / 6; p[1] = (4 - 6 * t2 + 3 * t3) / 6; p[2] = (1 + 3 * t + 3 * t2 - 3 * t3) / 6; p[3] = t3 / 6; }
    }
}
