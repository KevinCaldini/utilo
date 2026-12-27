using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Os traços do pincel como um mapa. Pintando, só o último traço muda: o mapa dos anteriores fica guardado e ele entra por cima.
    /// </summary>
    static class BrushRaster
    {
        const int Lado = 1536;
        static readonly LinkedList<(Serie<Traco> T, double Pena, int W, int H, Mapa M)> _guardados = new();

        public static void Limpar() { lock (_guardados) _guardados.Clear(); }

        /// <param name="w">Tamanho da foto: o mapa tem a mesma proporção.</param>
        /// <param name="pena">De 0 (beirada seca) a 100.</param>
        public static Mapa De(Serie<Traco> t, double w, double h, double pena)
        {
            double k = Math.Min(1, Lado / Math.Max(w, h)); int mw = Math.Max(1, (int)Math.Round(w * k)), mh = Math.Max(1, (int)Math.Round(h * k));
            lock (_guardados)
            {
                if (Achar(t, pena, mw, mh) is { } pronto) return pronto;
                var m = new Mapa(mw, mh); int de = 0;
                if (t.Count > 1 && Achar(new(t.Take(t.Count - 1).ToArray()), pena, mw, mh) is { } antes) { antes.V.CopyTo(m.V, 0); de = t.Count - 1; }
                else if (t.Count > 1)
                {
                    for (int i = 0; i < t.Count - 1; i++) Riscar(m, t[i], pena);
                    Guardar(new(t.Take(t.Count - 1).ToArray()), pena, new Mapa(mw, mh, (byte[])m.V.Clone())); de = t.Count - 1;
                }
                for (int i = de; i < t.Count; i++) Riscar(m, t[i], pena);
                Guardar(t, pena, m); return m;
            }
        }

        static Mapa Achar(Serie<Traco> t, double pena, int w, int h)
        {
            for (var n = _guardados.First; n != null; n = n.Next) if (n.Value.Pena == pena && n.Value.W == w && n.Value.H == h && n.Value.T == t) { _guardados.Remove(n); _guardados.AddFirst(n); return n.Value.M; }
            return null;
        }
        static void Guardar(Serie<Traco> t, double pena, Mapa m) { _guardados.AddFirst((t, pena, m.W, m.H, m)); while (_guardados.Count > 8) _guardados.RemoveLast(); }

        static void Riscar(Mapa m, Traco t, double pena)
        {
            if (t.Pontos.Count == 0) return;
            double r = Math.Max(0.75, t.Raio * Math.Min(m.W, m.H)), dentro = r * (1 - Math.Clamp(pena, 0, 100) / 100 * 0.95), faixa = Math.Max(1, r - dentro);
            var p = t.Pontos.Select(q => (X: q.X * m.W - 0.5, Y: q.Y * m.H - 0.5)).ToArray();
            int y0 = Math.Max(0, (int)Math.Floor(p.Min(q => q.Y) - r - 1)), y1 = Math.Min(m.H - 1, (int)Math.Ceiling(p.Max(q => q.Y) + r + 1)), n = Math.Max(1, p.Length - 1);
            if (y1 < y0) return;
            Parallel.For(y0, y1 + 1, y =>
            {
                // a menor distância de cada ponto da linha até o traço inteiro: passar duas vezes no mesmo lugar não soma
                Span<float> d = m.W <= 4096 ? stackalloc float[m.W] : new float[m.W]; d.Fill(float.MaxValue); int de = m.W, ate = -1;
                for (int i = 0; i < n; i++)
                {
                    var a = p[i]; var b = p[Math.Min(i + 1, p.Length - 1)]; if (y < Math.Min(a.Y, b.Y) - r - 1 || y > Math.Max(a.Y, b.Y) + r + 1) continue;
                    double vx = b.X - a.X, vy = b.Y - a.Y, l = vx * vx + vy * vy; int x0 = Math.Max(0, (int)(Math.Min(a.X, b.X) - r - 1)), x1 = Math.Min(m.W - 1, (int)(Math.Max(a.X, b.X) + r + 2));
                    for (int x = x0; x <= x1; x++)
                    {
                        double q = l == 0 ? 0 : Math.Clamp(((x - a.X) * vx + (y - a.Y) * vy) / l, 0, 1), dx = x - a.X - q * vx, dy = y - a.Y - q * vy; float s = (float)(dx * dx + dy * dy);
                        if (s < d[x]) d[x] = s;
                    }
                    de = Math.Min(de, x0); ate = Math.Max(ate, x1);
                }
                for (int x = de; x <= ate; x++)
                {
                    if (d[x] == float.MaxValue) continue;
                    double g = Math.Clamp((dentro + faixa - Math.Sqrt(d[x])) / faixa, 0, 1); g = g * g * (3 - 2 * g); ref byte v = ref m.V[y * m.W + x];
                    v = t.Apaga ? (byte)Math.Round(v * (1 - g)) : Math.Max(v, (byte)Math.Round(255 * g));
                }
            });
        }
    }
}
