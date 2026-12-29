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
        readonly System.Windows.Controls.Primitives.ToggleButton _mudo;
        readonly TextBox _apelido;
        PortaMidi _renomeando;
        readonly TextBlock _estado, _estadoDaSaida;
        bool _pedal;
        readonly Ellipse _luz;

        public InputCard(UtiloSynthView v) : base(v, "\uE765", "Entrada (MIDI)", out var corpo)
        {
            // apagada: um ponto cinza; a cada tecla, o verde acende e se apaga sozinho
            var apagada = Cores.Pintar(new Ellipse { Width = 9, Height = 9 }, Shape.FillProperty, Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
            _luz = Cores.Pintar(new Ellipse { Width = 9, Height = 9, Opacity = 0 }, Shape.FillProperty, Verde);
            var luz = new Grid { Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Assunto, 1, 8, 0), Children = { apagada, _luz } };
            Kit.Dica(luz, "Luz do teclado", "Acende a cada tecla que chega do teclado MIDI. Se ela não acende, o teclado não está mandando nada: confira o cabo e se ele está ligado.");
            // a luz e o que ela quer dizer ficam no alto, na ponta direita
            _estado = Situacao();
            var situacao = Kit.Colunas("Auto", "*"); situacao.Children.Add(luz); situacao.Children.Add(Kit.Em(_estado, 1));
            NoCanto(situacao);

            _lista = Caixa(null, Montar);
            // o lápis troca a lista por uma caixa de texto, no mesmo lugar
            _apelido = Kit.Estilo(new TextBox { MaxLength = Apelidos.Maximo, Height = 32, FontSize = 12, Tag = "Apelido do teclado", Visibility = Visibility.Collapsed }, "FieldBox");
            _apelido.LostKeyboardFocus += (_, _) => Renomeado(true);
            _apelido.PreviewKeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; Renomeado(e.Key == Key.Enter); } };
            _lapis = Kit.Botao("BotaoIcone", Icone.Lapis, null, Renomear); _lapis.Width = _lapis.Height = 32; _lapis.Margin = new Thickness(4, 0, 0, 0);
            Kit.Dica(_lapis, "Renomear", "Dá um apelido a este teclado. Ele aparece na frente do nome de fábrica e continua valendo depois de tirar o cabo ou reiniciar o PC. Vazio, volta só o nome de fábrica.");
            _acao = Kit.Botao("PilulaCurta", null, null, Agir); _acao.Height = 32; _acao.Margin = new Thickness(Junto, 0, 0, 0);
            var escolha = Kit.Colunas("*", "Auto", "Auto"); escolha.Children.Add(_lista); escolha.Children.Add(_apelido); escolha.Children.Add(Kit.Em(_acao, 1)); escolha.Children.Add(Kit.Em(_lapis, 2));

            // a saída tem o mesmo desenho: nome em cima, lista embaixo e um botão na ponta
            var topo = Cabecalho("\uE88E", "Saída MIDI", out var nome);
            nome.Children.Add(Info("Saída MIDI", "O piano que toca junto com as teclas da tela e, sozinho, as músicas do Reprodutor, pela mesma USB. Só aparecem aparelhos MIDI que recebem notas do PC."));
            _estadoDaSaida = Situacao(); _estadoDaSaida.HorizontalAlignment = HorizontalAlignment.Right; topo.Children.Add(Kit.Em(_estadoDaSaida, 1));
            _saida = Caixa(null, MontarSaidas);
            _mudo = Kit.Chave("ChaveMudo", null, null, Calar); _mudo.Width = _mudo.Height = 32; _mudo.Margin = new Thickness(4, 0, 0, 0);
            var saida = Kit.Colunas("*", "Auto"); saida.Children.Add(_saida); saida.Children.Add(Kit.Em(_mudo, 1));
            corpo.Children.Add(new StackPanel { Children = { escolha, Risco(), topo, saida } });
            Mudo();
        }

        static TextBlock Situacao() { var t = Peca.Fraco(); t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.VerticalAlignment = VerticalAlignment.Center; return t; }

        /// <summary>Nada mais vai para o piano, que continua escolhido; o que estava soando lá é solto na hora.</summary>
        void Calar(bool sim) { P.PianoMudo = sim; SynthSettings.Touch(); V.Motor.Pianos.Mudo = sim; Mudo(); Atualizar(); }

        void Mudo()
        {
            bool sim = P.PianoMudo;
            _mudo.IsChecked = sim; _mudo.Content = Kit.Glifo(sim ? Icone.Mudo : Icone.Som, 15);
            if (sim) Kit.Dica(_mudo, "Ativar saída MIDI", "Volta a mandar as notas para o piano físico.");
            else Kit.Dica(_mudo, "Mutar saída MIDI", "Impede o envio de notas para o piano físico sem desconectar o dispositivo.");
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
                SituacaoMidi.Pronto => _pedal ? "Pronto para tocar • Pedal ativo" : "Pronto para tocar",
                SituacaoMidi.Nenhum => "Ligue o teclado pela USB",
                SituacaoMidi.EmUso => "Em uso por outro programa",
                SituacaoMidi.Falhou => "Tire o cabo e ligue de novo",
                _ => "Procurando…",
            };
            string acao = s switch { SituacaoMidi.EmUso or SituacaoMidi.Falhou => "Tentar de novo", SituacaoMidi.Nenhum => "Não apareceu?", _ => null };
            _acao.Content = acao; _acao.Visibility = Peca.Se(acao != null); _lapis.Visibility = Peca.Se(m.Atual != null || acao == null);
            var piano = V.Piano;
            Escrever(_saida, piano != null ? Apelidos.Mostrar(piano, V.Motor.Pianos.Lista) : "Nenhum piano ligado");
            _mudo.IsEnabled = piano != null || P.PianoMudo;
            _estadoDaSaida.Text = P.PianoMudo ? "Mutada" : piano != null && V.Motor.NoPiano.NaoAbriu ? "Em uso por outro programa" : "";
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
        readonly FrameworkElement _porqueDoBloco, _porqueSo;
        const string BlocoLivre = "Quantas amostras o Utilo Synth prepara de cada vez. Quanto menor o número, mais rápido o som sai depois da tecla, e mais o PC trabalha. Se o som estalar, suba um degrau. O Windows usa o valor mais próximo que a sua placa de som aceita.";
        const string Exclusiva = "Envia o áudio direto para o dispositivo, sem passar pelo mixer do Windows, para o som sair o mais rápido possível depois da tecla. Enquanto o Utilo Synth estiver aberto, os outros programas ficam sem som nesse dispositivo.";
        int _menor; string _dito, _agora;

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
            // o "i" encosta no nome; a explicação e o que está valendo agora moram nele
            var nomeSo = (TextBlock)((Grid)_linhaSo).Children[0]; nomeSo.Margin = new Thickness(0);
            ((Grid)_linhaSo).Children.Remove(nomeSo); ((Grid)_linhaSo).Children.Insert(0, Kit.Fila(nomeSo, _porqueSo = Info("Saída exclusiva", Exclusiva)));

            _estado = Peca.Fraco(); _estado.TextWrapping = TextWrapping.NoWrap; _estado.TextTrimming = TextTrimming.CharacterEllipsis; _estado.Margin = new Thickness(Assunto, 0, 0, 0);
            NoCanto(_estado);
            corpo.Children.Add(new StackPanel { Children = { _lista, volume, _linhaRapida, _linhaBloco, _linhaSo } });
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
            _linhaRapida.Visibility = Peca.Se(!P.Avancado); _linhaBloco.Visibility = _linhaSo.Visibility = Peca.Se(P.Avancado); _so.IsChecked = P.Exclusivo;
            Limitar(P.Avancado && e.Exclusivo ? e.MenorBloco : 0);
            _rapida.IsChecked = P.Bloco <= 256; Peca.Marcar(_blocos, Serve(P.Bloco) ? P.Bloco : Array.Find(Preferencias.Blocos, Serve));
            bool trocou = P.SaidaId != null && e.Atual != null && e.Atual.Id != P.SaidaId;
            _estado.Text = e.Erro != null ? "Sem som" : e.Taxa == 0 ? "Abrindo o som…" : $"Atraso: {Math.Max(1, Math.Round(e.AtrasoMs))} ms{((e.Direto ?? e.Atual)?.Bluetooth == true ? " + Bluetooth" : e.Exclusivo ? ", exclusiva" : "")}";
            _estado.ToolTip = e.Erro ?? (e.Taxa == 0 ? null : trocou ? $"{P.SaidaNome} não está ligada. Tocando em {e.Atual.Nome}." : "O som sai em " + (e.Direto ?? e.Atual).Nome);
            // o que está valendo vem depois da explicação, só quando há o que contar
            string agora = !P.Exclusivo || e.Taxa == 0 ? null : e.SemExclusivo ?? (e.Direto != null ? $"Agora o som vai direto para {e.Direto.Nome}." : null);
            if (agora != _agora) { _agora = agora; Kit.Dica(_porqueSo, "Saída exclusiva", agora == null ? Exclusiva : Exclusiva + " " + agora); }
            // um problema novo é dito uma vez, com todas as letras: no alto do cartão só cabe um resumo
            string problema = e.Erro ?? (P.Avancado && P.Exclusivo && e.Taxa > 0 && !e.Exclusivo ? e.SemExclusivo : null);
            if (problema != _dito) { _dito = problema; if (problema != null) V.Dizer(problema, true); }
        }

        /// <summary>Cabe no mínimo do aparelho? O mínimo raramente é um dos cinco números: 144 vale como 128.</summary>
        bool Serve(int bloco) => bloco >= _menor * 0.85;

        /// <summary>
        /// Quando o driver não vai abaixo de um tamanho, só os menores que ele ficam apagados, e o "i" diz por quê. A escolha da pessoa continua
        /// guardada.
        /// </summary>
        void Limitar(int menor)
        {
            if (_menor == menor) return;
            _menor = menor;
            foreach (RadioButton r in ((Panel)_blocos.Child).Children) r.IsEnabled = Serve((int)r.Tag);
            Kit.Dica(_porqueDoBloco, "Bloco de som", menor == 0 ? BlocoLivre : $"Nesta saída, o driver não aceita blocos menores que {menor} amostras no modo exclusivo. Os menores ficam apagados, porque o som estalaria.");
        }
    }
}
