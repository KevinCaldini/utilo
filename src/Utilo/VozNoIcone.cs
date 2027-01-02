using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo
{
    /// <summary>
    /// O ícone do Ditado com o mouse em cima: as quatro barras da voz sobem e descem como numa fala, cada uma no seu compasso, uma luz respira no meio do balão e ele cresce
    /// um pouco. Ao sair, tudo volta ao desenho parado a partir de onde estava, e as animações são soltas.
    /// </summary>
    sealed class VozNoIcone
    {
        const int Barras = 4; const double Meio = 8.3;
        static readonly Duration Sai = TimeSpan.FromMilliseconds(240);
        // altura de cada barra (1 é a do desenho) a cada 130 ms: a fala sobe, quebra e sobe de novo
        static readonly double[][] Fala =
        {
            new[] { 1, 1.9, 1.1, 2.6, 1.5, 0.9, 2.1, 1.3, 1 },
            new[] { 1, 0.6, 1.35, 0.8, 1.45, 1.1, 0.55, 1.3, 1 },
            new[] { 1, 1.7, 0.9, 1.5, 2.1, 0.8, 1.9, 1.2, 1 },
            new[] { 1, 1.2, 2.4, 1.3, 0.8, 2.3, 1.4, 1.9, 1 },
        };

        readonly FrameworkElement _icone; readonly Path _balao, _luz; readonly ScaleTransform _cresce = new(1, 1, 10, 9), _halo = new(0.7, 0.7, 10, Meio);
        readonly ScaleTransform[] _barras = new ScaleTransform[Barras];
        bool _dentro, _anda; int _vez;

        VozNoIcone(FrameworkElement icone, Canvas desenho)
        {
            _icone = icone; _balao = (Path)desenho.Children[0]; _balao.RenderTransform = _cresce;
            for (int i = 0; i < Barras; i++) desenho.Children[1 + i].RenderTransform = _barras[i] = new ScaleTransform(1, 1, 0, Meio);
            // luz desenhada dentro do balão, e não um efeito: sem sombra e sem passar da borda
            var luz = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new Point(10, Meio), GradientOrigin = new Point(10, Meio), RadiusX = 8, RadiusY = 6.5, Transform = _halo, GradientStops = { new(Color.FromArgb(0xA8, 190, 228, 255), 0), new(Color.FromArgb(0x50, 160, 212, 255), 0.55), new(Color.FromArgb(0, 160, 212, 255), 1) } };
            _luz = new Path { Data = _balao.Data, Fill = luz, Opacity = 0, IsHitTestVisible = false, RenderTransform = _cresce }; desenho.Children.Insert(1, _luz);
            icone.Unloaded += (_, __) => Parar();
            icone.IsVisibleChanged += (_, __) => { if (!icone.IsVisible) Parar(); };
        }

        /// <summary>Devolve quem avisa que o mouse entrou ou saiu; nulo se o desenho do catálogo não for o do balão com quatro barras.</summary>
        public static Action<bool> Ligar(FrameworkElement icone, Canvas desenho) => desenho.Children.Count == 1 + Barras ? new VozNoIcone(icone, desenho).Mouse : null;

        void Mouse(bool dentro)
        {
            if (_dentro == dentro || dentro && !_icone.IsVisible) return;
            _dentro = dentro; _vez++;
            if (dentro)
            {
                _anda = true;
                Ir(_cresce, 1.05);
                for (int i = 0; i < Barras; i++)
                {
                    var k = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
                    for (int q = 0; q < Fala[i].Length; q++) k.KeyFrames.Add(new EasingDoubleKeyFrame(Fala[i][q], TimeSpan.FromMilliseconds(q * 130), new SineEase { EasingMode = EasingMode.EaseInOut }));
                    _barras[i].BeginAnimation(ScaleTransform.ScaleYProperty, k);
                }
                var respira = new DoubleAnimation(0.7, 1.15, TimeSpan.FromMilliseconds(520)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                _halo.BeginAnimation(ScaleTransform.ScaleXProperty, respira); _halo.BeginAnimation(ScaleTransform.ScaleYProperty, respira);
                _luz.BeginAnimation(UIElement.OpacityProperty, Ate(1));
                return;
            }
            int vez = _vez; Ir(_cresce, 1); foreach (var b in _barras) b.BeginAnimation(ScaleTransform.ScaleYProperty, Ate(1));
            var apaga = Ate(0); apaga.Completed += (_, __) => { if (vez == _vez) Parar(); }; _luz.BeginAnimation(UIElement.OpacityProperty, apaga);
        }

        static DoubleAnimation Ate(double v) => new(v, Sai) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        static void Ir(ScaleTransform s, double v) { s.BeginAnimation(ScaleTransform.ScaleXProperty, Ate(v)); s.BeginAnimation(ScaleTransform.ScaleYProperty, Ate(v)); }

        void Parar()
        {
            if (!_anda) return;
            _anda = _dentro = false; _vez++;
            foreach (var s in new[] { _cresce, _halo, _barras[0], _barras[1], _barras[2], _barras[3] }) { s.BeginAnimation(ScaleTransform.ScaleXProperty, null); s.BeginAnimation(ScaleTransform.ScaleYProperty, null); }
            _luz.BeginAnimation(UIElement.OpacityProperty, null);
        }
    }
}
