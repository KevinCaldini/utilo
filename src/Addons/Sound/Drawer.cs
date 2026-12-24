using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Gaveta que entra pela direita por cima dos cartões: título, "Fechar" e o conteúdo de quem herda. A tela garante que só
    /// uma fica aberta por vez.
    /// </summary>
    abstract class Gaveta : Border
    {
        const double Largo = 316;
        readonly TranslateTransform _t = new(Largo, 0);

        /// <summary>A pessoa fechou pelo X de dentro.</summary>
        public event Action Fechou;
        public bool Aberta { get; private set; }

        protected Gaveta()
        {
            Width = Largo; HorizontalAlignment = HorizontalAlignment.Right; Visibility = Visibility.Collapsed;
            Cores.Pintar(this, BackgroundProperty, Tokens.SuperficieSolida); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            BorderThickness = new Thickness(1, 1, 0, 0); CornerRadius = new CornerRadius(8, 0, 0, 0);
            RenderTransform = _t;
        }

        protected Grid Topo(string titulo)
        {
            var topo = Kit.Colunas("*", "Auto"); topo.Margin = new Thickness(16, 10, 10, 4);
            topo.Children.Add(new TextBlock { Text = titulo, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            topo.Children.Add(Kit.Em(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 11), "Fechar", () => { Mostrar(false); Fechou?.Invoke(); }), 1));
            return topo;
        }

        protected static ScrollViewer Rolagem(UIElement conteudo) =>
            Kit.Estilo(new ScrollViewer { Content = conteudo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false }, "OverlayScroll");

        /// <summary>Vai aparecer: hora de se atualizar.</summary>
        protected abstract void Abrindo();
        public abstract void Atualizar();

        public void Mostrar(bool sim)
        {
            if (sim == Aberta) return;
            Aberta = sim;
            Suspensa.Fechar();
            // trocando uma gaveta pela outra, a que entra passa por cima da que sai
            Panel.SetZIndex(this, sim ? 1 : 0);
            if (sim) { Visibility = Visibility.Visible; Abrindo(); }
            var a = new DoubleAnimation(sim ? 0 : Largo, TimeSpan.FromMilliseconds(sim ? Tokens.Abrir : Tokens.Fechar)) { EasingFunction = new CubicEase { EasingMode = sim ? EasingMode.EaseOut : EasingMode.EaseIn } };
            if (!sim) a.Completed += (_, __) => { if (!Aberta) Visibility = Visibility.Collapsed; };
            _t.BeginAnimation(TranslateTransform.XProperty, a);
        }
    }
}
