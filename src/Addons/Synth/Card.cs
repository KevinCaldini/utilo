using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>Um cartão da tela: ícone e nome em cima, com um lugar à direita, e o conteúdo embaixo.</summary>
    abstract class Card : Border
    {
        readonly StackPanel _nome;
        readonly Grid _topo;
        protected readonly UtiloSynthView V;
        protected static Preferencias P => SynthSettings.Valor;

        protected Card(UtiloSynthView v, string glifo, string titulo, out Grid corpo)
        {
            V = v;
            CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); Padding = new Thickness(12, 8, 12, 12);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);
            var g = Kit.Glifo(glifo, 15); g.Margin = new Thickness(0, 0, 10, 0);
            _nome = Kit.Fila(g, new TextBlock { Text = titulo, FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            _topo = Kit.Colunas("*", "Auto"); _topo.MinHeight = 32; _topo.Margin = new Thickness(0, 0, 0, 6);
            _topo.Children.Add(_nome);
            corpo = new Grid();
            var tudo = new Grid(); tudo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); tudo.RowDefinitions.Add(new RowDefinition());
            tudo.Children.Add(_topo); tudo.Children.Add(Kit.Em(corpo, 0, 1));
            Child = tudo;
        }

        protected void NoCanto(FrameworkElement el) { el.VerticalAlignment = VerticalAlignment.Center; _topo.Children.Add(Kit.Em(el, 1)); }
        /// <summary>Encosta uma peça no nome do cartão.</summary>
        protected void NoNome(FrameworkElement el) { el.VerticalAlignment = VerticalAlignment.Center; el.Margin = new Thickness(10, 1, 0, 0); _nome.Children.Add(el); }

        public abstract void Atualizar();

        /// <summary>Só a caixa do cartão, sem título.</summary>
        public static Border Moldura(UIElement conteudo, Thickness dentro, Thickness fora)
        {
            var b = new Border { Child = conteudo, CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Padding = dentro, Margin = fora };
            Cores.Pintar(b, BackgroundProperty, Tokens.Cartao); Cores.Pintar(b, BorderBrushProperty, Bordas.Cartao);
            return b;
        }

        /// <summary>O nome de um controle, em cima dele, com a explicação no "i".</summary>
        protected static FrameworkElement Rotulo(string nome, string explica = null, double emCima = 12)
        {
            var t = new TextBlock { Text = nome, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            var f = Kit.Fila(t); f.Margin = new Thickness(0, emCima, 0, 6);
            if (explica != null) f.Children.Add(Info(nome, explica));
            return f;
        }

        protected static FrameworkElement Info(string nome, string explica)
        {
            var i = Kit.Glifo(Icone.Info, 13); i.Margin = new Thickness(7, 1, 0, 0); i.Background = System.Windows.Media.Brushes.Transparent;
            Cores.Pintar(i, TextBlock.ForegroundProperty, Tokens.TextoFraco);
            return Kit.Dica(i, nome, explica);
        }

        /// <summary>Uma lista suspensa da largura do cartão, com o texto que cabe.</summary>
        protected static Button Caixa(string dica, System.Action<Suspensa> montar)
        {
            Button b = null;
            b = Kit.Botao("Caixa", new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }, dica, () => Suspensa.Abrir(b, b.ActualWidth, montar));
            return b;
        }
        protected static void Escrever(Button caixa, string texto) => ((TextBlock)caixa.Content).Text = texto;
    }
}
