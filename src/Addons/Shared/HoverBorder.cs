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

    /// <summary>
    /// Os pontinhos de neve do ícone do Clima na Tela: parados em repouso; caem devagar em loop (cada um no seu tempo,
    /// sumindo e voltando) só enquanto o mouse está em cima do ícone ou do que é clicável em volta dele (card, botão,
    /// linha). Ao sair, voltam suave para o desenho parado. Sem mouse em cima, nenhuma animação roda.
    /// </summary>
    public static class NeveNoIcone
    {
        public static void Ligar(FrameworkElement icone, System.Collections.Generic.IList<UIElement> flocos)
        {
            var moves = new TranslateTransform[flocos.Count];
            for (int i = 0; i < flocos.Count; i++) { moves[i] = new TranslateTransform(); flocos[i].RenderTransform = moves[i]; }
            bool on = false;
            void Liga(bool v, bool suave)
            {
                if (v == on) return;
                on = v;
                for (int i = 0; i < flocos.Count; i++)
                {
                    if (!v)
                    {
                        if (!suave) { moves[i].BeginAnimation(TranslateTransform.YProperty, null); flocos[i].BeginAnimation(UIElement.OpacityProperty, null); continue; }
                        // assenta: do ponto em que está até o desenho parado
                        var dur0 = new Duration(TimeSpan.FromMilliseconds(220));
                        var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; ease.Freeze();
                        var y0 = new DoubleAnimation(0, dur0) { EasingFunction = ease, FillBehavior = FillBehavior.Stop }; y0.Freeze();
                        var o0 = new DoubleAnimation(1, dur0) { EasingFunction = ease, FillBehavior = FillBehavior.Stop }; o0.Freeze();
                        moves[i].BeginAnimation(TranslateTransform.YProperty, y0);
                        flocos[i].BeginAnimation(UIElement.OpacityProperty, o0);
                        continue;
                    }
                    var dur = TimeSpan.FromMilliseconds(1700);
                    var begin = TimeSpan.FromMilliseconds(i * 200); // cada um sai no seu tempo
                    var y = new DoubleAnimationUsingKeyFrames { Duration = dur, RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin };
                    y.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                    y.KeyFrames.Add(new LinearDoubleKeyFrame(2.2, KeyTime.FromPercent(0.55)));
                    y.KeyFrames.Add(new DiscreteDoubleKeyFrame(-1.6, KeyTime.FromPercent(0.56)));
                    y.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                    var o = new DoubleAnimationUsingKeyFrames { Duration = dur, RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin };
                    o.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0)));
                    o.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.3)));
                    o.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0.55)));
                    o.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0.56)));
                    o.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(1)));
                    y.Freeze(); o.Freeze();
                    moves[i].BeginAnimation(TranslateTransform.YProperty, y);
                    flocos[i].BeginAnimation(UIElement.OpacityProperty, o);
                }
            }
            FrameworkElement host = null;
            void Entrou(object s, System.Windows.Input.MouseEventArgs e) => Liga(true, true);
            void Saiu(object s, System.Windows.Input.MouseEventArgs e) => Liga(false, true);
            icone.Loaded += (_, __) =>
            {
                // o mesmo alvo do gesto dos outros ícones: o que é clicável em volta (card, botão, linha) ou o próprio ícone
                FrameworkElement alvo = icone;
                DependencyObject d = icone;
                for (int i = 0; i < 8 && d != null; i++)
                {
                    d = VisualTreeHelper.GetParent(d);
                    if (d is System.Windows.Controls.Primitives.ButtonBase || d is ListBoxItem || (d is FrameworkElement fe && fe.Cursor == System.Windows.Input.Cursors.Hand))
                    { alvo = (FrameworkElement)d; break; }
                }
                if (host != alvo)
                {
                    if (host != null) { host.MouseEnter -= Entrou; host.MouseLeave -= Saiu; }
                    host = alvo;
                    host.MouseEnter += Entrou; host.MouseLeave += Saiu;
                }
                if (host.IsMouseOver) Liga(true, false);
            };
            icone.Unloaded += (_, __) => Liga(false, false);
            icone.IsVisibleChanged += (_, __) => { if (!icone.IsVisible) Liga(false, false); };
        }
    }
}
