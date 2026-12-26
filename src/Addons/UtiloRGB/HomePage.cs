using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>A tela Início: os 10 efeitos prontos. Um clique e o PC inteiro muda.</summary>
    sealed class HomePage : Grid
    {
        readonly UtiloRgbView _v;
        readonly PilulaDoEstado _estado = new();
        readonly List<(Efeito Efeito, Button Botao, EffectPreview Previa)> _cartoes = [];
        readonly Border _recado;

        public HomePage(UtiloRgbView v)
        {
            _v = v;
            foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) }) RowDefinitions.Add(new RowDefinition { Height = h });

            var topo = Kit.Colunas("*", "Auto", "Auto"); topo.Height = 32; topo.Margin = new Thickness(0, 0, 0, Tokens.Respiro);
            topo.Children.Add(new TextBlock { Text = "Início", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
            topo.Children.Add(Kit.Em(_estado, 1));
            var apagar = Kit.Botao("BotaoLargo", Peca.ComIcone("\uE7E8", "Apagar luzes"), null, _v.Apagar); apagar.Margin = new Thickness(16, 0, 0, 0);
            topo.Children.Add(Kit.Em(apagar, 2));
            Children.Add(topo);

            _recado = new Border { Visibility = Visibility.Collapsed };
            Children.Add(Kit.Em(_recado, 0, 1));

            var grade = new Grade();
            foreach (var e in RgbPresets.Inicio) grade.Children.Add(Cartao(e));
            Children.Add(Kit.Em(grade, 0, 2));
        }

        Button Cartao(Efeito e)
        {
            // estrelas são um ponto cada uma, e poucas; um anel de borda dura precisa de muitos
            int pontos = e.Movimento switch { Movimento.Vagalumes => 21, Movimento.Pulsar => 84, _ => 56 };
            var previa = new EffectPreview(e.Movimento, e.Ciclo, e.Cores, new CornerRadius(7, 7, 0, 0), pontos, pontos * 8 / 7);
            var texto = new StackPanel { Margin = new Thickness(12, 9, 12, 11) };
            texto.Children.Add(new TextBlock { Text = e.Nome, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var sub = Peca.Fraco(e.Descricao); sub.Margin = new Thickness(0, 2, 0, 0); sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis; texto.Children.Add(sub);
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(previa); g.Children.Add(Kit.Em(texto, 0, 1));
            var b = Kit.Estilo(new Button { Content = g }, "CartaoDeEfeito");
            b.Click += (_, __) => { var c = new Cena(); c.Luzes[Cena.Tudo] = Luz.De(e); _v.Aplicar(c, "inicio:" + e.Id); };
            b.MouseEnter += (_, __) => previa.Anda = true;
            b.MouseLeave += (_, __) => previa.Anda = EmUso(e);
            _cartoes.Add((e, b, previa));
            return b;
        }

        static bool EmUso(Efeito e) => RgbProfileStorage.Valor.Origem == "inicio:" + e.Id;

        public void Atualizar()
        {
            _estado.Atualizar(_v.Estado);
            foreach (var (e, b, p) in _cartoes) { bool sim = EmUso(e); b.Tag = sim ? "on" : null; p.Anda = sim || b.IsMouseOver; }
            var a = Aviso.DaConexao(_v);
            _recado.Child = a == null ? null : a.Cartao();
            _recado.Visibility = Peca.Se(a != null);
        }

        /// <summary>Cinco por linha, em duas linhas, com 8 px entre os cartões. As beiradas caem sempre num pixel inteiro, e as de fora nas da página.</summary>
        sealed class Grade : Panel
        {
            const int Colunas = 5, Linhas = 2;
            static Rect Lugar(int i, Size s)
            {
                double X(int c) => Math.Round(c * (s.Width + Tokens.Respiro) / Colunas); double Y(int l) => Math.Floor(l * (s.Height + Tokens.Respiro) / Linhas);
                int c = i % Colunas, l = i / Colunas;
                return new(X(c), Y(l), Math.Max(0, X(c + 1) - X(c) - Tokens.Respiro), Math.Max(0, Y(l + 1) - Y(l) - Tokens.Respiro));
            }
            protected override Size MeasureOverride(Size s) { for (int i = 0; i < InternalChildren.Count; i++) InternalChildren[i].Measure(Lugar(i, s).Size); return new Size(0, 0); }
            protected override Size ArrangeOverride(Size s) { for (int i = 0; i < InternalChildren.Count; i++) InternalChildren[i].Arrange(Lugar(i, s)); return s; }
        }
    }
}
