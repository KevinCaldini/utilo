using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo
{
    /// <summary>
    /// O ícone do Utilo Gamepad com o mouse em cima: o controle vira de um lado para o outro, como na mão de quem joga, o direcional inclina junto e os quatro botões são
    /// apertados um depois do outro, cada um acendendo na cor dele. Ao sair, tudo volta ao desenho parado a partir de onde estava, e as animações são soltas.
    /// </summary>
    sealed class ControleNoIcone
    {
        const int Direcional = 1, Primeiro = 2, Botoes = 4; const double Volta = 1600;
        static readonly Duration Sai = TimeSpan.FromMilliseconds(240);
        // de cima, de baixo, da esquerda e da direita: o centro, a vez de cada um (o da direita, o de cima, o da esquerda, o de baixo) e a cor acesa
        static readonly (Point C, int Vez, Color Cor)[] Cada =
        {
            (new(13.8, 7.1), 1, Color.FromRgb(0xFF, 0xD2, 0x3F)), (new(13.8, 10.7), 3, Color.FromRgb(0x7B, 0xF0, 0x8A)),
            (new(12, 8.9), 2, Color.FromRgb(0x6C, 0xC8, 0xFF)), (new(15.6, 8.9), 0, Color.FromRgb(0xFF, 0x7A, 0x7A)),
        };

        readonly FrameworkElement _icone; readonly RotateTransform _vira = new(0, 10, 10); readonly TranslateTransform _sobe = new(), _cruz = new();
        readonly ScaleTransform[] _botoes = new ScaleTransform[Botoes]; readonly Ellipse[] _luzes = new Ellipse[Botoes];
        bool _dentro, _anda; int _vez;

        ControleNoIcone(FrameworkElement icone, Canvas desenho)
        {
            _icone = icone; desenho.RenderTransformOrigin = new Point(0, 0); desenho.RenderTransform = new TransformGroup { Children = { _vira, _sobe } };
            desenho.Children[Direcional].RenderTransform = _cruz;
            for (int i = 0; i < Botoes; i++)
            {
                var (c, _, cor) = Cada[i];
                desenho.Children[Primeiro + i].RenderTransform = _botoes[i] = new ScaleTransform(1, 1, c.X, c.Y);
                // a cor acesa por cima do botão, com um clarão em volta desenhado em degradê
                Color Com(byte a) => Color.FromArgb(a, cor.R, cor.G, cor.B);
                var luz = new RadialGradientBrush { GradientStops = { new(Com(0xFF), 0), new(Com(0xFF), 0.44), new(Com(0x70), 0.5), new(Com(0), 1) } }; luz.Freeze();
                _luzes[i] = new Ellipse { Width = 4.2, Height = 4.2, Fill = luz, Opacity = 0, IsHitTestVisible = false }; Canvas.SetLeft(_luzes[i], c.X - 2.1); Canvas.SetTop(_luzes[i], c.Y - 2.1);
            }
            foreach (var l in _luzes) desenho.Children.Add(l);
            icone.Unloaded += (_, __) => Parar();
            icone.IsVisibleChanged += (_, __) => { if (!icone.IsVisible) Parar(); };
        }

        /// <summary>Devolve quem avisa que o mouse entrou ou saiu; nulo se o desenho do catálogo não for o do controle.</summary>
        public static Action<bool> Ligar(FrameworkElement icone, Canvas desenho) => desenho.Children.Count == Primeiro + Botoes ? new ControleNoIcone(icone, desenho).Mouse : null;

        void Mouse(bool dentro)
        {
            if (_dentro == dentro || dentro && !_icone.IsVisible) return;
            _dentro = dentro; _vez++;
            if (dentro)
            {
                _anda = true;
                _vira.BeginAnimation(RotateTransform.AngleProperty, Quadros((0, 0), (400, -9), (1200, 9), (Volta, 0)));
                _sobe.BeginAnimation(TranslateTransform.YProperty, Quadros((0, 0), (400, -0.6), (800, 0), (1200, -0.6), (Volta, 0)));
                _cruz.BeginAnimation(TranslateTransform.XProperty, Quadros((0, 0), (400, -0.55), (1200, 0.55), (Volta, 0)));
                for (int i = 0; i < Botoes; i++)
                {
                    double t = 120 + Cada[i].Vez * 360;
                    var aperta = Quadros((0, 1), (t, 1), (t + 80, 0.72), (t + 240, 1.1), (t + 340, 1), (Volta, 1));
                    _botoes[i].BeginAnimation(ScaleTransform.ScaleXProperty, aperta); _botoes[i].BeginAnimation(ScaleTransform.ScaleYProperty, aperta);
                    _luzes[i].BeginAnimation(UIElement.OpacityProperty, Quadros((0, 0), (t, 0), (t + 80, 1), (t + 200, 1), (t + 390, 0), (Volta, 0)));
                }
                return;
            }
            int vez = _vez;
            _sobe.BeginAnimation(TranslateTransform.YProperty, Ate(0)); _cruz.BeginAnimation(TranslateTransform.XProperty, Ate(0));
            foreach (var b in _botoes) { b.BeginAnimation(ScaleTransform.ScaleXProperty, Ate(1)); b.BeginAnimation(ScaleTransform.ScaleYProperty, Ate(1)); }
            foreach (var l in _luzes) l.BeginAnimation(UIElement.OpacityProperty, Ate(0));
            var volta = Ate(0); volta.Completed += (_, __) => { if (vez == _vez) Parar(); }; _vira.BeginAnimation(RotateTransform.AngleProperty, volta);
        }

        static DoubleAnimation Ate(double v) => new(v, Sai) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };

        static DoubleAnimationUsingKeyFrames Quadros(params (double T, double V)[] k)
        {
            var a = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromMilliseconds(Volta) };
            foreach (var (t, v) in k) a.KeyFrames.Add(new EasingDoubleKeyFrame(v, TimeSpan.FromMilliseconds(t), new SineEase { EasingMode = EasingMode.EaseInOut }));
            return a;
        }

        void Parar()
        {
            if (!_anda) return;
            _anda = _dentro = false; _vez++;
            _vira.BeginAnimation(RotateTransform.AngleProperty, null); _sobe.BeginAnimation(TranslateTransform.YProperty, null); _cruz.BeginAnimation(TranslateTransform.XProperty, null);
            foreach (var b in _botoes) { b.BeginAnimation(ScaleTransform.ScaleXProperty, null); b.BeginAnimation(ScaleTransform.ScaleYProperty, null); }
            foreach (var l in _luzes) l.BeginAnimation(UIElement.OpacityProperty, null);
        }
    }
}
