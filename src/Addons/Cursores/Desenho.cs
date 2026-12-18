using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Cursores
{
    /// <summary>Um dos estilos de cursor (o desenho; as cores vêm do tema ou da pessoa).</summary>
    public sealed class CursorStyle
    {
        public string Id, Name;
        public CursorStyle(string id, string name) { Id = id; Name = name; }
    }

    public static class Styles
    {
        public static readonly CursorStyle[] All =
        {
            new("fluente", "Fluente"),
            new("conceito", "Conceito Utilo"),
            new("origami", "Origami"),
            new("dardo", "Dardo"),
            new("argila", "Argila"),
            new("obsidiana", "Obsidiana"),
            new("gatinho", "Gatinho"),
            new("vidro", "Vidro"),
            new("contorno", "Contorno"),
            new("aurora", "Aurora"),
        };

        public static CursorStyle Find(string id) => All.FirstOrDefault(s => s.Id == id);
    }

    /// <summary>Cores de um conjunto: preenchimento, borda (fina, acinzentada) e destaque (anel de espera).</summary>
    public readonly struct Palette
    {
        public readonly Color Fill, Border, Accent;
        public Palette(Color fill, Color border, Color accent) { Fill = fill; Border = border; Accent = accent; }

        // claro: branco com borda cinza suave; escuro: grafite azulado (o tom da Mica escura), nunca preto puro
        public static readonly Palette Light = new(Tint.Parse("#FFFFFF"), Tint.Parse("#8A929E"), Tint.Parse("#0078D4"));
        public static readonly Palette Dark = new(Tint.Parse("#2C323C"), Tint.Parse("#9AA6B6"), Tint.Parse("#4CC2FF"));

        public static Palette For(Config c, bool systemLight) => c.Mode switch
        {
            "claro" => Light,
            "escuro" => Dark,
            "cor" => new Palette(Tint.Parse(c.Fill), Tint.Parse(c.Border), Tint.Saturated(Tint.Parse(c.Fill)) ? Tint.Parse(c.Fill) : Tint.Parse("#4CC2FF")),
            // automático: contraste com o tema (Windows escuro → cursor claro; Windows claro → cursor escuro)
            _ => systemLight ? Dark : Light,
        };
    }

    public static class Tint
    {
        public static bool Valid(string hex) => hex != null && hex.Length == 7 && hex[0] == '#' && int.TryParse(hex[1..], NumberStyles.HexNumber, null, out _);
        public static Color Parse(string hex) => Valid(hex) ? (Color)ColorConverter.ConvertFromString(hex) : Colors.White;
        public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
            (byte)Math.Round(a.A + (b.A - a.A) * t), (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
        public static Color Lighter(Color c, double t) => Mix(c, Color.FromArgb(c.A, 255, 255, 255), t);
        public static Color Darker(Color c, double t) => Mix(c, Color.FromArgb(c.A, 0, 0, 0), t);
        public static Color Alpha(Color c, double a) => Color.FromArgb((byte)Math.Round(255 * a), c.R, c.G, c.B);
        public static double Luma(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;
        public static bool Saturated(Color c) => Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)) > 60;
        /// <summary>Faceta/sombra: escurece cor clara e clareia cor escura (sempre visível).</summary>
        public static Color Shade(Color c, double t) => Luma(c) > 0.35 ? Darker(c, t) : Lighter(c, t);
    }

    /// <summary>Os estados do cursor no Windows (nomes das chaves em HKCU\Control Panel\Cursors).</summary>
    public static class Roles
    {
        public static readonly string[] All =
        {
            "Arrow", "Help", "AppStarting", "Wait", "Crosshair", "IBeam", "NWPen", "No",
            "SizeNS", "SizeWE", "SizeNWSE", "SizeNESW", "SizeAll", "UpArrow", "Hand", "Pin", "Person",
        };

        public static bool Animated(string role) => role is "Wait" or "AppStarting";
    }

    /// <summary>
    /// Desenha os cursores a partir de formas vetoriais (numa grade de 32 unidades) com o estilo e as cores pedidas.
    /// Nada é imagem pronta: qualquer cor ou tamanho sai na hora.
    /// </summary>
    public static class Painter
    {
        public const int Frames = 20; // anel de espera: uma volta em 1 segundo (20 quadros de 50 ms)

        enum Kind { Body, Accent, Track }

        sealed class Layer
        {
            public Geometry Geo; public Kind Kind;
            public Layer(Geometry g, Kind k) { Geo = g; Kind = k; }
        }

        /// <summary>Ponto quente (onde o clique acontece), na grade de 32.</summary>
        public static Point Hotspot(string role, string style) => role switch
        {
            "Arrow" or "Help" or "AppStarting" or "Pin" or "Person" => ArrowTip(style),
            "Hand" => style == "gatinho" ? new Point(12.4, 5.2) : new Point(11.6, 2.6),
            "UpArrow" => new Point(16, 3),
            "NWPen" => new Point(7.4, 24.6),
            _ => new Point(16, 16),
        };

        static Point ArrowTip(string style) => style switch
        {
            "conceito" => new Point(4.6, 3.6),
            "dardo" => new Point(4.3, 3.1),
            _ => new Point(4.5, 3.4),
        };

        // ---------------- formas ----------------

        /// <summary>Polígono com cantos arredondados (cada canto com o próprio raio).</summary>
        static Geometry Round(Point[] p, params double[] r)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                int n = p.Length;
                Point Cut(int i, int toward, double rr)
                {
                    var v = p[toward] - p[i];
                    double len = v.Length;
                    double d = Math.Min(rr, len / 2);
                    v.Normalize();
                    return p[i] + v * d;
                }
                for (int i = 0; i < n; i++)
                {
                    double ri = r.Length == 0 ? 0 : r[Math.Min(i, r.Length - 1)];
                    var a = Cut(i, (i + n - 1) % n, ri);
                    var b = Cut(i, (i + 1) % n, ri);
                    if (i == 0) c.BeginFigure(a, true, true); else c.LineTo(a, true, true);
                    c.QuadraticBezierTo(p[i], b, true, true);
                }
            }
            g.Freeze();
            return g;
        }

        static Point[] P(params double[] xy)
        {
            var p = new Point[xy.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = new Point(xy[i * 2], xy[i * 2 + 1]);
            return p;
        }

        static Geometry Rect(double x, double y, double w, double h, double r) => new RectangleGeometry(new System.Windows.Rect(x, y, w, h), r, r);
        static Geometry Circle(double cx, double cy, double r) => new EllipseGeometry(new Point(cx, cy), r, r);
        static Geometry Ring(double cx, double cy, double r, double t) => Geometry.Combine(Circle(cx, cy, r), Circle(cx, cy, r - t), GeometryCombineMode.Exclude, null);

        static Geometry Union(params Geometry[] gs)
        {
            Geometry acc = gs[0];
            for (int i = 1; i < gs.Length; i++) acc = Geometry.Combine(acc, gs[i], GeometryCombineMode.Union, null);
            return acc;
        }

        static Geometry Moved(Geometry g, Transform t)
        {
            var c = g.Clone();
            c.Transform = t;
            return c.GetFlattenedPathGeometry();
        }

        static Geometry Rotated(Geometry g, double deg, double cx = 16, double cy = 16) => Moved(g, new RotateTransform(deg, cx, cy));

        /// <summary>A seta, sem a cauda, com os cantos arredondados (o desenho de cada estilo).</summary>
        static Geometry Arrow(string style)
        {
            switch (style)
            {
                case "conceito":
                    return Round(P(4.5, 2.5, 5.2, 21.5, 10.6, 16.8, 18.6, 16.2), 2.0, 3.2, 2.4, 3.2);
                case "dardo":
                    return Round(P(4, 2.5, 6.6, 22.8, 9.8, 15.2, 18.4, 13.2), 1.1, 1.5, 1.2, 1.5);
                case "gatinho":
                    var body = Round(P(4, 2.5, 4, 23, 9.2, 18.2, 16.6, 17.6), 1.4, 2.2, 1.6, 2.2);
                    // orelhinhas na borda de cima da seta
                    var ear1 = Round(P(6.9, 7.0, 11.9, 5.3, 9.6, 10.3), 0.8, 1.3, 0.8);
                    var ear2 = Round(P(10.0, 10.6, 14.9, 8.7, 12.6, 13.8), 0.8, 1.3, 0.8);
                    return Union(body, ear1, ear2);
                default:
                    return Round(P(4, 2.5, 4, 23, 9.2, 18.2, 16.6, 17.6), 1.4, 2.2, 1.6, 2.2);
            }
        }

        /// <summary>Seta menor para os cursores com um selo no canto (ajuda, alfinete, pessoa, trabalhando).</summary>
        static Geometry SmallArrow(string style) => Moved(Arrow(style), new ScaleTransform(0.86, 0.86, 4.5, 3.4));

        static Geometry Hand(string style)
        {
            if (style == "gatinho")
            {
                // patinha: almofada e quatro dedinhos
                return Union(
                    new EllipseGeometry(new Point(16, 21.5), 7.4, 6.2),
                    new EllipseGeometry(new Point(7.8, 13.6), 2.6, 3.2),
                    new EllipseGeometry(new Point(12.4, 8.6), 2.7, 3.4),
                    new EllipseGeometry(new Point(19.6, 8.6), 2.7, 3.4),
                    new EllipseGeometry(new Point(24.2, 13.6), 2.6, 3.2));
            }
            var thumb = Rotated(Rect(3.2, 16.4, 8.4, 4.5, 2.25), 38, 10, 18.6);
            return Union(
                Rect(9.4, 1.8, 4.4, 16.4, 2.2),
                Rect(13.4, 9.0, 4.1, 9.5, 2.05),
                Rect(17.1, 10.2, 3.9, 9.0, 1.95),
                Rect(20.6, 11.8, 3.5, 8.0, 1.75),
                Rect(8.0, 13.2, 16.1, 15.4, 5.2),
                thumb);
        }

        static Geometry IBeam() => Union(Rect(15.1, 6.2, 1.8, 19.6, 0.6), Rect(11.6, 4.4, 8.8, 2.0, 1.0), Rect(11.6, 25.6, 8.8, 2.0, 1.0));

        static Geometry Cross() => Union(
            Ring(16, 16, 8.2, 1.6),
            Rect(15.2, 2.8, 1.6, 7.0, 0.8), Rect(15.2, 22.2, 1.6, 7.0, 0.8),
            Rect(2.8, 15.2, 7.0, 1.6, 0.8), Rect(22.2, 15.2, 7.0, 1.6, 0.8),
            Circle(16, 16, 1.3));

        static Geometry DoubleNS(double len = 1)
        {
            double top = 16 - 13.5 * len, bottom = 16 + 13.5 * len;
            return Union(
                Rect(14.8, top + 5, 2.4, bottom - top - 10, 0.6),
                Round(P(16, top, 22.2, top + 7.2, 9.8, top + 7.2), 1.0, 1.6, 1.6),
                Round(P(16, bottom, 9.8, bottom - 7.2, 22.2, bottom - 7.2), 1.0, 1.6, 1.6));
        }

        static Geometry Move() => Union(
            Rect(14.9, 7, 2.2, 18, 0.5), Rect(7, 14.9, 18, 2.2, 0.5),
            Round(P(16, 2.4, 21, 8.2, 11, 8.2), 0.9, 1.4, 1.4),
            Round(P(16, 29.6, 11, 23.8, 21, 23.8), 0.9, 1.4, 1.4),
            Round(P(2.4, 16, 8.2, 11, 8.2, 21), 0.9, 1.4, 1.4),
            Round(P(29.6, 16, 23.8, 21, 23.8, 11), 0.9, 1.4, 1.4));

        static Geometry Up() => Union(Rect(14.8, 9, 2.4, 19.5, 0.6), Round(P(16, 2.5, 23, 10.6, 9, 10.6), 1.0, 1.8, 1.8));

        static Geometry No() => Union(Ring(16, 16, 10, 2.8), Rotated(Rect(7.6, 14.6, 16.8, 2.8, 1.0), 45));

        static Geometry Pen() => Rotated(Union(Rect(13, 2.5, 6, 19.5, 2.2), Round(P(13, 21.2, 19, 21.2, 16, 28.5), 0.4, 0.4, 0.8)), 45);

        static Geometry QuestionBadge()
        {
            var ft = new FormattedText("?", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 9.5, Brushes.Black, 1.0);
            var q = ft.BuildGeometry(new Point(0, 0));
            var b = q.Bounds;
            var mark = Moved(q, new TranslateTransform(23.2 - (b.Left + b.Width / 2), 23.2 - (b.Top + b.Height / 2)));
            return Geometry.Combine(Circle(23.2, 23.2, 6.4), mark, GeometryCombineMode.Exclude, null);
        }

        static Geometry PinBadge() => Geometry.Combine(
            Union(Circle(23.2, 20.2, 5.0), Round(P(19.0, 22.8, 27.4, 22.8, 23.2, 30.2), 0.6, 0.6, 1.0)),
            Circle(23.2, 20.2, 1.8), GeometryCombineMode.Exclude, null);

        static Geometry PersonBadge() => Union(Circle(23.2, 17.6, 3.0), Rect(17.4, 21.6, 11.6, 7.8, 3.9));

        // ---------------- camadas de cada estado ----------------

        static List<Layer> Layers(string role, string style, double phase)
        {
            var l = new List<Layer>();
            void Body(Geometry g) => l.Add(new Layer(g, Kind.Body));
            void Spinner(double cx, double cy, double r, double t)
            {
                l.Add(new Layer(Ring(cx, cy, r, t), Kind.Track));
                l.Add(new Layer(Arc(cx, cy, r - t / 2, t, phase), Kind.Accent));
            }
            switch (role)
            {
                case "Arrow": Body(Arrow(style)); break;
                case "Help": Body(SmallArrow(style)); Body(QuestionBadge()); break;
                case "Pin": Body(SmallArrow(style)); Body(PinBadge()); break;
                case "Person": Body(SmallArrow(style)); Body(PersonBadge()); break;
                case "AppStarting": Body(SmallArrow(style)); Spinner(23.2, 23.2, 6.2, 2.4); break;
                case "Wait": Spinner(16, 16, 11, 3.4); break;
                case "Hand": Body(Hand(style)); break;
                case "IBeam": Body(IBeam()); break;
                case "Crosshair": Body(Cross()); break;
                case "NWPen": Body(Pen()); break;
                case "No": Body(No()); break;
                case "SizeNS": Body(DoubleNS()); break;
                case "SizeWE": Body(Rotated(DoubleNS(), 90)); break;
                case "SizeNWSE": Body(Rotated(DoubleNS(0.92), -45)); break;
                case "SizeNESW": Body(Rotated(DoubleNS(0.92), 45)); break;
                case "SizeAll": Body(Move()); break;
                case "UpArrow": Body(Up()); break;
            }
            return l;
        }

        /// <summary>Pedaço do anel (o que gira no cursor de espera), com pontas arredondadas.</summary>
        static Geometry Arc(double cx, double cy, double r, double t, double phase)
        {
            double sweep = 110, start = phase * 360 - 90;
            Point At(double deg) => new(cx + r * Math.Cos(deg * Math.PI / 180), cy + r * Math.Sin(deg * Math.PI / 180));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(At(start), false, false);
                c.ArcTo(At(start + sweep), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            var pen = new Pen(Brushes.Black, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            return g.GetWidenedPathGeometry(pen);
        }

        // ---------------- pintura ----------------

        const double Line = 1.05; // borda fina (1 px no tamanho de 32)

        static void Paint(DrawingContext dc, Layer layer, string style, Palette p)
        {
            var g = layer.Geo;
            switch (layer.Kind)
            {
                case Kind.Track:
                    dc.DrawGeometry(new SolidColorBrush(Tint.Alpha(p.Fill, 0.55)), new Pen(new SolidColorBrush(Tint.Alpha(p.Border, 0.55)), Line * 0.8), g);
                    return;
                case Kind.Accent:
                    dc.DrawGeometry(new SolidColorBrush(p.Accent), null, g);
                    return;
            }
            var b = g.Bounds;
            Brush fill = new SolidColorBrush(p.Fill);
            var border = p.Border;
            double width = Line;
            switch (style)
            {
                case "argila":
                    fill = new RadialGradientBrush(Tint.Lighter(p.Fill, 0.18), Tint.Darker(p.Fill, Tint.Luma(p.Fill) > 0.35 ? 0.12 : 0.05))
                    { Center = new Point(0.32, 0.26), GradientOrigin = new Point(0.32, 0.26), RadiusX = 0.95, RadiusY = 0.95 };
                    border = Tint.Mix(p.Border, p.Fill, 0.35);
                    break;
                case "obsidiana":
                    fill = new LinearGradientBrush(Tint.Lighter(p.Fill, 0.10), Tint.Darker(p.Fill, 0.18), 90);
                    border = Tint.Lighter(p.Border, 0.30);
                    break;
                case "vidro":
                    fill = new SolidColorBrush(Tint.Alpha(p.Fill, 0.72));
                    border = Tint.Alpha(Tint.Lighter(p.Border, 0.2), 0.9);
                    break;
                case "contorno":
                    fill = new SolidColorBrush(Tint.Alpha(p.Fill, 0.25));
                    width = Line * 1.6;
                    break;
                case "aurora":
                    fill = new LinearGradientBrush(p.Fill, Tint.Mix(p.Fill, p.Accent, 0.75), 55);
                    break;
            }
            dc.DrawGeometry(fill, null, g);

            // detalhes por cima, sempre recortados no próprio desenho
            dc.PushClip(g);
            switch (style)
            {
                case "origami":
                    // duas faces: a metade de baixo e da direita um tom mais fechada
                    var facet = new StreamGeometry();
                    using (var c = facet.Open())
                    {
                        c.BeginFigure(b.TopLeft, true, true);
                        c.LineTo(new Point(b.Right + 1, b.Bottom + 1), false, false);
                        c.LineTo(new Point(b.Right + 1, b.Top - 1), false, false);
                    }
                    var facet2 = new StreamGeometry();
                    using (var c = facet2.Open())
                    {
                        c.BeginFigure(b.TopLeft, true, true);
                        c.LineTo(new Point(b.Left + b.Width * 0.62, b.Bottom + 1), false, false);
                        c.LineTo(new Point(b.Right + 1, b.Bottom + 1), false, false);
                    }
                    dc.DrawGeometry(new SolidColorBrush(Tint.Shade(p.Fill, 0.10)), null, facet);
                    dc.DrawGeometry(new SolidColorBrush(Tint.Shade(p.Fill, 0.20)), null, facet2);
                    break;
                case "argila":
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(0x70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)), null,
                        new Point(b.Left + b.Width * 0.3, b.Top + b.Height * 0.25), b.Width * 0.35, b.Height * 0.3);
                    break;
                case "vidro":
                    dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0x70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90), null,
                        new System.Windows.Rect(b.Left, b.Top, b.Width, b.Height * 0.5));
                    break;
                case "dardo":
                    // filete de destaque no meio da asa
                    var pen = new Pen(new SolidColorBrush(p.Accent), 1.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawLine(pen, new Point(b.Left + 1.4, b.Top + 1.6), new Point(b.Left + b.Width * 0.42, b.Top + b.Height * 0.6));
                    break;
            }
            dc.Pop();
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(border), width) { LineJoin = PenLineJoin.Round }, g);
        }

        /// <summary>Desenha um estado no tamanho pedido (pixels). <paramref name="phase"/> de 0 a 1 gira o anel.</summary>
        public static BitmapSource Render(string role, string style, Palette p, int size, double phase = 0)
        {
            double s = size / 32.0;
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(s, s));
                foreach (var layer in Layers(role, style, phase)) Paint(dc, layer, style, p);
                dc.Pop();
            }
            // sombra suave no lugar do contorno preto duro
            v.Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.30, BlurRadius = 2.6 * s, ShadowDepth = 0.9 * s, Direction = 270, RenderingBias = RenderingBias.Quality };
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(v);
            bmp.Freeze();
            return bmp;
        }
    }
}
