using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo
{
    /// <summary>
    /// O ícone do Teletexto: o texto sobe pela linha de leitura uma linha por vez, enquanto o mouse está em cima. A de cima some, outra entra por baixo, e a do meio
    /// é sempre a mais clara. Ao sair, o passo do momento termina, o desenho parado volta e nenhuma animação fica ligada.
    /// </summary>
    static class TextoNoIcone
    {
        const int PrimeiraLinha = 2, Linhas = 3, Lugares = Linhas + 1;     // o lugar a mais é o de quem está entrando, apagado
        const double Entre = 3.15, Sobe = 460, Passo = 840;               // distância entre as linhas; milissegundos
        static readonly double[] Claro = { .55, 1, .55, 0 };

        /// <summary>Devolve quem avisa que o mouse entrou ou saiu; nulo se o desenho do catálogo não for o do texto.</summary>
        public static Action<bool> Ligar(FrameworkElement icone, Canvas desenho)
        {
            if (desenho.Children.Count != PrimeiraLinha + Linhas) return null;
            desenho.Children.Add(new Path { Data = Geometry.Parse("M5.2,18.35 H12.8"), StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            var linhas = new (Path P, TranslateTransform M)[Lugares];
            for (int i = 0; i < Lugares; i++)
            {
                var p = (Path)desenho.Children[PrimeiraLinha + i]; var m = new TranslateTransform();
                p.Stroke = Brushes.White; p.Opacity = Claro[i]; p.RenderTransform = m; linhas[i] = (p, m);
            }
            bool anda = false, dentro = false; int vez = 0; var desde = DateTime.MinValue;

            void Parar()
            {
                if (!anda) return;
                anda = dentro = false; vez++;
                foreach (var (p, m) in linhas) { m.BeginAnimation(TranslateTransform.YProperty, null); p.BeginAnimation(UIElement.OpacityProperty, null); }
            }
            void Mouse(bool sim)
            {
                if (sim == dentro || sim && !icone.IsVisible) return;
                dentro = sim; int minha = ++vez;
                if (!sim)
                {
                    // o passo que está no meio acaba, e só então o desenho volta ao de sempre
                    double t = (DateTime.Now - desde).TotalMilliseconds % (Passo * Lugares); int passo = (int)(t / Passo); double falta = Math.Max(0, Sobe - (t - passo * Passo));
                    var espera = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(falta) };
                    espera.Tick += (_, __) => { espera.Stop(); if (minha == vez) Assentar((passo + 1) % Lugares, minha); };
                    espera.Start();
                    return;
                }
                if (anda) Parar();
                dentro = anda = true; desde = DateTime.Now;
                for (int i = 0; i < Lugares; i++)
                {
                    int n = i;
                    linhas[i].M.BeginAnimation(TranslateTransform.YProperty, Volta(i, l => (l - n) * Entre));
                    linhas[i].P.BeginAnimation(UIElement.OpacityProperty, Volta(i, l => l < 0 ? 0 : Claro[l]));
                }
            }
            // as linhas têm comprimentos diferentes: a troca para o desenho parado é um apagar e acender curto
            void Assentar(int passos, int minha)
            {
                if (passos == 0) { Parar(); return; }
                DoubleAnimation Ate(double v) => new(v, TimeSpan.FromMilliseconds(110)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                var apaga = Ate(0);
                apaga.Completed += (_, __) =>
                {
                    if (minha != vez) return;
                    for (int i = 0; i < Lugares; i++)
                    {
                        linhas[i].M.BeginAnimation(TranslateTransform.YProperty, null);
                        var acende = Ate(Claro[i]); if (i == 0) acende.Completed += (_, __) => { if (minha == vez) Parar(); };
                        linhas[i].P.BeginAnimation(UIElement.OpacityProperty, acende);
                    }
                };
                for (int i = 0; i < Lugares; i++) linhas[i].P.BeginAnimation(UIElement.OpacityProperty, i == 0 ? apaga : Ate(0));
            }
            icone.Unloaded += (_, __) => Parar();
            icone.IsVisibleChanged += (_, __) => { if (!icone.IsVisible) Parar(); };
            return Mouse;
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
