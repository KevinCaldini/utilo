using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>O conteúdo do painel da direita para uma ferramenta.</summary>
    interface IPainel
    {
        string Titulo { get; }
        double Largura { get; }
        /// <summary>Outra página, ou a mesma mudou.</summary>
        void Atualizar();
    }

    /// <summary>
    /// O painel da direita. Fechado não ocupa nada; escolher uma ferramenta o abre deslizando e a página encolhe junto. Trocar de ferramenta
    /// desliza um conteúdo pelo outro.
    /// </summary>
    sealed class InspectorDrawer : Border
    {
        readonly Palco _palco = new();
        readonly Border _cartao;
        readonly TextBlock _titulo;
        IPainel _aberto;
        int _ordem;

        public event Action Fechou;
        public bool Aberta => _aberto != null;

        public InspectorDrawer()
        {
            Width = 0; ClipToBounds = true;
            _titulo = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var topo = Kit.Colunas("*", "Auto"); topo.Margin = new Thickness(16, 8, 8, 8);
            topo.Children.Add(_titulo); topo.Children.Add(Kit.Em(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 10), "Fechar painel", () => Fechou?.Invoke()), 1));
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            g.Children.Add(topo); g.Children.Add(Kit.Em(_palco, 0, 1));
            // o vão de 8 px até a página faz parte da largura: some junto quando o painel fecha
            _cartao = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(Tokens.Respiro, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Child = g };
            Cores.Pintar(_cartao, BackgroundProperty, Tokens.Cartao); Cores.Pintar(_cartao, BorderBrushProperty, Bordas.Cartao);
            Child = _cartao;
        }

        public void Mostrar(IPainel p, int ordem)
        {
            if (p == _aberto) { p?.Atualizar(); return; }
            bool estava = _aberto != null;
            _aberto = p;
            if (p != null)
            {
                p.Atualizar();
                _titulo.Text = p.Titulo;
                _palco.Trocar((UIElement)p, estava ? Math.Sign(ordem - _ordem) : 0);
                _ordem = ordem;
                _cartao.BeginAnimation(WidthProperty, null); _cartao.Width = p.Largura;
            }
            double ate = p == null ? 0 : p.Largura + Tokens.Respiro;
            BeginAnimation(WidthProperty, new DoubleAnimation(ate, TimeSpan.FromMilliseconds(p == null ? Tokens.Fechar : Tokens.Abrir)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        public void Atualizar() => _aberto?.Atualizar();
    }

    /// <summary>Peças repetidas nos painéis: cartões com 8 px em volta e entre eles.</summary>
    static class Peca
    {
        public static ScrollViewer Rolagem(UIElement conteudo) =>
            Kit.Estilo(new ScrollViewer { Content = conteudo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false }, "OverlayScroll8");

        public static StackPanel Pagina(params UIElement[] cartoes) { var s = new StackPanel { Margin = Tokens.Pagina8 }; foreach (var c in cartoes) s.Children.Add(c); return s; }

        public static Border Cartao(params UIElement[] itens)
        {
            var s = new StackPanel(); foreach (var i in itens) s.Children.Add(i);
            var b = new Border { Child = s, CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Padding = new Thickness(12, 10, 12, 12), Margin = new Thickness(0, 0, 0, Tokens.Respiro) };
            Cores.Pintar(b, Border.BackgroundProperty, Tokens.Cartao); Cores.Pintar(b, Border.BorderBrushProperty, Bordas.Cartao);
            return b;
        }

        public static TextBlock Titulo(string t) => new() { Text = t, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        public static TextBlock Fraco(string t = "") => Cores.Pintar(new TextBlock { Text = t, FontSize = 11.5, TextWrapping = TextWrapping.Wrap }, TextBlock.ForegroundProperty, Tokens.TextoFraco);

        /// <summary>Nome à esquerda e interruptor à direita; a linha inteira liga e desliga.</summary>
        public static CheckBox Interruptor(string nome, bool ligado, Action<bool> mudou, out FrameworkElement linha)
        {
            var c = Kit.Estilo(new CheckBox { IsChecked = ligado }, "Switch"); c.Click += (_, __) => mudou(c.IsChecked == true);
            var g = Kit.Colunas("*", "Auto"); g.Background = Brushes.Transparent; g.MinHeight = 28; g.Cursor = Cursors.Hand;
            g.Children.Add(new TextBlock { Text = nome, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0) }); g.Children.Add(Kit.Em(c, 1));
            g.MouseLeftButtonUp += (_, e) => { if (e.Handled) return; c.IsChecked = c.IsChecked != true; mudou(c.IsChecked == true); };
            linha = g;
            return c;
        }

        /// <summary>Partes de um botão só, em linhas de até "colunas" (Tag de cada uma: o valor).</summary>
        public static Border Partes<T>(string grupo, int colunas, Action<T> escolheu, params (T Valor, string Nome, Func<RadioButton, RadioButton> Dica)[] itens)
        {
            var g = new UniformGrid { Columns = colunas };
            foreach (var (v, n, dica) in itens)
            {
                var r = Kit.Estilo(new RadioButton { Content = n, GroupName = "Utilo.Docs." + grupo, Tag = v, Margin = new Thickness(0, 1, 0, 1) }, "Parte");
                r.Click += (_, __) => escolheu(v);
                g.Children.Add(dica == null ? r : dica(r));
            }
            var b = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(0, 1, 0, 1), Child = g };
            Cores.Pintar(b, Border.BackgroundProperty, Tokens.Cartao); Cores.Pintar(b, Border.BorderBrushProperty, Bordas.Cartao);
            return b;
        }

        /// <summary>O cartão "Aparência" das configurações: o tema desta janela.</summary>
        public static Border Aparencia()
        {
            var p = Partes<string>("Tema", 3, ThemeKit.AoClicar, Array.ConvertAll(ThemeKit.Temas, t => (t.Id, t.Nome, (Func<RadioButton, RadioButton>)null)));
            p.IsVisibleChanged += (_, __) => Marcar(p, ThemeKit.Choice);
            var c = Cartao(Titulo("Aparência"), p);
            if (!ThemeKit.PodeEscolher) c.Visibility = Visibility.Collapsed;
            return c;
        }

        public static void Marcar<T>(Border partes, T valor) { foreach (RadioButton r in ((Panel)partes.Child).Children) r.IsChecked = Equals(r.Tag, valor); }

        /// <summary>Uma barra de -100 a 100 com o valor ao lado do nome. Dois cliques voltam ao zero.</summary>
        public static Slider Barra(string nome, double de, double ate, Action<double> mudou, out FrameworkElement caixa, Func<double, string> escreve = null)
        {
            escreve ??= v => Math.Round(v) == 0 ? "0" : Math.Round(v).ToString("+0;-0");
            var valor = Kit.Fixos(Fraco(escreve(Math.Clamp(0, de, ate)))); valor.TextAlignment = TextAlignment.Right;
            var s = Kit.Estilo(new Slider { Minimum = de, Maximum = ate, LargeChange = (ate - de) / 20 }, "Deslizante");
            s.ValueChanged += (_, e) => { valor.Text = escreve(e.NewValue); if (!Equals(s.Tag, "quieto")) mudou(e.NewValue); };
            if (de < 0) s.MouseDoubleClick += (_, __) => s.Value = 0;
            var topo = Kit.Colunas("*", "Auto"); topo.Children.Add(new TextBlock { Text = nome, FontSize = 12.5 }); topo.Children.Add(Kit.Em(valor, 1));
            // a bolinha encosta na beirada: a barra volta para o alinhamento do texto
            s.Margin = new Thickness(-1, 2, -1, 0);
            caixa = new StackPanel { Children = { topo, s } };
            return s;
        }

        /// <summary>Muda o valor sem avisar: foi a página que trocou, não a pessoa.</summary>
        public static void Por(Slider s, double v) { s.Tag = "quieto"; s.Value = v; s.Tag = null; }

        public static Visibility Se(bool sim) => sim ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>Botão com texto (o <see cref="Kit.Botao"/> toma um texto solto por ícone).</summary>
        public static Button Botao(string estilo, string texto, string dica, Action clique) => Kit.Botao(estilo, Kit.Meio(texto), dica, clique);

        public static StackPanel ComIcone(string glifo, string texto, double tam = 14)
        {
            var g = Kit.Glifo(glifo, tam); g.FontWeight = FontWeights.Normal; g.Margin = new Thickness(0, 0, 8, 0);
            return Kit.Fila(g, Kit.Meio(texto));
        }
    }
}
