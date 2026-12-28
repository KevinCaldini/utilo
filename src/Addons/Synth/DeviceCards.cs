using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>Entrada (MIDI): só teclados e outros aparelhos MIDI. Microfone nenhum aparece aqui, porque a lista vem das portas MIDI do Windows.</summary>
    sealed class InputCard : Card
    {
        static readonly Color Verde = Color.FromRgb(0x5E, 0xD8, 0x7A);
        readonly Button _lista, _acao;
        readonly TextBlock _estado;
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
            _estado = Peca.Fraco(); _estado.VerticalAlignment = VerticalAlignment.Center;
            _acao = Kit.Botao("PilulaCurta", null, null, Agir); _acao.Height = 26; _acao.Margin = new Thickness(8, 0, 0, 0);
            var linha = Kit.Colunas("*", "Auto"); linha.MinHeight = 32; linha.Margin = new Thickness(0, 8, 0, 0);
            linha.Children.Add(_estado); linha.Children.Add(Kit.Em(_acao, 1));
            corpo.Children.Add(new StackPanel { Children = { _lista, linha } });
        }

        void Montar(Suspensa s)
        {
            var m = V.Motor.Midi;
            if (m.Lista.Count == 0) { s.Nota("Nenhum teclado MIDI ligado. Ele aparece aqui sozinho quando você conectar o cabo."); return; }
            foreach (var t in m.Lista) s.Item(t.Nome, t == m.Atual, () => { P.MidiId = t.Id; P.MidiNome = t.Nome; SynthSettings.Touch(); m.Ligar(t.Id, t.Nome); });
        }

        void Agir()
        {
            if (V.Motor.Midi.Situacao is SituacaoMidi.EmUso or SituacaoMidi.Falhou) V.Motor.Reler(); else V.Gaveta(true);
        }

        public override void Atualizar()
        {
            var m = V.Motor.Midi; var s = m.Situacao;
            Escrever(_lista, m.Atual?.Nome ?? (s == SituacaoMidi.Nenhum ? "Nenhum teclado ligado" : "Procurando…"));
            _estado.Text = s switch
            {
                SituacaoMidi.Pronto => "Pronto para tocar.",
                SituacaoMidi.Nenhum => "Ligue o teclado pela USB. Enquanto isso, toque com o mouse.",
                SituacaoMidi.EmUso => "Outro programa está usando este teclado.",
                SituacaoMidi.Falhou => "O teclado não abriu. Tire o cabo e ligue de novo.",
                _ => "Procurando teclados…",
            };
            string acao = s switch { SituacaoMidi.EmUso or SituacaoMidi.Falhou => "Tentar de novo", SituacaoMidi.Nenhum => "Não apareceu?", _ => null };
            _acao.Content = acao; _acao.Visibility = Peca.Se(acao != null);
        }

        /// <summary>Chegou uma tecla.</summary>
        public void Piscar() => _luz.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
    }

    /// <summary>Saída (Áudio): todas as saídas de som do Windows, o volume e a rapidez.</summary>
    sealed class OutputCard : Card
    {
        readonly Button _lista;
        readonly Slider _volume;
        readonly CheckBox _rapida;
        readonly FrameworkElement _linhaRapida;
        readonly StackPanel _linhaBloco;
        readonly Border _blocos;
        readonly TextBlock _estado;

        public OutputCard(UtiloSynthView v) : base(v, Icone.Som, "Saída (Áudio)", out var corpo)
        {
            _lista = Caixa(null, Montar);
            _volume = Peca.Barra("Volume", 0, 100, x => { P.Volume = x / 100; SynthSettings.Touch(); V.Motor.Volume(P.Volume); }, out var volume, x => Math.Round(x) + "%");
            ((FrameworkElement)volume).Margin = new Thickness(0, 12, 0, 0);
            Peca.Por(_volume, P.Volume * 100);

            _rapida = Peca.Interruptor("Baixa latência", true, sim => Bloco(sim ? Preferencias.BlocoRapido : Preferencias.BlocoFolgado), out _linhaRapida);
            _linhaRapida.Margin = new Thickness(0, 8, 0, 0);
            Kit.Dica(_linhaRapida, "Baixa latência", "O som sai quase junto com a tecla. Se ele estalar ou falhar neste PC, desligue: o som sai um pouco depois, com mais folga.");

            _blocos = Peca.Partes<int>("Bloco", 4, Bloco, Array.ConvertAll(Preferencias.Blocos, n => (n, n.ToString(), (Func<RadioButton, RadioButton>)null)));
            _linhaBloco = new StackPanel { Children = { Rotulo("Bloco de som (latência)", "Quantas amostras o Utilo Synth prepara de cada vez. Quanto menor o número, mais rápido o som sai depois da tecla, e mais o PC trabalha. Se o som estalar, suba um degrau. O Windows usa o valor mais próximo que a sua placa de som aceita."), _blocos } };

            _estado = Peca.Fraco(); _estado.Margin = new Thickness(0, 10, 0, 0);
            corpo.Children.Add(new StackPanel { Children = { _lista, volume, _linhaRapida, _linhaBloco, _estado } });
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
            _linhaRapida.Visibility = Peca.Se(!P.Avancado); _linhaBloco.Visibility = Peca.Se(P.Avancado);
            _rapida.IsChecked = P.Bloco <= 256; Peca.Marcar(_blocos, P.Bloco);
            bool trocou = P.SaidaId != null && e.Atual != null && e.Atual.Id != P.SaidaId;
            _estado.Text = e.Erro ?? (e.Taxa == 0 ? "Abrindo o som…"
                : e.Atual.Bluetooth ? "Fones Bluetooth atrasam o som. Para tocar, prefira um fone com fio."
                : trocou ? $"{P.SaidaNome} não está ligada. Tocando em {e.Atual.Nome}."
                : $"O som sai cerca de {Math.Max(1, Math.Round(e.AtrasoMs))} ms depois da tecla.");
        }
    }
}
