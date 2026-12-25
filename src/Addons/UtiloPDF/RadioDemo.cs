using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// O (i) do Botão de opção: com o mouse em cima, um desenho mostra dois botões do mesmo grupo e um clique passando a marca de um para o outro.
    /// São vetores animados pelo WPF: a volta de 3,6 s só roda com o cartão aberto, e fechado não existe relógio nenhum.
    /// </summary>
    sealed class RadioDemo
    {
        const double Volta = 3600, Y = 58, XA = 40, XB = 150;
        static readonly Color Papel = Colors.White, Tinta = Color.FromRgb(0x1A, 0x1A, 0x1A), Azul = Color.FromRgb(0x17, 0x69, 0xC4);

        readonly Popup _p; readonly ScaleTransform _a = new(1, 1), _b = new(0, 0), _dedo = new(1, 1), _onda = new(0, 0); readonly TranslateTransform _mouse = new(); readonly Ellipse _aro;

        public Button Botao { get; }
        /// <summary>Vai na mesma árvore do botão, para herdar o tema.</summary>
        public Popup Cartao => _p;

        public RadioDemo()
        {
            Botao = Kit.Botao("BotaoIcone", Kit.Glifo("\uE946", 14), null, () => { }); Botao.Width = Botao.Height = 28;
            var c = new Canvas { Width = 252, Height = 116, ClipToBounds = true };
            void Por(UIElement el, double x, double y) { Canvas.SetLeft(el, x); Canvas.SetTop(el, y); c.Children.Add(el); }
            Por(new TextBlock { Text = "Grupo 1", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Tokens.Pincel(Color.FromRgb(0x5F, 0x66, 0x6E)) }, 24, 14);
            foreach (var (x, nome, marca) in new[] { (XA, "Sim", _a), (XB, "Não", _b) })
            {
                Por(new Ellipse { Width = 32, Height = 32, Stroke = Tokens.Pincel(Color.FromRgb(0x4B, 0x53, 0x5C)), StrokeThickness = 1.6, Fill = Brushes.White }, x - 16, Y - 16);
                Por(new Ellipse { Width = 16, Height = 16, Fill = Tokens.Pincel(Azul), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = marca }, x - 8, Y - 8);
                Por(new TextBlock { Text = nome, FontSize = 18, Foreground = Tokens.Pincel(Tinta) }, x + 24, Y - 13);
            }
            _aro = new Ellipse { Width = 48, Height = 48, Fill = Tokens.Pincel(Color.FromArgb(0x38, Azul.R, Azul.G, Azul.B)), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new TransformGroup { Children = { _onda, _mouse } } }; Por(_aro, -24, -24);
            Por(new Path { Data = Geometry.Parse("M0,0 L0,19 L4.6,14.8 L7.6,21.6 L10.6,20.3 L7.7,13.6 L13.8,13.6 Z"), Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1.1, StrokeLineJoin = PenLineJoin.Round, RenderTransform = new TransformGroup { Children = { _dedo, _mouse } } }, 0, 0);
            var papel = new Border { CornerRadius = new CornerRadius(8), Background = Tokens.Pincel(Papel), Child = c };
            var frase = new TextBlock { Text = "No mesmo grupo, marcar um desmarca o outro. Para perguntas separadas, use grupos com nomes diferentes.", FontSize = 12, TextWrapping = TextWrapping.Wrap, Width = 252, Margin = new Thickness(0, Tokens.Respiro, 0, 0) };
            var caixa = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(Tokens.Respiro), Child = new StackPanel { Children = { papel, frase } }, UseLayoutRounding = true, IsHitTestVisible = false };
            Cores.Vestir(caixa); Cores.Pintar(caixa, Border.BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C)); Cores.Pintar(caixa, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            System.Windows.Documents.TextElement.SetFontFamily(caixa, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            _p = SemSombra.Vestir(new Popup { PlacementTarget = Botao, Placement = PlacementMode.Bottom, HorizontalOffset = 28 - 270, VerticalOffset = 4, AllowsTransparency = true, StaysOpen = true, PopupAnimation = PopupAnimation.Fade, Child = caixa });
            _p.Opened += (_, __) => Tocar(); _p.Closed += (_, __) => Parar();
            Botao.MouseEnter += (_, __) => _p.IsOpen = true; Botao.MouseLeave += (_, __) => _p.IsOpen = false; Botao.Unloaded += (_, __) => _p.IsOpen = false; Botao.IsVisibleChanged += (_, __) => { if (!Botao.IsVisible) _p.IsOpen = false; };
        }

        /// <summary>Um relógio só para todas as peças: elas nunca saem do passo.</summary>
        static AnimationTimeline Quadros(params (double T, double V)[] q)
        {
            var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(Volta), RepeatBehavior = RepeatBehavior.Forever }; var suave = new CubicEase { EasingMode = EasingMode.EaseInOut };
            foreach (var (t, v) in q) a.KeyFrames.Add(new EasingDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(t)), suave));
            Timeline.SetDesiredFrameRate(a, 60); a.Freeze(); return a;
        }

        void Tocar()
        {
            // 0,9 s: chega no Não e clica; 2,7 s: volta ao Sim e clica
            _mouse.BeginAnimation(TranslateTransform.XProperty, Quadros((0, XA + 6), (200, XA + 6), (800, XB + 4), (2000, XB + 4), (2600, XA + 6), (Volta, XA + 6)));
            _mouse.BeginAnimation(TranslateTransform.YProperty, Quadros((0, Y + 6), (200, Y + 6), (500, Y + 16), (800, Y + 4), (2000, Y + 4), (2300, Y + 16), (2600, Y + 6), (Volta, Y + 6)));
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            {
                _dedo.BeginAnimation(p, Quadros((0, 1), (840, 1), (920, 0.82), (1040, 1), (2640, 1), (2720, 0.82), (2840, 1), (Volta, 1)));
                _onda.BeginAnimation(p, Quadros((0, 0), (900, 0), (1200, 1), (1201, 0), (2700, 0), (3000, 1), (3001, 0), (Volta, 0)));
                _a.BeginAnimation(p, Quadros((0, 1), (920, 1), (1080, 0), (2720, 0), (2880, 1), (Volta, 1)));
                _b.BeginAnimation(p, Quadros((0, 0), (920, 0), (1080, 1), (2720, 1), (2880, 0), (Volta, 0)));
            }
        }
        void Parar()
        {
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) foreach (var s in new[] { _dedo, _onda, _a, _b }) s.BeginAnimation(p, null);
            _mouse.BeginAnimation(TranslateTransform.XProperty, null); _mouse.BeginAnimation(TranslateTransform.YProperty, null);
        }
    }
}
