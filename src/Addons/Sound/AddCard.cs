using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// "Adicionar novo": ocupa o próximo lugar da grade, do tamanho de um cartão. Clicar cria o cartão ali mesmo e este
    /// desliza para o lugar seguinte. Some quando a categoria chega ao limite.
    /// </summary>
    sealed class CartaoNovo : Button
    {
        public CartaoNovo(TipoCanal t, Action clique)
        {
            Kit.Estilo(this, "CartaoNovo");
            var p = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(Kit.Glifo(Pagina.Rotulo(t).Icone, 26));
            p.Children.Add(new TextBlock { Text = "Adicionar novo", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 11, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
            Content = p;
            Click += (_, __) => clique();
        }

        /// <summary>Faz "mudar" e desliza do lugar de antes até o novo.</summary>
        public void Deslizar(Action mudar)
        {
            var pai = VisualTreeHelper.GetParent(this) as UIElement;
            bool estava = pai != null && IsVisible;
            var antes = estava ? TranslatePoint(default, pai) : default;
            mudar();
            if (!estava) return;
            pai.UpdateLayout();
            if (!IsVisible || VisualTreeHelper.GetParent(this) != pai) return;
            var agora = TranslatePoint(default, pai);
            if ((antes - agora).Length < 1) return;
            var t = new TranslateTransform();
            RenderTransform = t;
            DoubleAnimation De(double d) => new(d, 0, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            t.BeginAnimation(TranslateTransform.XProperty, De(antes.X - agora.X));
            t.BeginAnimation(TranslateTransform.YProperty, De(antes.Y - agora.Y));
        }
    }
}
