using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>Uma pergunta dentro da própria janela: a tela escurece e um cartão sobe no meio. Sem sombra, como tudo no Utilo.</summary>
    class InnerDialog : Grid
    {
        readonly TaskCompletionSource<string> _fim = new();
        readonly Border _cartao;
        protected readonly StackPanel Corpo = new(); protected readonly StackPanel Pe = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        readonly TextBlock _erro;
        bool _saiu; Button _padrao;

        public InnerDialog(string titulo, double largura)
        {
            Children.Add(new Border { Background = Tokens.Pincel(Color.FromArgb(0x80, 0, 0, 0)), CornerRadius = UtiloFotosView.CantosDeBaixo });
            _erro = Kit.Estilo(new TextBlock { Tag = "atencao", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed }, "Aviso");
            var t = new TextBlock { Text = titulo, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
            _cartao = new Border { Width = largura, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16), Child = new StackPanel { Children = { t, Corpo, _erro, Pe } }, RenderTransform = new TranslateTransform() };
            Cores.Pintar(_cartao, Border.BackgroundProperty, Tokens.SuperficieSolida); Cores.Pintar(_cartao, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            Children.Add(_cartao);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            ((TranslateTransform)_cartao.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            KeyDown += (_, e) => { if (e.Key == Key.Enter && !(e.OriginalSource is TextBox { AcceptsReturn: true })) { e.Handled = true; Entrar(); } };
        }

        /// <summary>O nome do botão apertado; nulo: Esc ou Cancelar.</summary>
        public Task<string> Resultado => _fim.Task;
        protected virtual void Entrar() { if (_padrao != null) { _padrao.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); return; } if (Pe.Children.OfType<Button>().LastOrDefault() is { IsEnabled: true } b) b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
        protected void Erro(string t) { _erro.Text = t ?? ""; _erro.Visibility = Peca.Se(t != null); }

        protected Button Botao(string nome, bool principal, Action clique)
        {
            var b = Peca.Botao(principal ? "BotaoPrincipal" : "BotaoLargo", nome, null, clique); b.MinWidth = 92; if (Pe.Children.Count > 0) b.Margin = new Thickness(8, 0, 0, 0);
            Pe.Children.Add(b); return b;
        }
        protected static TextBlock Rotulo(string t) { var x = Peca.Titulo(t); x.Margin = new Thickness(0, 12, 0, 6); return x; }

        public void Sair(string r)
        {
            if (_saiu) return;
            _saiu = true; IsHitTestVisible = false; Suspensa.Fechar();
            var some = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            some.Completed += (_, __) => (Parent as Panel)?.Children.Remove(this);
            BeginAnimation(OpacityProperty, some);
            _fim.TrySetResult(r);
        }

        /// <summary>Uma pergunta simples; o último botão é o principal.</summary>
        public static InnerDialog Pergunta(string titulo, string texto, params string[] botoes)
        {
            var d = new InnerDialog(titulo, 420); d.Corpo.Children.Add(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, LineHeight = 18 });
            for (int i = 0; i < botoes.Length; i++) { var n = botoes[i]; d.Botao(n, i == botoes.Length - 1, () => d.Sair(n == "Cancelar" ? null : n)); }
            return d;
        }

        /// <summary>Uma pergunta em que o sim perde trabalho: o foco começa no Cancelar, e o Enter é dele. Tab passa de um botão ao outro.</summary>
        public static InnerDialog Cuidado(string titulo, string texto, string acao)
        {
            var d = new InnerDialog(titulo, 400); d.Corpo.Children.Add(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, LineHeight = 18 });
            var nao = d._padrao = d.Botao("Cancelar", false, () => d.Sair(null)); var sim = Kit.Botao("BotaoDescartar", Kit.Meio(acao), null, () => d.Sair(acao)); sim.MinWidth = 92; sim.Height = 32; sim.Margin = new Thickness(8, 0, 0, 0); d.Pe.Children.Add(sim);
            foreach (var b in new[] { nao, sim }) { b.Focusable = true; b.SetResourceReference(FocusVisualStyleProperty, "FocoDoBotao"); b.GotKeyboardFocus += (_, __) => d._padrao = b; }
            KeyboardNavigation.SetTabNavigation(d, KeyboardNavigationMode.Cycle); KeyboardNavigation.SetDirectionalNavigation(d, KeyboardNavigationMode.Cycle);
            d.Loaded += (_, __) => nao.Focus();
            return d;
        }
    }
}
