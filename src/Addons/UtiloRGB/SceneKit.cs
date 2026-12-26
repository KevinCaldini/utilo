using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// As ferramentas das cenas (<see cref="PresetScenes"/>): halos, degradês, traços com brilho e o acaso que dá sempre o mesmo. Tudo em vetores,
    /// então a borda é lisa em qualquer escala da tela. Os pincéis prontos ficam guardados: desenhar um quadro quase não cria nada.
    /// </summary>
    static class SceneKit
    {
        const int Guardados = 6000;
        static readonly Dictionary<(uint, int), Brush> _halos = [], _lisos = [];
        static readonly Dictionary<(uint, int, int), Pen> _penas = [];

        // cor em degraus de 4 e força em 64 passos: a diferença não se vê, e o mesmo pincel serve a muitos quadros
        static uint Chave(Color c) => (uint)(c.R >> 2 << 16 | c.G >> 2 << 8 | c.B >> 2);
        static int Passo(double a) => (int)(Math.Clamp(a, 0, 1) * 64 + 0.5);
        static Color Com(Color c, double a) => Color.FromArgb((byte)(Math.Clamp(a, 0, 1) * 255 + 0.5), c.R, c.G, c.B);

        /// <summary>Uma bola de luz que se desfaz para as bordas, sem beirada.</summary>
        public static void Halo(DrawingContext d, double x, double y, double rx, double ry, Color c, double a)
        {
            int p = Passo(a); if (p == 0 || rx <= 0 || ry <= 0) return;
            var k = (Chave(c), p);
            if (!_halos.TryGetValue(k, out var b))
            {
                if (_halos.Count > Guardados) _halos.Clear();
                double f = p / 64.0; var g = new GradientStopCollection(7);
                foreach (var (onde, q) in new[] { (0.0, 1.0), (0.18, 0.88), (0.36, 0.62), (0.54, 0.34), (0.72, 0.13), (0.87, 0.03), (1.0, 0.0) }) g.Add(new GradientStop(Com(c, f * q), onde));
                b = new RadialGradientBrush(g); b.Freeze(); _halos[k] = b;
            }
            d.DrawEllipse(b, null, new Point(x, y), rx, ry);
        }

        public static Brush Liso(Color c, double a = 1)
        {
            var k = (Chave(c), Passo(a)); if (_lisos.TryGetValue(k, out var b)) return b;
            if (_lisos.Count > Guardados) _lisos.Clear();
            b = new SolidColorBrush(Com(c, k.Item2 / 64.0)); b.Freeze(); return _lisos[k] = b;
        }

        public static void Bola(DrawingContext d, double x, double y, double r, Color c, double a = 1) { if (Passo(a) > 0) d.DrawEllipse(Liso(c, a), null, new Point(x, y), r, r); }

        public static Pen Pena(Color c, double a, double grossa)
        {
            var k = (Chave(c), Passo(a), (int)(grossa * 8 + 0.5)); if (_penas.TryGetValue(k, out var p)) return p;
            if (_penas.Count > Guardados) _penas.Clear();
            p = new Pen(Liso(c, a), Math.Max(1, k.Item3) / 8.0) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return _penas[k] = p;
        }

        /// <summary>De cima para baixo (ou da esquerda para a direita).</summary>
        public static Brush Degrade(bool deitado, params (Color Cor, double Onde)[] cores)
        {
            var g = new GradientStopCollection(cores.Length); foreach (var (c, o) in cores) g.Add(new GradientStop(c, o));
            var b = new LinearGradientBrush(g, new Point(0, 0), deitado ? new Point(1, 0) : new Point(0, 1)); b.Freeze(); return b;
        }

        /// <summary>Um traço de néon: a luz larga e fraca por fora, o miolo quase branco por dentro.</summary>
        public static void Neon(Color c, double a, double u, Action<Pen> traca, double miolo = 1.7)
        {
            traca(Pena(c, a * 0.09, 17 * u)); traca(Pena(c, a * 0.17, 10 * u)); traca(Pena(c, a * 0.60, 5 * u)); traca(Pena(Claro(c, 0.50), a, miolo * u));
        }

        // ---------------- cores ----------------

        public static Color Escuro(Color c, double f) => Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));
        public static Color Claro(Color c, double t) => Meio(c, Colors.White, t);
        public static Color Meio(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0, 1);
            byte C(byte x, byte y) => (byte)(Math.Sqrt(x * x * (1 - t) + y * y * t) + 0.5);
            return Color.FromRgb(C(a.R, b.R), C(a.G, b.G), C(a.B, b.B));
        }
        /// <summary>A cor de número n, dando a volta.</summary>
        public static Color Da(Color[] c, long n) => c[(int)((n % c.Length + c.Length) % c.Length)];
        /// <summary>Da primeira à última cor, sem dar a volta.</summary>
        public static Color Reta(Color[] c, double p) { p = Math.Clamp(p, 0, 1) * (c.Length - 1); int i = Math.Min((int)p, Math.Max(0, c.Length - 2)); return c.Length == 1 ? c[0] : Meio(c[i], c[i + 1], p - i); }

        // ---------------- acaso e tempo ----------------

        /// <summary>De 0 a 1, sempre o mesmo para os mesmos números.</summary>
        public static double Acaso(long n, int semente)
        {
            uint h = (uint)n * 374761393u + (uint)semente * 668265263u; h = (h ^ h >> 13) * 1274126177u; h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216.0;
        }
        public static double Sen(double voltas) => Math.Sin(voltas * Math.PI * 2);
        /// <summary>A parte depois da vírgula, também dos negativos.</summary>
        public static double Resto(double v) => v - Math.Floor(v);
        public static double Suave(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

        /// <summary>Um desenho fechado ou uma linha, ponto a ponto.</summary>
        public static Geometry Forma(bool fechada, IReadOnlyList<Point> p, bool curva = false)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(p[0], fechada, fechada); for (int i = 1; i < p.Count; i++) c.LineTo(p[i], true, curva); }
            g.Freeze(); return g;
        }
    }
}
