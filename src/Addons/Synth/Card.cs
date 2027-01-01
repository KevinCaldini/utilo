using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Um cartão da tela: ícone e nome em cima, com um lugar à direita, e o conteúdo embaixo. Os espaços são os mesmos em todos: 12 da borda ao
    /// conteúdo e entre um assunto e outro, 8 entre as peças do mesmo assunto.
    /// </summary>
    abstract class Card : Border
    {
        public const double Dentro = 12, Assunto = 12, Junto = Tokens.Respiro;
        /// <summary>Entre dois ícones vizinhos, no cabeçalho e em toda linha: o realce de um nunca encosta no do outro.</summary>
        public const double Vao = 2;
        readonly StackPanel _nome;
        readonly Grid _topo;
        protected readonly UtiloSynthView V;
        protected static Preferencias P => SynthSettings.Valor;

        protected Card(UtiloSynthView v, string glifo, string titulo, out Grid corpo)
        {
            V = v;
            CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); Padding = new Thickness(Dentro);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);
            _topo = Cabecalho(glifo, titulo, out _nome);
            corpo = new Grid();
            var tudo = new Grid(); tudo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); tudo.RowDefinitions.Add(new RowDefinition());
            tudo.Children.Add(_topo); tudo.Children.Add(Kit.Em(corpo, 0, 1));
            Child = tudo;
        }

        /// <summary>Ícone e nome à esquerda e um lugar à direita: o alto do cartão e de cada parte dele.</summary>
        protected static Grid Cabecalho(string glifo, string titulo, out StackPanel nome)
        {
            var g = Kit.Glifo(glifo, 15); g.Margin = new Thickness(0, 0, 10, 0);
            nome = Kit.Fila(g, new TextBlock { Text = titulo, FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var topo = Kit.Colunas("Auto", "*"); topo.MinHeight = 24; topo.Margin = new Thickness(0, 0, 0, Junto);
            topo.Children.Add(nome);
            return topo;
        }

        /// <summary>O risco fino entre duas partes do mesmo cartão.</summary>
        protected static Border Risco() => Cores.Pintar(new Border { Height = 1, Margin = new Thickness(0, Assunto, 0, Assunto), SnapsToDevicePixels = true }, BackgroundProperty, Bordas.Divisor);

        protected void NoCanto(FrameworkElement el) { el.VerticalAlignment = VerticalAlignment.Center; el.HorizontalAlignment = HorizontalAlignment.Right; _topo.Children.Add(Kit.Em(el, 1)); }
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
        public static FrameworkElement Rotulo(string nome, string explica = null, double emCima = Assunto)
        {
            var t = new TextBlock { Text = nome, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            var f = Kit.Fila(t); f.Margin = new Thickness(0, emCima, 0, Junto);
            if (explica != null) f.Children.Add(Info(nome, explica));
            return f;
        }

        public static FrameworkElement Info(string nome, string explica, params string[] passos)
        {
            var i = Kit.Glifo(Icone.Info, 13); i.Margin = new Thickness(7, 1, 0, 0); i.Background = System.Windows.Media.Brushes.Transparent;
            Cores.Pintar(i, TextBlock.ForegroundProperty, Tokens.TextoFraco);
            return Kit.Dica(i, nome, explica, passos);
        }

        /// <summary>Uma lista suspensa da largura do cartão, com o texto que cabe.</summary>
        public static Button Caixa(string dica, System.Action<Suspensa> montar)
        {
            Button b = null;
            b = Kit.Botao("Caixa", new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }, dica, () => Suspensa.Abrir(b, b.ActualWidth, montar));
            return b;
        }
        public static void Escrever(Button caixa, string texto) => ((TextBlock)caixa.Content).Text = texto;
    }

    /// <summary>Uma página dentro do cartão de gravar e tocar.</summary>
    abstract class Pagina : Grid
    {
        protected readonly UtiloSynthView V;
        protected static Preferencias P => SynthSettings.Valor;
        protected Pagina(UtiloSynthView v) => V = v;

        /// <summary>As linhas ficam alinhadas com o resto do cartão, com os mesmos 12 px dos quatro lados, e a barra fina flutua nessa folga.</summary>
        public static FrameworkElement Lista(params UIElement[] itens)
        {
            var pagina = new StackPanel { Margin = new Thickness(Card.Dentro) }; foreach (var i in itens) pagina.Children.Add(i);
            RecorteArredondado.SetEmCima(pagina, true);
            return Kit.Estilo(Peca.Rolagem(pagina), "OverlayScroll");
        }
    }

    /// <summary>
    /// Gravar e tocar, em três abas: o Gravador, o Reprodutor de músicas .mid e o Vídeo tutorial. As páginas vão até as beiradas do cartão, por isso cada uma tem a
    /// própria margem.
    /// </summary>
    sealed class MusicCard : Card
    {
        public const double Lado = Dentro;
        readonly Border _abas;
        readonly Palco _palco = new() { Margin = new Thickness(-Lado, Assunto, -Lado, -Lado) };
        readonly Pagina[] _paginas;
        int _qual;

        public MusicCard(UtiloSynthView v, Pagina gravador, Pagina tocador, Pagina video) : base(v, Icone.Gravar, "Gravar e tocar", out var corpo)
        {
            _paginas = new[] { gravador, tocador, video };
            _abas = Peca.Partes<int>("Musica", 3, Ir, (0, "Gravador", null), (1, "Reprodutor", null), (2, "Vídeo tutorial", null));
            corpo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); corpo.RowDefinitions.Add(new RowDefinition());
            corpo.Children.Add(_abas); corpo.Children.Add(Kit.Em(_palco, 0, 1));
            _palco.Trocar(_paginas[0], 0); Atualizar();
        }

        public void Ir(int qual)
        {
            if (qual == _qual) return;
            int lado = System.Math.Sign(qual - _qual); _qual = qual;
            _palco.Trocar(_paginas[qual], lado); Atualizar();
        }

        public override void Atualizar() => Peca.Marcar(_abas, _qual);
    }
}
