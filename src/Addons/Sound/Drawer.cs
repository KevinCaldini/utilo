using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Gaveta que entra pela direita (ou pela esquerda, se o botão dela está lá) por cima dos cartões: título, "Fechar" e o
    /// conteúdo de quem herda. A tela garante que só uma fica aberta por vez.
    /// </summary>
    abstract class Gaveta : Border
    {
        const double Largo = 316;
        readonly double _fora;
        readonly TranslateTransform _t;

        /// <summary>A pessoa fechou pelo X de dentro.</summary>
        public event Action Fechou;
        public bool Aberta { get; private set; }

        protected Gaveta(bool esquerda = false)
        {
            _t = new TranslateTransform(_fora = esquerda ? -Largo : Largo, 0);
            Width = Largo; HorizontalAlignment = esquerda ? HorizontalAlignment.Left : HorizontalAlignment.Right; Visibility = Visibility.Collapsed;
            Cores.Pintar(this, BackgroundProperty, Tokens.SuperficieSolida); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);
            BorderThickness = new Thickness(esquerda ? 0 : 1, 1, esquerda ? 1 : 0, 0); CornerRadius = new CornerRadius(esquerda ? 0 : 8, esquerda ? 8 : 0, 0, 0);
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

        /// <summary>O tema desta janela: Automático, Escuro ou Claro (<see cref="ThemeKit.Temas"/>), dentro de um cartão das configurações.</summary>
        protected static StackPanel Temas()
        {
            var s = new StackPanel { Margin = new Thickness(-10, -5, -10, -5) };
            foreach (var (id, nome) in ThemeKit.Temas)
            {
                var r = Kit.Estilo(new RadioButton { Content = nome, GroupName = "Utilo.Tema", Tag = id }, "OptionRow");
                r.Click += (_, __) => ThemeKit.AoClicar(id);
                s.Children.Add(r);
            }
            s.IsVisibleChanged += (_, __) => { foreach (RadioButton r in s.Children) r.IsChecked = Equals(r.Tag, ThemeKit.Choice); };
            return s;
        }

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
            var a = new DoubleAnimation(sim ? 0 : _fora, TimeSpan.FromMilliseconds(sim ? Tokens.Abrir : Tokens.Fechar)) { EasingFunction = new CubicEase { EasingMode = sim ? EasingMode.EaseOut : EasingMode.EaseIn } };
            if (!sim) a.Completed += (_, __) => { if (!Aberta) Visibility = Visibility.Collapsed; };
            _t.BeginAnimation(TranslateTransform.XProperty, a);
        }
    }
}
