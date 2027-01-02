using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// O cartão da nota escolhida no editor: a mão, o tempo e a força, cada um com o original ao lado e a volta só dele, e o excluir. Fica na
    /// beirada mais longe da nota, e nunca em cima dela.
    /// </summary>
    sealed class NoteCard : Border
    {
        const double Largura = 236;
        readonly TextBlock _nome, _nova, _maoDela, _forcaDela; readonly TextBlock[] _tempos = new TextBlock[4];
        readonly Border _mao, _forca; readonly Button _voltaMao, _voltaTempo, _voltaForca;

        /// <summary>O que o editor faz com a nota escolhida. "Voltar" refaz só aquela parte como no original.</summary>
        public Action<bool> Mao; public Action<int> Forca; public Action VoltarMao, VoltarTempo, VoltarForca, Excluir;

        static NiveisDeForca Niveis => SynthSettings.Valor.Niveis ?? NiveisDeForca.DeFabrica;
        static readonly string[] Faixas = { "Baixa", "Média", "Alta" };
        public static string Faixa(int forca) => Faixas[Niveis.Faixa(forca)];
        public static string NomeDaMao(bool direita) => direita ? "Mão direita" : "Mão esquerda";
        public static string Dura(double s) => s.ToString("0.00", DialBase.PtBr) + " s";
        public static string Quando(double s) => Kit.Relogio(s) + "," + (int)(Math.Max(0, s) * 10) % 10;

        /// <summary>A bolinha com a cor de uma mão, igual à das notas.</summary>
        public static Ellipse Bolinha(bool direita) => new() { Width = 10, Height = 10, StrokeThickness = 1, Stroke = ThemeKit.Fixa(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0))), Fill = ThemeKit.Fixa(new SolidColorBrush(LessonRenderer.CorDa(direita))), Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center };

        public NoteCard()
        {
            Width = Largura; Margin = new Thickness(Tokens.Respiro); Padding = new Thickness(Card.Dentro); CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); VerticalAlignment = VerticalAlignment.Top; Visibility = Visibility.Collapsed;
            Cores.Pintar(this, BackgroundProperty, Tokens.SuperficieSolida); Cores.Pintar(this, BorderBrushProperty, Bordas.Janela);

            _nome = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            _nova = Peca.Fraco("Nota nova"); _nova.VerticalAlignment = VerticalAlignment.Center; _nova.HorizontalAlignment = HorizontalAlignment.Right;
            var topo = Kit.Colunas("Auto", "*"); topo.Children.Add(_nome); topo.Children.Add(Kit.Em(_nova, 1));

            _mao = Peca.Partes<bool>("MaoDaNota", 2, d => Mao(d), (false, "Esquerda", null), (true, "Direita", null));
            foreach (RadioButton b in ((Panel)_mao.Child).Children) b.Content = Kit.Fila(Bolinha((bool)b.Tag), Kit.Meio((string)b.Content));
            _forca = Peca.Partes<int>("ForcaDaNota", 3, f => Forca(f), (0, Faixas[0], null), (1, Faixas[1], null), (2, Faixas[2], null));
            _maoDela = Original(); _forcaDela = Original();

            // o tempo, em duas colunas: como veio e como está
            var t = Kit.Colunas("*", "62", "62"); for (int i = 0; i < 3; i++) t.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            void Por(string texto, int c, int l, bool fraco) { var x = Celula(texto, c, fraco); t.Children.Add(Kit.Em(x, c, l)); if (texto == null) _tempos[(l - 1) * 2 + c - 1] = x; }
            Por("Original", 1, 0, true); Por("Agora", 2, 0, true); Por("Começa", 0, 1, false); Por(null, 1, 1, true); Por(null, 2, 1, false); Por("Dura", 0, 2, false); Por(null, 1, 2, true); Por(null, 2, 2, false);

            var excluir = Kit.Botao("BotaoDescartar", Peca.ComIcone(Icone.Lixeira, "Excluir nota", 13), "Excluir nota (Delete)", () => Excluir()); excluir.Height = 32; excluir.HorizontalAlignment = HorizontalAlignment.Stretch; excluir.Margin = new Thickness(0, Card.Assunto, 0, 0);
            Child = new StackPanel
            {
                Children =
                {
                    topo,
                    Parte("Mão", out _voltaMao, () => VoltarMao()), _mao, _maoDela,
                    Parte("Tempo", out _voltaTempo, () => VoltarTempo()), t,
                    Parte("Força da tecla", out _voltaForca, () => VoltarForca()), _forca, _forcaDela,
                    excluir,
                },
            };
        }

        static TextBlock Original() { var t = Peca.Fraco(); t.Margin = new Thickness(0, 4, 0, 0); return t; }
        static TextBlock Celula(string texto, int coluna, bool fraco)
        {
            var x = Kit.Fixos(fraco ? Peca.Fraco(texto) : new TextBlock { Text = texto, FontSize = 12 }); x.TextWrapping = TextWrapping.NoWrap; x.Margin = new Thickness(0, 2, 0, 2);
            if (coluna > 0) x.TextAlignment = TextAlignment.Right;
            return x;
        }

        static Grid Parte(string nome, out Button volta, Action faz)
        {
            volta = Kit.Botao("BotaoIcone", Kit.Glifo(Simbolo.Desfazer), "Voltar ao original", faz); volta.Width = volta.Height = 24;
            var g = Kit.Colunas("*", "Auto"); g.MinHeight = 24; g.Margin = new Thickness(0, Card.Assunto, 0, 4);
            g.Children.Add(new TextBlock { Text = nome, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center }); g.Children.Add(Kit.Em(volta, 1));
            return g;
        }

        /// <param name="o">Como veio do arquivo. Nulo: a nota foi criada aqui.</param>
        public void Mostrar(string nome, NotaDaLicao n, NotaDaLicao? o, bool naDireita)
        {
            HorizontalAlignment = naDireita ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            _nome.Text = nome; _nova.Visibility = Peca.Se(o == null);
            Peca.Marcar(_mao, n.Direita); Peca.Marcar(_forca, Niveis.Faixa(n.Forca));
            _tempos[1].Text = Quando(n.De); _tempos[3].Text = Dura(n.Dura);
            _maoDela.Visibility = _forcaDela.Visibility = Peca.Se(o != null);
            if (o is { } x) { _maoDela.Text = "Original: " + NomeDaMao(x.Direita).ToLower(DialBase.PtBr); _forcaDela.Text = "Original: " + Faixa(x.Forca).ToLower(DialBase.PtBr); _tempos[0].Text = Quando(x.De); _tempos[2].Text = Dura(x.Dura); }
            else _tempos[0].Text = _tempos[2].Text = "–";
            void Volta(Button b, bool mudou) => b.Visibility = mudou ? Visibility.Visible : Visibility.Hidden;
            Volta(_voltaMao, o is { } a && a.Direita != n.Direita); Volta(_voltaTempo, o is { } c && !c.MesmoTamanho(n)); Volta(_voltaForca, o is { } d && d.Forca != n.Forca);
            Visibility = Visibility.Visible;
        }

        /// <summary>A força que o botão de uma faixa dá; na faixa do original, a exata dele.</summary>
        public static int ForcaDa(int faixa, NotaDaLicao? o) => o is { } x && Niveis.Faixa(x.Forca) == faixa ? x.Forca : Niveis.DaFaixa(faixa);
    }
}
