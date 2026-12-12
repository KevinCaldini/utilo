using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Utilo.Addons
{
    /// <summary>
    /// Uma linha de botões que ocupa toda a largura, com tamanhos o mais parecidos possível:
    /// cada um ganha pelo menos o que precisa e o espaço que sobra vai primeiro para os menores.
    /// </summary>
    public sealed class EvenPanel : Panel
    {
        public double Spacing { get; set; } = 5;

        protected override Size MeasureOverride(Size avail)
        {
            double h = 0, w = 0;
            foreach (UIElement c in InternalChildren)
            {
                c.Measure(new Size(double.PositiveInfinity, avail.Height));
                h = Math.Max(h, c.DesiredSize.Height);
                w += c.DesiredSize.Width;
            }
            w += Spacing * Math.Max(0, InternalChildren.Count - 1);
            return new Size(double.IsInfinity(avail.Width) ? w : Math.Max(w, avail.Width), h);
        }

        protected override Size ArrangeOverride(Size final)
        {
            var kids = InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
            int n = kids.Count;
            if (n == 0) return final;
            double room = final.Width - Spacing * (n - 1);
            var need = kids.Select(c => c.DesiredSize.Width).ToArray();
            var width = (double[])need.Clone();
            double extra = room - need.Sum();
            if (extra > 0)
            {
                // "enche de água": sobe a largura dos menores até igualar, enquanto houver espaço
                var order = Enumerable.Range(0, n).OrderBy(i => need[i]).ToArray();
                double level = need[order[0]];
                int k = 1;
                while (true)
                {
                    double next = k < n ? need[order[k]] : double.PositiveInfinity;
                    double cost = (next - level) * k;
                    if (cost >= extra || k >= n) { level += extra / k; break; }
                    extra -= cost; level = next; k++;
                }
                for (int i = 0; i < n; i++) width[i] = Math.Max(need[i], level);
            }
            double x = 0;
            for (int i = 0; i < n; i++)
            {
                kids[i].Arrange(new Rect(x, 0, width[i], final.Height));
                x += width[i] + Spacing;
            }
            return final;
        }
    }
}
