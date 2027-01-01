using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Utilo.Addons.Animacoes
{
    /// <summary>
    /// Animações de minimizar e restaurar. A imagem da janela vira uma malha (Viewport3D com câmera ortográfica, que
    /// a placa de vídeo desenha) e cada animação só move os vértices: papel amassado, pinça de tecido, gênio e Beelzebub.
    /// Tudo em DIPs do palco. O quadro é uma posição de 0 (a janela inteira no lugar) a 1 (dentro do ícone da barra), então
    /// restaurar é a mesma animação percorrida de volta e a duração é só a velocidade com que a posição anda.
    /// </summary>
    static partial class Minimizar
    {
        public const string Papel = "papel", Tecido = "tecido", Genio = "genio", Beelzebub = "beelzebub";

        /// <summary>
        /// Monta a animação no palco. img: a janela; r: onde ela fica (DIPs); alvo: centro do ícone na barra; icone: tamanho
        /// do ícone (DIPs). Devolve o quadro, que recebe a posição de 0 a 1.
        /// </summary>
        public static Action<double> Montar(Stage st, BitmapSource img, Rect r, Point alvo, double icone, string preset, int seed = 7)
        {
            var m = new Malha(st.Area, img, preset is Papel or Tecido, preset == Papel);
            var palco = new Canvas { Width = st.Area.Width, Height = st.Area.Height }; // tudo da animação num elemento só
            palco.Children.Add(m.View);
            st.Layer.Children.Add(palco);
            Action<double> anim = preset switch
            {
                Papel => Amassar(m, r, alvo, icone, seed),
                Tecido => Pincar(m, r),
                Beelzebub => Sugar(m, palco, r),
                _ => GenieFx(m, r, alvo, icone),
            };
            return p => anim(Clamp(p));
        }

        // ---------------- malha ----------------

        sealed class Malha
        {
            public readonly Viewport3D View;
            public readonly MeshGeometry3D Mesh = new();
            public Malha(Size area, BitmapSource img, bool lit, bool paperBack)
            {
                var brush = new ImageBrush(img) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1, 1), Stretch = Stretch.Fill };
                RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
                brush.Freeze();
                var front = new DiffuseMaterial(brush);
                Material back = paperBack ? new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xEC, 0xEA, 0xE4))) : front;
                var model = new GeometryModel3D(Mesh, front) { BackMaterial = back };
                var group = new Model3DGroup();
                if (lit)
                {
                    group.Children.Add(new AmbientLight(Color.FromRgb(0x92, 0x92, 0x92)));
                    group.Children.Add(new DirectionalLight(Color.FromRgb(0x7A, 0x7A, 0x7A), new Vector3D(-0.35, 0.45, -1)));
                }
                else group.Children.Add(new AmbientLight(Colors.White));
                group.Children.Add(model);
                View = new Viewport3D
                {
                    Width = area.Width, Height = area.Height, IsHitTestVisible = false, ClipToBounds = false,
                    Camera = new OrthographicCamera(new Point3D(area.Width / 2, -area.Height / 2, 1000), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), area.Width) { NearPlaneDistance = 1, FarPlaneDistance = 4000 },
                };
                View.Children.Add(new ModelVisual3D { Content = group });
                Canvas.SetLeft(View, 0); Canvas.SetTop(View, 0);
            }
        }

        /// <summary>Ponto da tela (DIPs, y para baixo) no mundo 3D (y para cima).</summary>
        static Point3D W(double x, double y, double z = 0) => new(x, -y, z);

        static double Clamp(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
        static double P(double t, double a, double b) => Clamp((t - a) / (b - a));
        static double EIO(double x) => x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2;
        static double Smooth(double x) { x = Clamp(x); return x * x * (3 - 2 * x); }
        static double Lerp(double a, double b, double x) => a + (b - a) * x;

        /// <summary>Grade de (cols+1)x(rows+1) vértices com coordenadas de textura e triângulos virados para a câmera.</summary>
        static void Grade(MeshGeometry3D mesh, int cols, int rows)
        {
            var tc = new PointCollection((cols + 1) * (rows + 1));
            for (int j = 0; j <= rows; j++) for (int i = 0; i <= cols; i++) tc.Add(new Point(i / (double)cols, j / (double)rows));
            var idx = new Int32Collection(cols * rows * 6);
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    int a = j * (cols + 1) + i, b = a + 1, c = a + cols + 1, d = c + 1;
                    idx.Add(a); idx.Add(c); idx.Add(b);
                    idx.Add(b); idx.Add(c); idx.Add(d);
                }
            tc.Freeze(); idx.Freeze();
            mesh.TextureCoordinates = tc;
            mesh.TriangleIndices = idx;
        }

        // =========================================================== gênio

        static Action<double> GenieFx(Malha m, Rect r, Point alvo, double icone)
        {
            // colunas no meio também: num funil tão fechado, uma coluna só entortaria a imagem na diagonal de cada faixa
            const int cols = 8, rows = 110;
            Grade(m.Mesh, cols, rows);
            bool down = alvo.Y >= r.Y + r.Height / 2;
            double tw = Math.Max(4, icone * 0.22); // a ponta: um fio no meio do ícone
            return p =>
            {
                double bend = EIO(P(p, 0, 0.45));             // primeiro o pé afunila na direção do ícone
                double slide = EIO(P(p, 0.18, 1));            // depois a janela escorre pelo funil
                var pos = new Point3DCollection((rows + 1) * (cols + 1));
                for (int j = 0; j <= rows; j++)
                {
                    double v = j / (double)rows, y, f;
                    if (down)
                    {
                        double span = Math.Max(1, alvo.Y - r.Top);
                        y = Math.Min(alvo.Y, r.Top + v * r.Height + slide * span);
                        f = Funil((y - r.Top) / span);
                    }
                    else
                    {
                        double span = Math.Max(1, r.Bottom - alvo.Y);
                        y = Math.Max(alvo.Y, r.Bottom - (1 - v) * r.Height - slide * span);
                        f = Funil((r.Bottom - y) / span);
                    }
                    double k = bend * f;
                    double esq = Lerp(r.Left, alvo.X - tw / 2, k), dir = Lerp(r.Right, alvo.X + tw / 2, k);
                    for (int i = 0; i <= cols; i++) pos.Add(W(Lerp(esq, dir, i / (double)cols), y));
                }
                pos.Freeze();
                m.Mesh.Positions = pos;
                m.View.Opacity = 1 - P(p, 0.9, 1);
            };
        }

        /// <summary>Quanto o funil já fechou (0 em cima, 1 no ícone): parte suave da borda de cima e aperta forte no resto, então a
        /// metade de baixo é um pescoço fino, e não uma rampa.</summary>
        static double Funil(double x) => 1 - Math.Pow(1 - Smooth(x), 2.4);

        // =========================================================== papel amassado

        const double Amassado = 0.13 / 0.45; // parte do tempo amassando; o resto é o voo da bolinha
        static readonly double[] Steps = { 0, 0.3, 0.52, 0.7, 0.86, 1 };

        static Action<double> Amassar(Malha m, Rect r, Point alvo, double icone, int seed)
        {
            const int cols = 6, rows = 5;
            var rnd = new Random(seed);
            var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            double rb = Math.Clamp(Math.Min(r.Width, r.Height) * 0.09, 20, 42); // raio da bolinha
            int nv = (cols + 1) * (rows + 1);
            var orig = new Point[nv];
            var fin = new Point3D[nv];
            for (int j = 0; j <= rows; j++)
                for (int i = 0; i <= cols; i++)
                {
                    int k = j * (cols + 1) + i;
                    var o = new Point(r.X + r.Width * i / cols, r.Y + r.Height * j / rows);
                    orig[k] = o;
                    bool edge = i == 0 || j == 0 || i == cols || j == rows;
                    double ang = Math.Atan2(o.Y - c.Y, o.X - c.X) + (rnd.NextDouble() - 0.5) * 0.5;
                    double rad = edge ? rb * (0.78 + 0.27 * rnd.NextDouble()) : rb * 0.72 * Math.Sqrt(rnd.NextDouble());
                    fin[k] = new Point3D(c.X + Math.Cos(ang) * rad, c.Y + Math.Sin(ang) * rad, (rnd.NextDouble() - 0.5) * rb * 1.6);
                }

            // etapas com vincos novos (tremidos), como animação à mão; entre uma e outra o papel passa sem saltos, para as
            // durações longas não ficarem aos trancos
            double jit = Math.Min(r.Width, r.Height) * 0.07;
            var keys = new Point3D[Steps.Length][];
            for (int s = 0; s < Steps.Length; s++)
            {
                double a = Steps[s], amp = Math.Sin(Math.PI * a);
                keys[s] = new Point3D[nv];
                for (int k = 0; k < nv; k++)
                {
                    double x = Lerp(orig[k].X, fin[k].X, a) + (rnd.NextDouble() - 0.5) * 2 * jit * amp;
                    double y = Lerp(orig[k].Y, fin[k].Y, a) + (rnd.NextDouble() - 0.5) * 2 * jit * amp;
                    double z = fin[k].Z * a + (rnd.NextDouble() - 0.5) * jit * 3 * amp;
                    keys[s][k] = new Point3D(x, y, z);
                }
            }

            // cada triângulo com vértices próprios: faces chapadas, com luz e sombra nos vincos
            var tri = new int[cols * rows * 6];
            var tc = new PointCollection(tri.Length);
            int n = 0;
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    int a = j * (cols + 1) + i, b = a + 1, cc = a + cols + 1, d = cc + 1;
                    foreach (var v in new[] { a, cc, b, b, cc, d }) tri[n++] = v;
                }
            var idx = new Int32Collection(tri.Length);
            for (int q = 0; q < tri.Length; q++)
            {
                int v = tri[q];
                tc.Add(new Point((v % (cols + 1)) / (double)cols, (v / (cols + 1)) / (double)rows));
                idx.Add(q);
            }
            tc.Freeze(); idx.Freeze();
            m.Mesh.TextureCoordinates = tc;
            m.Mesh.TriangleIndices = idx;

            double endScale = Math.Max(4, icone * 0.5) / (2 * rb); // chega com metade do tamanho do ícone
            var ctrl = new Point(Lerp(c.X, alvo.X, 0.45), Math.Min(c.Y, alvo.Y) - Math.Min(70, r.Height * 0.12));
            double spin = (alvo.X >= c.X ? 1 : -1) * 220 * Math.PI / 180;
            return p =>
            {
                if (p <= Amassado)
                {
                    double q = p / Amassado * (Steps.Length - 1);
                    int s = Math.Min(Steps.Length - 2, (int)q);
                    double f = q - s;
                    var pos = new Point3DCollection(tri.Length);
                    foreach (var v in tri) { var a = keys[s][v]; var b = keys[s + 1][v]; pos.Add(W(Lerp(a.X, b.X, f), Lerp(a.Y, b.Y, f), Lerp(a.Z, b.Z, f))); }
                    pos.Freeze();
                    m.Mesh.Positions = pos;
                    m.View.Opacity = 1;
                    return;
                }
                // a bolinha cai num arco até o ícone, girando e encolhendo
                double u = P(p, Amassado, 1);
                double ue = u * u * 0.55 + u * 0.45;
                double iu = 1 - ue;
                var at = new Point(iu * iu * c.X + 2 * iu * ue * ctrl.X + ue * ue * alvo.X, iu * iu * c.Y + 2 * iu * ue * ctrl.Y + ue * ue * alvo.Y);
                double sc = Lerp(1, endScale, EIO(u)), ang = spin * ue, cs = Math.Cos(ang), sn = Math.Sin(ang);
                var last = keys[Steps.Length - 1];
                var p2 = new Point3DCollection(tri.Length);
                foreach (var v in tri)
                {
                    double dx = (last[v].X - c.X) * sc, dy = (last[v].Y - c.Y) * sc;
                    p2.Add(W(at.X + dx * cs - dy * sn, at.Y + dx * sn + dy * cs, last[v].Z * sc));
                }
                p2.Freeze();
                m.Mesh.Positions = p2;
                m.View.Opacity = 1 - P(u, 0.86, 1);
            };
        }

        // =========================================================== pinça de tecido

        static Action<double> Pincar(Malha m, Rect r)
        {
            const int cols = 22, rows = 16;
            Grade(m.Mesh, cols, rows);
            var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            double rmax = Math.Sqrt(r.Width * r.Width + r.Height * r.Height) / 2;
            int nv = (cols + 1) * (rows + 1);
            var d = new Vector[nv]; var rho = new double[nv]; var th = new double[nv];
            for (int j = 0; j <= rows; j++)
                for (int i = 0; i <= cols; i++)
                {
                    int k = j * (cols + 1) + i;
                    d[k] = new Point(r.X + r.Width * i / cols, r.Y + r.Height * j / rows) - c;
                    rho[k] = d[k].Length / rmax;
                    th[k] = Math.Atan2(d[k].Y, d[k].X);
                }
            const double lead = 0.75, folds = 7;
            return x =>
            {
                // começa com calma e acelera; o meio vai antes e o resto do pano é puxado atrás até sumir no ponto
                double p = Math.Pow(x, 1.5);
                var pos = new Point3DCollection(nv);
                for (int k = 0; k < nv; k++)
                {
                    double pe = Clamp(p * (1 + lead) - lead * rho[k]);
                    double keep = 1 - EIO(pe);
                    double wave = Math.Sin(folds * th[k]) * Math.Sin(Math.PI * pe);
                    double len = d[k].Length * keep;
                    var dir = len > 1e-6 ? d[k] / d[k].Length : new Vector(0, 0);
                    var perp = new Vector(-dir.Y, dir.X);
                    var off = dir * len + perp * (len * 0.09 * wave);
                    double z = -Math.Pow(1 - Math.Min(1, rho[k]), 2) * rmax * 0.5 * Math.Min(1, p * 2) + len * 0.16 * wave;
                    pos.Add(W(c.X + off.X, c.Y + off.Y, z));
                }
                pos.Freeze();
                m.Mesh.Positions = pos;
                m.View.Opacity = Lerp(1, 0.94, P(p, 0, 0.1)) * (1 - P(p, 0.9, 1)); // cheia nas pontas: não pisca ao trocar com a janela
            };
        }
    }
}
