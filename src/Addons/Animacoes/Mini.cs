using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Utilo.Addons.Animacoes
{
    /// <summary>
    /// Miniatura arredondada que repete, em pequeno, a animação escolhida de um gatilho. Não tem relógio próprio: quem
    /// a mostra chama Quadro(segundos) enquanto a lista está na tela, então nada roda com o painel fechado.
    /// </summary>
    sealed class Mini : Border
    {
        const double W = 56, H = 42, Ciclo = 1.8;
        readonly Canvas _cv = new() { Width = W, Height = H };
        readonly Rectangle _item = new() { RadiusX = 1.5, RadiusY = 1.5 };
        readonly ScaleTransform _s = new();
        readonly RotateTransform _r = new();
        readonly TranslateTransform _t = new();
        readonly Rectangle _flash = new() { Width = W, Height = H, Fill = Brushes.White, Opacity = 0, IsHitTestVisible = false };
        readonly Action<double> _aplicar;
        FrameworkElement _alvo;
        readonly ScaleTransform _alvoS = new();

        public Mini(string preset)
        {
            Width = W; Height = H;
            CornerRadius = new CornerRadius(6);
            BorderThickness = new Thickness(1);
            BorderBrush = Cor(0x17, 0xFF, 0xFF, 0xFF);
            Background = Cor(0x26, 0x00, 0x00, 0x00);
            ClipToBounds = true;
            IsHitTestVisible = false;
            VerticalAlignment = VerticalAlignment.Center;
            // recorte arredondado (o ClipToBounds sozinho deixaria os cantos retos)
            var clip = new RectangleGeometry(new Rect(0, 0, W - 2, H - 2), 5, 5); clip.Freeze();
            _cv.Clip = clip;
            Child = _cv;

            var tg = new TransformGroup();
            tg.Children.Add(_s); tg.Children.Add(_r); tg.Children.Add(_t);
            _item.RenderTransform = tg;

            _aplicar = preset switch
            {
                "gravidade" => Gravidade(),
                "buraconegro" => BuracoNegro(),
                "iniciar" => Iniciar(),
                "flash" => Flash(),
                "papel" => Papel(),
                "tecido" => Tecido(),
                "beelzebub" => Beelzebub(),
                _ => Genio(),
            };
            _cv.Children.Add(_flash);
            Quadro(0.35 * Ciclo); // parada, mostra um quadro do meio da animação
        }

        /// <summary>Desenha o instante "segundos" (a animação se repete a cada ciclo).</summary>
        public void Quadro(double segundos) => _aplicar((segundos % Ciclo) / Ciclo);

        // ---------------- peças ----------------

        static SolidColorBrush Cor(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
        static double Ease(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);
        static double EaseIn(double t) { t = Math.Clamp(t, 0, 1); return t * t; }
        static double Seg(double t, double a, double b) => Math.Clamp((t - a) / (b - a), 0, 1);

        void Item(double x, double y, double w, double h, Brush fill)
        {
            _item.Width = w; _item.Height = h; _item.Fill = fill;
            Canvas.SetLeft(_item, x); Canvas.SetTop(_item, y);
            _item.RenderTransformOrigin = new Point(0.5, 0.5);
            _cv.Children.Add(_item);
        }

        void Alvo(FrameworkElement el, double x, double y)
        {
            _alvo = el;
            el.RenderTransformOrigin = new Point(0.5, 1);
            el.RenderTransform = _alvoS;
            Canvas.SetLeft(el, x); Canvas.SetTop(el, y);
            _cv.Children.Add(el);
        }

        void Barra()
        {
            var bar = new Rectangle { Width = W, Height = 5, Fill = Cor(0x30, 0xFF, 0xFF, 0xFF) };
            Canvas.SetTop(bar, H - 7);
            _cv.Children.Add(bar);
        }

        static TextBlock Icone(string g, double size, string cor) => new()
        {
            Text = g, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(cor)),
        };

        // ---------------- as animações ----------------

        /// <summary>Um arquivo pula, faz o arco e cai dentro da lixeira, que balança.</summary>
        Action<double> Gravidade()
        {
            Alvo(Icone("\uE74D", 15, "#4CC2FF"), 34, 20);
            Item(8, 8, 10, 12, Cor(0xFF, 0xE8, 0xEE, 0xF4));
            return t =>
            {
                double k = Seg(t, 0.05, 0.6);
                double x = 27 * k, y = -10 * Math.Sin(Math.PI * Math.Min(k * 1.2, 1)) + 18 * EaseIn(k);
                _t.X = x; _t.Y = y;
                _s.ScaleX = _s.ScaleY = 1 - 0.55 * k;
                _r.Angle = 200 * k;
                _item.Opacity = t < 0.58 ? 1 : 0;
                double b = Seg(t, 0.58, 0.8);
                _alvoS.ScaleY = 1 - 0.14 * Math.Sin(Math.PI * b);
                _alvoS.ScaleX = 1 + 0.08 * Math.Sin(Math.PI * b);
            };
        }

        /// <summary>O arquivo gira em espiral e some dentro de um círculo escuro.</summary>
        Action<double> BuracoNegro()
        {
            var hole = new Ellipse { Width = 14, Height = 14, Fill = Cor(0xFF, 0x08, 0x08, 0x0A), Stroke = Cor(0xFF, 0xD6, 0xDA, 0xE0), StrokeThickness = 1.4 };
            Alvo(hole, 21, 14);
            Item(24, 17, 9, 11, Cor(0xFF, 0xE8, 0xEE, 0xF4));
            return t =>
            {
                double k = Ease(Seg(t, 0.05, 0.75));
                double ang = 4.2 * Math.PI * k, raio = 17 * (1 - k);
                _t.X = raio * Math.Cos(ang + 0.6) + 0.5; _t.Y = raio * Math.Sin(ang + 0.6) * 0.75 - 2;
                _s.ScaleX = _s.ScaleY = 1 - 0.9 * k;
                _r.Angle = 540 * k;
                _item.Opacity = t < 0.75 ? 1 : 0;
                _alvoS.ScaleX = _alvoS.ScaleY = 1 + 0.12 * Math.Sin(Math.PI * Seg(t, 0.7, 0.9));
            };
        }

        /// <summary>A tela pisca, encolhe e voa até o Iniciar.</summary>
        Action<double> Iniciar()
        {
            Barra();
            var start = new Canvas { Width = 7, Height = 7 };
            foreach (var (x, y) in new[] { (0.0, 0.0), (4.0, 0.0), (0.0, 4.0), (4.0, 4.0) })
            {
                var r = new Rectangle { Width = 3, Height = 3, Fill = Cor(0xFF, 0x4C, 0xC2, 0xFF) };
                Canvas.SetLeft(r, x); Canvas.SetTop(r, y); start.Children.Add(r);
            }
            Alvo(start, 24.5, H - 8.5);
            Item(6, 5, 44, 28, Cor(0xFF, 0x6B, 0x84, 0xA6));
            return t =>
            {
                _flash.Opacity = 0.7 * Math.Max(0, 1 - Seg(t, 0.04, 0.2) * 1.0) * (t > 0.04 ? 1 : 0);
                double k = Ease(Seg(t, 0.18, 0.7));
                _s.ScaleX = _s.ScaleY = 1 - 0.88 * k;
                _t.X = 0 * k; _t.Y = 18 * k;
                _r.Angle = 0;
                _item.Opacity = t < 0.72 ? 1 : 0;
                _alvoS.ScaleX = _alvoS.ScaleY = 1 + 0.35 * Math.Sin(Math.PI * Seg(t, 0.68, 0.86));
            };
        }

        /// <summary>Flash na tela e a captura encolhe para o canto.</summary>
        Action<double> Flash()
        {
            Item(6, 5, 44, 30, Cor(0xFF, 0x6B, 0x84, 0xA6));
            _item.Stroke = Cor(0xFF, 0xFF, 0xFF, 0xFF); _item.StrokeThickness = 0;
            return t =>
            {
                _flash.Opacity = t < 0.04 ? 0 : 0.85 * (1 - Seg(t, 0.04, 0.22));
                double k = Ease(Seg(t, 0.2, 0.55));
                _s.ScaleX = _s.ScaleY = 1 - 0.62 * k;
                _t.X = 12 * k; _t.Y = 8 * k;
                _item.StrokeThickness = 2.4 * k;
                _item.Opacity = 1 - Seg(t, 0.8, 0.95);
            };
        }

        /// <summary>A janela amassa como papel numa bolinha e cai na barra.</summary>
        Action<double> Papel()
        {
            Barra();
            Item(13, 6, 30, 22, Cor(0xFF, 0xF1, 0xF5, 0xF9));
            return t =>
            {
                double k = Ease(Seg(t, 0.05, 0.45));
                _s.ScaleX = 1 - 0.7 * k; _s.ScaleY = 1 - 0.6 * k;
                _item.RadiusX = _item.RadiusY = 1.5 + 9 * k;
                _r.Angle = -35 * k + 160 * EaseIn(Seg(t, 0.45, 0.75));
                double q = EaseIn(Seg(t, 0.45, 0.75));
                _t.X = 0; _t.Y = 22 * q;
                _item.Opacity = t < 0.75 ? 1 : 0;
            };
        }

        /// <summary>A janela é pinçada pelo meio e puxada para a barra.</summary>
        Action<double> Tecido()
        {
            Barra();
            Item(10, 5, 36, 24, Cor(0xFF, 0x5E, 0xEA, 0xD4));
            return t =>
            {
                double k = Ease(Seg(t, 0.05, 0.6));
                _s.ScaleX = 1 - 0.92 * k; _s.ScaleY = 1 - 0.7 * k;
                _r.Angle = 0;
                _t.X = 0; _t.Y = 20 * EaseIn(Seg(t, 0.2, 0.65));
                _item.Opacity = t < 0.66 ? 1 - 0.3 * k : 0;
            };
        }

        /// <summary>O portal abre no meio da janela, que torce e entra nele.</summary>
        Action<double> Beelzebub()
        {
            Item(10, 7, 36, 26, Cor(0xFF, 0x8F, 0x9B, 0xB3));
            var portal = new Canvas { Width = 20, Height = 20 };
            portal.Children.Add(new Ellipse { Width = 20, Height = 20, Fill = Cor(0xFF, 0x6D, 0x28, 0xD9) });
            portal.Children.Add(new Path { Data = Geometry.Parse("M10,1 Q10.7,9.3 19,10 Q10.7,10.7 10,19 Q9.3,10.7 1,10 Q9.3,9.3 10,1 Z"), Fill = Cor(0xFF, 0xFF, 0xE4, 0xF5) });
            Alvo(portal, 18, 10);
            portal.RenderTransformOrigin = new Point(0.5, 0.5);
            return t =>
            {
                double k = EaseIn(Seg(t, 0.18, 0.6));
                _s.ScaleX = _s.ScaleY = 1 - k;
                _r.Angle = 65 * k;
                _alvoS.ScaleX = _alvoS.ScaleY = 0.9 * Ease(Seg(t, 0.03, 0.2)) * (1 - EaseIn(Seg(t, 0.62, 0.76)));
            };
        }

        /// <summary>A janela escorre para baixo como a lâmpada do gênio.</summary>
        Action<double> Genio()
        {
            Barra();
            Item(10, 4, 36, 24, Cor(0xFF, 0xA7, 0x8B, 0xFA));
            _item.RenderTransformOrigin = new Point(0.5, 1);
            return t =>
            {
                double k = Ease(Seg(t, 0.05, 0.62));
                _s.ScaleY = 1 - 0.92 * k; _s.ScaleX = 1 - 0.75 * EaseIn(Seg(t, 0.05, 0.62));
                _r.Angle = 0;
                _t.X = 0; _t.Y = 10 * k;
                _item.Opacity = t < 0.66 ? 1 : 0;
            };
        }
    }
}
