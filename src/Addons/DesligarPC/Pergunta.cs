using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Utilo.Addons.DesligarPC
{
    sealed class Pergunta : Grid
    {
        public event Action Fechou;

        public Pergunta(string texto, string sim, Action fazer, string desistir = "Cancelar")
        {
            // o véu acompanha a curva da janela
            var veu = new Border { CornerRadius = new CornerRadius(7), Background = Peca.Cor("#99000000") };
            veu.MouseLeftButtonUp += (_, e) => { e.Handled = true; Fechar(); };
            Children.Add(veu);
            var pilha = new StackPanel();
            var t = Peca.Texto(texto, 13.5); t.TextWrapping = TextWrapping.Wrap; t.LineHeight = 20; pilha.Children.Add(t);
            var botoes = Peca.Colunas("*", "8", "*"); botoes.Margin = new Thickness(0, 18, 0, 0);
            Button B(string nome, string estilo, Action a)
            {
                var b = PecasDoPainel.Botao(nome, null, () => { Fechar(); a?.Invoke(); }, estilo);
                b.Height = 34; b.Focusable = true; b.FocusVisualStyle = null;
                return b;
            }
            var nao = B(desistir, "Pill", null);
            botoes.Children.Add(nao); botoes.Children.Add(Peca.Na(B(sim, "AccentPill", fazer), 2)); pilha.Children.Add(botoes);
            Children.Add(new Border
            {
                Child = pilha, Width = 340, Padding = new Thickness(20, 18, 20, 18), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Janela, Background = Peca.Cor("#2C2C2C"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)));
            Loaded += (_, __) => nao.Focus();
        }

        public void Fechar() => Fechou?.Invoke();
    }
}
