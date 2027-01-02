using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo
{
    /// <summary>
    /// O ícone do Utilo Record com o mouse em cima: a lente cresce um pouco, como quem acha o foco, e o ponto vermelho pulsa devagar com um brilho em volta, como numa câmera
    /// gravando. Ao sair, tudo volta ao desenho parado a partir de onde estava, sem salto. Parado não existe nenhuma animação: elas são tiradas das peças no fim da volta.
    /// </summary>
    sealed class PontoNoIcone
    {
        const int Tela = 1, Lente = 3, Ponto = 4; const double X = 10, Y = 8.8;
        static readonly Duration Entra = TimeSpan.FromMilliseconds(220), Pulso = TimeSpan.FromMilliseconds(620), Sai = TimeSpan.FromMilliseconds(260);

        readonly ScaleTransform _tela = new(1, 1, X, Y), _lente = new(1, 1, X, Y), _ponto = new(1, 1, X, Y), _halo = new(0.6, 0.6, X, Y);
        readonly Ellipse _brilho; readonly FrameworkElement _icone; bool _dentro, _anda; int _vez;

        PontoNoIcone(FrameworkElement icone, Canvas desenho)
        {
            _icone = icone; var cor = ((SolidColorBrush)((Path)desenho.Children[Ponto]).Fill).Color; Color Com(byte a) => Color.FromArgb(a, cor.R, cor.G, cor.B);
            desenho.Children[Tela].RenderTransform = _tela; desenho.Children[Lente].RenderTransform = _lente; desenho.Children[Ponto].RenderTransform = _ponto;
            // luz desenhada, e não um efeito: é só um degradê, igual nos dois temas e sem sombra
            var luz = new RadialGradientBrush { GradientStops = { new(Com(0xE0), 0), new(Com(0x80), 0.45), new(Com(0), 1) } }; luz.Freeze();
            _brilho = new Ellipse { Width = 9.6, Height = 9.6, Fill = luz, Opacity = 0, IsHitTestVisible = false, RenderTransform = _halo }; Canvas.SetLeft(_brilho, X - 4.8); Canvas.SetTop(_brilho, Y - 4.8);
            _halo.CenterX = _halo.CenterY = 4.8; desenho.Children.Insert(Ponto, _brilho);
            // tirado da tela com o mouse em cima (o menu fechou no clique): volta parado
            icone.Unloaded += (_, __) => Parar();
            icone.IsVisibleChanged += (_, __) => { if (!icone.IsVisible) Parar(); };
        }

        /// <summary>Devolve quem avisa que o mouse entrou ou saiu; nulo se o desenho do catálogo não for o da câmera.</summary>
        public static Action<bool> Ligar(FrameworkElement icone, Canvas desenho) =>
            desenho.Children.Count == Ponto + 1 && desenho.Children[Ponto] is Path { Fill: SolidColorBrush } ? new PontoNoIcone(icone, desenho).Mouse : null;

        void Mouse(bool dentro)
        {
            if (_dentro == dentro || dentro && !_icone.IsVisible) return;
            _dentro = dentro; _vez++;
            if (dentro)
            {
                _anda = true;
                Ir(_tela, 0.95, Entra); Ir(_lente, 1.16, Entra);
                Pulsar(_ponto, 1.3); Pulsar(_halo, 1.12); _brilho.BeginAnimation(UIElement.OpacityProperty, Onda(1));
                return;
            }
            int vez = _vez; Ir(_tela, 1, Sai); Ir(_lente, 1, Sai); Ir(_ponto, 1, Sai); Ir(_halo, 0.6, Sai);
            var apaga = Ate(0, Sai); apaga.Completed += (_, __) => { if (vez == _vez) Parar(); }; _brilho.BeginAnimation(UIElement.OpacityProperty, apaga);
        }

        static DoubleAnimation Ate(double v, Duration d) => new(v, d) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        static DoubleAnimation Onda(double v) => new(v, Pulso) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        static void Ir(ScaleTransform s, double v, Duration d) { s.BeginAnimation(ScaleTransform.ScaleXProperty, Ate(v, d)); s.BeginAnimation(ScaleTransform.ScaleYProperty, Ate(v, d)); }
        static void Pulsar(ScaleTransform s, double v) { s.BeginAnimation(ScaleTransform.ScaleXProperty, Onda(v)); s.BeginAnimation(ScaleTransform.ScaleYProperty, Onda(v)); }

        void Parar()
        {
            if (!_anda) return;
            _anda = _dentro = false; _vez++;
            foreach (var s in new[] { _tela, _lente, _ponto, _halo }) { s.BeginAnimation(ScaleTransform.ScaleXProperty, null); s.BeginAnimation(ScaleTransform.ScaleYProperty, null); }
            _brilho.BeginAnimation(UIElement.OpacityProperty, null);
        }
    }
}
