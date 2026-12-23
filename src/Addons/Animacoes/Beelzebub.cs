using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Utilo.Addons.Animacoes
{
    /// <summary>
    /// Beelzebub: um portal roxo com uma estrela de 4 pontas nasce no centro da janela, abre até 50 DIPs de raio e puxa a
    /// janela para dentro com uma torção leve, que começa no meio e chega às bordas por último. Da metade em diante os 4 cantos viram
    /// braços curvos, e o miolo não para de girar: os braços esticam e se enrolam cada vez mais, até uma ponta quase
    /// encostar na outra, enquanto são engolidos; depois o portal fecha num ponto.
    /// O redemoinho e a estrela são imagens calculadas uma vez só; a cada quadro a placa de vídeo só gira e escala as
    /// imagens e desenha a malha da janela.
    /// </summary>
    static partial class Minimizar
    {
        const double PortalRaio = 50;      // DIPs: acompanha a escala da tela
        const double PortalFolga = 1.6;    // a imagem vai além do raio, para caber a aura
        const double Torcao = 1.15;        // radianos (uns 65 graus) no total: a janela ainda se reconhece enquanto gira

        const double Bracos = 0.45;        // daqui em diante a janela vira 4 braços; antes disso só torce
        const double Curva = 6.4;          // radianos que cada braço se enrola da ponta até o miolo, crescendo até quase o fim

        static Action<double> Sugar(Malha m, Canvas palco, Rect r)
        {
            const int cols = 96, rows = 64; // malha fina: as pontas dos braços são estreitas e bem curvas
            Grade(m.Mesh, cols, rows);
            var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            double rmax = Math.Sqrt(r.Width * r.Width + r.Height * r.Height) / 2;
            int nv = (cols + 1) * (rows + 1);
            double a = r.Width / 2, b = r.Height / 2, alcance = Math.Min(rmax, Math.Min(a, b) * 1.3);
            var d = new Vector[nv]; var rho = new double[nv];
            var dir = new double[nv]; var vira = new double[nv]; var aberto = new double[nv]; var enrolado = new double[nv];
            for (int j = 0; j <= rows; j++)
                for (int i = 0; i <= cols; i++)
                {
                    int k = j * (cols + 1) + i;
                    d[k] = new Point(r.X + r.Width * i / cols, r.Y + r.Height * j / rows) - c;
                    rho[k] = d[k].Length / rmax;
                    dir[k] = Math.Atan2(d[k].Y, d[k].X);
                    // nos braços os cantos ficam a 90 graus um do outro, seja qual for o formato da janela
                    double x = d[k].X / a, y = d[k].Y / b, reto = Math.Atan2(y, x);
                    vira[k] = reto - dir[k];
                    // quatro lóbulos: 1 na direção dos cantos (em ponta) e o fundo do vão no meio dos lados. Enrolados, os braços
                    // ficam mais largos na base: a curva forte os afina, e sem isso virariam fios. |cos 2t| = raiz((1 + cos 4t) / 2)
                    double lobulo = 1 - Math.Sqrt((1 + Math.Cos(4 * reto)) / 2), anel = alcance * Math.Max(Math.Abs(x), Math.Abs(y));
                    aberto[k] = anel * Lerp(0.26, 1, Math.Pow(lobulo, 1.15));
                    enrolado[k] = anel * Lerp(0.3, 1, Math.Pow(lobulo, 0.75));
                }

            double raio = Math.Min(PortalRaio, Math.Min(r.Width, r.Height) * 0.4), lado = raio * PortalFolga * 2;
            var portal = new Canvas { Width = lado, Height = lado };
            var abre = new ScaleTransform(0, 0, lado / 2, lado / 2);
            portal.RenderTransform = abre;
            Canvas.SetLeft(portal, c.X - lado / 2); Canvas.SetTop(portal, c.Y - lado / 2);
            T Camada<T>(BitmapSource img, T t) where T : Transform
            {
                var el = new Image { Source = img, Width = lado, Height = lado, RenderTransform = t };
                RenderOptions.SetBitmapScalingMode(el, BitmapScalingMode.HighQuality);
                portal.Children.Add(el);
                return t;
            }
            var giro = Camada(Redemoinho.Value, new RotateTransform(0, lado / 2, lado / 2));
            var nevoa = Camada(Nevoa.Value, new RotateTransform(0, lado / 2, lado / 2));
            var brilho = Camada(Estrela.Value, new ScaleTransform(0, 0, lado / 2, lado / 2));
            palco.Children.Add(portal);

            const double lead = 0.9;
            return p =>
            {
                double q = P(p, 0.14, 0.88);
                double forma = Smooth(P(p, Bracos, 0.7)), enrola = Smooth(P(p, 0.55, 0.8));
                // o tamanho segura no começo e o giro acelera até o fim, para nunca parecer uma figura parada encolhendo
                double some = 1 - Math.Pow(P(p, 0.5, 0.93), 2.3);
                double curva = Curva * Math.Pow(P(p, Bracos, 0.9), 1.3), giroTodo = 1.5 * Math.Pow(P(p, Bracos, 0.95), 1.6);
                double canto = Torcao * Smooth(Clamp(q * (1 + lead) - lead)), ponta = Math.Max(1e-6, Lerp(rmax, alcance * some, forma));
                var pos = new Point3DCollection(nv);
                for (int k = 0; k < nv; k++)
                {
                    // o meio vai antes: encolhe e torce primeiro, e as bordas são puxadas atrás dele
                    double pe = Smooth(Clamp(q * (1 + lead) - lead * rho[k]));
                    double dist = Lerp(rho[k] * rmax * (1 - pe), Lerp(aberto[k], enrolado[k], enrola) * some, forma);
                    // a curva depende só da distância já encolhida: as pontas ficam para trás e a malha não dobra
                    double ang = dir[k] + vira[k] * forma + Lerp(Torcao * pe, canto, forma) + giroTodo + curva * (1 - Clamp(dist / ponta));
                    pos.Add(W(c.X + dist * Math.Cos(ang), c.Y + dist * Math.Sin(ang)));
                }
                pos.Freeze();
                m.Mesh.Positions = pos;
                m.View.Opacity = 1 - P(p, 0.9, 0.93);

                double nasce = 1 - Math.Pow(1 - P(p, 0, 0.2), 3), fecha = 1 - Smooth(P(p, 0.87, 1));
                double gole = 1 + 0.08 * Math.Sin(Math.PI * P(p, 0.68, 0.92)); // incha de leve ao engolir as bordas
                abre.ScaleX = abre.ScaleY = nasce * fecha * gole;
                portal.Opacity = P(p, 0, 0.04) * (1 - P(p, 0.96, 1));
                giro.Angle = 230 * p;
                nevoa.Angle = 380 * p;
                brilho.ScaleX = brilho.ScaleY = Smooth(P(p, 0.03, 0.24)) * (1 + 0.07 * Math.Sin(6 * Math.PI * p));
            };
        }

        // ---------------- imagens do portal ----------------

        static readonly Lazy<BitmapSource> Redemoinho = new(() => Pintar((x, y) =>
        {
            double r = Math.Sqrt(x * x + y * y), th = Math.Atan2(y, x), l = Math.Log(r + 0.12);
            double braco = 0.5 + 0.5 * Math.Sin(3 * th - 6.5 * l), fino = 0.5 + 0.5 * Math.Sin(5 * th - 10 * l + 1.3);
            double corpo = 1 - Smooth((r - 0.78) / 0.24);
            double aura = r > 0.8 ? 0.55 * Math.Exp(-Math.Pow((r - 0.8) / 0.32, 2)) * (1 - Smooth((r - 1.3) / 0.3)) : 0;
            var cor = Mistura((0x1A, 0x06, 0x38), (0x7A, 0x2B, 0xDE), 0.18 + 0.62 * braco);
            cor = Mistura(cor, (0xC7, 0x7B, 0xFF), 0.55 * fino * fino * braco);
            cor = Mistura(cor, (0x8B, 0x3D, 0xF0), Smooth((r - 0.75) / 0.25)); // a borda se desfaz na aura
            return (cor, Math.Max(0.96 * corpo, aura));
        }));

        static readonly Lazy<BitmapSource> Nevoa = new(() => Pintar((x, y) =>
        {
            double r = Math.Sqrt(x * x + y * y), th = Math.Atan2(y, x), l = Math.Log(r + 0.2);
            double fio = Math.Pow(0.5 + 0.5 * Math.Sin(2 * th - 5 * l + 0.8), 4);
            return ((0xD9, 0x9B, 0xFF), 0.42 * fio * Smooth(r / 0.35) * (1 - Smooth((r - 0.6) / 0.5)));
        }));

        static readonly Lazy<BitmapSource> Estrela = new(() => Pintar((x, y) =>
        {
            double r = Math.Sqrt(x * x + y * y);
            static double Raio(double ao, double do_)
            {
                double f = 1 - Math.Abs(ao) / 0.92;
                if (f <= 0) return 0;
                double larg = 0.012 + 0.05 * f * f;
                return Math.Pow(f, 1.1) * Math.Exp(-(do_ * do_) / (larg * larg));
            }
            double luz = Math.Max(Raio(x, y), Raio(y, x)) + Math.Exp(-(r * r) / 0.012);
            double halo = 0.75 * Math.Exp(-(r * r) / 0.07) + 0.25 * Math.Exp(-(r * r) / 0.3);
            var cor = Mistura((0xA8, 0x4B, 0xF7), (0xFF, 0xA6, 0xDC), Clamp(halo * 0.6 + luz));
            cor = Mistura(cor, (0xFF, 0xF4, 0xF8), Smooth(luz * 1.15));
            return (cor, Clamp(luz + halo));
        }));

        static (double r, double g, double b) Mistura((double r, double g, double b) a, (double r, double g, double b) b, double k)
        {
            k = Clamp(k);
            return (Lerp(a.r, b.r, k), Lerp(a.g, b.g, k), Lerp(a.b, b.b, k));
        }

        /// <summary>Uma imagem quadrada calculada ponto a ponto. x e y em raios do portal, com o centro em (0, 0).</summary>
        static BitmapSource Pintar(Func<double, double, ((double r, double g, double b) cor, double alfa)> f)
        {
            const int N = 288;
            var px = new int[N * N];
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    var (c, a) = f(((i + 0.5) / N * 2 - 1) * PortalFolga, ((j + 0.5) / N * 2 - 1) * PortalFolga);
                    a = Clamp(a);
                    px[j * N + i] = ((int)Math.Round(255 * a) << 24) | ((int)(c.r * a) << 16) | ((int)(c.g * a) << 8) | (int)(c.b * a);
                }
            var b = BitmapSource.Create(N, N, 96, 96, PixelFormats.Pbgra32, null, px, N * 4);
            b.Freeze();
            return b;
        }
    }
}
