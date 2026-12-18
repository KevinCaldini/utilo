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
            public Flyer(BitmapSource icon)
            {
                FrameworkElement body;
                if (icon != null) body = new Image { Source = icon, Width = 48, Height = 48, Stretch = Stretch.Uniform };
                else
                {
                    var g = new Canvas { Width = 48, Height = 48 };
                    var page = new Path { Data = Geometry.Parse("M12,5 H29 L38,14 V41 Q38,44 35,44 H12 Q9,44 9,41 V8 Q9,5 12,5 Z"), Fill = V("#FFFFFF", "#E8EDF3"), Stroke = B("#8A94A3"), StrokeThickness = 1.2 };
                    var fold = new Path { Data = Geometry.Parse("M29,5 V14 H38"), Fill = B("#D5DCE5"), Stroke = B("#8A94A3"), StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round };
                    var lines = new Path { Data = Geometry.Parse("M15,22 H32 M15,27 H32 M15,32 H26"), Stroke = B("#4CC2FF"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                    g.Children.Add(page); g.Children.Add(fold); g.Children.Add(lines);
                    body = g;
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
            const double S = 150;
            // o buraco abre ao lado do item (para cima e à direita), sempre inteiro dentro do monitor
            double hx = Math.Clamp(o.X + 140, work.Left + S, work.Right - S);
            double hy = Math.Clamp(o.Y - 80, work.Top + S, work.Bottom - S);
            if (Math.Abs(hx - o.X) < 60 && Math.Abs(hy - o.Y) < 60) hx = Math.Clamp(o.X - 140, work.Left + S, work.Right - S);
            var hc = new Point(hx, hy);

            // esfera preta fosca (como a referência): sem disco de acreção, só uma sombra clara e suave em volta
            // para separar a esfera do fundo, e dois reflexos foscos e apagados dentro
            var hole = new Canvas { Width = S * 1.4, Height = S * 1.4 };
            double c = S * 0.7;
            var halo = new Ellipse { Width = S * 0.98, Height = S * 0.98, Fill = B("#D7DBE1", 0.38), Effect = new BlurEffect { Radius = 16 } };
            At(halo, c - S * 0.49, c - S * 0.49);
            var disc = new Ellipse { Width = S * 0.86, Height = S * 0.86 };
            var dg = new RadialGradientBrush { GradientOrigin = new Point(0.34, 0.3), Center = new Point(0.42, 0.4), RadiusX = 0.72, RadiusY = 0.72 };
            dg.GradientStops.Add(new GradientStop(Color.FromRgb(0x1C, 0x1D, 0x21), 0));
            dg.GradientStops.Add(new GradientStop(Color.FromRgb(0x0B, 0x0B, 0x0D), 0.55));
            dg.GradientStops.Add(new GradientStop(Color.FromRgb(0x05, 0x05, 0x06), 1));
            disc.Fill = dg;
            At(disc, c - S * 0.43, c - S * 0.43);
            // véu fosco por cima (lembra o Mica): claro bem leve em cima, some embaixo
            var veil = new Ellipse { Width = S * 0.86, Height = S * 0.86, Fill = new LinearGradientBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 90) };
            At(veil, c - S * 0.43, c - S * 0.43);
            var swirl = new Canvas { Width = S * 1.4, Height = S * 1.4 };
            var stroke = new PathFigure { StartPoint = new Point(c - S * 0.2, c + S * 0.12), IsFilled = false };
            stroke.Segments.Add(new BezierSegment(new Point(c - S * 0.24, c - S * 0.06), new Point(c - S * 0.2, c - S * 0.2), new Point(c - S * 0.08, c - S * 0.27), true));
            var left = new PathGeometry(); left.Figures.Add(stroke); left.Freeze();
            swirl.Children.Add(new Path { Data = left, Stroke = B("#4A4D54", 0.55), StrokeThickness = S * 0.085, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Effect = new BlurEffect { Radius = 7 } });
            swirl.Children.Add(new Path { Data = Arc(c, c, S * 0.27, 10, 60), Stroke = B("#4A4D54", 0.45), StrokeThickness = S * 0.075, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Effect = new BlurEffect { Radius = 7 } });
            var spin = new RotateTransform(0, c, c);
            swirl.RenderTransform = spin;
            hole.Children.Add(halo); hole.Children.Add(disc); hole.Children.Add(veil); hole.Children.Add(swirl);
            var hs = new ScaleTransform(0, 0, c, c);
            hole.RenderTransform = hs;
            At(hole, hc.X - c, hc.Y - c);


            int n = Math.Max(1, Math.Min(3, icons?.Count ?? 0));
            var flyers = new List<Flyer>();
            for (int i = 0; i < n; i++) flyers.Add(new Flyer(icons != null && i < icons.Count ? icons[i] : null));
            st.Layer.Children.Add(hole);
            foreach (var f in flyers) st.Layer.Children.Add(f.El);

            const double end = 1.32;
            return t =>
            {
                double grow = Back(P(t, 0, 0.32));
                double close = EI(P(t, 1.02, 1.28));
                double pulse = 1 + 0.06 * Math.Sin(Math.PI * P(t, 0.9, 1.04));
                hs.ScaleX = hs.ScaleY = Math.Max(0, grow * pulse * (1 - close));
                spin.Angle = 40 * t + 160 * close * close; // giro lento: a esfera quase parada
                hole.Opacity = Clamp(P(t, 0, 0.12)) * (1 - P(t, 1.2, 1.3));

                for (int i = 0; i < n; i++)
                {
                    var f = flyers[i];
                    var start = new Point(o.X + i * 9, o.Y + i * 6);
                    double s0 = 0.16 + 0.05 * i;
                    if (t < s0) { f.Place(start, 1, 0, EO(P(t, 0, 0.08))); continue; }
                    double u = EI(P(t, s0, 0.98));
                    // espiral: o raio encolhe enquanto o item dá uma volta e meia em volta do centro
                    double dx = start.X - hc.X, dy = start.Y - hc.Y;
                    double r0 = Math.Sqrt(dx * dx + dy * dy), a0 = Math.Atan2(dy, dx);
                    double ang = a0 + u * Math.PI * 2.6;
                    double r = r0 * (1 - u);
                    var pos = new Point(hc.X + r * Math.Cos(ang), hc.Y + r * Math.Sin(ang));
                    f.Place(pos, Lerp(1, 0.06, u), 320 * u, 1 - P(u, 0.8, 1));
                }

                return t < end;
            };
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
