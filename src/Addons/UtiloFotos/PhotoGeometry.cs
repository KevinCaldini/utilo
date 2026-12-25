using System;

namespace Utilo.Addons.Fotos
{
    /// <summary>Uma conta de lugar: x' = A·x + C·y + E, y' = B·x + D·y + F.</summary>
    readonly record struct Afim(double A, double B, double C, double D, double E, double F)
    {
        public static readonly Afim Nada = new(1, 0, 0, 1, 0, 0);
        public static Afim Anda(double x, double y) => new(1, 0, 0, 1, x, y);
        public static Afim Escala(double x, double y) => new(x, 0, 0, y, 0, 0);
        public static Afim Gira(double graus) { var (s, c) = Exato(graus); return new(c, s, -s, c, 0, 0); }
        /// <summary>Primeiro esta, depois a outra.</summary>
        public Afim Depois(Afim o) => new(A * o.A + B * o.C, A * o.B + B * o.D, C * o.A + D * o.C, C * o.B + D * o.D, E * o.A + F * o.C + o.E, E * o.B + F * o.D + o.F);
        public Ponto De(double x, double y) => new(A * x + C * y + E, B * x + D * y + F);
        public Ponto De(Ponto p) => De(p.X, p.Y);
        public Afim Volta() { double d = 1 / (A * D - B * C); return new(D * d, -B * d, -C * d, A * d, (C * F - D * E) * d, (B * E - A * F) * d); }
        /// <summary>Quantas unidades de lá cabem numa daqui.</summary>
        public double Tamanho => Math.Sqrt(Math.Abs(A * D - B * C));

        // um quarto de volta tem de ser exato: com o seno de 90° em ponto flutuante a foto sairia reamostrada
        static (double, double) Exato(double g)
        {
            double r = ((g % 360) + 360) % 360;
            return r switch { 0 => (0, 1), 90 => (1, 0), 180 => (0, -1), 270 => (-1, 0), _ => Math.SinCos(g * Math.PI / 180) };
        }
    }

    static class Geometria
    {
        /// <summary>O tamanho da foto depois dos quartos de volta.</summary>
        public static (double W, double H) Virada(Recorte r, double w, double h) => r.Quartos % 2 == 0 ? (w, h) : (h, w);

        /// <summary>Quanto a foto cresce ao ser endireitada, para não sobrar canto vazio.</summary>
        public static double Folga(double w, double h, double graus) { var (s, c) = Math.SinCos(Math.Abs(graus) * Math.PI / 180); return Math.Max(c + h / w * s, c + w / h * s); }

        /// <summary>Da foto virada, espelhada e endireitada (pixels, a partir do canto) para a foto como está no arquivo.</summary>
        public static Afim ParaFoto(Recorte r, double w, double h)
        {
            var (ow, oh) = Virada(r, w, h); var m = Afim.Anda(-ow / 2, -oh / 2);
            if (r.Angulo != 0) m = m.Depois(Afim.Gira(-r.Angulo)).Depois(Afim.Escala(1 / Folga(ow, oh, r.Angulo), 1 / Folga(ow, oh, r.Angulo)));
            if (r.EspelhoH || r.EspelhoV) m = m.Depois(Afim.Escala(r.EspelhoH ? -1 : 1, r.EspelhoV ? -1 : 1));
            return m.Depois(Afim.Gira(-90 * r.Quartos)).Depois(Afim.Anda(w / 2, h / 2));
        }

        /// <summary>Do projeto para dentro da camada: pixels do projeto a partir do canto dela, sem o giro.</summary>
        public static Afim ParaCamada(Camada c) => Afim.Anda(-c.X - c.W / 2, -c.Y - c.H / 2).Depois(Afim.Gira(-c.Giro)).Depois(Afim.Anda(c.W / 2, c.H / 2));

        /// <summary>Do projeto para os pixels da foto.</summary>
        public static Afim ParaFoto(Camada c, double w, double h)
        {
            var (ow, oh) = Virada(c.Recorte, w, h); var r = c.Recorte;
            return ParaCamada(c).Depois(Afim.Escala(r.W * ow / c.W, r.H * oh / c.H)).Depois(Afim.Anda(r.X * ow, r.Y * oh)).Depois(ParaFoto(r, w, h));
        }

