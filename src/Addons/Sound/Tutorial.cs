using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// "Como usar o Utilo Sound" (ou o Utilo Docs): o vídeo do tutorial dentro da própria janela, com tocar, som e andamento. O vídeo só é
    /// aberto aqui e é solto ao voltar; o arquivo vem com o instalador (pasta videos).
    /// </summary>
    sealed class Tutorial : Border
    {
        const string NaInternet = "https://raw.githubusercontent.com/KevinCaldini/utilo/main/installer/videos/";
        readonly string _arquivo;
        readonly MediaElement _video = new() { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Stretch = Stretch.Uniform, Volume = 0.6, ScrubbingEnabled = true };
        readonly BarraDeTempo _barra = new() { VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock _tempo, _falhou;
        readonly Button _tocar, _som;
        readonly DispatcherTimer _anda = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        bool _tocando, _acabou;

        public Tutorial(Action voltar, string titulo = "Como usar o Utilo Sound", string arquivo = "sound-tutorial.mp4")
        {
            _arquivo = arquivo;
            Cores.Pintar(this, BackgroundProperty, Tokens.SuperficieSolida);
            var g = new Grid { Margin = new Thickness(12, 10, 12, 12) };
            foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.RowDefinitions.Add(new RowDefinition { Height = h });

            var topo = Kit.Fila(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Voltar, 13), "Voltar", voltar),
                new TextBlock { Text = titulo, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center });
            topo.Margin = new Thickness(0, 0, 0, 10);
            g.Children.Add(topo);

            _falhou = Cores.Pintar(new TextBlock { Text = "O Windows não abriu o vídeo.", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed }, TextBlock.ForegroundProperty, Tokens.TextoFraco);
            var tela = new Grid { Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
            tela.Children.Add(_video); tela.Children.Add(_falhou);
            tela.MouseLeftButtonUp += (_, __) => Alternar();
            // cantos do vídeo iguais aos dos cartões
            _video.SizeChanged += (_, __) => _video.Clip = new RectangleGeometry(new Rect(_video.RenderSize), 8, 8);
            g.Children.Add(Kit.Em(tela, 0, 1));

            _tempo = Cores.Pintar(new TextBlock { Text = "0:00", FontSize = 12, Margin = new Thickness(12, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center }, TextBlock.ForegroundProperty, Tokens.TextoFraco);
            _tocar = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Pausar, 15), "Pausar", Alternar);
            _som = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Som, 15), "Tirar o som", () =>
            {
                _video.IsMuted = !_video.IsMuted;
                ((TextBlock)_som.Content).Text = _video.IsMuted ? Icone.Mudo : Icone.Som;
                _som.ToolTip = _video.IsMuted ? "Ligar o som" : "Tirar o som";
            });
            var baixo = Kit.Colunas("Auto", "*", "Auto", "Auto"); baixo.Margin = new Thickness(0, 10, 0, 0);
            _barra.Margin = new Thickness(8, 0, 0, 0);
            baixo.Children.Add(_tocar); baixo.Children.Add(Kit.Em(_barra, 1)); baixo.Children.Add(Kit.Em(_tempo, 2)); baixo.Children.Add(Kit.Em(_som, 3));
            g.Children.Add(Kit.Em(baixo, 0, 2));
            Child = g;

            _barra.Ir += s =>
            {
                _video.Position = TimeSpan.FromSeconds(s);
                if (_acabou) { _acabou = false; Continuar(true); }
            };
            _video.MediaOpened += (_, __) => Andar();
            _video.MediaEnded += (_, __) => { _acabou = true; Continuar(false); };
            _video.MediaFailed += (_, e) =>
            {
                Falha.Registrar(e.ErrorException);
                // sem o arquivo no PC, ele viria da internet: pode ainda não existir ou faltar conexão
                if (_video.Source?.IsFile != true) _falhou.Text = "O vídeo do tutorial não está disponível agora.";
                _falhou.Visibility = Visibility.Visible; Continuar(false);
            };
            _anda.Tick += (_, __) => Andar();
        }

        /// <summary>Abre o vídeo e começa (chamado depois da animação de entrada, para ela não engasgar).</summary>
        public void Tocar()
        {
            var aqui = Path.Combine(AppContext.BaseDirectory, "videos", _arquivo);
            _video.Source = new Uri(File.Exists(aqui) ? aqui : NaInternet + _arquivo);
            Continuar(true);
        }

        public void Soltar() { _anda.Stop(); _video.Close(); _video.Source = null; }

        void Alternar()
        {
            if (_video.Source == null || _falhou.Visibility == Visibility.Visible) return;
            if (_acabou) { _acabou = false; _video.Position = TimeSpan.Zero; }
            Continuar(!_tocando);
        }

        void Continuar(bool sim)
        {
            _tocando = sim;
            if (sim) { _video.Play(); _anda.Start(); } else { _video.Pause(); _anda.Stop(); Andar(); }
            ((TextBlock)_tocar.Content).Text = sim ? Icone.Pausar : Icone.Tocar;
            _tocar.ToolTip = sim ? "Pausar" : "Tocar";
        }

        void Andar()
        {
            double dur = _video.NaturalDuration.HasTimeSpan ? _video.NaturalDuration.TimeSpan.TotalSeconds : 0;
            _barra.Andar(_video.Position.TotalSeconds, dur);
            _tempo.Text = dur > 0 ? Kit.Relogio(_barra.Ponto) + " / " + Kit.Relogio(dur) : "";
        }
    }
}
