using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    enum Aba { Perfis, Mapa, Analogicos, Gatilhos, Luz }

    /// <summary>Uma página do cartão da direita.</summary>
    abstract class ConfigPage : Border
    {
        protected readonly GamepadViewModel M;
        protected readonly UtiloGamepadView V;
        protected ConfigPage(UtiloGamepadView v) { V = v; M = v.Modelo; }
        /// <summary>O perfil, o controle ou o botão escolhido mudou.</summary>
        public abstract void Atualizar();
        /// <summary>Uma leitura nova, só com a página à vista.</summary>
        public virtual void Viver(in Leitura l, bool vivo) { }

        protected static Slider Barra(string nome, Action<int> mudou, out FrameworkElement caixa, string explica = null, Func<double, string> escreve = null)
        {
            var s = Peca.Barra(nome, 0, 100, v => mudou((int)Math.Round(v)), out caixa, escreve ?? (v => Math.Round(v) + "%"));
            var topo = (Grid)((StackPanel)caixa).Children[0];
            if (explica != null) { var t = (TextBlock)topo.Children[0]; topo.Children.Remove(t); topo.Children.Add(Kit.Fila(t, Info(nome, explica))); }
            caixa.Margin = new Thickness(0, 10, 0, 0);
            return s;
        }

        protected static TextBlock Info(string nome, string explica)
        {
            var i = Kit.Glifo(Icone.Info, 13); i.Margin = new Thickness(7, 1, 0, 0); i.Background = Brushes.Transparent;
            Cores.Pintar(i, TextBlock.ForegroundProperty, Tokens.TextoFraco);
            return Kit.Dica(i, nome, explica);
        }

        /// <summary>Uma lista suspensa da largura do cartão.</summary>
        protected static Button Lista(string dica, Action<Suspensa> montar)
        {
            Button b = null;
            b = Kit.Botao("Caixa", new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }, dica, () => Suspensa.Abrir(b, b.ActualWidth, montar));
            return b;
        }
        protected static void Escrever(Button lista, string texto) => ((TextBlock)lista.Content).Text = texto;

        protected static TextBlock Nota(string t) { var x = Peca.Fraco(t); x.LineHeight = 16.5; return x; }
        protected static T Abaixo<T>(T el, double vao = Tokens.Respiro) where T : FrameworkElement { el.Margin = new Thickness(el.Margin.Left, vao, el.Margin.Right, el.Margin.Bottom); return el; }
    }

    /// <summary>O cartão da direita, sempre aberto: a página à esquerda e as abas, com ícone e nome, na beirada.</summary>
    sealed class ConfigCard : Border
    {
        public const double Largo = 392, LarguraDasAbas = 76;
        readonly Palco _palco = new();
        readonly TextBlock _titulo = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        readonly ConfigPage[] _paginas;
        readonly RadioButton[] _abas;
        static readonly (string Nome, string Titulo, string Glifo, string Dica)[] _itens =
        [
            ("Perfis", "Perfis", "\uE77B", "Criar, renomear e prender perfis a um controle"), ("Mapa", "Mapa do botão", "\uE765", "O que o botão escolhido faz no Windows"), ("Analógicos", "Analógicos", "\uE7FC", "Desvio, folgas e curva de cada analógico"),
            ("Gatilhos", "Gatilhos e vibração", "\uE945", "Pressão, folgas e teste de vibração"), ("Luz", "Iluminação", "\uE790", "A cor da luz do controle"),
        ];

        public Aba Atual { get; private set; }

        public ConfigCard(UtiloGamepadView v)
        {
            CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); Width = Largo;
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);
            _paginas = [new ProfilePage(v), new MapPage(v), new SticksPage(v), new TriggersPage(v), new LightPage(v)];

            var tira = new StackPanel { Margin = new Thickness(Tokens.Respiro) };
            _abas = new RadioButton[_itens.Length];
            for (int i = 0; i < _itens.Length; i++)
            {
                int qual = i; var (nome, _, glifo, dica) = _itens[i];
                var t = new TextBlock { Text = nome, FontSize = 10.5, Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
                var r = Kit.Estilo(new RadioButton { Content = new StackPanel { Children = { Kit.Glifo(glifo, 17), t } }, GroupName = "Utilo.Gamepad.Aba", Height = 58, ToolTip = dica, Margin = new Thickness(0, 0, 0, 4) }, "ItemDaBarra");
                System.Windows.Automation.AutomationProperties.SetName(r, nome);
                r.Click += (_, _) => Ir((Aba)qual);
                _abas[i] = r; tira.Children.Add(r);
            }
            var beirada = new Border { Child = tira, BorderThickness = new Thickness(1, 0, 0, 0) }; Cores.Pintar(beirada, BorderBrushProperty, Bordas.Divisor);

            var topo = new Border { Child = _titulo, Height = 40, Padding = new Thickness(Tokens.Respiro + 12, 0, 12, 0) };
            var dentro = new Grid(); dentro.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); dentro.RowDefinitions.Add(new RowDefinition());
            dentro.Children.Add(topo); dentro.Children.Add(Kit.Em(_palco, 0, 1));
            var g = Kit.Colunas("*", LarguraDasAbas.ToString(System.Globalization.CultureInfo.InvariantCulture)); g.Children.Add(dentro); g.Children.Add(Kit.Em(beirada, 1));
            Child = g;
            Ir(Aba.Mapa, true);
        }

        ConfigPage Pagina => _paginas[(int)Atual];

        public void Ir(Aba qual, bool primeira = false)
        {
            _abas[(int)qual].IsChecked = true;
            if (qual == Atual && !primeira) return;
            Suspensa.Fechar();
            int lado = primeira ? 0 : Math.Sign(qual - Atual);
            Atual = qual; _titulo.Text = _itens[(int)qual].Titulo;
            Pagina.Atualizar(); _palco.Trocar(Pagina, lado);
        }

        public void Atualizar() => Pagina.Atualizar();
        public void Viver(in Leitura l, bool vivo) => Pagina.Viver(l, vivo);
        /// <summary>Uma tecla que a página está esperando (a de "Gravar tecla"). Verdadeiro: era dela.</summary>
        public bool Gravando => Pagina is MapPage { Gravando: true };
        public void Parar() { foreach (var p in _paginas) if (p is MapPage m) m.PararDeGravar(); }
    }
}
