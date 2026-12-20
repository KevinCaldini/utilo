using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons
{
    /// <summary>
    /// Borda cujo fundo muda sempre em transição suave (~150 ms, desacelerando), entrando e saindo do hover, do
    /// pressionado ou do selecionado. Os gatilhos do modelo continuam trocando o Background como sempre; a borda
    /// troca essa cor por um pincel próprio que anima da cor atual até a nova. Um pincel só por borda, reaproveitado
    /// (nada é criado a cada passagem do mouse além da animação).
    /// </summary>
    public class HoverBorder : Border
    {
        SolidColorBrush _brush;
        bool _guard;

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != BackgroundProperty || _guard) return;
            if (e.NewValue is not SolidColorBrush sb || ReferenceEquals(sb, _brush)) return;
            _brush = Hover.Animar(_brush, sb.Color, IsLoaded);
            _guard = true;
            try { SetCurrentValue(BackgroundProperty, _brush); }
            finally { _guard = false; }
        }
    }

    /// <summary>Transição suave de cor de fundo para quem troca o Background no código (MouseEnter/MouseLeave).</summary>
    public static class Hover
    {
        public static readonly Duration Duracao = new(TimeSpan.FromMilliseconds(150));
        static readonly IEasingFunction Ease = Congelar(new CubicEase { EasingMode = EasingMode.EaseOut });
        static readonly DependencyProperty PincelProperty =
            DependencyProperty.RegisterAttached("Pincel", typeof(SolidColorBrush), typeof(Hover), new PropertyMetadata(null));

        static IEasingFunction Congelar(CubicEase e) { e.Freeze(); return e; }

        /// <summary>Anima o pincel (criado na primeira vez) da cor que mostra agora até "para".</summary>
        internal static SolidColorBrush Animar(SolidColorBrush b, Color para, bool animar)
        {
            if (b == null) return new SolidColorBrush(para);
            var atual = b.Color; // valor animado neste instante
            b.BeginAnimation(SolidColorBrush.ColorProperty, null);
            b.Color = atual;
            if (!animar || atual == para) { b.Color = para; return b; }
            b.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(atual, para, Duracao) { EasingFunction = Ease });
            return b;
        }

        /// <summary>Troca o fundo de um elemento (Border, Panel ou Control) com a transição suave.</summary>
        public static void Fundo(FrameworkElement el, Brush alvo)
        {
            DependencyProperty p = el switch
            {
                Border => Border.BackgroundProperty,
                Panel => Panel.BackgroundProperty,
                Control => Control.BackgroundProperty,
                _ => null,
            };
            if (p == null) return;
            if (alvo is not SolidColorBrush to) { el.SetValue(p, alvo); return; }
            var b = (SolidColorBrush)el.GetValue(PincelProperty);
            if (b == null || !ReferenceEquals(el.GetValue(p), b))
            {
                var cur = el.GetValue(p) as SolidColorBrush;
                b = new SolidColorBrush(cur?.Color ?? Color.FromArgb(0, to.Color.R, to.Color.G, to.Color.B));
                el.SetValue(PincelProperty, b);
                el.SetValue(p, b);
            }
            Animar(b, to.Color, el.IsLoaded);
        }
    }
}
