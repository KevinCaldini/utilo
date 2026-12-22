using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Utilo.Addons
{
    /// <summary>
    /// Área de rolagem com o recorte de baixo arredondado: os cartões que passam da borda de baixo somem atrás de cantos
    /// suaves (raio dos cartões), nunca cortados num retângulo reto. Usado no modelo da rolagem fina (OverlayScroll).
    /// </summary>
    public sealed class RecorteArredondado : Decorator
    {
        public static readonly DependencyProperty RaioProperty =
            DependencyProperty.Register(nameof(Raio), typeof(double), typeof(RecorteArredondado),
                new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsArrange));

        /// <summary>Raio dos dois cantos de baixo (os de cima ficam retos: o conteúdo entra por baixo do cabeçalho).</summary>
        public double Raio { get => (double)GetValue(RaioProperty); set => SetValue(RaioProperty, value); }

        Size _ultimo;

        protected override Size ArrangeOverride(Size arrangeSize)
        {
            var s = base.ArrangeOverride(arrangeSize);
            if (s != _ultimo)
            {
                _ultimo = s;
                Clip = Forma(s.Width, s.Height, Raio);
            }
            return s;
        }

        static Geometry Forma(double w, double h, double r)
        {
            if (w <= 0 || h <= 0) return null;
            r = Math.Max(0, Math.Min(r, Math.Min(w, h) / 2));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(0, 0), true, true);
                c.LineTo(new Point(w, 0), false, false);
                c.LineTo(new Point(w, h - r), false, false);
                c.ArcTo(new Point(w - r, h), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(r, h), false, false);
                c.ArcTo(new Point(0, h - r), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            }
            g.Freeze();
            return g;
        }
    }
}
