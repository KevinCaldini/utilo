using System;
using System.Windows;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>
    /// Um analógico visto de cima: a folga interna no meio, a externa na beirada, a bolinha cinza onde ele está de verdade e a azul no que vale depois
    /// das folgas e da curva. Quadrado do tamanho que derem.
    /// </summary>
    sealed class StickVisualizerControl : FrameworkElement
    {
        static readonly Color Fundo = Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF), Linha = Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF), Cinza = Color.FromRgb(0xC4, 0xC4, 0xC4);
        float _x, _y; Analogico _a = new(); bool _escolhido;
        float _px, _py; long _parado;

        /// <summary>Quanto ele fica fora do centro, de 0 a 100, depois de meio segundo solto. Nulo: ainda se mexe.</summary>
        public int? Desvio { get; private set; }

        public StickVisualizerControl() { Cores.Mudou += InvalidateVisual; Unloaded += (_, _) => Cores.Mudou -= InvalidateVisual; Loaded += (_, _) => { Cores.Mudou -= InvalidateVisual; Cores.Mudou += InvalidateVisual; InvalidateVisual(); }; }

        protected override Size MeasureOverride(Size s) { double l = Math.Min(double.IsInfinity(s.Width) ? 120 : s.Width, double.IsInfinity(s.Height) ? 400 : s.Height); return new(l, l); }

        public void Ajustar(Analogico a, bool escolhido) { if (a == _a && escolhido == _escolhido) return; _a = a; _escolhido = escolhido; InvalidateVisual(); }

        public void Por(float x, float y, bool vivo)
        {
            long agora = Environment.TickCount64;
            if (!vivo) { _parado = agora; Desvio = null; }
            else if (Math.Abs(x - _px) + Math.Abs(y - _py) > 0.02f || Math.Sqrt(x * x + y * y) > 0.3) { _parado = agora; _px = x; _py = y; Desvio = null; }
            else if (agora - _parado > 500) Desvio = (int)Math.Round(Math.Sqrt(x * x + y * y) * 100);
            if (x == _x && y == _y) return;
            _x = x; _y = y; InvalidateVisual();
        }

        static SolidColorBrush Tinta(Color c) => Tokens.Pincel(Cores.Da(c));
        static Color Azul(byte a) { var c = Cores.Da(Tokens.Acento); return Color.FromArgb(a, c.R, c.G, c.B); }

        protected override void OnRender(DrawingContext c)
        {
            double r = Math.Min(ActualWidth, ActualHeight) / 2 - 2; if (r < 8) return;
            var m = new Point(ActualWidth / 2, ActualHeight / 2);
            var fina = new Pen(Tinta(Linha), 1);
            c.DrawEllipse(Tinta(Fundo), new Pen(_escolhido ? Tinta(Tokens.Acento) : Tinta(Linha), _escolhido ? 1.6 : 1), m, r, r);
            // a faixa em que já vale o máximo
            if (_a.Externa > 0)
            {
                double e = r * (1 - Math.Min(0.99, _a.Externa / 100.0));
                c.DrawGeometry(Tokens.Pincel(Azul(0x1E)), null, new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(m, r - 1, r - 1), new EllipseGeometry(m, e, e)));
            }
            c.DrawLine(fina, new(m.X - r, m.Y), new(m.X + r, m.Y)); c.DrawLine(fina, new(m.X, m.Y - r), new(m.X, m.Y + r));
            if (_a.Interna > 0) c.DrawEllipse(Tokens.Pincel(Azul(0x2E)), new Pen(Tokens.Pincel(Azul(0x80)), 1), m, r * _a.Interna / 100, r * _a.Interna / 100);
            Point P(double x, double y) { double k = Math.Max(1, Math.Sqrt(x * x + y * y)); return new(m.X + x / k * (r - 5), m.Y - y / k * (r - 5)); }
            var (tx, ty) = StickMath.Tratar(_x, _y, _a);
            var real = P(_x, _y); var vale = P(tx, ty);
            c.DrawLine(new Pen(Tokens.Pincel(Azul(0x90)), 1.4), m, vale);
            c.DrawEllipse(Tinta(Cinza), null, real, 3.5, 3.5);
            c.DrawEllipse(Tinta(Tokens.Acento), null, vale, 5, 5);
        }
    }

    /// <summary>A pressão de um gatilho: a barra mostra o que o controle manda, e o risco é onde a folga termina.</summary>
    sealed class TriggerBar : FrameworkElement
    {
        double _v; int _folga;
        public TriggerBar() { Height = 14; Loaded += (_, _) => { Cores.Mudou -= InvalidateVisual; Cores.Mudou += InvalidateVisual; InvalidateVisual(); }; Unloaded += (_, _) => Cores.Mudou -= InvalidateVisual; }
        public void Por(double v, int folga) { if (v == _v && folga == _folga) return; _v = v; _folga = folga; InvalidateVisual(); }

        protected override void OnRender(DrawingContext c)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 4) return;
            var forma = new RectangleGeometry(new Rect(0, 0, w, h), 4, 4);
            c.DrawGeometry(Tokens.Pincel(Cores.Da(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF))), null, forma);
            c.PushClip(forma);
            // abaixo da folga ainda não vale: a mesma cor, fraca
            var azul = Cores.Da(Tokens.Acento); bool vale = _v * 100 > _folga;
            c.DrawRectangle(Tokens.Pincel(vale ? azul : Color.FromArgb(0x60, azul.R, azul.G, azul.B)), null, new Rect(0, 0, w * Math.Clamp(_v, 0, 1), h));
            if (_folga is > 0 and < 100) c.DrawRectangle(Tokens.Pincel(Cores.Da(Tokens.Texto)), null, new Rect(Math.Round(w * _folga / 100) - 1, 0, 2, h));
            c.Pop();
        }
    }
}
