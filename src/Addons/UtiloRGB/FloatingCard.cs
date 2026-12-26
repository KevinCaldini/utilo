using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// Um cartão no meio da janela, com a tela escurecida atrás. Sem sombra: quem o separa do fundo é o escuro e a borda de 1 px. Fecha com Esc,
    /// com o clique fora e pelos botões dele.
    /// </summary>
    class FloatingCard : Grid
    {
        readonly Border _cartao;
        bool _saiu;

        /// <summary>Saiu, por qualquer caminho. Uma vez só.</summary>
        public event Action Fechou;

        protected FloatingCard(double largura)
        {
            Focusable = true; FocusVisualStyle = null;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
            var veu = new Border { Background = Tokens.Pincel(Color.FromArgb(0x80, 0, 0, 0)), CornerRadius = new CornerRadius(0, 0, Tokens.Raio.BottomLeft, Tokens.Raio.BottomRight) };
            veu.MouseLeftButtonDown += (_, e) => { e.Handled = true; Sair(); };
            _cartao = new Border { Width = largura, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Padding = new Thickness(16), RenderTransform = new TranslateTransform() };
            Cores.Pintar(_cartao, Border.BackgroundProperty, Tokens.SuperficieSolida); Cores.Pintar(_cartao, Border.BorderBrushProperty, Bordas.Janela);
            Children.Add(veu); Children.Add(_cartao);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            ((TranslateTransform)_cartao.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            // o foco sai do que ficou por baixo
            Loaded += (_, __) => { if (!IsKeyboardFocusWithin) Focus(); };
        }

        protected UIElement Conteudo { set => _cartao.Child = value; }

        public void Sair()
        {
            if (_saiu) return;
            _saiu = true; IsHitTestVisible = false;
            Saindo();
            var some = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            some.Completed += (_, __) => (Parent as Panel)?.Children.Remove(this);
            BeginAnimation(OpacityProperty, some);
            Fechou?.Invoke();
        }

        /// <summary>Hora de parar o que se mexe: a janela pode sumir antes de a animação de saída terminar.</summary>
        protected virtual void Saindo() { }
    }
}
