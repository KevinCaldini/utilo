using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// A esquerda da janela: as cenas, a prévia e a barra do tempo. No modo simples as cenas são uma barra curta em cima da prévia. No Modo avançado a prévia sobe para o
    /// alto e as cenas descem, num cartão que ocupa todo o resto da altura. Ligar e desligar anda de um arranjo ao outro.
    /// </summary>
    sealed class Palco : Panel
    {
        const double Barra = 48, Vao = Tokens.Respiro, MenorCartao = 150, Tempo = 320;

        /// <summary>De 0 (modo simples) a 1 (Modo avançado).</summary>
        static readonly DependencyProperty AvancoProperty = DependencyProperty.Register("Avanco", typeof(double), typeof(Palco), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange, (o, e) => ((Palco)o)._cenas.Misturar((double)e.NewValue)));

        readonly CartaoDasCenas _cenas; readonly Previa _previa; readonly FrameworkElement _barra; int _vez;

        /// <summary>As partes estão andando: não é hora de pedir ao motor uma prévia de outro tamanho.</summary>
        public bool Andando { get; private set; }
        /// <summary>Tudo parou no lugar novo.</summary>
        public event Action Chegou;

        public Palco(CartaoDasCenas cenas, Previa previa, FrameworkElement barra)
        {
            (_cenas, _previa, _barra) = (cenas, previa, barra); ClipToBounds = true;
            // o cartão das cenas passa por cima da prévia no caminho
            Children.Add(previa); Children.Add(barra); Children.Add(cenas); cenas.Misturar(0);
            previa.Formato += InvalidateMeasure;
        }

        public void Modo(bool avancado, bool desliza)
        {
            double ate = avancado ? 1 : 0; int vez = ++_vez;
            if (!desliza || !IsVisible) { Andando = false; BeginAnimation(AvancoProperty, null); SetValue(AvancoProperty, ate); return; }
            if (!Andando && (double)GetValue(AvancoProperty) == ate) return;
            Andando = true;
            var a = new DoubleAnimation(ate, TimeSpan.FromMilliseconds(Tempo)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
            a.Completed += (_, __) => { if (vez != _vez) return; Andando = false; BeginAnimation(AvancoProperty, null); SetValue(AvancoProperty, ate); Chegou?.Invoke(); };
            BeginAnimation(AvancoProperty, a);
        }

        /// <summary>Onde cada parte fica neste instante, e a altura do cartão das cenas quando ele chegar embaixo.</summary>
        (Rect Previa, Rect Barra, Rect Cenas, double Cheio) Lugares(Size s)
        {
            double w = s.Width, h = s.Height, t = (double)GetValue(AvancoProperty), pe = Barra + Vao;
            // em baixo sobra sempre lugar para as cenas: com uma imagem muito alta, é a prévia que diminui
            double alto = Math.Round(Math.Clamp(w / _previa.Proporcao, 80, Math.Max(80, h - pe - Vao - MenorCartao))), cheio = Math.Max(0, h - alto - pe - Vao);
            Rect Meio(Rect a, Rect b) => new(a.X, a.Y + (b.Y - a.Y) * t, a.Width, a.Height + (b.Height - a.Height) * t);
            return (Meio(new(0, pe, w, Math.Max(0, h - 2 * pe)), new(0, 0, w, alto)), Meio(new(0, Math.Max(0, h - Barra), w, Barra), new(0, alto + Vao, w, Barra)), Meio(new(0, 0, w, Barra), new(0, alto + Vao + pe, w, cheio)), cheio);
        }

        protected override Size MeasureOverride(Size s)
        {
            if (double.IsInfinity(s.Width) || double.IsInfinity(s.Height)) return default;
            var l = Lugares(s); _cenas.Cheio = l.Cheio;
            _previa.Measure(l.Previa.Size); _barra.Measure(l.Barra.Size); _cenas.Measure(l.Cenas.Size);
            return default;
        }

        protected override Size ArrangeOverride(Size s)
        {
            var l = Lugares(s); _previa.Arrange(l.Previa); _barra.Arrange(l.Barra); _cenas.Arrange(l.Cenas);
            return s;
        }
    }
}
