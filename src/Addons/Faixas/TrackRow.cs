using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>Os controles fixos de uma faixa (à esquerda) e a onda dela (à direita). A tela põe cada um na sua coluna.</summary>
    sealed class TrackRow
    {
        public Trilha T { get; }
        public ContentControl Coluna { get; }
        public WaveformControl Onda { get; }

        readonly Path _desenho;
        readonly ToggleButton _mudo, _solo;
        readonly VolumeSlider _volume;
        readonly TextBlock _porCento;

        public event Action Escolheu, Baixar, Mudou;

        public TrackRow(Trilha t, Vista v)
        {
            T = t; var nome = Nomes.De(t.Qual);
            _desenho = new Path { Data = Paleta.Desenho(t.Qual), StrokeThickness = 1.35, Width = 16, Height = 16, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center };
            var topo = Kit.Colunas("Auto", "*", "Auto");
            topo.Children.Add(_desenho);
            topo.Children.Add(Kit.Em(new TextBlock { Text = nome, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(9, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center }, 1));
            topo.Children.Add(Kit.Em(FaixasTooltips.Baixar(Kit.Botao("BotaoIcone", Kit.Glifo("\uE896", 13), null, () => Baixar?.Invoke()), nome), 2));

            _mudo = FaixasTooltips.Mudo(Kit.Chave("Letra", "M", null, sim => { T.Mudo = sim; Mudou?.Invoke(); }));
            _solo = FaixasTooltips.Solo(Kit.Chave("Letra", "S", null, sim => { T.Solo = sim; Mudou?.Invoke(); }));
            _volume = FaixasTooltips.Volume(new VolumeSlider { Margin = new Thickness(7, 0, 8, 0) });
            _porCento = FaixasTooltips.Volume(Kit.Fixos(new TextBlock { FontSize = 11.5, Width = 34, Background = Brushes.Transparent, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center }));
            _porCento.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { e.Handled = true; _volume.Original(); } };
            Cores.Pintar(_porCento, TextBlock.ForegroundProperty, Color.FromRgb(0xC8, 0xC8, 0xC8));
            _volume.Mudou += x => { T.Volume = x; Porcento(); Mudou?.Invoke(); };
            var baixo = Kit.Colunas("Auto", "Auto", "*", "Auto"); baixo.Margin = new Thickness(0, 5, 0, 0);
            baixo.Children.Add(_mudo); baixo.Children.Add(Kit.Em(_solo, 1)); baixo.Children.Add(Kit.Em(_volume, 2)); baixo.Children.Add(Kit.Em(_porCento, 3));

            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 12, 0) };
            s.Children.Add(topo); s.Children.Add(baixo);
            Coluna = Kit.Estilo(new ContentControl { Content = s }, "LinhaDaFaixa");
            Coluna.MouseLeftButtonDown += (_, __) => Escolheu?.Invoke();

            Onda = new WaveformControl(t, v);
            Onda.Escolheu += () => Escolheu?.Invoke();
            Atualizar(); Repintar();
        }

        void Porcento() => _porCento.Text = Math.Round(T.Volume * 100) + "%";
        public void Atualizar() { _mudo.IsChecked = T.Mudo; _solo.IsChecked = T.Solo; _volume.Valor = T.Volume; Porcento(); }
        public void Escolher(bool sim) { Coluna.Tag = sim ? "on" : null; Onda.Escolhida = sim; }
        public void Repintar() { _desenho.Stroke = Tokens.Pincel(Paleta.De(T.Qual)); Onda.Refazer(); }
    }
}