        /// <summary>
        /// Outro recorte na mesma foto: a caixa muda junto para o que continua à vista ficar onde estava, no mesmo tamanho.
        /// </summary>
        public static Camada Recortar(Camada c, Recorte novo, double w, double h)
        {
            var (aw, ah) = Virada(c.Recorte, w, h); var (nw, nh) = Virada(novo, w, h);
            // pixels do projeto por pixel da foto virada, nos dois sentidos
            double kx = c.W / (c.Recorte.W * aw), ky = c.H / (c.Recorte.H * ah); if ((c.Recorte.Quartos - novo.Quartos) % 2 != 0) (kx, ky) = (ky, kx);
            double lw = novo.W * nw * kx, lh = novo.H * nh * ky;
            if (c.Recorte.Quartos != novo.Quartos) return c with { Recorte = novo, X = c.X + c.W / 2 - lw / 2, Y = c.Y + c.H / 2 - lh / 2, W = lw, H = lh };
            // o centro novo, medido dentro da caixa antiga e levado para o projeto
            double cx = (novo.X + novo.W / 2 - c.Recorte.X) * aw * kx, cy = (novo.Y + novo.H / 2 - c.Recorte.Y) * ah * ky; var p = ParaCamada(c).Volta().De(cx, cy);
            return c with { Recorte = novo, X = p.X - lw / 2, Y = p.Y - lh / 2, W = lw, H = lh };
        }

        /// <summary>O maior recorte com esta proporção no meio de uma foto de w x h: ela cobre a caixa inteira sem esticar.</summary>
        public static Recorte Cobrir(double w, double h, double proporcao) { double f = proporcao * h / w; return f <= 1 ? Recorte.Inteiro with { X = (1 - f) / 2, W = f } : Recorte.Inteiro with { Y = (1 - 1 / f) / 2, H = 1 / f }; }
        /// <summary>O mesmo, para uma moldura já recortada e que vai mudar de proporção.</summary>
        public static Recorte Ajeitar(Camada c, double proporcao) { var r = c.Recorte; double foto = c.W / c.H * r.H / r.W; if (Math.Abs(proporcao - c.W / c.H) < 1e-6) return r; var n = Cobrir(foto, 1, proporcao); return r with { X = n.X, Y = n.Y, W = n.W, H = n.H }; }

        /// <summary>Um quarto de volta para a direita (1) ou para a esquerda (-1), em volta do centro da camada.</summary>
        public static Camada Virar(Camada c, int para, double w, double h)
        {
            if (!c.EhFoto) return c with { X = c.X + c.W / 2 - c.H / 2, Y = c.Y + c.H / 2 - c.W / 2, W = c.H, H = c.W, Gradiente = c.Gradiente is { Radial: false } g ? g with { Angulo = (g.Angulo + 90 * para + 360) % 360 } : c.Gradiente };
            var r = c.Recorte; double x = para > 0 ? 1 - r.Y - r.H : r.Y, y = para > 0 ? r.X : 1 - r.X - r.W;
            return c with { Recorte = r with { Quartos = (r.Quartos + para + 4) % 4, X = x, Y = y, W = r.H, H = r.W, EspelhoH = r.EspelhoV, EspelhoV = r.EspelhoH }, X = c.X + c.W / 2 - c.H / 2, Y = c.Y + c.H / 2 - c.W / 2, W = c.H, H = c.W };
        }

        /// <summary>Espelha o que está à vista: o recorte vai para o outro lado da foto e o endireitar troca de sentido.</summary>
        public static Recorte Espelhar(Recorte r, bool deitado)
        {
            return r with { X = deitado ? 1 - r.X - r.W : r.X, Y = deitado ? r.Y : 1 - r.Y - r.H, Angulo = -r.Angulo, EspelhoH = r.EspelhoH ^ deitado, EspelhoV = r.EspelhoV ^ !deitado };
        }

        // ------------------------------------------------ a lente ------------------------------------------------
        /// <summary>Onde ler a foto para corrigir a distorção: do ponto certo para o ponto torto. Nunca cai fora dela.</summary>
        public static Ponto Lente(double x, double y, double w, double h, double distorcao)
        {
            if (distorcao == 0) return new(x, y); double k = distorcao / 100 * 0.35, dx = x - w / 2, dy = y - h / 2, f = (1 + k * (dx * dx + dy * dy) / ((w * w + h * h) / 4)) / (k > 0 ? 1 + k : 1);
            return new(w / 2 + dx * f, h / 2 + dy * f);
        }
        /// <summary>O caminho de volta, para desenhar na tela o que está guardado em pontos da foto.</summary>
        public static Ponto LenteDeVolta(double x, double y, double w, double h, double distorcao)
        {
            if (distorcao == 0) return new(x, y); double a = x, b = y;
            for (int i = 0; i < 12; i++) { var p = Lente(a, b, w, h, distorcao); a += x - p.X; b += y - p.Y; }
            return new(a, b);
        }
    }
}
