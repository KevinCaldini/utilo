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
    /// As gotas do ícone do Clima na Tela: paradas em repouso; ao entrar com o mouse (no ícone ou no que é clicável
    /// em volta dele: card, botão, linha), caem UMA vez, rápidas, cada uma um instante depois da outra, e voltam ao
    /// desenho parado (~430 ms no total, no ritmo dos gestos dos outros ícones). Ficar com o mouse parado em cima não
    /// repete; só uma entrada nova toca de novo. Fora do gesto, nenhuma animação roda.
    /// </summary>
    public static class NeveNoIcone
    {
        const double Queda = 2.6, Volta = -2.0;

        public static void Ligar(FrameworkElement icone, System.Collections.Generic.IList<UIElement> flocos)
        {
            var moves = new TranslateTransform[flocos.Count];
            for (int i = 0; i < flocos.Count; i++) { moves[i] = new TranslateTransform(); flocos[i].RenderTransform = moves[i]; }
            bool tocando = false;
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn }; ease.Freeze();
            var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut }; easeOut.Freeze();
            void Tocar()
            {
                if (tocando || !icone.IsVisible) return;
                tocando = true;
                int fim = 0;
                for (int i = 0; i < flocos.Count; i++)
                {
                    double d = i * 55; // uma gota depois da outra
                    // cai acelerando e some; reaparece um pouco acima e assenta no lugar
                    var y = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                    y.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
                    y.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(d))));
                    y.KeyFrames.Add(new EasingDoubleKeyFrame(Queda, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(d + 170)), ease));
                    y.KeyFrames.Add(new DiscreteDoubleKeyFrame(Volta, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(d + 175))));
                    y.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(d + 320)), easeOut));
                    var o = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                    o.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
                    o.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(d + 60))));
                    o.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(d + 170))));
                    o.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(d + 175))));
                    o.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(d + 320))));
                    y.Freeze(); o.Freeze();
                    moves[i].BeginAnimation(TranslateTransform.YProperty, y);
                    flocos[i].BeginAnimation(UIElement.OpacityProperty, o);
                    fim = (int)(d + 320);
                }
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(fim + 20) };
                t.Tick += (_, __) => { t.Stop(); tocando = false; };
                t.Start();
            }
            void Parar()
            {
                for (int i = 0; i < flocos.Count; i++) { moves[i].BeginAnimation(TranslateTransform.YProperty, null); flocos[i].BeginAnimation(UIElement.OpacityProperty, null); }
                tocando = false;
            }
            FrameworkElement host = null;
            void Entrou(object s, System.Windows.Input.MouseEventArgs e) => Tocar();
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
                if (host == alvo) return;
                if (host != null) host.MouseEnter -= Entrou;
                host = alvo;
                host.MouseEnter += Entrou;
            };
            icone.Unloaded += (_, __) => Parar();
            icone.IsVisibleChanged += (_, __) => { if (!icone.IsVisible) Parar(); };
        }
    }
}
