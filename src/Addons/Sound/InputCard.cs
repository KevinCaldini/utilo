using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Utilo.Addons.Sound
{
    /// <summary>Dispositivo de Entrada (E1, E2...): microfone com ganho, Noise Gate, Comp e envio ao Utilo Sound.</summary>
    sealed class CartaoEntrada : Cartao
    {
        readonly RotaryDial _ganho;
        readonly CirculoDial _gate, _comp;
        readonly ToggleButton _mono, _solo, _mudo;
        readonly BotaoUtiloSound _som;

        public CartaoEntrada(SoundView v, Canal c) : base(v, c)
        {
            _ganho = DialGanho();
            _gate = NoiseGate(x => C.Gate = x);
            _comp = Compressor(x => C.Comp = x);
            _mono = Mono(s => C.Mono = s);
            _solo = Solo(s => C.Solo = s);
            _mudo = Mudo("deste microfone", s => C.Mudo = s);
            _som = new BotaoUtiloSound(this);
            Montar(ComBotoes(new GrupoDeDials(_ganho) { Reserva = LarguraDosDials, Embaixo = true }.Com(_gate, 0.47, -0.265).Com(_comp, 0.47, 0.265), new[] { _mono, _solo, _mudo }, _som));
        }

        protected override string Nome()
        {
            var a = Motor.Catalogo.Resolver(C.AparelhoId, C.AparelhoNome, true);
            return Nomes.Curto(a?.Nome ?? C.AparelhoNome) ;
        }

        protected override (string, bool) Situacao() => C.Medidor.Situacao switch
        {
            Sound.Situacao.Desconectado => ("Desconectado", true),
            Sound.Situacao.Erro => ("O Windows não liberou este microfone", true),
            _ when NoMesmoCabo => ("Voz dobrada: o Windows usa o mesmo cabo", true),
            Sound.Situacao.Parado when C.Medidor.Detalhe == "reservado" => ("Bluetooth: abre quando for usado", false),
            Sound.Situacao.Ativo when Bluetooth.NoModoDeChamada(Aparelho, C.Medidor.Taxa) => ("Bluetooth: o fone passa para som de chamada", true),
            _ => (null, false),
        };

        Aparelho Aparelho => Motor.Catalogo.Resolver(C.AparelhoId, C.AparelhoNome, true);
        protected override object Explicacao() => NoMesmoCabo ? _dobrada ??= Kit.Dica("A sua voz pode sair dobrada",
                "O cabo virtual gratuito é um só. Com ele também como saída de som do Windows, a sua voz entra no som do PC: gravações de tela e chamadas podem ouvi-la duas vezes.",
                "No Windows, deixe a saída de som no seu fone ou caixa. Dá para voltar em Configurações, no alto da mesa.",
                $"No Dispositivo de Saída, abra Monitorar e marque \"{CartaoSaida.PcNome}\" para ouvir o PC em outro aparelho.")
            : Aparelho is { Bluetooth: true } ? Bluetooth.Porque : null;
        ToolTip _dobrada;

        /// <summary>O microfone vai para o mesmo cabo em que o Windows toca tudo: quem grava o som do PC grava a voz junto.</summary>
        bool NoMesmoCabo => C.UtiloSound && C.AparelhoId != null && Motor.Catalogo.PadraoDoWindows(false)?.Cabo is { } dele && Motor.Catalogo.ResolverCabo(C.CaboId)?.Nome == dele;

        protected override void EscolherOrigem(FrameworkElement alvo) => Suspensa.Abrir(alvo, 300, s =>
        {
            var cat = Motor.Catalogo;
            if (!cat.Microfones.Any()) s.Nota("Nenhum microfone ligado.");
            foreach (var a in cat.Microfones) s.Item(a.Nome, C.AparelhoId == a.Id, () => Usar(a.Id, a.Nome), a.Bluetooth ? "Bluetooth: em uso, o fone perde qualidade" : null);
            s.Item("Nenhum", C.AparelhoId == null, () => Usar(null, null));
        });

        void Usar(string id, string nome) { C.AparelhoId = id; C.AparelhoNome = nome; Mudou(); V.Sincronizar(null); }

        public override void Atualizar()
        {
            base.Atualizar();
            _ganho.Valor = C.Ganho; _gate.Valor = C.Gate; _comp.Valor = C.Comp;
            _mono.IsChecked = C.Mono; _solo.IsChecked = C.Solo; _mudo.IsChecked = C.Mudo;
            _som.Atualizar();
        }

        public override void Quadro(double dt)
        {
            var l = C.Medidor.Ler();
            _ganho.Alimentar(Math.Max(l.PicoE, l.PicoD)); _gate.Alimentar(l.Gate); _comp.Alimentar(l.Comp);
            _ganho.Quadro(dt); _gate.Quadro(dt); _comp.Quadro(dt);
        }
    }
}
