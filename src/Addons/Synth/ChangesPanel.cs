using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>As notas mudadas, uma por linha, com o antes e o depois e um X que desfaz só aquela. Sobe do botão do rodapé, na direita do editor.</summary>
    sealed class ChangesPanel : Border
    {
        const int DeCadaVez = 60;
        readonly StackPanel _linhas = new() { Margin = new Thickness(Tokens.Respiro, 0, Tokens.Respiro, Tokens.Respiro) }; readonly TextBlock _titulo;
        readonly Func<int, (string Nome, string Mudou)> _conta; readonly Action<int> _vai, _desfaz; int _cabem = DeCadaVez;
        public bool Aberto => Visibility == Visibility.Visible;

        /// <param name="conta">O nome da nota e o que mudou nela.</param>
        public ChangesPanel(Func<int, (string, string)> conta, Action<int> vai, Action<int> desfaz)
        {
            _conta = conta; _vai = vai; _desfaz = desfaz;
            Width = 340; HorizontalAlignment = HorizontalAlignment.Right; VerticalAlignment = VerticalAlignment.Bottom; Margin = new Thickness(Tokens.Respiro); CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); Visibility = Visibility.Collapsed; RenderTransform = new TranslateTransform();
            Cores.Pintar(this, BackgroundProperty, Tokens.SuperficieSolida); Cores.Pintar(this, BorderBrushProperty, Bordas.Janela);
            _titulo = new TextBlock { FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var topo = Kit.Colunas("*", "Auto"); topo.Margin = new Thickness(Tokens.Respiro + 10, Tokens.Respiro, Tokens.Respiro, Tokens.Respiro);
            topo.Children.Add(_titulo); topo.Children.Add(Kit.Em(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 10), "Fechar", Fechar), 1));
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            g.Children.Add(topo); g.Children.Add(Kit.Em(Kit.Estilo(Peca.Rolagem(_linhas), "OverlayScroll8"), 0, 1)); Child = g;
        }

        public void Mostrar(List<int> mudadas)
        {
            if (mudadas.Count == 0) { Fechar(); return; }
            _titulo.Text = Quantas(mudadas.Count); _linhas.Children.Clear();
            for (int k = 0; k < Math.Min(_cabem, mudadas.Count); k++) _linhas.Children.Add(Linha(mudadas[k]));
            if (mudadas.Count > _cabem) { var b = Peca.Botao("BotaoLargo", "Mostrar mais", null, () => { _cabem += DeCadaVez; Mostrar(mudadas); }); b.Height = 32; b.Margin = new Thickness(0, 4, 0, 0); _linhas.Children.Add(b); }
            if (Aberto) return;
            Visibility = Visibility.Visible; var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; var t = TimeSpan.FromMilliseconds(Tokens.TrocaDePagina);
            ((TranslateTransform)RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(40, 0, t) { EasingFunction = ease }); BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, t) { EasingFunction = ease });
        }

        public static string Quantas(int n) => n == 1 ? "1 nota mudada" : n + " notas mudadas";

        Grid Linha(int nota)
        {
            var (nome, mudou) = _conta(nota);
            var sub = Peca.Fraco(mudou); sub.TextWrapping = TextWrapping.Wrap; sub.Margin = new Thickness(0, 1, 0, 0);
            var ir = Kit.Estilo(new Button { Content = new StackPanel { Children = { new TextBlock { Text = nome, FontSize = 12.5 }, sub } }, ToolTip = "Mostrar esta nota" }, "LinhaMenu"); ir.Click += (_, _) => _vai(nota);
            var volta = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 10), "Desfazer a mudança desta nota", () => _desfaz(nota)); volta.Margin = new Thickness(Card.Vao, 0, 0, 0);
            var g = Kit.Colunas("*", "Auto"); g.Children.Add(ir); g.Children.Add(Kit.Em(volta, 1));
            return g;
        }

        public void Fechar()
        {
            if (!Aberto) return;
            BeginAnimation(OpacityProperty, null); Visibility = Visibility.Collapsed; _linhas.Children.Clear(); _cabem = DeCadaVez;
        }
    }
}
