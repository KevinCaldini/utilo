using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Utilo.Addons.Fotos
{
    /// <summary>Ícones que a fonte do Windows não tem, no mesmo traço dela e na cor do texto do botão.</summary>
    static class Desenhos
    {
        static T Cor<T>(T s, DependencyProperty p) where T : Shape { s.SetBinding(p, new Binding { RelativeSource = RelativeSource.Self, Path = new PropertyPath(TextElement.ForegroundProperty) }); return s; }
        static Path Traco(string d, double t = 1.3) => Cor(new Path { Data = Geometry.Parse(d), StrokeThickness = t, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round }, Shape.StrokeProperty);
        static Path Cheio(string d) => Cor(new Path { Data = Geometry.Parse(d) }, Shape.FillProperty);
        static FrameworkElement Quadro(params UIElement[] p) { var g = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; foreach (var x in p) g.Children.Add(x); return g; }

        /// <summary>Um quadro com a linha no meio e a metade de lá cheia.</summary>
        public static FrameworkElement Comparar() => Quadro(Traco("M3,2.5 L13,2.5 A1.5,1.5 0 0 1 14.5,4 L14.5,12 A1.5,1.5 0 0 1 13,13.5 L3,13.5 A1.5,1.5 0 0 1 1.5,12 L1.5,4 A1.5,1.5 0 0 1 3,2.5 Z M8,0.8 L8,15.2"), Cheio("M8,2.5 L13,2.5 A1.5,1.5 0 0 1 14.5,4 L14.5,12 A1.5,1.5 0 0 1 13,13.5 L8,13.5 Z"));
        public static FrameworkElement Varinha() => Quadro(Traco("M1.8,14.2 L9.6,6.4 M8,8 L9.6,6.4"), Cheio("M12,0.6 L12.9,3.1 L15.4,4 L12.9,4.9 L12,7.4 L11.1,4.9 L8.6,4 L11.1,3.1 Z"), Cheio("M5.4,1.4 L6,3 L7.6,3.6 L6,4.2 L5.4,5.8 L4.8,4.2 L3.2,3.6 L4.8,3 Z"), Cheio("M13.2,9.4 L13.7,10.8 L15.1,11.3 L13.7,11.8 L13.2,13.2 L12.7,11.8 L11.3,11.3 L12.7,10.8 Z"));
        public static FrameworkElement Gradiente() => Quadro(Traco("M3,2.5 L13,2.5 A1.5,1.5 0 0 1 14.5,4 L14.5,12 A1.5,1.5 0 0 1 13,13.5 L3,13.5 A1.5,1.5 0 0 1 1.5,12 L1.5,4 A1.5,1.5 0 0 1 3,2.5 Z"), Cheio("M2,13 L14,13 L14,10.6 L2,10.6 Z M2,9.4 L14,9.4 L14,7.9 L2,7.9 Z M2,6.7 L14,6.7 L14,6 L2,6 Z"));
        public static FrameworkElement Moldura() => Quadro(Traco("M3,1.5 L13,1.5 A1.5,1.5 0 0 1 14.5,3 L14.5,13 A1.5,1.5 0 0 1 13,14.5 L3,14.5 A1.5,1.5 0 0 1 1.5,13 L1.5,3 A1.5,1.5 0 0 1 3,1.5 Z M5,4.5 L11,4.5 L11.5,5 L11.5,11 L11,11.5 L5,11.5 L4.5,11 L4.5,5 Z"));
        public static FrameworkElement Cor() => Quadro(Cheio("M3,1.8 L13,1.8 A1.4,1.4 0 0 1 14.4,3.2 L14.4,12.8 A1.4,1.4 0 0 1 13,14.2 L3,14.2 A1.4,1.4 0 0 1 1.6,12.8 L1.6,3.2 A1.4,1.4 0 0 1 3,1.8 Z"));
        public static FrameworkElement Tarja() => Quadro(Cheio("M2,5 L14,5 A1,1 0 0 1 15,6 L15,10 A1,1 0 0 1 14,11 L2,11 A1,1 0 0 1 1,10 L1,6 A1,1 0 0 1 2,5 Z"));
        public static FrameworkElement Pixels() => Quadro(Cheio("M1,1 L5.6,1 L5.6,5.6 L1,5.6 Z M10.2,1 L14.8,1 L14.8,5.6 L10.2,5.6 Z M5.6,5.6 L10.2,5.6 L10.2,10.2 L5.6,10.2 Z M1,10.2 L5.6,10.2 L5.6,14.8 L1,14.8 Z M10.2,10.2 L14.8,10.2 L14.8,14.8 L10.2,14.8 Z"));
        public static FrameworkElement Gota() => Quadro(Traco("M8,1.2 C8,1.2 3,6.6 3,10 A5,5 0 0 0 13,10 C13,6.6 8,1.2 8,1.2 Z M8,12.6 A2.6,2.6 0 0 1 5.4,10"));
        public static FrameworkElement Linear() => Quadro(Traco("M1,3 L15,3 M1,8 L15,8", 1.3), Traco("M3,13 L4,13 M7.5,13 L8.5,13 M12,13 L13,13"));
        public static FrameworkElement Radial() => Quadro(Traco("M8,1 A7,7 0 1 1 7.99,1 Z"), Cheio("M8,5 A3,3 0 1 1 7.99,5 Z"));
    }
}
