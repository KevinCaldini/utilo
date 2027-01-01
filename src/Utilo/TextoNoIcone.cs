using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo
{
    /// <summary>
    /// O ícone do Teletexto: o texto sobe pela linha de leitura uma linha por vez, sem parar, enquanto o ícone está à vista. A de cima some, outra entra por baixo, e a do
    /// meio é sempre a mais clara. Ícone escondido, fora da tela ou em janela minimizada: as animações são soltas e o desenho volta a ser o parado.
    /// </summary>
    static class TextoNoIcone
    {
        const int PrimeiraLinha = 2, Linhas = 3, Lugares = Linhas + 1;     // o lugar a mais é o de quem está entrando, apagado
        const double Entre = 3.15, Sobe = 460, Passo = 840;               // distância entre as linhas; milissegundos
        static readonly double[] Claro = { .55, 1, .55, 0 };

        public static void Ligar(FrameworkElement icone, Canvas desenho)
        {
            if (desenho.Children.Count != PrimeiraLinha + Linhas) return;
            desenho.Children.Add(new Path { Data = Geometry.Parse("M5.2,18.35 H12.8"), StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            var linhas = new (Path P, TranslateTransform M)[Lugares];
            for (int i = 0; i < Lugares; i++)
            {
                var p = (Path)desenho.Children[PrimeiraLinha + i]; var m = new TranslateTransform();
                p.Stroke = Brushes.White; p.Opacity = Claro[i]; p.RenderTransform = m; linhas[i] = (p, m);
            }
            bool anda = false; Window janela = null;

            void Acertar(object s, EventArgs e)
            {
                bool sim = icone.IsLoaded && icone.IsVisible && janela?.WindowState != WindowState.Minimized;
                if (sim == anda) return;
                anda = sim;
                for (int i = 0; i < Lugares; i++)
                {
                    linhas[i].M.BeginAnimation(TranslateTransform.YProperty, sim ? Volta(i, l => (l - i) * Entre) : null);
                    linhas[i].P.BeginAnimation(UIElement.OpacityProperty, sim ? Volta(i, l => l < 0 ? 0 : Claro[l]) : null);
                }
            }
            icone.Loaded += (s, e) => { if (janela != null) janela.StateChanged -= Acertar; janela = Window.GetWindow(icone); if (janela != null) janela.StateChanged += Acertar; Acertar(s, e); };
            icone.Unloaded += (s, e) => { if (janela != null) janela.StateChanged -= Acertar; janela = null; Acertar(s, e); };
            icone.IsVisibleChanged += (s, _) => Acertar(s, EventArgs.Empty);
        }

        /// <summary>Uma volta inteira da linha que começa neste lugar: a cada passo sobe um, e de cima de tudo passa, apagada, para baixo de tudo.</summary>
        static DoubleAnimationUsingKeyFrames Volta(int lugar, Func<int, double> valor)
        {
            var k = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromMilliseconds(Passo * Lugares) };
            for (int i = 0; i < Lugares; i++)
            {
                int l = (lugar - i + Lugares) % Lugares; double t = i * Passo;
                k.KeyFrames.Add(new DiscreteDoubleKeyFrame(valor(l), TimeSpan.FromMilliseconds(t)));
                k.KeyFrames.Add(new EasingDoubleKeyFrame(valor(l - 1), TimeSpan.FromMilliseconds(t + Sobe), new SineEase { EasingMode = EasingMode.EaseInOut }));
            }
            Timeline.SetDesiredFrameRate(k, 30);
            k.Freeze();
            return k;
        }
    }
}
