using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using static Utilo.Addons.Animacoes.Native;

namespace Utilo.Addons.Animacoes
{
    /// <summary>Os desenhos e o tempo de cada animação. Tudo em DIPs do palco; o tempo t em segundos.</summary>
    static class Efeitos
    {
        // ---------------- curvas ----------------
        static double Clamp(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
        static double P(double t, double a, double b) => Clamp((t - a) / (b - a));
        static double EO(double x) => 1 - Math.Pow(1 - x, 3);
        static double EI(double x) => x * x * x;
        static double EIO(double x) => x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2;
        static double Back(double x) { const double c = 1.25; return 1 + (c + 1) * Math.Pow(x - 1, 3) + c * Math.Pow(x - 1, 2); }
        static double Lerp(double a, double b, double x) => a + (b - a) * x;
        static Point Bezier(Point a, Point c, Point b, double u) =>
            new((1 - u) * (1 - u) * a.X + 2 * (1 - u) * u * c.X + u * u * b.X, (1 - u) * (1 - u) * a.Y + 2 * (1 - u) * u * c.Y + u * u * b.Y);

        static SolidColorBrush B(string hex, double alpha = 1)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            c.A = (byte)Math.Round(c.A * alpha);
            var b = new SolidColorBrush(c); b.Freeze(); return b;
        }

