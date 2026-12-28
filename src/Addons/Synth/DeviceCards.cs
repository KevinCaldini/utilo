using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>Entrada e saída MIDI: só teclados e outros aparelhos MIDI. Microfone nenhum aparece aqui, porque as listas vêm das portas MIDI do Windows.</summary>
    sealed class InputCard : Card
    {
        static readonly Color Verde = Color.FromRgb(0x5E, 0xD8, 0x7A);
        readonly Button _lista, _acao, _lapis, _saida;
        readonly TextBox _apelido;
        PortaMidi _renomeando;
        readonly TextBlock _estado;
        bool _pedal;
        readonly Ellipse _luz;

        public InputCard(UtiloSynthView v) : base(v, "\uE765", "Entrada (MIDI)", out var corpo)
        {
            // apagada: um ponto cinza; a cada tecla, o verde acende e se apaga sozinho
            var apagada = Cores.Pintar(new Ellipse { Width = 9, Height = 9 }, Shape.FillProperty, Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
            _luz = Cores.Pintar(new Ellipse { Width = 9, Height = 9, Opacity = 0 }, Shape.FillProperty, Verde);
            var luz = new Grid { Background = Brushes.Transparent, Children = { apagada, _luz } };
            Kit.Dica(luz, "Luz do teclado", "Acende a cada tecla que chega do teclado MIDI. Se ela não acende, o teclado não está mandando nada: confira o cabo e se ele está ligado.");
            NoNome(luz);

            _lista = Caixa(null, Montar);
            // o lápis troca a lista por uma caixa de texto, no mesmo lugar
            _apelido = Kit.Estilo(new TextBox { MaxLength = Apelidos.Maximo, Height = 32, FontSize = 12, Tag = "Apelido do teclado", Visibility = Visibility.Collapsed }, "FieldBox");
            _apelido.LostKeyboardFocus += (_, _) => Renomeado(true);
            _apelido.PreviewKeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; Renomeado(e.Key == Key.Enter); } };
            _lapis = Kit.Botao("BotaoIcone", Icone.Lapis, null, Renomear); _lapis.Width = _lapis.Height = 32; _lapis.Margin = new Thickness(4, 0, 0, 0);
            Kit.Dica(_lapis, "Renomear", "Dá um apelido a este teclado. Ele aparece na frente do nome de fábrica e continua valendo depois de tirar o cabo ou reiniciar o PC. Vazio, volta só o nome de fábrica.");
            var escolha = Kit.Colunas("*", "Auto"); escolha.Children.Add(_lista); escolha.Children.Add(_apelido); escolha.Children.Add(Kit.Em(_lapis, 1));
            _estado = Peca.Fraco(); _estado.VerticalAlignment = VerticalAlignment.Center;
            _acao = Kit.Botao("PilulaCurta", null, null, Agir); _acao.Height = 26; _acao.Margin = new Thickness(8, 0, 0, 0);
            var linha = Kit.Colunas("*", "Auto"); linha.MinHeight = 26; linha.Margin = new Thickness(0, Junto, 0, 0);
            linha.Children.Add(_estado); linha.Children.Add(Kit.Em(_acao, 1));
            
            _saida = Caixa(null, MontarSaidas); _saida.Margin = new Thickness(10, 0, 0, 0);
            var nome = Rotulo("Saída MIDI", "O piano que toca junto com as teclas da tela e, sozinho, as músicas do Reprodutor, pela mesma USB. Só aparecem aparelhos MIDI que recebem notas do PC.", 0); nome.Margin = new Thickness(0); nome.VerticalAlignment = VerticalAlignment.Center;
            var saida = Kit.Colunas("Auto", "*"); saida.Margin = new Thickness(0, Junto, 0, 0); saida.Children.Add(nome); saida.Children.Add(Kit.Em(_saida, 1));
            corpo.Children.Add(new StackPanel { Children = { escolha, linha, saida } });
        }

        void Montar(Suspensa s)
        {
            var m = V.Motor.Midi;
            if (m.Lista.Count == 0) { s.Nota("Nenhum teclado MIDI ligado. Ele aparece aqui sozinho quando você conectar o cabo."); return; }
            foreach (var t in m.Lista) s.Item(Apelidos.Mostrar(t, m.Lista), t == m.Atual, () => { P.MidiId = t.Id; P.MidiNome = t.Nome; SynthSettings.Touch(); m.Ligar(t.Id, t.Nome); });
        }

        void MontarSaidas(Suspensa s)
        {
            var l = V.Motor.Pianos.Lista;
            if (l.Count == 0) { s.Nota("Nenhum aparelho ligado recebe notas do PC. O seu piano aparece aqui sozinho quando você conectar o cabo USB."); return; }
            foreach (var t in l) s.Item(Apelidos.Mostrar(t, l), t == V.Piano, () => { P.PianoId = t.Id; P.PianoNome = t.Nome; SynthSettings.Touch(); V.MudouPiano(); });
        }

        void Renomear()
        {
            if (V.Motor.Midi.Atual is not { } t) return;
            _renomeando = t; _apelido.Text = Apelidos.De(t, V.Motor.Midi.Lista) ?? "";
            _lista.Visibility = Visibility.Hidden; _apelido.Visibility = Visibility.Visible;
            Dispatcher.BeginInvoke(() => { _apelido.Focus(); _apelido.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
        }

        void Renomeado(bool vale)
        {
            if (_renomeando is not { } t) return;
            _renomeando = null; _apelido.Visibility = Visibility.Collapsed; _lista.Visibility = Visibility.Visible;
            if (vale) Apelidos.Dar(t, _apelido.Text);
            V.Atualizar();
        }

        void Agir()
        {
            if (V.Motor.Midi.Situacao is SituacaoMidi.EmUso or SituacaoMidi.Falhou) V.Motor.Reler(); else V.Gaveta(true);
        }

        public override void Atualizar()
        {
            var m = V.Motor.Midi; var s = m.Situacao;
            _lapis.IsEnabled = m.Atual != null;
            Escrever(_lista, m.Atual is { } t ? Apelidos.Mostrar(t, m.Lista) : (s == SituacaoMidi.Nenhum ? "Nenhum teclado ligado" : "Procurando…"));
            _pedal = V.Motor.Sustentando;
            _estado.Text = s switch
            {
                SituacaoMidi.Pronto when _pedal => "Pronto para tocar. Pedal ativo.",
                SituacaoMidi.Pronto when V.Motor.NoPiano.NaoAbriu => "A saída MIDI está em uso por outro programa.",
                SituacaoMidi.Pronto => "Pronto para tocar.",
                SituacaoMidi.Nenhum => "Ligue o teclado pela USB. Enquanto isso, toque com o mouse.",
                SituacaoMidi.EmUso => "Outro programa está usando este teclado.",
                SituacaoMidi.Falhou => "O teclado não abriu. Tire o cabo e ligue de novo.",
                _ => "Procurando teclados…",
            };
            string acao = s switch { SituacaoMidi.EmUso or SituacaoMidi.Falhou => "Tentar de novo", SituacaoMidi.Nenhum => "Não apareceu?", _ => null };
            Escrever(_saida, V.Piano is { } p ? Apelidos.Mostrar(p, V.Motor.Pianos.Lista) : "Nenhum piano ligado");
            _acao.Content = acao; _acao.Visibility = Peca.Se(acao != null);
        }

        /// <summary>Chegou uma tecla ou o pedal.</summary>
        public void Piscar()
        {
            if (V.Motor.Sustentando != _pedal) Atualizar();
            _luz.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
        }
    }

    /// <summary>Saída (Áudio): todas as saídas de som do Windows, o volume e a rapidez.</summary>
    sealed class OutputCard : Card
    {
        readonly Button _lista;
        readonly Slider _volume;
        readonly CheckBox _rapida, _so;
        readonly FrameworkElement _linhaRapida, _linhaSo;
        readonly StackPanel _linhaBloco;
        readonly Border _blocos;
        readonly TextBlock _estado;
        readonly FrameworkElement _porqueDoBloco;
        const string BlocoLivre = "Quantas amostras o Utilo Synth prepara de cada vez. Quanto menor o número, mais rápido o som sai depois da tecla, e mais o PC trabalha. Se o som estalar, suba um degrau. O Windows usa o valor mais próximo que a sua placa de som aceita.";
        const string BlocoPreso = "Com a Saída exclusiva ligada, o bloco fica em 512: abaixo disso o som estala, principalmente com plugins. Desligue a Saída exclusiva para escolher outro.";
        bool? _preso;

        public OutputCard(UtiloSynthView v) : base(v, Icone.Som, "Saída (Áudio)", out var corpo)
        {
            NoNome(Info("Atraso do som", "Fones e caixas Bluetooth, como a Alexa, somam de 100 a 250 ms por conta própria, seja qual for o bloco escolhido. Para tocar no tempo certo, use um fone com fio ou as caixas ligadas no PC."));
            _lista = Caixa(null, Montar);
            _volume = Peca.Barra("Volume", 0, 100, x => { P.Volume = x / 100; SynthSettings.Touch(); V.Motor.Volume(P.Volume); }, out var volume, x => Math.Round(x) + "%");
            ((FrameworkElement)volume).Margin = new Thickness(0, Assunto, 0, 0);
            Peca.Por(_volume, P.Volume * 100);

            _rapida = Peca.Interruptor("Baixa latência", true, sim => Bloco(sim ? Preferencias.BlocoRapido : Preferencias.BlocoFolgado), out _linhaRapida);
            _linhaRapida.Margin = new Thickness(0, 8, 0, 0);
            Kit.Dica(_linhaRapida, "Baixa latência", "O som sai quase junto com a tecla. Se ele estalar ou falhar neste PC, desligue: o som sai um pouco depois, com mais folga.");

            _blocos = Peca.Partes<int>("Bloco", 5, Bloco, Array.ConvertAll(Preferencias.Blocos, n => (n, n.ToString(), (Func<RadioButton, RadioButton>)null)));
            var nomeDoBloco = Kit.Fila(new TextBlock { Text = "Bloco de som (latência)", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center }, _porqueDoBloco = Info("Bloco de som", BlocoLivre));
            nomeDoBloco.Margin = new Thickness(0, Assunto, 0, Junto);
            _linhaBloco = new StackPanel { Children = { nomeDoBloco, _blocos } };
            _so = Peca.Interruptor("Saída exclusiva", P.Exclusivo, sim => { P.Exclusivo = sim; SynthSettings.Touch(); V.Motor.Exclusivo(sim); Atualizar(); }, out _linhaSo);
            _linhaSo.Margin = new Thickness(0, 8, 0, 0);
            Kit.Dica(_linhaSo, "Saída exclusiva", "Envia o áudio direto para o dispositivo selecionado, ignorando o mixer do Windows para reduzir o atraso. Enquanto o Utilo Synth estiver aberto, os outros programas ficam sem som nesse dispositivo.");

            _estado = Peca.Fraco(); _estado.Margin = new Thickness(0, Junto, 0, 0);
            corpo.Children.Add(new StackPanel { Children = { _lista, volume, _linhaRapida, _linhaBloco, _linhaSo, _estado } });
        }

        void Bloco(int n) { P.Bloco = n; SynthSettings.Touch(); V.Motor.Bloco(n); Atualizar(); }

        void Montar(Suspensa s)
        {
            var e = V.Motor.Estado; var padrao = e.Saidas.FirstOrDefault(x => x.Padrao);
            if (e.Saidas.Count == 0) { s.Nota("Nenhuma saída de som ligada ao PC."); return; }
            void Escolher(Saida x) { P.SaidaId = x?.Id; P.SaidaNome = x?.Nome; SynthSettings.Touch(); V.Motor.EscolherSaida(x?.Id, x?.Nome); }
            s.Item("Padrão do Windows", P.SaidaId == null, () => Escolher(null), padrao == null ? null : "Agora: " + padrao.Nome);
            foreach (var x in e.Saidas) s.Item(x.Nome, P.SaidaId == x.Id, () => Escolher(x), x.Bluetooth ? "Bluetooth: o som chega atrasado" : null);
        }

        public override void Atualizar()
        {
            var e = V.Motor.Estado;
            Escrever(_lista, P.SaidaId == null ? e.Atual == null ? "Padrão do Windows" : $"Padrão do Windows ({e.Atual.Nome})" : e.Atual?.Id == P.SaidaId || e.Atual == null ? P.SaidaNome : e.Atual.Nome);
            // recusada pelo aparelho, ou no Bluetooth, a saída é a comum, e o bloco volta a ser o da pessoa
            bool preso = P.Avancado && P.Exclusivo && e.SemExclusivo == null && e.Atual?.Bluetooth != true;
            _linhaRapida.Visibility = Peca.Se(!P.Avancado); _linhaBloco.Visibility = _linhaSo.Visibility = Peca.Se(P.Avancado); _so.IsChecked = P.Exclusivo;
            _rapida.IsChecked = P.Bloco <= 256; Peca.Marcar(_blocos, preso ? Preferencias.BlocoExclusivo : P.Bloco); Prender(preso);
            bool trocou = P.SaidaId != null && e.Atual != null && e.Atual.Id != P.SaidaId;
            _estado.Text = e.Erro ?? (e.Taxa == 0 ? "Abrindo o som…"
                : e.Atual.Bluetooth ? "Fones Bluetooth atrasam o som. Para tocar, prefira um fone com fio."
                : trocou ? $"{P.SaidaNome} não está ligada. Tocando em {e.Atual.Nome}."
                : $"O som sai cerca de {Math.Max(1, Math.Round(e.AtrasoMs))} ms depois da tecla." + Porque(e));
        }

        /// <summary>Na saída exclusiva só o 512 vale: os outros ficam apagados, e o "i" diz por quê. A escolha da pessoa continua guardada.</summary>
        void Prender(bool sim)
        {
            if (_preso == sim) return;
            _preso = sim;
            foreach (RadioButton r in ((Panel)_blocos.Child).Children) r.IsEnabled = !sim || (int)r.Tag == Preferencias.BlocoExclusivo;
            Kit.Dica(_porqueDoBloco, "Bloco de som", sim ? BlocoPreso : BlocoLivre);
        }

        /// <summary>O que ainda segura o atraso, quando há o que fazer.</summary>
        static string Porque(EstadoDoSom e) =>
            P.Avancado && P.Exclusivo && e.SemExclusivo != null ? " " + e.SemExclusivo
            : P.Avancado && !e.Exclusivo && e.Periodo > P.Bloco * 1.5 ? " O driver desta saída não vai abaixo disso no modo comum."
            : "";
    }
}
