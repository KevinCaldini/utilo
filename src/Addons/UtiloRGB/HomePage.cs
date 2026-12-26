using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>A tela Início: os 10 efeitos prontos. Um clique e o PC inteiro muda; o lápis leva o efeito para o Personalizado.</summary>
    sealed class HomePage : Grid
    {
        readonly UtiloRgbView _v;
        readonly PilulaDoEstado _estado = new();
        readonly List<PresetCard> _cartoes = [];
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
            foreach (var e in RgbPresets.Inicio) { var c = new PresetCard(e, () => Aplicar(e), () => _v.Editar(e)); _cartoes.Add(c); grade.Children.Add(c); }
            Children.Add(Kit.Em(grade, 0, 2));
        }

        void Aplicar(Efeito e) { var c = new Cena(); c.Luzes[Cena.Tudo] = Luz.De(e); _v.Aplicar(c, "inicio:" + e.Id); }

        public void Atualizar()
        {
            _estado.Atualizar(_v.Estado);
            foreach (var c in _cartoes) c.Escolhido = RgbProfileStorage.Valor.Origem == "inicio:" + c.Efeito.Id;
            var a = Aviso.DaConexao(_v);
            _recado.Child = a == null ? null : a.Cartao();
            _recado.Visibility = Peca.Se(a != null);
        }

        /// <summary>
        /// Quatro linhas de cartões largos e baixos (dois, três, três e dois), com 8 px entre eles: os dez fecham a grade sem deixar buraco, e as
        /// beiradas caem sempre num pixel inteiro.
        /// </summary>
        sealed class Grade : Panel
        {
            static readonly int[] PorLinha = [2, 3, 3, 2];

            static Rect Lugar(int i, Size s)
            {
                int l = 0; while (l < PorLinha.Length - 1 && i >= PorLinha[l]) i -= PorLinha[l++];
                double X(int c) => Math.Round(c * (s.Width + Tokens.Respiro) / PorLinha[l]); double Y(int n) => Math.Round(n * (s.Height + Tokens.Respiro) / PorLinha.Length);
                return new(X(i), Y(l), Math.Max(0, X(i + 1) - X(i) - Tokens.Respiro), Math.Max(0, Y(l + 1) - Y(l) - Tokens.Respiro));
            }
            protected override Size MeasureOverride(Size s) { for (int i = 0; i < InternalChildren.Count; i++) InternalChildren[i].Measure(Lugar(i, s).Size); return new Size(0, 0); }
            protected override Size ArrangeOverride(Size s) { for (int i = 0; i < InternalChildren.Count; i++) InternalChildren[i].Arrange(Lugar(i, s)); return s; }
        }
    }
}
