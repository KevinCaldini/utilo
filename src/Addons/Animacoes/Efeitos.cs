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
    static partial class Efeitos
    {
        // ---------------- curvas ----------------
        static double Clamp(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
        static double P(double t, double a, double b) => Clamp((t - a) / (b - a));
        static double EO(double x) => 1 - Math.Pow(1 - x, 3);
        static double EI(double x) => x * x * x;
        static double EIO(double x) => x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2;
        static double Back(double x) { const double c = 1.25; return 1 + (c + 1) * Math.Pow(x - 1, 3) + c * Math.Pow(x - 1, 2); }
        static double Lerp(double a, double b, double x) => a + (b - a) * x;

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
