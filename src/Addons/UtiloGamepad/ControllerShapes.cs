using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.Gamepad
{
    /// <summary>Onde fica cada coisa num controle, em pontos de um quadro de 640 x 460, e com que cores ele é feito.</summary>
    sealed class Desenho
    {
        public Familia Familia;
        public Geometry Corpo;
        /// <summary>A parte de outra cor por cima do corpo (o miolo preto do DualSense). Pode não haver.</summary>
        public Geometry Miolo, Painel;
        /// <summary>As luzes do controle, na cor do perfil.</summary>
        public Geometry Luz;
        public Point Le, Ld, Cruz, Face;
        public double Alavanca = 37, Afasta = 33, Raio = 16.5;
        public Color Claro, Escuro, MioloClaro, MioloEscuro, Peca, PecaFunda, Letra;
        /// <summary>Cor de cada letra (A, B, X, Y). Nulo: todas na cor da letra.</summary>
        public Color[] Cores;
        public bool CruzPartida;
        public readonly Dictionary<Botao, Geometry> Zonas = [];
    }

    /// <summary>Os seis controles. As peças que se clicam, que acendem e que se desenham são sempre a mesma forma.</summary>
    static class Desenhos
    {
        public const double Largura = 640, Altura = 460, Meio = 320;
        static readonly Dictionary<Familia, Desenho> _prontos = [];

        public static Desenho De(Familia f) => _prontos.TryGetValue(f, out var d) ? d : _prontos[f] = Montar(f);
        public static bool Tem(Familia f, Botao b, bool palhetas) => De(f).Zonas.ContainsKey(b) && (palhetas || b is not (Botao.PalhetaE or Botao.PalhetaD));

        static Color C(uint v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);

        static Desenho Montar(Familia f)
        {
            var d = new Desenho { Familia = f };
            switch (f)
            {
                case Familia.Xbox: Xbox(d); break;
                case Familia.DualSense: DualSense(d); break;
                case Familia.DualShock4: DualShock(d); break;
                case Familia.Switch: Switch(d); break;
                case Familia.Bitdo: Bitdo(d); break;
                default: Generico(d); break;
            }
            Comum(d);
            foreach (var g in d.Zonas.Values) if (g.CanFreeze) g.Freeze();
            return d;
        }

        // ---------------- os corpos ----------------

        static void Xbox(Desenho d)
        {
            (d.Claro, d.Escuro, d.Peca, d.PecaFunda, d.Letra) = (C(0x4A4D52), C(0x26282B), C(0x3A3C40), C(0x141517), C(0xF0F0F0));
            d.Cores = [C(0x7BC95B), C(0xF0564F), C(0x4BA3F2), C(0xF4C23B)];
            d.Corpo = Espelho(320, 92, [352,92, 378,93, 402,97, 434,84, 482,86, 512,101, 550,120, 568,164, 582,216, 598,276, 608,332, 608,370, 608,410, 584,430, 556,424, 528,418, 508,388, 486,358, 470,336, 450,326, 422,326], 320, 326);
            d.Miolo = Espelho(320, 92, [346,92, 366,93, 388,95, 384,112, 372,138, 352,146, 342,150, 330,151, 320,151], 320, 151);
            (d.MioloClaro, d.MioloEscuro) = (C(0x34363A), C(0x232528));
            (d.Le, d.Cruz, d.Ld, d.Face) = (new(176, 178), new(246, 268), new(394, 268), new(464, 178));
            d.Zonas[Botao.Guia] = Bola(320, 120, 18); d.Zonas[Botao.Ver] = Bola(282, 178, 11); d.Zonas[Botao.Menu] = Bola(358, 178, 11);
            Ombros(d, 0);
        }

        static void Bitdo(Desenho d)
        {
            (d.Claro, d.Escuro, d.Peca, d.PecaFunda, d.Letra) = (C(0xF1EFEA), C(0xC2BFB8), C(0x35373B), C(0x1B1C1E), C(0xF0F0F0));
            d.Corpo = Espelho(320, 90, [362,90, 398,91, 424,92, 462,82, 500,88, 526,106, 560,130, 574,178, 584,228, 596,286, 602,330, 600,366, 598,408, 568,426, 542,412, 518,398, 506,370, 488,346, 472,326, 450,318, 424,318], 320, 318);
            (d.Le, d.Cruz, d.Ld, d.Face) = (new(170, 174), new(242, 262), new(398, 262), new(470, 174));
            d.Zonas[Botao.Guia] = Bola(320, 196, 13); d.Zonas[Botao.Ver] = Bola(276, 146, 10.5); d.Zonas[Botao.Menu] = Bola(364, 146, 10.5);
            Ombros(d, 0);
        }

        static void Switch(Desenho d)
        {
            (d.Claro, d.Escuro, d.Peca, d.PecaFunda, d.Letra) = (C(0x55575A), C(0x2C2E30), C(0x44464A), C(0x18191B), C(0xE9E9E9));
            d.Corpo = Espelho(320, 88, [368,88, 412,88, 440,90, 480,88, 516,98, 538,122, 562,150, 574,196, 582,240, 592,296, 598,330, 594,364, 588,404, 560,420, 536,406, 512,392, 502,364, 484,342, 468,322, 448,314, 420,314], 320, 314);
            (d.Le, d.Cruz, d.Ld, d.Face) = (new(168, 170), new(240, 258), new(400, 258), new(472, 170));
            d.Zonas[Botao.Ver] = Bola(258, 130, 10.5); d.Zonas[Botao.Menu] = Bola(382, 130, 10.5); d.Zonas[Botao.Captura] = Caixa(274, 160, 20, 20, 4); d.Zonas[Botao.Guia] = Bola(356, 170, 11.5);
            Ombros(d, -2);
        }

        static void DualSense(Desenho d)
        {
            (d.Claro, d.Escuro, d.Peca, d.PecaFunda, d.Letra) = (C(0xF6F7F9), C(0xC4C7CE), C(0xE9EBEF), C(0x0F1012), C(0x6A6D74));
            (d.MioloClaro, d.MioloEscuro) = (C(0x303236), C(0x17181A));
            d.Corpo = Espelho(320, 96, [372,96, 412,95, 436,93, 472,80, 516,84, 540,104, 568,130, 582,182, 594,238, 608,304, 614,356, 606,396, 598,432, 568,440, 544,420, 520,400, 508,368, 496,340, 486,326, 470,326, 446,328], 320, 330);
            d.Miolo = Espelho(320, 200, [352,200, 384,200, 408,199, 424,198, 430,190, 432,176, 436,150, 440,122, 445,94, 448,130, 450,170, 460,204, 474,240, 500,276, 499,340, 486,326, 470,326, 446,328], 320, 330);
            d.Painel = Almofada(218, 98, 204, 98, 12);
            d.Luz = Grupo(Traco(Espelhado("M427,104 C425,140 424,162 419,186", true), 4), Traco(Geometry.Parse("M427,104 C425,140 424,162 419,186"), 4));
            (d.Cruz, d.Le, d.Ld, d.Face, d.Cores, d.CruzPartida) = (new(154, 178), new(236, 268), new(404, 268), new(486, 178), null, true);
            d.Zonas[Botao.Guia] = Bola(320, 268, 13); d.Zonas[Botao.Touch] = d.Painel;
            d.Zonas[Botao.Ver] = Caixa(197, 104, 10, 23, 5); d.Zonas[Botao.Menu] = Caixa(433, 104, 10, 23, 5);
            Ombros(d, 4);
        }

        static void DualShock(Desenho d)
        {
            (d.Claro, d.Escuro, d.Peca, d.PecaFunda, d.Letra) = (C(0x46484D), C(0x1F2124), C(0x2C2E32), C(0x0F1012), C(0xB9BCC2));
            d.Cores = [C(0x8AA8E8), C(0xF07C7C), C(0xE59ACB), C(0x6FD0B4)];
            d.Corpo = Espelho(320, 96, [370,96, 404,96, 430,94, 462,82, 508,84, 530,102, 556,126, 570,178, 582,232, 596,296, 604,350, 596,388, 588,422, 560,430, 538,412, 514,392, 502,360, 490,334, 482,318, 468,314, 440,314], 320, 314);
            d.Painel = Almofada(222, 100, 196, 92, 9);
            d.Luz = Caixa(236, 102.5, 168, 4, 2);
            (d.Cruz, d.Le, d.Ld, d.Face, d.CruzPartida) = (new(158, 178), new(240, 262), new(400, 262), new(482, 178), true);
            d.Zonas[Botao.Guia] = Bola(320, 262, 12.5); d.Zonas[Botao.Touch] = d.Painel;
            d.Zonas[Botao.Ver] = Caixa(200, 104, 10, 22, 5); d.Zonas[Botao.Menu] = Caixa(430, 104, 10, 22, 5);
            Ombros(d, 4);
        }

        static void Generico(Desenho d)
        {
            (d.Claro, d.Escuro, d.Peca, d.PecaFunda, d.Letra) = (C(0x59606B), C(0x2B2F36), C(0x3A3F48), C(0x17191D), C(0xEDEDED));
            d.Corpo = Espelho(320, 98, [364,98, 400,98, 426,96, 460,84, 504,86, 528,106, 554,130, 568,180, 580,232, 594,292, 602,340, 596,378, 590,414, 560,426, 536,408, 512,390, 502,362, 488,338, 478,322, 464,318, 436,318], 320, 318);
            (d.Cruz, d.Le, d.Ld, d.Face) = (new(160, 180), new(240, 264), new(400, 264), new(480, 180));
            d.Zonas[Botao.Ver] = Caixa(268, 160, 26, 13, 6.5); d.Zonas[Botao.Menu] = Caixa(346, 160, 26, 13, 6.5); d.Zonas[Botao.Guia] = Bola(320, 204, 13);
            Ombros(d, 2);
        }

        // ---------------- o que todos têm ----------------

        static void Ombros(Desenho d, double y)
        {
            const string botao = "M404,94 C406,82 414,76 430,74 C474,70 512,80 534,112 C506,88 452,80 404,94 Z", gatilho = "M434,70 C436,44 450,28 474,28 C502,28 518,48 523,84 C498,70 464,66 434,70 Z";
            Geometry M(string g, bool vira, double y) { var x = Espelhado(g, vira); x.Transform = vira ? new MatrixTransform(-1, 0, 0, 1, Largura, y) : new TranslateTransform(0, y); return x.GetFlattenedPathGeometry(0.05, ToleranceType.Absolute); }
            d.Zonas[Botao.LT] = M(gatilho, true, y - 14); d.Zonas[Botao.RT] = M(gatilho, false, y - 14); d.Zonas[Botao.LB] = M(botao, true, y - 9); d.Zonas[Botao.RB] = M(botao, false, y - 9);
        }

        static void Comum(Desenho d)
        {
            d.Zonas[Botao.L3] = Bola(d.Le.X, d.Le.Y, d.Alavanca); d.Zonas[Botao.R3] = Bola(d.Ld.X, d.Ld.Y, d.Alavanca);
            var f = d.Face;
            d.Zonas[Botao.A] = Bola(f.X, f.Y + d.Afasta, d.Raio); d.Zonas[Botao.B] = Bola(f.X + d.Afasta, f.Y, d.Raio); d.Zonas[Botao.X] = Bola(f.X - d.Afasta, f.Y, d.Raio); d.Zonas[Botao.Y] = Bola(f.X, f.Y - d.Afasta, d.Raio);
            // um braço da cruz; os outros são ele girado
            string braco = d.CruzPartida ? "M-11,-41 Q-11,-44 -8,-44 L8,-44 Q11,-44 11,-41 L11,-21 L0,-9 L-11,-21 Z" : "M-12,-39 Q-12,-42 -9,-42 L9,-42 Q12,-42 12,-39 L12,-12 L0,0 L-12,-12 Z";
            foreach (var (b, g) in new[] { (Botao.Cima, 0), (Botao.Direita, 90), (Botao.Baixo, 180), (Botao.Esquerda, 270) })
            {
                var x = Geometry.Parse(braco).Clone();
                x.Transform = new TransformGroup { Children = { new RotateTransform(g), new TranslateTransform(d.Cruz.X, d.Cruz.Y) } };
                d.Zonas[b] = x;
            }
            // as de trás não se veem de frente: aparecem embaixo, entre os punhos
            d.Zonas[Botao.PalhetaE] = Caixa(238, 356, 74, 26, 9); d.Zonas[Botao.PalhetaD] = Caixa(328, 356, 74, 26, 9);
        }

        // ---------------- formas ----------------

        static Geometry Bola(double x, double y, double r) => new EllipseGeometry(new Point(x, y), r, r);
        static Geometry Caixa(double x, double y, double w, double h, double r) => new RectangleGeometry(new Rect(x, y, w, h), r, r);
        static Geometry Grupo(params Geometry[] g) { var x = new GeometryGroup(); foreach (var i in g) x.Children.Add(i); x.Freeze(); return x; }
        static Geometry Traco(Geometry g, double e) { var x = g.GetWidenedPathGeometry(new Pen(Brushes.Black, e) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }); x.Freeze(); return x; }
        static Geometry Espelhado(string g, bool vira) { var x = Geometry.Parse(g).Clone(); if (vira) x.Transform = new MatrixTransform(-1, 0, 0, 1, Largura, 0); return x; }

        /// <summary>O touchpad: mais estreito embaixo, com os cantos redondos.</summary>
        static Geometry Almofada(double x, double y, double w, double h, double r)
        {
            double b = 8;      // quanto cada lado entra até embaixo
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new(x + r, y), true, true);
                c.LineTo(new(x + w - r, y), true, true); c.QuadraticBezierTo(new(x + w, y), new(x + w - 0.5, y + r), true, true);
                c.LineTo(new(x + w - b, y + h - r), true, true); c.QuadraticBezierTo(new(x + w - b - 1, y + h), new(x + w - b - r, y + h), true, true);
                c.LineTo(new(x + b + r, y + h), true, true); c.QuadraticBezierTo(new(x + b + 1, y + h), new(x + b, y + h - r), true, true);
                c.LineTo(new(x + 0.5, y + r), true, true); c.QuadraticBezierTo(new(x, y), new(x + r, y), true, true);
            }
            g.Freeze();
            return g;
        }

        /// <summary>A metade da direita, do alto do meio até embaixo do meio, em curvas; a da esquerda é o espelho dela.</summary>
        static Geometry Espelho(double x0, double y0, double[] k, double xf, double yf)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new(x0, y0), true, true);
                for (int i = 0; i < k.Length; i += 6) c.BezierTo(new(k[i], k[i + 1]), new(k[i + 2], k[i + 3]), new(k[i + 4], k[i + 5]), true, true);
                c.LineTo(new(xf, yf), true, true);
                c.LineTo(new(Largura - k[^2], k[^1]), true, true);
                for (int i = k.Length - 6; i >= 0; i -= 6)
                    c.BezierTo(new(Largura - k[i + 2], k[i + 3]), new(Largura - k[i], k[i + 1]), i == 0 ? new(x0, y0) : new(Largura - k[i - 2], k[i - 1]), true, true);
            }
            g.Freeze();
            return g;
        }
    }
}
