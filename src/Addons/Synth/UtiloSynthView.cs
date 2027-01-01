using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Utilo.Addons.Docs;
using Utilo.Addons.Faixas;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// A tela: a barra de cima, os cartões e o teclado embaixo. É a mesma na janela acoplada e na solta. O Modo Simples tem entrada, saída,
    /// gravador e reprodutor; o avançado abre no meio a coluna do instrumento e põe o toque em cima do gravador. Aqui ficam a janela, os modos e o compasso do que se mexe; cada
    /// cartão cuida do seu assunto.
    /// </summary>
    sealed class UtiloSynthView : Grid
    {
        /// <summary>O menor tamanho em que tudo cabe sem apertar; em janelas menores a tela inteira diminui por igual.</summary>
        const double LarguraMinima = 1040, AlturaMinima = 696, LarguraBoa = 1240, AlturaBoa = 760, VaoDosBotoes = 2;

        readonly UtiloSynthWindow _j;
        readonly SynthSettingsDrawer _configuracoes;
        readonly NoticeBar _recado = new() { Inteiro = true };
        readonly ToggleButton _configurar, _fixar, _soltar;
        readonly CheckBox _modo;
        readonly Grid _corpo = new() { ClipToBounds = true }, _cartoes;
        readonly ColumnDefinition _colunaDoMeio;
        readonly FrameworkElement _meio, _direita;
        readonly InputCard _entrada;
        readonly OutputCard _saida;
        readonly InstrumentCard _instrumento;
        readonly TouchCard _toque;
        readonly MusicCard _musica;
        readonly RecorderPage _gravador;
        readonly PlayerPage _tocador;
        readonly LessonPage _video;
        readonly PianoKeys _teclado;
        readonly DispatcherTimer _compasso = new(DispatcherPriority.Background);
        FrameworkElement _guia;
        int _avisado, _tocado, _andou;

        static Preferencias P => SynthSettings.Valor;
        public SynthEngine Motor { get; } = new();
        /// <summary>A mesma tela está passando de uma janela para a outra: não é hora de soltar o som.</summary>
        public bool Trocando { get; set; }
        bool _aVista;

        public UtiloSynthView(UtiloSynthWindow j)
        {
            _j = j;
            Cores.Vestir(this);
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.BarraDoTopo) });
            RowDefinitions.Add(new RowDefinition());

            // ---- barra de cima: engrenagem e modo | ícone e nome, no meio da janela | Tutorial e botões da janela ----
            var cab = Kit.Colunas("*", "Auto", "*"); cab.Background = Brushes.Transparent;
            cab.MouseLeftButtonDown += (_, e) => { if (_j.Solta && e.ButtonState == MouseButtonState.Pressed) { try { _j.Atual.DragMove(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); } } };
            _configurar = Kit.Chave("Chave", Kit.Glifo(Icone.Ajustes, 14), "Configurações", sim => _configuracoes.Mostrar(sim));
            _configurar.SetResourceReference(HeightProperty, "AlturaDoCabecalho"); _configurar.SetResourceReference(WidthProperty, "AlturaDoCabecalho");
            _modo = Kit.Estilo(new CheckBox { Content = "Modo avançado", IsChecked = P.Avancado, Margin = new Thickness(Tokens.Respiro, 0, 0, 0) }, "ChaveDeModo");
            Kit.Dica(_modo, "Modo avançado", "Mostra outros instrumentos, SoundFonts, plugins VST3, a força das teclas, o pedal e a transposição. Desligado, o Utilo Synth volta a ser só o piano, e o que você escolheu fica guardado.");
            _modo.Click += (_, _) => Avancado(_modo.IsChecked == true);
            var titulo = Kit.Texto(NaBarraDeTarefas.Nome, "PageTitle"); titulo.Margin = new Thickness(10, 0, 0, 0); titulo.FontSize = 15; titulo.FontWeight = FontWeights.SemiBold;
            var meio = Kit.Fila(PanelWindow.IconeDaLoja(), titulo); meio.IsHitTestVisible = false;
            var tocar = Icone.TocarNoCirculo(); tocar.Margin = new Thickness(0, 0, 8, 0);
            var ajuda = Kit.Botao("BotaoDoCabecalho", Kit.Fila(tocar, Kit.Meio("Tutorial")), "Como usar o Utilo Synth", () => Guiar(Guide.Uso(FecharGuia)));
            ((FrameworkElement)ajuda.Content).Height = 30;
            _fixar = Kit.Chave("ChaveIcone", null, null, sim => { P.Fixado = sim; SynthSettings.Touch(); _j.Fixar(sim); Janela(); });
            _soltar = Kit.Chave("ChaveJanela", Kit.Glifo(Icone.Soltar), null, _ => _j.AlternarSolta());
            var direita = Kit.Fila(ajuda, _fixar, _soltar, Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Minimizar, 10), "Minimizar", () => _j.Minimizar()), Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Fechar, 10), "Fechar", () => _j.Fechar()));
            for (int i = 1; i < direita.Children.Count; i++) ((FrameworkElement)direita.Children[i]).Margin = new Thickness(VaoDosBotoes, 0, 0, 0);
            direita.HorizontalAlignment = HorizontalAlignment.Right; direita.Margin = new Thickness(0, 0, Tokens.Respiro, 0);
            var esquerda = Kit.Fila(_configurar, _modo); esquerda.HorizontalAlignment = HorizontalAlignment.Left; esquerda.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            cab.Children.Add(esquerda); cab.Children.Add(Kit.Em(meio, 1)); cab.Children.Add(Kit.Em(direita, 2));
            var faixa = new Border { Child = cab, BorderThickness = new Thickness(0, 0, 0, 1) };
            Cores.Pintar(faixa, Border.BackgroundProperty, Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)); Cores.Pintar(faixa, Border.BorderBrushProperty, Bordas.Divisor);
            Children.Add(Cores.Pintar(new Border { Child = faixa }, Border.BackgroundProperty, Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)));

            // ---- os cartões e o teclado, com 8 px em volta e entre eles ----
            _entrada = new InputCard(this); _saida = new OutputCard(this); _instrumento = new InstrumentCard(this); _toque = new TouchCard(this); _gravador = new RecorderPage(this); _tocador = new PlayerPage(this); _video = new LessonPage(this); _musica = new MusicCard(this, _gravador, _tocador, _video);
            _teclado = new PianoKeys(Motor);
            _cartoes = Kit.Colunas("*", "0", "*");
            _colunaDoMeio = _cartoes.ColumnDefinitions[1];
            _cartoes.Children.Add(EmPe(_entrada, _saida, false));
            _meio = _instrumento; _meio.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            _cartoes.Children.Add(Kit.Em(_meio, 1));
            _direita = EmPe(_toque, _musica, false); _direita.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            _cartoes.Children.Add(Kit.Em(_direita, 2));
            var tudo = new Grid { Margin = new Thickness(Tokens.Respiro) };
            tudo.RowDefinitions.Add(new RowDefinition()); tudo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            tudo.Children.Add(_cartoes);
            tudo.Children.Add(Kit.Em(Card.Moldura(_teclado, new Thickness(Tokens.Respiro), new Thickness(0, Tokens.Respiro, 0, 0)), 0, 1));

            _configuracoes = new SynthSettingsDrawer(this);
            _configuracoes.Fechou += () => _configurar.IsChecked = false;
            _corpo.Children.Add(tudo); _corpo.Children.Add(_recado); _corpo.Children.Add(_configuracoes);
            Children.Add(Kit.Em(_corpo, 0, 1));
            // um clique fora fecha a gaveta
            tudo.PreviewMouseLeftButtonDown += (_, e) => { if (_configuracoes.Aberta) { Gaveta(false); e.Handled = true; } };

            Motor.Preparar(P, !P.Avancado);
            Motor.Mudou += Avisar; Motor.Midi.Mudou += Avisar; Motor.Pianos.Mudou += Avisar; Motor.NoPiano.Mudou += Avisar; Motor.Tocou += Tocou; Motor.AndouControle += AndouControle;
            Motor.GravacaoParou += (g, motivo) => Dispatcher.BeginInvoke(() => { _gravador.Parou(g); Dizer(motivo, true); });
            Motor.PedalRevelado += ja => Dispatcher.BeginInvoke(() => Pedal(ja));
            _compasso.Tick += (_, _) => Andar();
            Cores.Mudou += _teclado.Repintar;
            Colunas(false);
            Kit.FecharDicas(this);
            Janela();
        }

        /// <summary>Dois cartões um embaixo do outro. "Primeiro": é ele que ocupa a sobra; senão, o de baixo.</summary>
        static Grid EmPe(FrameworkElement cima, FrameworkElement baixo, bool primeiro)
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = primeiro ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = primeiro ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            baixo.Margin = new Thickness(0, Tokens.Respiro, 0, 0);
            g.Children.Add(cima); g.Children.Add(Kit.Em(baixo, 0, 1));
            return g;
        }

        // ---------------- janela ----------------

        /// <summary>Botões que dependem de onde a tela está.</summary>
        public void Janela()
        {
            _fixar.IsChecked = P.Fixado;
            _fixar.Content = Kit.Glifo(P.Fixado ? Icone.AlfinetePreso : Icone.Alfinete);
            _fixar.ToolTip = P.Fixado ? "Soltar do topo" : "Fixar no topo";
            _soltar.IsChecked = _j.Solta;
            _soltar.ToolTip = _j.Solta ? "Voltar para a barra de tarefas" : "Soltar em uma janela";
        }

        /// <summary>
        /// A janela vai aparecer. Em telas pequenas (resolução baixa ou escala alta) tudo diminui por igual; em monitores grandes cresce um pouco. É
        /// também a hora de abrir o teclado e o som, que não existem com ela fechada.
        /// </summary>
        public void Ajustar(double w, double h)
        {
            double k = Math.Min(1, Math.Min(w / LarguraMinima, h / AlturaMinima));
            if (k == 1) k = Math.Clamp(Math.Min(w / LarguraBoa, h / AlturaBoa), 1, 1.35);
            LayoutTransform = Math.Abs(k - 1) < 0.01 ? null : new ScaleTransform(k, k);
            if (_aVista) return;
            _aVista = true;
            Motor.Acordar(P.MidiId, P.MidiNome);
            _gravador.Abrindo(); _tocador.Abrindo(); _video.Abrindo(); _instrumento.Abrindo();
            Atualizar();
            Compassar();
        }

        /// <summary>A janela sumiu: o teclado, o som e o plugin são soltos, a não ser que haja uma gravação andando ou uma música tocando.</summary>
        public void Escondida()
        {
            if (Trocando) return;
            _aVista = false;
            Suspensa.Fechar(); MenuDeContexto.Fechar();
            _teclado.Soltar();
            if (_configuracoes.Aberta) Gaveta(false);
            // o editor de mãos espera a volta: o que foi pintado e ainda não foi aplicado não se perde
            if (_guia is HandEditor ed) ed.Parar(); else if (_guia != null) { _corpo.Children.Remove(_guia); _guia = null; }
            _instrumento.Escondendo();
            Motor.Dormir();
            _gravador.Escondendo();
            Compassar();
        }

        public void Soltar()
        {
            _compasso.Stop();
            Cores.Mudou -= _teclado.Repintar;
            Motor.Mudou -= Avisar; Motor.Midi.Mudou -= Avisar; Motor.Pianos.Mudou -= Avisar; Motor.NoPiano.Mudou -= Avisar; Motor.Tocou -= Tocou; Motor.AndouControle -= AndouControle;
            _instrumento.Escondendo();
            Motor.Encerrar();
        }

        public void Gaveta(bool sim) { _configuracoes.Mostrar(sim); _configurar.IsChecked = sim; }

        /// <summary>Uma tecla com a janela em foco. Verdadeiro: era nossa.</summary>
        public bool Tecla(Key k)
        {
            if (k != Key.Escape) return false;
            if (MenuDeContexto.Aberto) { MenuDeContexto.Fechar(); return true; }      // só o menu, não a tela embaixo dele
            if (_guia is HandEditor ed) { ed.Sair(); return true; }
            if (_guia != null) { FecharGuia(); return true; }
            if (_configuracoes.Aberta) { Gaveta(false); return true; }
            return false;
        }

        public void Dizer(string texto, bool problema = false, string acao = null, Action faz = null) => _recado.Dizer(texto, problema, acao, faz);

        /// <summary>Janela de escolher arquivo ou pasta: enquanto aberta, o painel não desce.</summary>
        public bool Dialogo(Microsoft.Win32.CommonDialog d)
        {
            var w = _j.Atual;
            w.Hold++;
            try { return d.ShowDialog(w) == true; }
            finally { w.Hold--; w.Activate(); }
        }

        /// <summary>A pasta de plugins mudou: a lista é outra.</summary>
        public void MudouPasta() { if (P.Avancado) _instrumento.Procurar(false); }

        public void TelaDoPlugin(string timbre, bool sim) { if (sim) Motor.MostrarPlugin(timbre, _j.PorCima); else Motor.EsconderPlugin(timbre); }

        /// <summary>A força das teclas, o pedal ou a transposição mudou.</summary>
        public void MudouToque() { SynthSettings.Touch(); Motor.Ajustar(P.Avancado ? P.DoToque() : Toque.Simples(P.Pedal)); _instrumento.Valores(); }

        /// <summary>
        /// O pedal do teclado não está como a tela supunha. O piano não avisa que foi ligado com o pé no pedal: só dá para saber na primeira pisada,
        /// e quem decide é a pessoa.
        /// </summary>
        void Pedal(bool jaAtivo)
        {
            if (!_aVista || P.Pedal != (jaAtivo ? ModoDoPedal.Pedal : ModoDoPedal.JaAtivo)) return;
            Dizer(jaAtivo ? "O piano foi ligado com o pedal já ativo." : "O piano foi ligado com o pedal comum.", false, jaAtivo ? "Usar assim" : "Usar do teclado", () =>
            {
                P.Pedal = jaAtivo ? ModoDoPedal.JaAtivo : ModoDoPedal.Pedal; MudouToque(); Atualizar();
            });
        }

        /// <summary>O piano que recebe as notas da tela e as músicas (nulo: nenhum ligado).</summary>
        public PortaMidi Piano => Motor.Pianos.Qual(P.PianoId, P.PianoNome, Motor.Midi.Atual);

        /// <summary>A escolha da saída MIDI mudou: a música que tocava segue no outro piano.</summary>
        public void MudouPiano() { _tocador.Continuar(); Atualizar(); }

        /// <summary>Uma gravação, tocada pelo piano: abre o Reprodutor já com ela.</summary>
        public void TocarNoPiano(Gravacao g) { _gravador.PararDeOuvir(); _musica.Ir(1); _tocador.TocarNoPiano(g.Mid, "Gravação de " + g.Quando.ToString("dd/MM, HH:mm")); }

        /// <summary>Uma gravação nova já pode virar vídeo.</summary>
        public void Gravou(Gravacao g) => _video.Chegou(g);

        // ---------------- guias ----------------

        /// <summary>Um passo a passo, ou o editor de mãos, por cima da tela: entra pela direita e sai por onde veio.</summary>
        public void Guiar(FrameworkElement g)
        {
            if (_guia != null) return;
            Suspensa.Fechar(); MenuDeContexto.Fechar(); if (_configuracoes.Aberta) Gaveta(false);
            _guia = g; _corpo.Children.Insert(_corpo.Children.IndexOf(_recado), g);      // os recados ficam por cima
            Deslizar(g, true, null);
        }

        public void FecharGuia()
        {
            if (_guia is not { } g) return;
            _guia = null; g.IsHitTestVisible = false;
            Deslizar(g, false, () => _corpo.Children.Remove(g));
        }

        void Deslizar(FrameworkElement el, bool entra, Action fim)
        {
            double w = Math.Max(1, _corpo.ActualWidth); var move = new TranslateTransform(entra ? w : 0, 0); el.RenderTransform = move;
            var a = new DoubleAnimation(entra ? w : 0, entra ? 0 : w, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            if (fim != null) a.Completed += (_, _) => fim();
            move.BeginAnimation(TranslateTransform.XProperty, a);
        }

        // ---------------- modos ----------------

        void Avancado(bool sim)
        {
            Suspensa.Fechar();
            P.Avancado = sim; SynthSettings.Touch();
            Motor.Modo(P, !sim);
            Colunas(true);
            if (sim) _instrumento.Abrindo(); else _instrumento.Escondendo();
            Atualizar();
        }

        /// <summary>A coluna do meio só existe no Modo avançado. Ela entra deslizando da direita, por baixo do gravador.</summary>
        void Colunas(bool animada)
        {
            bool sim = P.Avancado;
            _colunaDoMeio.Width = sim ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            _meio.Visibility = _toque.Visibility = Peca.Se(sim);
            _musica.Margin = new Thickness(0, sim ? Tokens.Respiro : 0, 0, 0);      // sem o Toque em cima, nenhum vão sobra
            _teclado.Alto = sim ? PianoKeys.Baixo : PianoKeys.Grande;
            if (!animada || !sim) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; var t = TimeSpan.FromMilliseconds(Tokens.TrocaDePagina);
            var move = new TranslateTransform(); _meio.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(60, 0, t) { EasingFunction = ease });
            _meio.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, t) { EasingFunction = ease });
        }

        // ---------------- o que o motor diz ----------------

        /// <summary>Vem de linhas de fundo, às vezes várias vezes seguidas: a tela se atualiza uma vez só.</summary>
        void Avisar() { if (Interlocked.Exchange(ref _avisado, 1) == 0) Dispatcher.BeginInvoke(() => { Interlocked.Exchange(ref _avisado, 0); Atualizar(); }); }

        /// <summary>Vem da linha do driver do teclado: nada de trabalho aqui, só o pedido de um desenho.</summary>
        void Tocou()
        {
            if (Interlocked.Exchange(ref _tocado, 1) != 0) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () => { Interlocked.Exchange(ref _tocado, 0); if (!_aVista) return; _teclado.Conferir(); _entrada.Piscar(); });
        }

        /// <summary>Um ajuste do som andou: vários avisos viram uma leitura só.</summary>
        void AndouControle() { if (Interlocked.Exchange(ref _andou, 1) == 0) Dispatcher.BeginInvoke(() => { Interlocked.Exchange(ref _andou, 0); if (_aVista) _instrumento.Valores(); }); }

        public void Atualizar()
        {
            var piano = _aVista ? Piano : null;
            Motor.NoPiano.Usar(piano, piano != null && piano.Id == Motor.Midi.Atual?.Id);
            _entrada.Atualizar(); _saida.Atualizar(); _instrumento.Atualizar(); _toque.Atualizar(); _musica.Atualizar(); _gravador.Atualizar(); _tocador.Atualizar(); _video.Atualizar(); _teclado.Conferir();
            Compassar();
        }

        /// <summary>O relógio só existe gravando, ouvindo uma gravação, com uma música tocando ou com um vídeo sendo criado.</summary>
        public void Compassar()
        {
            bool grava = Motor.Gravando, ouve = Motor.Reprodutor != null, musica = Motor.Musica is { Tocando: true } or { Acabou: true };
            bool cria = _video.Criando && _aVista;
            if (!grava && !musica && !cria && !(ouve && _aVista)) { if (_compasso.IsEnabled) { _compasso.Stop(); Andar(); } return; }
            _compasso.Interval = TimeSpan.FromMilliseconds(!_aVista ? 1000 : ouve || musica ? 33 : 100);
            if (!_compasso.IsEnabled) _compasso.Start();
        }

        void Andar()
        {
            try
            {
                if (Motor.Gravando) Motor.ConferirGravacao();
                if (Motor.Musica is { } m && (m.Acabou || m.PianoCaiu))
                {
                    Motor.PararMusica(); Atualizar();
                    if (m.PianoCaiu) Dizer("O piano saiu da USB, e a música parou.", true);
                }
                if (!_aVista) return;
                _gravador.Andar(); _tocador.Andar(); _video.Andar(); _teclado.Conferir();
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }
    }
}
