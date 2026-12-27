using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Utilo.Addons.Sound
{
    /// <summary>Os valores em dB, só do mixer.</summary>
    static partial class Kit
    {
        /// <summary>Sem som, no lugar de um valor em dB: um traço só.</summary>
        public const string SemSom = "-";
        /// <summary>"−28 dB", "0 dB", "+2 dB".</summary>
        public static string Decibeis(double db, string formato = "0")
        {
            string n = Math.Abs(db).ToString(formato, DialBase.PtBr);
            return (n == 0.ToString(formato, DialBase.PtBr) ? "" : db < 0 ? "−" : "+") + n + " dB";
        }

        /// <summary>De -60 a 0 dB para 0 a 1 (altura do líquido e das barras).</summary>
        public static double Altura(float linear) { double d = Db.De(linear); return d <= -60 ? 0 : Math.Min(1, (d + 60) / 60); }
    }

    /// <summary>
    /// O dial grande com os pequenos em arco à direita dele, todos crescendo e encolhendo juntos para caber no espaço: nunca
    /// passam por baixo do cabeçalho nem uns dos outros. O diâmetro dos pequenos é em relação ao grande e a altura do centro
    /// deles também (negativa: para cima); a distância para o lado sai daí, com a mesma folga em volta do dial grande.
    /// </summary>
    sealed class GrupoDeDials : Panel
    {
        const double Folga = 0.045, Maior = 236;
        /// <summary>A menor largura contada na escala: grupos lado a lado ficam com o dial grande do mesmo tamanho.</summary>
        public double Reserva { get; init; }
        readonly List<(UIElement El, double Diametro, double X, double Y)> _d = new();
        double _x0 = -0.5, _x1 = 0.5, _y0 = -0.5, _y1 = 0.5;

        public GrupoDeDials(DialBase grande) { Children.Add(grande); _d.Add((grande, 1, 0, 0)); }

        public GrupoDeDials Com(DialBase pequeno, double diametro, double y)
        {
            double longe = 0.5 + diametro / 2 + Folga, x = Math.Sqrt(longe * longe - y * y), r = diametro / 2;
            Children.Add(pequeno); _d.Add((pequeno, diametro, x, y));
            _x0 = Math.Min(_x0, x - r); _x1 = Math.Max(_x1, x + r); _y0 = Math.Min(_y0, y - r); _y1 = Math.Max(_y1, y + r);
            return this;
        }

        /// <summary>Encosta embaixo o que sobrar de altura (senão, divide em cima e embaixo).</summary>
        public bool Embaixo { get; init; }
        /// <summary>A altura vazia em cima dos dials.</summary>
        public double Sobra { get; private set; }

        double Escala(Size s) => Math.Max(0, Math.Min(Maior, Math.Min(s.Width / Math.Max(Reserva, _x1 - _x0), s.Height / (_y1 - _y0))));

        protected override Size MeasureOverride(Size s)
        {
            double k = Escala(s);
            foreach (var d in _d) d.El.Measure(new Size(d.Diametro * k, d.Diametro * k));
            return new Size((_x1 - _x0) * k, (_y1 - _y0) * k);
        }

        protected override Size ArrangeOverride(Size s)
        {
            double k = Escala(s), sobraY = s.Height - (_y1 - _y0) * k;
            double cx = (s.Width - (_x1 - _x0) * k) / 2 - _x0 * k, cy = (Sobra = Embaixo ? sobraY : sobraY / 2) - _y0 * k;
            foreach (var d in _d) { double t = d.Diametro * k; d.El.Arrange(new Rect(cx + d.X * k - t / 2, cy + d.Y * k - t / 2, t, t)); }
            return s;
        }
    }
}
