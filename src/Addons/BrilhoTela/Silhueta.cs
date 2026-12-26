using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>O desenho de cada tipo de tela, só em vetores. A tela escurece junto com o brilho.</summary>
    sealed class Silhueta : Viewbox
    {
        readonly Canvas _c = new();
        Path _sombra;

        /// <param name="proporcao">A do monitor de verdade: um ultralargo sai largo e um em pé sai em pé.</param>
        public Silhueta(Tipo tipo, double proporcao = 16 / 9.0)
        {
            Stretch = Stretch.Uniform; Child = _c; IsHitTestVisible = false; UseLayoutRounding = false;
            switch (tipo)
            {
                case Tipo.TV: TV(); break;
                case Tipo.Mini: Mini(); break;
                case Tipo.Laptop: Laptop(); break;
                case Tipo.Celular: Celular(); break;
                default: Monitor(Math.Clamp(proporcao, .5, 3.6)); break;
            }
        }

        public void Brilho(int v) { if (_sombra != null) _sombra.Opacity = .72 * (1 - Math.Clamp(v, 0, 100) / 100.0); }

        // ---------------- os cinco ----------------

        void Monitor(double p)
        {
            double h = p < 1 ? 128 : p > 2.4 ? 86 : 104, w = h * p, x = 0;
            _c.Width = Math.Max(w + 8, 84); _c.Height = h + 8 + 22; x = (_c.Width - w - 8) / 2;
            double m = _c.Width / 2;
            Forma(Poligono((m - 11, h + 4), (m + 11, h + 4), (m + 14, h + 26), (m - 14, h + 26)), Pe());
            Caixa(m - 38, h + 24, 76, 6, 3, Corpo());
            Aparelho(x, 0, w + 8, h + 8, 7, 4, 4);
        }

        void TV()
        {
            _c.Width = 204; _c.Height = 129;
            Forma(Poligono((34, 116), (40, 116), (30, 129), (23, 129)), Pe());
            Forma(Poligono((164, 116), (170, 116), (181, 129), (174, 129)), Pe());
            Aparelho(0, 0, 204, 117, 4, 2.5, 2.5);
            Caixa(92, 114.6, 20, 1.4, .7, Detalhe());
        }

        void Mini()
        {
            _c.Width = 150; _c.Height = 112;
            Forma(Poligono((58, 92), (92, 92), (104, 110), (46, 110)), Pe());
            Caixa(40, 106, 70, 6, 3, Corpo());
            Aparelho(0, 0, 150, 98, 14, 8, 8);
        }

        void Laptop()
        {
            _c.Width = 212; _c.Height = 124;
            Aparelho(22, 0, 168, 111, 8, 5, 4);
            Forma(Geometry.Parse("M2,111 H210 A2,2 0 0 1 212,113 C212,119 207,123 201,123 H11 C5,123 0,119 0,113 A2,2 0 0 1 2,111 Z"), Corpo());
            Forma(Geometry.Parse("M88,111 H124 C124,114 122,115.5 119,115.5 H93 C90,115.5 88,114 88,111 Z"), Detalhe());
        }

        void Celular()
        {
            _c.Width = 64; _c.Height = 130;
            Aparelho(0, 0, 64, 130, 13, 4, 9.5);
            Caixa(23, 8.5, 18, 5, 2.5, new SolidColorBrush(Color.FromRgb(0x10, 0x11, 0x14)));
        }

        // ---------------- peças ----------------

        void Aparelho(double x, double y, double w, double h, double raio, double moldura, double raioTela)
        {
            Caixa(x, y, w, h, raio, Corpo()).Stroke = Tema.B("#30FFFFFF", "#22000000");
            var tela = new Rect(x + moldura, y + moldura, w - 2 * moldura, h - 2 * moldura);
            Caixa(tela.X, tela.Y, tela.Width, tela.Height, raioTela, Ceu());
            // o brilho suave no meio, como no papel de parede do Windows 11
            var luz = new RadialGradientBrush(Color.FromArgb(0xB0, 0xBF, 0xE8, 0xFF), Color.FromArgb(0, 0xBF, 0xE8, 0xFF)) { Center = new Point(.68, .78), GradientOrigin = new Point(.68, .78), RadiusX = .55, RadiusY = .75 };
            Caixa(tela.X, tela.Y, tela.Width, tela.Height, raioTela, luz);
            _sombra = Caixa(tela.X, tela.Y, tela.Width, tela.Height, raioTela, Brushes.Black);
            _sombra.Opacity = 0;
        }

        Path Caixa(double x, double y, double w, double h, double r, Brush cor) => Forma(new RectangleGeometry(new Rect(x, y, w, h), r, r), cor);

        Path Forma(Geometry g, Brush cor)
        {
            g.Freeze(); if (cor.CanFreeze) cor.Freeze();
            var p = new Path { Data = g, Fill = cor, StrokeThickness = 1 };
            _c.Children.Add(p);
            return p;
        }

        static Geometry Poligono(params (double X, double Y)[] p)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(p[0].X, p[0].Y), true, true);
                for (int i = 1; i < p.Length; i++) c.LineTo(new Point(p[i].X, p[i].Y), true, false);
            }
            return g;
        }

        static Color H(string s) => (Color)ColorConverter.ConvertFromString(s);
        static Brush Dois(string escuro1, string escuro2, string claro1, string claro2) => Tema.Light ? new LinearGradientBrush(H(claro1), H(claro2), 90) : new LinearGradientBrush(H(escuro1), H(escuro2), 90);
        static Brush Corpo() => Dois("#5A5F6A", "#3D414A", "#D5D9E0", "#BDC2CB");
        static Brush Pe() => Dois("#3B3F48", "#5A606B", "#AEB4BE", "#C6CBD3");
        static Brush Detalhe() => Dois("#1D1F24", "#25272C", "#A6ACB6", "#B4BAC4");
        static Brush Ceu() => new LinearGradientBrush(new GradientStopCollection { new(H("#1D3F8F"), 0), new(H("#2F6FD8"), .55), new(H("#58B4F5"), 1) }, 55);
    }
}
