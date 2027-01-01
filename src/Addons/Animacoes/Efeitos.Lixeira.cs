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
    /// <summary>As animações de mover para a lixeira: a lixeira com gravidade e o buraco negro.</summary>
    static partial class Efeitos
    {
        // =========================================================== lixeira

        static Stage _lixeira; // a animação da lixeira que está na tela

        /// <summary>
        /// Itens foram para a lixeira. origin: de onde saíram (pixels da tela). O Windows já moveu os itens quando isto é
        /// chamado: a duração escolhida só vale para o desenho, nunca segura a exclusão.
        /// </summary>
        public static void Trash(POINT origin, IList<BitmapSource> icons, int count, string preset, bool test = false)
        {
            var mon = MonitorAt(origin);
            if (!test && !Settings.Current.Fullscreen && FullscreenOn(mon)) return;
            double total = Settings.Current.TrashDur;
            // uma por vez: com durações longas, a exclusão seguinte toma o lugar da anterior
            _lixeira?.Dispensar();
            Stage palco = null;
            palco = Stage.Play(mon, st =>
            {
                st.Prazo(total + 4);
                return preset == "buraconegro" ? BlackHole(st, origin, icons, total) : GravityCan(st, origin, icons, count, total);
            }, null, () => { if (_lixeira == palco) _lixeira = null; });
            _lixeira = palco;
        }

        /// <summary>
        /// Uma duração total para a animação inteira. As fases são escritas no tempo natural (somam "natural" segundos) e
        /// todas esticam ou encolhem juntas: fase = fase natural × (total ÷ natural). A última acaba exatamente em "total".
        /// </summary>
        static Func<double, bool> NoTempo(double natural, double total, Action<double> quadro) => t =>
        {
            double k = Math.Min(1, t / total);
            quadro(k * natural);
            return k < 1;
        };

        /// <summary>Tamanho da lixeira em relação ao desenho original (64 x 78).</summary>
        const double CanScale = 0.75;

        static Func<double, bool> GravityCan(Stage st, POINT origin, IList<BitmapSource> icons, int count, double total)
        {
            var o = st.Dip(origin);
            var work = st.Dip(st.Mon.Work);
            var area = st.Area;
            // canto inferior direito, com a base 38 acima da barra de tarefas
            double cx = work.Right - 78, chao = work.Bottom - 38;

            // duas camadas com os itens no meio: o fundo da boca atrás deles e o corpo com a tampa na frente. As duas são
            // recortadas na borda da barra de tarefas, então a lixeira sai de trás dela e volta para trás dela
            var fundo = new Canvas { Width = 64, Height = 78 };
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
            var lidUp = new TranslateTransform(); // a tampa só anda reto, para cima e para baixo
            lid.RenderTransform = lidUp;
            fundo.Children.Add(mouth);
            can.Children.Add(body); can.Children.Add(ribs); can.Children.Add(lid);

            // número de itens (aparece quando chegam dois ou mais)
            var badge = new Border
            {
                CornerRadius = new CornerRadius(9), MinWidth = 18, Height = 18, Padding = new Thickness(5, 0, 5, 0), Background = B("#4CC2FF"), Opacity = 0,
                Child = new TextBlock { Text = count > 99 ? "99+" : count.ToString(), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = B("#0B1A26"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI") },
            };
            At(badge, 46, 26);
            can.Children.Add(badge);

            var cs = new ScaleTransform(CanScale, CanScale, 32, 75); // apoiada na base: o chão continua no mesmo lugar
            var ct = new TranslateTransform();
            var tg = new TransformGroup { Children = { cs, ct } };
            fundo.RenderTransform = tg;
            can.RenderTransform = tg;
            can.Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Direction = 270, Opacity = 0.32 };
            var recorte = new RectangleGeometry(new Rect(0, 0, area.Width, work.Bottom)); recorte.Freeze();
            Canvas Camada(Canvas peca)
            {
                At(peca, cx - 32, chao - 75);
                var c = new Canvas { Width = area.Width, Height = area.Height, Clip = recorte };
                c.Children.Add(peca);
                return c;
            }

            int n = Math.Max(1, Math.Min(3, icons?.Count ?? 0));
            var flyers = new List<Flyer>();
            for (int i = 0; i < n; i++) flyers.Add(new Flyer(icons != null && i < icons.Count ? icons[i] : null));
            st.Layer.Children.Add(Camada(fundo));
            for (int i = n - 1; i >= 0; i--) st.Layer.Children.Add(flyers[i].El);
            st.Layer.Children.Add(Camada(can));

            double boca = chao - (75 - 24) * CanScale;              // altura da boca
            double sumir = work.Bottom - chao + 75 * CanScale + 16;  // quanto desce para ficar inteira atrás da barra (com a sombra)
            const double alto = 30, salto = 13;                      // subida da tampa (no desenho) e do pulinho

            // fases no tempo natural
            const double sobe = 0.46, abre0 = 0.36, abre1 = 0.68, sai = 0.5, entre = 0.09, voo = 0.64;
            double chegou = sai + entre * (n - 1) + voo;
            double fecha0 = chegou + 0.02, fecha1 = fecha0 + 0.3;
            double pulo0 = fecha1 + 0.03, pulo1 = pulo0 + 0.24, fim = pulo1 + 0.32;

            return NoTempo(fim, total, t =>
            {
                double s = P(t, 0, sobe), y = (1 - (EO(s) + Suave(s)) / 2) * sumir;
                // a tampa sobe reta e fica flutuando de leve; só desce depois que o último item entrou inteiro
                double open = Suave(P(t, abre0, abre1)) * (1 - Suave(P(t, fecha0, fecha1)));
                lidUp.Y = -open * (alto + 1.6 * Math.Sin((t - abre0) * 7));
                mouth.Opacity = Clamp(open * 5);
                // a tampa encosta e o corpo cede um pouco; depois o pulinho, que para no alto, e a queda com gravidade
                double cede = Math.Sin(Math.PI * P(t, fecha1 - 0.06, pulo0 + 0.07));
                double estica = Math.Sin(Math.PI * P(t, pulo0 + 0.07, pulo1));
                y -= salto * Suave(P(t, pulo0, pulo1));
                double q = P(t, pulo1, fim);
                y += (salto + sumir) * q * q;
                ct.Y = y;
                cs.ScaleX = CanScale * (1 + 0.035 * cede - 0.025 * estica);
                cs.ScaleY = CanScale * (1 - 0.05 * cede + 0.04 * estica);
                if (count > 1) badge.Opacity = EO(P(t, sai + voo, sai + voo + 0.12));

                for (int i = 0; i < n; i++)
                {
                    var f = flyers[i];
                    double s0 = sai + entre * i;
                    var start = new Point(o.X + i * 9, o.Y + i * 6);
                    if (t < s0) { double k = EO(P(t, 0, 0.12)); f.Place(start, 0.9 + 0.18 * k, 0, k); continue; }
                    double x = P(t, s0, s0 + voo), u = 0.25 * x + 0.75 * Suave(x);
                    // um arco que entra pelo vão embaixo da tampa e desce até sumir atrás do corpo
                    double lado = start.X <= cx ? -1 : 1, dentro = boca + 15 + ct.Y;
                    var c1 = new Point(start.X + (cx - start.X) * 0.2, Math.Min(start.Y, boca) - 150);
                    var c2 = new Point(cx + lado * 30, boca - 30 + ct.Y);
                    f.Place(Cubica(start, c1, c2, new Point(cx, dentro), u), Lerp(1.08, 0.36 * CanScale, u), (i % 2 == 0 ? 1 : -1) * 28 * u, x < 1 ? 1 : 0);
                }
            });
        }

        static double Suave(double x) => 0.5 - 0.5 * Math.Cos(Math.PI * x);

        static Point Cubica(Point a, Point b, Point c, Point d, double u)
        {
            double v = 1 - u, k0 = v * v * v, k1 = 3 * v * v * u, k2 = 3 * v * u * u, k3 = u * u * u;
            return new Point(k0 * a.X + k1 * b.X + k2 * c.X + k3 * d.X, k0 * a.Y + k1 * b.Y + k2 * c.Y + k3 * d.Y);
        }

        static Func<double, bool> BlackHole(Stage st, POINT origin, IList<BitmapSource> icons, double total)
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
            return NoTempo(end, total, t =>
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
            });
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
                    Root.Opacity = 1;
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
    }
}
