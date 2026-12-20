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
        // os 7 estilos aprovados (desenhos em Formas.cs, gerados a partir das referências)
        public static readonly CursorStyle[] All = Painter.StyleList();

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
    /// Desenha os cursores a partir das formas vetoriais de Formas.cs (grade de 32 unidades), com as cores do tema
    /// ou da pessoa. Cada estado é uma lista de camadas: corpo (preenchimento + borda), tons recortados no corpo,
    /// traços, brilhos, formas soltas e anéis em degradê. Nada é imagem pronta: qualquer cor ou tamanho sai na hora.
    /// </summary>
    public static class Painter
    {
        public const int Frames = 20; // anel de espera: uma volta em 1 segundo (20 quadros de 50 ms)

        sealed class RoleData { public readonly List<string[]> Layers = new(); public Point Hot; }

        sealed class StyleData
        {
            public string Id, Name, Mode, K1, K2, Border;
            public bool Dark, Inner;
            public double ShadowOpacity, ShadowBlur, ShadowDepth;
            public readonly Dictionary<string, RoleData> Roles = new();
        }

        static readonly List<StyleData> Data = Load();

        static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

        static List<StyleData> Load()
        {
            var list = new List<StyleData>();
            StyleData cur = null; RoleData role = null;
            foreach (var raw in Formas.Text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0) continue;
                var f = line.Split('\t');
                switch (f[0])
                {
                    case "STYLE":
                        cur = new StyleData
                        {
                            Id = f[1], Name = f[2], Mode = f[3], K1 = f[4], K2 = f[5], Border = f[6],
                            Dark = f[8] == "1", ShadowOpacity = D(f[9]), ShadowBlur = D(f[10]), ShadowDepth = D(f[11]), Inner = f[12] == "1",
                        };
                        list.Add(cur);
                        break;
                    case "ROLE":
                        role = new RoleData { Hot = new Point(D(f[2]), D(f[3])) };
                        cur.Roles[f[1]] = role;
                        break;
                    default:
                        role.Layers.Add(f);
                        break;
                }
            }
            return list;
        }

        public static CursorStyle[] StyleList() => Data.Select(s => new CursorStyle(s.Id, s.Name)).ToArray();

        static StyleData Find(string id) => Data.FirstOrDefault(s => s.Id == id) ?? Data.First(s => s.Id == "conceito");

        /// <summary>Ponto quente (onde o clique acontece), na grade de 32.</summary>
        public static Point Hotspot(string role, string style) =>
            Find(style).Roles.TryGetValue(role, out var r) ? r.Hot : new Point(16, 16);

        // ---------------- formas (cache: as mesmas strings se repetem entre tamanhos e quadros) ----------------

        static readonly Dictionary<string, Geometry> Cache = new();

        static Geometry Parse(string d)
        {
            lock (Cache)
            {
                if (Cache.TryGetValue(d, out var g)) return g;
                g = Geometry.Parse(d);
                g.Freeze();
                Cache[d] = g;
                return g;
            }
        }

        static Pen RoundPen(Brush b, double w) => new(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

        /// <summary>Corpo = união das formas cheias com os traços engrossados (vira uma silhueta só, sem linhas internas);
        /// formas com "!" na frente viram buracos.</summary>
        static Geometry Body(string fills, string strokes)
        {
            string key = "B|" + fills + "|" + strokes;
            lock (Cache) { if (Cache.TryGetValue(key, out var hit)) return hit; }
            var parts = new List<Geometry>();
            var holes = new List<Geometry>();
            if (fills != "-") foreach (var d in fills.Split(';')) { if (d.StartsWith("!")) holes.Add(Parse(d[1..])); else parts.Add(Parse(d)); }
            if (strokes != "-")
                foreach (var s in strokes.Split(';'))
                {
                    int at = s.LastIndexOf('@');
                    parts.Add(Parse(s[..at]).GetWidenedPathGeometry(RoundPen(Brushes.Black, D(s[(at + 1)..]))));
                }
            Geometry acc = parts[0];
            for (int i = 1; i < parts.Count; i++) acc = Geometry.Combine(acc, parts[i], GeometryCombineMode.Union, null);
            foreach (var h in holes) acc = Geometry.Combine(acc, h, GeometryCombineMode.Exclude, null);
            if (acc.IsFrozen) acc = acc.Clone();
            acc.Freeze();
            lock (Cache) Cache[key] = acc;
            return acc;
        }

        static Geometry QuestionMark(double cx, double cy)
        {
            var ft = new FormattedText("?", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 9.5, Brushes.Black, 1.0);
            var q = ft.BuildGeometry(new Point(0, 0));
            var b = q.Bounds;
            q.Transform = new TranslateTransform(cx - (b.Left + b.Width / 2), cy - (b.Top + b.Height / 2));
            var g = q.GetFlattenedPathGeometry();
            g.Freeze();
            return g;
        }

        static Geometry ArcSegment(double cx, double cy, double r, double a0, double a1)
        {
            Point At(double deg) => new(cx + r * Math.Cos(deg * Math.PI / 180), cy + r * Math.Sin(deg * Math.PI / 180));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(At(a0), false, false);
                c.ArcTo(At(a1), new Size(r, r), 0, a1 - a0 > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        // ---------------- cores: chaves relativas à paleta, para tudo poder mudar de cor ----------------

        static Color Mix(Color a, Color b, double t) => Color.FromRgb(
            (byte)Math.Clamp(Math.Round(a.R + (b.R - a.R) * t), 0, 255),
            (byte)Math.Clamp(Math.Round(a.G + (b.G - a.G) * t), 0, 255),
            (byte)Math.Clamp(Math.Round(a.B + (b.B - a.B) * t), 0, 255));

        static readonly Color White = Color.FromRgb(255, 255, 255), Black = Color.FromRgb(0, 0, 0);

        /// <summary>F/B/A = preenchimento/borda/destaque; L/D = mais claro/escuro; BL/BD/AL/AD = idem na borda e no destaque;
        /// T = tom de sombra (escurece o claro e, no escuro, afunda mais); #RRGGBB = cor fixa; @0.5 = opacidade;
        /// "a|b" = a com preenchimento claro, b com preenchimento escuro.</summary>
        static Color Key(string key, Palette p)
        {
            int bar = key.IndexOf('|');
            if (bar >= 0) key = Tint.Luma(p.Fill) > 0.35 ? key[..bar] : key[(bar + 1)..];
            double a = 1;
            int at = key.IndexOf('@');
            if (at >= 0) { a = D(key[(at + 1)..]); key = key[..at]; }
            Color c;
            if (key.StartsWith("#")) c = Tint.Parse(key);
            else if (key == "F") c = p.Fill;
            else if (key == "B") c = p.Border;
            else if (key == "A") c = p.Accent;
            else if (key.StartsWith("BL")) c = Mix(p.Border, White, D(key[2..]));
            else if (key.StartsWith("BD")) c = Mix(p.Border, Black, D(key[2..]));
            else if (key.StartsWith("AL")) c = Mix(p.Accent, White, D(key[2..]));
            else if (key.StartsWith("AD")) c = Mix(p.Accent, Black, D(key[2..]));
            else if (key[0] == 'L') c = Mix(p.Fill, White, D(key[1..]));
            else if (key[0] == 'D') c = Mix(p.Fill, Black, D(key[1..]));
            else if (key[0] == 'T')
            {
                double t = D(key[1..]);
                if (Tint.Luma(p.Fill) > 0.35) c = t < 0 ? Mix(p.Fill, White, -t) : Mix(p.Fill, Mix(p.Border, Black, 0.1), t);
                else c = t < 0 ? Mix(p.Fill, White, -t * 0.8) : Mix(p.Fill, Black, t * 0.55);
            }
            else c = p.Fill;
            return Color.FromArgb((byte)Math.Round(255 * a), c.R, c.G, c.B);
        }

        static Brush Solid(string key, Palette p) { var b = new SolidColorBrush(Key(key, p)); b.Freeze(); return b; }

        static Brush Fill(string spec, StyleData sd, Palette p)
        {
            string mode, k1, k2;
            if (spec == "-") { mode = sd.Mode; k1 = sd.K1; k2 = sd.K2; }
            else if (spec.StartsWith("lin:")) { var s = spec.Split(':'); mode = "lin"; k1 = s[1]; k2 = s[2]; }
            else return Solid(spec, p);
            Brush b = mode == "rad"
                ? new RadialGradientBrush(Key(k1, p), Key(k2, p)) { Center = new Point(0.35, 0.3), GradientOrigin = new Point(0.35, 0.3), RadiusX = 0.9, RadiusY = 0.9 }
                : new LinearGradientBrush(Key(k1, p), Key(k2, p), new Point(0.1, 0), new Point(0.8, 1));
            b.Freeze();
            return b;
        }

        static bool Same(Palette a, Palette b) => a.Fill == b.Fill && a.Border == b.Border && a.Accent == b.Accent;

        /// <summary>Paleta de fato usada: estilos escuros por natureza (Dardo, Obsidiana) continuam escuros nas paletas automáticas.</summary>
        public static Palette Effective(string style, Palette p) => Find(style).Dark && Same(p, Palette.Light) ? Palette.Dark : p;

        // ---------------- desenho ----------------

        /// <summary>Desenha um estado no tamanho pedido (pixels). <paramref name="phase"/> de 0 a 1 gira o anel.</summary>
        /// <paramref name="shrink"/> encolhe o desenho em volta do ponto do clique (tamanho escolhido na extensão).
        /// <paramref name="outline"/> = grossura do contorno escuro em volta do cursor inteiro (grade de 32; 0 = sem contorno).
        public static BitmapSource Render(string role, string style, Palette p, int size, double phase = 0, double shrink = 1, double outline = 0)
        {
            var sd = Find(style);
            if (!sd.Roles.TryGetValue(role, out var rd)) rd = sd.Roles["Arrow"];
            p = Effective(style, p);

            double s = size / 32.0;
            var m = Matrix.Identity;
            m.ScaleAt(shrink, shrink, rd.Hot.X, rd.Hot.Y);
            m.Scale(s, s);
            double sk = s * shrink;
            var scale = new MatrixTransform(m);
            scale.Freeze();
            ContainerVisual root = null;
            Geometry clip = null;
            double spin = phase * 360;
            bool glows = true;

            DrawingVisual Layer(Action<DrawingContext> draw, Effect fx = null, double opacity = 1)
            {
                var v = new DrawingVisual { Effect = fx, Opacity = opacity };
                using (var dc = v.RenderOpen())
                {
                    dc.PushTransform(scale);
                    draw(dc);
                    dc.Pop();
                }
                root.Children.Add(v);
                return v;
            }
            Effect Blur(double r) => new BlurEffect { Radius = Math.Max(0.5, r * 2.5 * sk), RenderingBias = RenderingBias.Quality };

            void BodyLayer(Geometry geo, Brush fill, Brush border, double bw)
            {
                Layer(dc =>
                {
                    if (bw > 0) dc.DrawGeometry(border, new Pen(border, bw * 2) { LineJoin = PenLineJoin.Round }, geo);
                    dc.DrawGeometry(fill, null, geo);
                });
                clip = geo;
                if (sd.Inner) InnerShade(geo);
            }
            // volume de massinha: a borda escurece de leve para fora (forma convexa, como a referência), recortada no corpo
            void InnerShade(Geometry geo)
            {
                var holder = new ContainerVisual();
                var c = geo.Clone(); c.Transform = scale; c.Freeze();
                holder.Clip = c;
                var v = new DrawingVisual { Effect = Blur(1.0), Opacity = 0.55 };
                using (var dc = v.RenderOpen())
                {
                    dc.PushTransform(scale);
                    dc.PushTransform(new TranslateTransform(0.35, 0.55));
                    dc.DrawGeometry(null, new Pen(Solid("T0.5", p), 2.6), geo);
                    dc.Pop(); dc.Pop();
                }
                holder.Children.Add(v);
                root.Children.Add(holder);
            }

            ContainerVisual Build(bool withGlow)
            {
            root = new ContainerVisual(); clip = null; glows = withGlow;
            foreach (var f in rd.Layers)
            {
                switch (f[0])
                {
                    case "B":
                    {
                        var geo = Body(f[4], f[5]);
                        BodyLayer(geo, Fill(f[1], sd, p), Solid(f[2] == "-" ? sd.Border : f[2], p), D(f[3]));
                        break;
                    }
                    case "Q":
                    {
                        double cx = D(f[1]), cy = D(f[2]), r = D(f[3]);
                        var circle = new EllipseGeometry(new Point(cx, cy), r, r); circle.Freeze();
                        BodyLayer(circle, Fill("-", sd, p), Solid(sd.Border, p), 0.2);
                        var mark = QuestionMark(cx, cy);
                        Layer(dc => dc.DrawGeometry(Solid("T0.9", p), null, mark));
                        break;
                    }
                    case "T":
                    {
                        var g = Parse(f[2]); var cl = clip;
                        Layer(dc => { if (cl != null) dc.PushClip(cl); dc.DrawGeometry(Solid(f[1], p), null, g); if (cl != null) dc.Pop(); });
                        break;
                    }
                    case "S":
                    {
                        var g = Parse(f[4]); var cl = f[3] == "1" ? clip : null; var pen = RoundPen(Solid(f[1], p), D(f[2]));
                        Layer(dc => { if (cl != null) dc.PushClip(cl); dc.DrawGeometry(null, pen, g); if (cl != null) dc.Pop(); });
                        break;
                    }
                    case "G":
                    {
                        if (!glows) break;
                        var g = Parse(f[4]); double w = D(f[3]); var b = Solid(f[1], p);
                        Layer(dc =>
                        {
                            for (int i = 0; i < 2; i++)
                                if (w > 0) dc.DrawGeometry(null, RoundPen(b, w), g); else dc.DrawGeometry(b, null, g);
                        }, Blur(D(f[2])));
                        break;
                    }
                    case "P":
                    {
                        var g = Parse(f[5]); bool turn = f[2] == "1"; double cx = D(f[3]), cy = D(f[4]);
                        Layer(dc =>
                        {
                            if (turn) dc.PushTransform(new RotateTransform(spin, cx, cy));
                            dc.DrawGeometry(Solid(f[1], p), null, g);
                            if (turn) dc.Pop();
                        });
                        break;
                    }
                    case "C":
                    {
                        double cx = D(f[1]), cy = D(f[2]), r = D(f[3]), w = D(f[4]), a0 = D(f[7]) + spin, sweep = D(f[8]), glow = D(f[9]);
                        Color c0 = Key(f[5], p), c1 = Key(f[6], p);
                        void Ring(DrawingContext dc)
                        {
                            const int n = 48;
                            for (int i = 0; i < n; i++)
                            {
                                double t0 = a0 + sweep * i / n, t1 = a0 + sweep * Math.Min(i + 1.4, n) / n;
                                double t = i / (double)(n - 1);
                                var col = Color.FromArgb((byte)Math.Round(c0.A + (c1.A - c0.A) * t), 0, 0, 0);
                                var rgb = Mix(c0, c1, t);
                                var pen = new Pen(new SolidColorBrush(Color.FromArgb(col.A, rgb.R, rgb.G, rgb.B)), w);
                                dc.DrawGeometry(null, pen, ArcSegment(cx, cy, r, t0, t1));
                            }
                        }
                        if (glow > 0 && glows) Layer(Ring, Blur(glow));
                        Layer(Ring);
                        break;
                    }
                }
            }

            return root;
            }

            // sombra suave por baixo de tudo
            var shadow = new DropShadowEffect
            {
                Color = Colors.Black, Opacity = sd.ShadowOpacity, BlurRadius = sd.ShadowBlur * 2.5 * sk,
                ShadowDepth = sd.ShadowDepth * sk, Direction = 270, RenderingBias = RenderingBias.Quality,
            };
            if (outline <= 0)
            {
                var plain = Build(true);
                plain.Effect = shadow;
                return Snap(plain, size);
            }
            // contorno: a silhueta (sem os brilhos) engordada em volta, pintada por baixo do cursor
            var core = Snap(Build(false), size);
            var full = Snap(Build(true), size);
            var composed = Outlined(core, full, outline * sk, OutlineColor);
            var dv = new DrawingVisual { Effect = shadow };
            using (var dc = dv.RenderOpen()) dc.DrawImage(composed, new Rect(0, 0, size, size));
            return Snap(dv, size);
        }

        /// <summary>Preto limpo do contorno (grafite bem fechado, não o preto chapado).</summary>
        public static readonly Color OutlineColor = Color.FromRgb(0x12, 0x14, 0x18);

        static BitmapSource Snap(Visual v, int size)
        {
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(v);
            bmp.Freeze();
            return bmp;
        }

        /// <summary>Junta o cursor com um contorno de <paramref name="radius"/> pixels em volta da silhueta (borda suave).</summary>
        static BitmapSource Outlined(BitmapSource core, BitmapSource full, double radius, Color col)
        {
            int w = core.PixelWidth, h = core.PixelHeight, stride = w * 4;
            var a = new byte[h * stride]; core.CopyPixels(a, stride, 0);
            var b = new byte[h * stride]; full.CopyPixels(b, stride, 0);
            var alpha = new float[w * h];
            for (int i = 0; i < w * h; i++) alpha[i] = a[i * 4 + 3] / 255f;
            int R = (int)Math.Ceiling(radius + 1);
            var ring = new float[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float best = 0;
                    for (int dy = -R; dy <= R && best < 1; dy++)
                    {
                        int yy = y + dy; if (yy < 0 || yy >= h) continue;
                        for (int dx = -R; dx <= R; dx++)
                        {
                            int xx = x + dx; if (xx < 0 || xx >= w) continue;
                            float src = alpha[yy * w + xx]; if (src <= best) continue;
                            double cover = Math.Clamp(radius + 0.5 - Math.Sqrt(dx * dx + dy * dy), 0, 1);
                            float v = (float)(src * cover);
                            if (v > best) best = v;
                        }
                    }
                    ring[y * w + x] = best;
                }
            var o = new byte[h * stride];
            for (int i = 0; i < w * h; i++)
            {
                int k = i * 4;
                float fa = b[k + 3] / 255f, oa = ring[i] * (1 - fa);
                // pré-multiplicado: cursor por cima do contorno
                o[k] = (byte)Math.Clamp(Math.Round(b[k] + col.B * oa), 0, 255);
                o[k + 1] = (byte)Math.Clamp(Math.Round(b[k + 1] + col.G * oa), 0, 255);
                o[k + 2] = (byte)Math.Clamp(Math.Round(b[k + 2] + col.R * oa), 0, 255);
                o[k + 3] = (byte)Math.Clamp(Math.Round(255 * (fa + oa)), 0, 255);
            }
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, o, stride);
            bmp.Freeze();
            return bmp;
        }
    }
}