        static Brush V(string top, string bottom)
        {
            var g = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), 90);
            g.Freeze(); return g;
        }

        static void At(UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); }

        /// <summary>Um item que voa: o ícone do Explorador (ou uma folha genérica) com sombra leve.</summary>
        sealed class Flyer
        {
            public readonly FrameworkElement El;
            public readonly ScaleTransform S = new(1, 1, 24, 24);
            public readonly RotateTransform R = new(0, 24, 24);
            public Flyer(BitmapSource icon, double size = 48)
            {
                FrameworkElement body;
                if (icon != null) body = new Image { Source = icon, Width = size, Height = size, Stretch = Stretch.Uniform };
                else
                {
                    var g = new Canvas { Width = 48, Height = 48 };
                    var page = new Path { Data = Geometry.Parse("M12,5 H29 L38,14 V41 Q38,44 35,44 H12 Q9,44 9,41 V8 Q9,5 12,5 Z"), Fill = V("#FFFFFF", "#E8EDF3"), Stroke = B("#8A94A3"), StrokeThickness = 1.2 };
                    var fold = new Path { Data = Geometry.Parse("M29,5 V14 H38"), Fill = B("#D5DCE5"), Stroke = B("#8A94A3"), StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round };
                    var lines = new Path { Data = Geometry.Parse("M15,22 H32 M15,27 H32 M15,32 H26"), Stroke = B("#4CC2FF"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                    g.Children.Add(page); g.Children.Add(fold); g.Children.Add(lines);
                    body = new Viewbox { Child = g, Width = size, Height = size };
                }
                RenderOptions.SetBitmapScalingMode(body, BitmapScalingMode.HighQuality);
                body.Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Direction = 270, Opacity = 0.35 };
                body.RenderTransform = new TransformGroup { Children = { S, R } };
                El = body;
            }
            public void Place(Point c, double scale, double angle, double opacity)
            {
                At(El, c.X - 24, c.Y - 24);
                S.ScaleX = S.ScaleY = scale;
                R.Angle = angle;
                El.Opacity = opacity;
            }
        }

        // =========================================================== lixeira

        /// <summary>Itens foram para a lixeira. origin: de onde saíram (pixels da tela).</summary>
        public static void Trash(POINT origin, IList<BitmapSource> icons, int count, string preset, bool test = false)
        {
            var mon = MonitorAt(origin);
            if (!test && !Settings.Current.Fullscreen && FullscreenOn(mon)) return;
            if (preset == "buraconegro") Stage.Play(mon, st => BlackHole(st, origin, icons));
            else Stage.Play(mon, st => GravityCan(st, origin, icons, count));
        }

        static Func<double, bool> GravityCan(Stage st, POINT origin, IList<BitmapSource> icons, int count)
        {
            var o = st.Dip(origin);
            var work = st.Dip(st.Mon.Work);
            var area = st.Area;
            // a lixeira surge de baixo, no canto inferior direito (logo acima da barra de tarefas)
            var canC = new Point(work.Right - 78, work.Bottom - 74);

            var can = new Canvas { Width = 64, Height = 78 };
            var body = new Path
            {
                Data = Geometry.Parse("M7,24 H57 L52.4,70 Q51.9,75 46.9,75 H17.1 Q12.1,75 11.6,70 Z"),
                Fill = V("#FBFCFE", "#C9D3DF"), Stroke = B("#7C8796"), StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round,
            };
            var mouth = new Ellipse { Width = 46, Height = 8, Fill = B("#334155", 0.85) };
            At(mouth, 9, 20);
            var ribs = new Path { Data = Geometry.Parse("M21.5,32 L23,66 M32,32 V66 M42.5,32 L41,66"), Stroke = B("#94A3B8", 0.85), StrokeThickness = 2.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            var lid = new Canvas { Width = 64, Height = 24 };
            lid.Children.Add(new Path { Data = Geometry.Parse("M24,14 V9.5 Q24,7 26.5,7 H37.5 Q40,7 40,9.5 V14"), Stroke = B("#7C8796"), StrokeThickness = 2.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            lid.Children.Add(new Path { Data = Geometry.Parse("M8,14 H56 Q60.5,14 60.5,18.5 Q60.5,23 56,23 H8 Q3.5,23 3.5,18.5 Q3.5,14 8,14 Z"), Fill = V("#F1F5F9", "#CBD5E1"), Stroke = B("#7C8796"), StrokeThickness = 1.2 });
            var lidRot = new RotateTransform(0, 5, 22);
            lid.RenderTransform = lidRot;
            can.Children.Add(mouth); can.Children.Add(body); can.Children.Add(ribs); can.Children.Add(lid);

            // número de itens (aparece quando chegam dois ou mais)
            var badge = new Border
            {
                CornerRadius = new CornerRadius(9), MinWidth = 18, Height = 18, Padding = new Thickness(5, 0, 5, 0), Background = B("#4CC2FF"), Opacity = 0,
                Child = new TextBlock { Text = count > 99 ? "99+" : count.ToString(), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = B("#0B1A26"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI") },
            };
            At(badge, 46, 26);
            can.Children.Add(badge);

            var cs = new ScaleTransform(1, 1, 32, 75);
            var cr = new RotateTransform(0, 32, 45);
            var ct = new TranslateTransform();
            can.RenderTransform = new TransformGroup { Children = { cs, cr, ct } };
            can.Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Direction = 270, Opacity = 0.32 };
            At(can, canC.X - 32, canC.Y - 39);

            int n = Math.Max(1, Math.Min(3, icons?.Count ?? 0));
            var flyers = new List<Flyer>();
            for (int i = 0; i < n; i++) flyers.Add(new Flyer(icons != null && i < icons.Count ? icons[i] : null));
            st.Layer.Children.Add(can);
            for (int i = n - 1; i >= 0; i--) st.Layer.Children.Add(flyers[i].El);

            var mouthPt = new Point(canC.X, canC.Y - 22);
            const double fly = 0.55;
            double lastArrive = 0.2 + 0.07 * (n - 1) + fly;
            double hop = lastArrive + 0.14, drop = hop + 0.16, end = drop + 0.46;
            double fall = area.Height - (canC.Y - 39) + 40;
            double g = 2 * fall / (0.46 * 0.46);

            return t =>
            {
                // sobe e aparece
                double rise = EO(P(t, 0, 0.28));
                double y = (1 - rise) * 120, x = 0, sy = 1, sx = 1, rot = 0;
                can.Opacity = Clamp(rise * 1.6);
                // tampa abre para receber e fecha depois do último
                double open = EO(P(t, 0.14, 0.3)) * (1 - EO(P(t, lastArrive + 0.02, lastArrive + 0.14)));
                lidRot.Angle = -40 * open;
                mouth.Opacity = open;
                // pulinho e queda com gravidade forte
                if (t > hop && t <= drop) { double p = P(t, hop, drop); y -= 16 * Math.Sin(Math.PI * p); sy = 1 + 0.05 * Math.Sin(Math.PI * p); sx = 1 - 0.035 * Math.Sin(Math.PI * p); }
                if (t > lastArrive + 0.02 && t <= hop) { double p = P(t, lastArrive + 0.02, hop); sy = 1 - 0.07 * Math.Sin(Math.PI * p); sx = 1 + 0.05 * Math.Sin(Math.PI * p); }
                if (t > drop) { double tt = t - drop; y += 0.5 * g * tt * tt; rot = 14 * P(t, drop, end); x = 10 * P(t, drop, end); }
                ct.X = x; ct.Y = y; cs.ScaleX = sx; cs.ScaleY = sy; cr.Angle = rot;
                if (count > 1) badge.Opacity = EO(P(t, 0.2 + fly, 0.32 + fly));

                for (int i = 0; i < n; i++)
                {
                    var f = flyers[i];
                    double s0 = 0.2 + 0.07 * i;
                    var start = new Point(o.X + i * 9, o.Y + i * 6);
                    var target = new Point(mouthPt.X + ct.X, mouthPt.Y + ct.Y);
                    if (t < s0) { double k = EO(P(t, 0, 0.1)); f.Place(start, 0.9 + 0.18 * k, 0, k); continue; }
                    double u = EIO(P(t, s0, s0 + fly));
                    var ctrl = new Point((start.X + target.X) / 2, Math.Min(start.Y, target.Y) - 150);
                    var pos = Bezier(start, ctrl, target, u);
                    f.Place(pos, Lerp(1.08, 0.36, u), (i % 2 == 0 ? 1 : -1) * 28 * u, 1 - P(u, 0.86, 1));
                }
                return t < end;
            };
        }

        static Func<double, bool> BlackHole(Stage st, POINT origin, IList<BitmapSource> icons)
        {
            var o = st.Dip(origin);
            var work = st.Dip(st.Mon.Work);
            const double S = 78; // do tamanho da lixeira
            // fixo no mesmo lugar da lixeira (canto inferior direito); nasce ali mesmo, do nada
            var hc = new Point(work.Right - 78, work.Bottom - 74);

            // esfera preta fosca: só o fundo escuro com um véu claro bem leve por cima (lembra o Mica)
            var hole = new Canvas { Width = S, Height = S };
            var disc = new Ellipse { Width = S, Height = S };
            var dg = new RadialGradientBrush { GradientOrigin = new Point(0.34, 0.3), Center = new Point(0.42, 0.4), RadiusX = 0.72, RadiusY = 0.72 };
            dg.GradientStops.Add(new GradientStop(Color.FromRgb(0x1E, 0x1F, 0x23), 0));
            dg.GradientStops.Add(new GradientStop(Color.FromRgb(0x0B, 0x0B, 0x0D), 0.55));
            dg.GradientStops.Add(new GradientStop(Color.FromRgb(0x05, 0x05, 0x06), 1));
            disc.Fill = dg;
            // sombra preta bem leve e espalhada em volta (destaca a esfera em fundo escuro)
            disc.Effect = new DropShadowEffect { Color = Colors.Black, ShadowDepth = 0, BlurRadius = 26, Opacity = 0.55, RenderingBias = RenderingBias.Quality };
            var veil = new Ellipse { Width = S, Height = S, Fill = new LinearGradientBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 90) };
            hole.Children.Add(disc); hole.Children.Add(veil);
            var hs = new ScaleTransform(0, 0, S / 2, S / 2);
            hole.RenderTransform = hs;
            At(hole, hc.X - S / 2, hc.Y - S / 2);
            st.Layer.Children.Add(hole);

            int n = Math.Max(1, Math.Min(3, icons?.Count ?? 0));
            var genies = new List<Genie>();
            for (int i = 0; i < n; i++)
            {
                var start = new Point(o.X + i * 10, o.Y + i * 7);
                var g = new Genie(new Flyer(icons != null && i < icons.Count ? icons[i] : null, IconSize).El, start, new Point(hc.X - S * 0.4, hc.Y), work, IconSize);
                st.Layer.Children.Add(g.Root);
                genies.Add(g);
            }

            const double fly = 1.15;
            double appear = 0.3;
            double lastArrive = appear - 0.06 + 0.09 * (n - 1) + fly;
            double close0 = lastArrive + 0.05, end = close0 + 0.42;
            return t =>
            {
                // surge abrindo com tudo e assenta; no fim comprime devagar no começo e depois de uma vez
                double grow = Back(P(t, 0, appear));
                double gulp = 1 + 0.05 * Math.Sin(Math.PI * P(t, lastArrive - 0.08, lastArrive + 0.06));
                double shut = Math.Pow(P(t, close0, end), 4);
                hs.ScaleX = hs.ScaleY = Math.Max(0, grow * gulp * (1 - shut));
                for (int i = 0; i < n; i++)
                {
                    double s0 = appear - 0.06 + 0.09 * i;
                    genies[i].Frame(t < s0 ? -1 : P(t, s0, s0 + fly));
                }
                return t < end;
            };
        }

        const double IconSize = 64;

        /// <summary>
        /// Efeito gênio (como o minimizar do macOS) numa curva: o ícone sai descendo, faz a curva e chega na lateral
        /// esquerda do buraco vindo um pouco de baixo. Nos primeiros 2/3 vai inteiro e encolhe até a metade; no último
        /// 1/3 é fatiado ao longo da curva, a frente é puxada antes e afina até uma ponta de alfinete, e o resto
        /// escorre atrás como espaguete.
        /// </summary>
        sealed class Genie
        {
            const int N = 36, Samples = 240;
            const double GenieAt = 0.7;   // fração do tempo em que o centro chega a 3/4 do caminho
            const double ShrinkPart = 0.75; // 3/4 do caminho encolhendo, 1/4 esticando
            public readonly Canvas Root = new() { IsHitTestVisible = false };
            readonly FrameworkElement _whole;
            readonly ScaleTransform _wholeScale;
            readonly Rectangle[] _strips = new Rectangle[N];
            readonly MatrixTransform[] _mx = new MatrixTransform[N];
            readonly Point[] _pts = new Point[Samples + 1];
            readonly double[] _dist = new double[Samples + 1];
            readonly double _total, _size;

            public Genie(FrameworkElement icon, Point start, Point target, Rect work, double size)
            {
                _size = size;
                // a curva: sai para baixo, contorna e entra pela esquerda do buraco vindo de baixo
                double dx = target.X - start.X;
                // curva suave (metade da anterior)
                double low = Math.Min(work.Bottom - 12, Math.Max(start.Y, target.Y) + 45);
                var c1 = new Point(start.X + dx * 0.12, Math.Min(work.Bottom - 12, start.Y + Math.Max(80, (low - start.Y) * 0.55)));
                var c2 = new Point(target.X - Math.Max(120, Math.Abs(dx) * 0.38), Math.Min(work.Bottom - 12, target.Y + 35));
                for (int i = 0; i <= Samples; i++)
                {
                    double u = i / (double)Samples, v = 1 - u;
                    _pts[i] = new Point(v * v * v * start.X + 3 * v * v * u * c1.X + 3 * v * u * u * c2.X + u * u * u * target.X,
                                        v * v * v * start.Y + 3 * v * v * u * c1.Y + 3 * v * u * u * c2.Y + u * u * u * target.Y);
                    if (i > 0) _dist[i] = _dist[i - 1] + (_pts[i] - _pts[i - 1]).Length;
                }
                _total = Math.Max(1, _dist[Samples]);

                // o ícone inteiro (em pé) até a hora de esticar
                _whole = icon;
                _wholeScale = new ScaleTransform(1, 1, size / 2, size / 2);
                var img = Snap(icon, size, 0);
                var whole = new Image { Source = img, Width = size, Height = size };
                whole.RenderTransform = _wholeScale;
                Root.Children.Add(whole);
                _whole = whole;

                // as fatias, recortadas do ícone girado ao contrário da direção que a curva tem quando começa a esticar
                var (_, t0) = At(Travel(GenieAt));
                double ang = Math.Atan2(t0.Y, t0.X) * 180 / Math.PI;
                var turned = Snap(icon, size, -ang);
                for (int j = 0; j < N; j++)
                {
                    var brush = new ImageBrush(turned) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(j * size / N, 0, size / N, size), Stretch = Stretch.Fill };
                    brush.Freeze();
                    _mx[j] = new MatrixTransform();
                    _strips[j] = new Rectangle { Width = size / N, Height = size, Fill = brush, RenderTransform = _mx[j], Visibility = Visibility.Hidden };
                    Root.Children.Add(_strips[j]);
                }
            }

            static BitmapSource Snap(FrameworkElement icon, double size, double angle)
            {
                // primeiro o ícone como está, depois girado num desenho à parte
                icon.Width = size; icon.Height = size; icon.Effect = null; icon.RenderTransform = null;
                icon.Measure(new Size(size, size));
                icon.Arrange(new Rect(0, 0, size, size));
                var flat = new RenderTargetBitmap((int)(size * 2), (int)(size * 2), 192, 192, PixelFormats.Pbgra32);
                flat.Render(icon);
                flat.Freeze();
                if (Math.Abs(angle) < 0.01) return flat;
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.PushTransform(new RotateTransform(angle, size / 2, size / 2));
                    dc.DrawImage(flat, new Rect(0, 0, size, size));
                    dc.Pop();
                }
                var rtb = new RenderTargetBitmap((int)(size * 2), (int)(size * 2), 192, 192, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();
                return rtb;
            }

            /// <summary>Quanto do caminho o centro do ícone já andou (em distância).</summary>
            double Travel(double p)
            {
                // sem pausa: arranca suave e segue em velocidade contínua até o buraco
                p = Clamp(p);
                if (p >= GenieAt) return _total * (ShrinkPart + (1 - ShrinkPart) * (p - GenieAt) / (1 - GenieAt));
                double u = p / GenieAt;
                double m1 = (1 - ShrinkPart) / (1 - GenieAt) * GenieAt / ShrinkPart; // mesma velocidade na emenda
                return _total * ShrinkPart * ((-2 * u * u * u + 3 * u * u) + (u * u * u - u * u) * m1);
            }

            /// <summary>Ponto e direção da curva a esta distância do começo.</summary>
            (Point pt, Vector tan) At(double d)
            {
                d = Math.Clamp(d, 0, _total);
                int lo = 0, hi = Samples;
                while (hi - lo > 1) { int m = (lo + hi) / 2; if (_dist[m] < d) lo = m; else hi = m; }
                double seg = _dist[hi] - _dist[lo];
                double f = seg < 1e-6 ? 0 : (d - _dist[lo]) / seg;
                var a = _pts[lo]; var b = _pts[hi];
                var tan = b - a;
                if (tan.Length < 1e-6) tan = new Vector(1, 0); else tan.Normalize();
                return (new Point(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f), tan);
            }

            /// <summary>p de 0 a 1 ao longo do caminho; negativo: ainda parado no lugar.</summary>
            public void Frame(double p)
            {
                double s = _size;
                double dc = p < 0 ? 0 : Travel(p);
                double sc = Lerp(1, 0.5, EIO(Clamp(dc / (_total * ShrinkPart))));
                double g = p < 0 ? 0 : Clamp((dc / _total - ShrinkPart) / (1 - ShrinkPart));
                if (g <= 0)
                {
                    var (pt, _) = At(dc);
                    Canvas.SetLeft(_whole, pt.X - s / 2); Canvas.SetTop(_whole, pt.Y - s / 2);
                    _wholeScale.ScaleX = _wholeScale.ScaleY = sc;
                    _whole.Visibility = Visibility.Visible;
                    foreach (var r in _strips) r.Visibility = Visibility.Hidden;
                    Root.Opacity = p < 0 ? 1 : 1;
                    return;
                }
                _whole.Visibility = Visibility.Hidden;
                const double lag = 0.8, pin = 0.03;
                double funnel = Math.Max(s * 1.4, _total * 0.4);
                var pts = new Point[N + 1]; var tans = new Vector[N + 1]; var ws = new double[N + 1];
                for (int j = 0; j <= N; j++)
                {
                    double k = j / (double)N; // 0 = de trás, 1 = a frente
                    double left = _total - (dc + (k - 0.5) * s * sc);
                    double gj = Clamp(g * (1 + lag) - lag * (1 - k));
                    double pull = gj * gj * 0.35 + gj * 0.65; // estica aos poucos, sem tranco
                    double rest = Math.Max(0, left * (1 - pull));
                    var (pt, tan) = At(_total - rest);
                    double near = Clamp(rest / funnel);
                    double shape = Lerp(pin, 1, near * near * (3 - 2 * near));
                    pts[j] = pt; tans[j] = tan; ws[j] = s * sc * Lerp(1, shape, Clamp(g * 2.4));
                }
                for (int j = 0; j < N; j++)
                {
                    var a = pts[j]; var b = pts[j + 1];
                    var t = b - a; double len = t.Length;
                    if (len < 1e-4) { t = tans[j]; len = 0.01; } else t /= len;
                    len += 0.5; // sobra contra frestas
                    var nrm = new Vector(-t.Y, t.X);
                    double w = Math.Max(0.2, (ws[j] + ws[j + 1]) / 2);
                    double sw = s / N;
                    _mx[j].Matrix = new Matrix(t.X * len / sw, t.Y * len / sw, nrm.X * w / s, nrm.Y * w / s, a.X - nrm.X * w / 2, a.Y - nrm.Y * w / 2);
                    _strips[j].Visibility = Visibility.Visible;
                }
                Root.Opacity = 1 - Clamp((g - 0.9) / 0.1);
            }
        }

        static Geometry Arc(double cx, double cy, double r, double a0, double a1)
        {
            if (a1 < a0) a1 += 360;
            Point Pt(double a) => new(cx + r * Math.Cos(a * Math.PI / 180), cy + r * Math.Sin(a * Math.PI / 180));
            var fig = new PathFigure { StartPoint = Pt(a0), IsClosed = false, IsFilled = false };
            fig.Segments.Add(new ArcSegment(Pt(a1), new Size(r, r), 0, a1 - a0 > 180, SweepDirection.Clockwise, true));
            var g = new PathGeometry(); g.Figures.Add(fig); g.Freeze();
            return g;
        }

        // =========================================================== captura de tela

        /// <summary>A tela foi capturada. at: onde o mouse estava na hora (pixels da tela).</summary>
        public static void Screenshot(POINT at, BitmapSource img, string preset, bool test = false)
        {
            if (img == null) return;
            var mon = MonitorAt(at);
            if (!test && !Settings.Current.Fullscreen && FullscreenOn(mon)) return;
            if (preset != "flash") Taskbar.Refresh();
            Stage.Play(mon, st => Shot(st, at, img, preset == "flash"));
        }

        static Func<double, bool> Shot(Stage st, POINT at, BitmapSource img, bool flashOnly)
        {
            var work = st.Dip(st.Mon.Work);
            const double margin = 16;
            // a prévia no tamanho certo, sem esticar: mesma proporção da captura
            double iw = Math.Max(1, img.PixelWidth), ih = Math.Max(1, img.PixelHeight);
            double k = Math.Min(340 / iw, 220 / ih);
            double w = Math.Max(40, iw * k), h = Math.Max(40, ih * k);
            k = Math.Min(w / iw, h / ih); w = iw * k; h = ih * k;
            var m = st.Dip(at);
            // presa ao mouse, mas sempre inteira dentro do monitor (perto de bordas e cantos ela vem para dentro)
            double cx = Math.Clamp(m.X, work.Left + margin + w / 2, Math.Max(work.Left + margin + w / 2, work.Right - margin - w / 2));
            double cy = Math.Clamp(m.Y, work.Top + margin + h / 2, Math.Max(work.Top + margin + h / 2, work.Bottom - margin - h / 2));
            var c0 = new Point(cx, cy);

            var photo = new ImageBrush(img) { Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(photo, BitmapScalingMode.HighQuality);
            var card = new Border
            {
                Width = w, Height = h, CornerRadius = new CornerRadius(10), Background = photo,
                BorderBrush = B("#FFFFFF", 0.22), BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Direction = 270, Opacity = 0.4 },
            };
            var shine = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(10), Background = B("#FFFFFF") };
            var box = new Grid { Width = w, Height = h };
            box.Children.Add(card); box.Children.Add(shine);
            // escala igual nos dois eixos: a captura encolhe sem deformar
            var sc = new ScaleTransform(1, 1, w / 2, h / 2);
            box.RenderTransform = sc;
            st.Layer.Children.Add(box);

            Rectangle screenFlash = null;
            if (flashOnly)
            {
                screenFlash = new Rectangle { Width = st.Area.Width, Height = st.Area.Height, Fill = B("#FFFFFF"), Opacity = 0 };
                st.Layer.Children.Insert(0, screenFlash);
            }

            Point? target = null;
            double endScale = 26 / Math.Max(w, h);
            double end = flashOnly ? 0.82 : 0.8;
            return t =>
            {
                double pop = EO(P(t, 0, 0.12));
                shine.Opacity = 0.6 * (1 - P(t, 0, 0.2));
                if (flashOnly)
                {
                    screenFlash.Opacity = 0.3 * (1 - EO(P(t, 0, 0.3)));
                    double u = P(t, 0.42, end);
                    double s = Lerp(1, 0.05, EI(u) * 0.6 + EIO(u) * 0.4) * (0.94 + 0.06 * pop);
                    var p = new Point(Lerp(c0.X, m.X, EIO(u)), Lerp(c0.Y, m.Y, EIO(u)));
                    At(box, p.X - w / 2, p.Y - h / 2);
                    sc.ScaleX = sc.ScaleY = s;
                    box.Opacity = pop * (1 - P(u, 0.5, 1));
                    return t < end;
                }
                if (t < 0.2)
                {
                    At(box, c0.X - w / 2, c0.Y - h / 2);
                    sc.ScaleX = sc.ScaleY = 0.94 + 0.06 * pop;
                    box.Opacity = pop;
                    return true;
                }
                // depois de 0,2 s voa até o botão Iniciar, encolhendo por igual e sumindo ao chegar
                target ??= st.Dip(Taskbar.Target(st.Mon));
                double v = P(t, 0.2, end);
                double ex = EIO(v), ey = Math.Pow(v, 2.1);
                var pos = new Point(Lerp(c0.X, target.Value.X, ex), Lerp(c0.Y, target.Value.Y, ey));
                At(box, pos.X - w / 2, pos.Y - h / 2);
                sc.ScaleX = sc.ScaleY = Lerp(1, endScale, EIO(v));
                box.Opacity = 1 - P(v, 0.55, 1);
                return t < end;
            };
        }
    }
}
