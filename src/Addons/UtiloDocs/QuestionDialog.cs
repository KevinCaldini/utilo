using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// Uma pergunta em que o sim perde trabalho, dentro da própria janela: a tela escurece e um cartão sobe no meio, sem sombra. O Enter e o
    /// Esc são do Cancelar.
    /// </summary>
    sealed class QuestionDialog : Grid
    {
        readonly TaskCompletionSource<string> _fim = new();
        bool _saiu;

        /// <param name="acoes">Os botões que perdem trabalho, depois do Cancelar.</param>
        public QuestionDialog(string titulo, string texto, params string[] acoes)
        {
            Focusable = true; FocusVisualStyle = null;
            Children.Add(new Border { Background = Tokens.Pincel(Color.FromArgb(0x80, 0, 0, 0)), CornerRadius = new CornerRadius(0, 0, 8, 8) });
            var pe = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var nao = Peca.Botao("BotaoLargo", "Cancelar", null, () => Sair(null)); nao.MinWidth = 92; pe.Children.Add(nao);
            foreach (var a in acoes)
            {
                var b = Kit.Botao("BotaoDescartar", Kit.Meio(a), null, () => Sair(a)); b.MinWidth = 92; b.Height = 32; b.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
                pe.Children.Add(b);
            }
            var cartao = new Border
            {
                Width = 420, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16), RenderTransform = new TranslateTransform(),
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = titulo, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) },
                        new TextBlock { Text = texto, FontSize = 12.5, LineHeight = 18, TextWrapping = TextWrapping.Wrap }, pe,
                    },
                },
            };
            Cores.Pintar(cartao, Border.BackgroundProperty, Tokens.SuperficieSolida); Cores.Pintar(cartao, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            Children.Add(cartao);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            ((TranslateTransform)cartao.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            // o foco sai do que estava por baixo: digitar aqui não corrige o texto da página
            Loaded += (_, __) => Focus();
            KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Sair(null); } };
        }

        /// <summary>O nome do botão apertado; nulo: a pessoa desistiu.</summary>
        public Task<string> Resultado => _fim.Task;

        public void Sair(string r)
        {
            if (_saiu) return;
            _saiu = true; IsHitTestVisible = false;
            var some = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            some.Completed += (_, __) => (Parent as Panel)?.Children.Remove(this);
            BeginAnimation(OpacityProperty, some);
            _fim.TrySetResult(r);
        }
    }
}
