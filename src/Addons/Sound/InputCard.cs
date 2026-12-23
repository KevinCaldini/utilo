using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Utilo.Addons.Sound
{
    /// <summary>Dispositivo de Entrada (E1, E2...): microfone com ganho, Noise Gate, Comp, Supressor e envio ao Utilo Sound.</summary>
    sealed class CartaoEntrada : Cartao
    {
        readonly RotaryDial _ganho;
        readonly CirculoDial _gate, _comp, _supressor;
        readonly ToggleButton _mono, _solo, _mudo;
        readonly BotaoUtiloSound _som;

        public CartaoEntrada(SoundView v, Canal c) : base(v, c)
        {
            _ganho = DialGanho();
            _gate = NoiseGate(x => C.Gate = x);
            _comp = Compressor(x => C.Comp = x);
            _supressor = SupressorDeRuido(x => C.Supressor = Math.Round(x));
            _mono = Mono(s => C.Mono = s);
            _solo = Solo(s => C.Solo = s);
            _mudo = Mudo("deste microfone", s => C.Mudo = s);
            _som = new BotaoUtiloSound(this);
            Montar(ComBotoes(new GrupoDeDials(_ganho) { Reserva = LarguraDosDials, Embaixo = true }.Com(_gate, 0.31, -0.345).Com(_comp, 0.31, 0).Com(_supressor, 0.31, 0.345), new[] { _mono, _solo, _mudo }, _som));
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
            _ when AvisoDoCabo(C) is { } aviso => (aviso, true),
            _ when C.Supressor > 0 && Supressor.Falhou => ("O Supressor não funciona neste PC", true),
            _ when NoMesmoCabo => ("Voz dobrada: o Windows usa o mesmo cabo", true),
            Sound.Situacao.Parado when C.Medidor.Detalhe == "reservado" => ("Bluetooth: abre quando for usado", false),
            Sound.Situacao.Ativo when Bluetooth.NoModoDeChamada(Aparelho, C.Medidor.Taxa) => ("Bluetooth: o fone passa para som de chamada", true),
            _ => (null, false),
        };

        /// <summary>Por que a voz não está chegando ao microfone virtual (nulo: está, ou o Utilo Sound está desligado neste cartão).</summary>
        internal static string AvisoDoCabo(Canal c)
        {
            if (!c.UtiloSound || !c.TemFonte || Motor.Catalogo.ResolverCabo(c.CaboId) is not { } cabo) return null;
            if (Motor.MedidorDoCabo(cabo.Nome).Situacao is Sound.Situacao.Erro or Sound.Situacao.Desconectado) return "O Windows não liberou o microfone virtual";
            if (cabo.Saida == null) return "O microfone virtual está desativado no Windows";
            return Motor.MicrofoneVirtualMudo ? "O microfone virtual está mudo no Windows" : Motor.VozRetida ? "O Windows está calando o Utilo: veja o misturador de volume" : null;
        }

        Aparelho Aparelho => Motor.Catalogo.Resolver(C.AparelhoId, C.AparelhoNome, true);
        protected override object Explicacao() => NoMesmoCabo ? _dobrada ??= Kit.Dica("A sua voz pode sair dobrada",
                $"O Windows está tocando em \"{GuiaDoCabo.Ponta(Motor.Catalogo.PadraoDoWindows(false), NomesDoCabo.Interna)}\", o mesmo cabo que leva a sua voz ao Discord e aos jogos. Quem ouve o microfone virtual recebe o som do PC junto.",
                "Em Configurações, no alto da mesa, defina o HI-FI Cable como saída de som.",
                "Ou escolha o seu fone ou caixa como saída no Windows.")
            : Aparelho is { Bluetooth: true } ? Bluetooth.Porque : null;
        ToolTip _dobrada;

        /// <summary>
        /// O microfone vai para o mesmo cabo em que o Windows toca tudo. É a rede de segurança de quem escolheu a CABLE Input como
        /// saída: com o HI-FI Cable, um fone ou uma caixa, some sozinho (sempre lido do estado de agora, nada fica guardado).
        /// </summary>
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
            _ganho.Valor = C.Ganho; _gate.Valor = C.Gate; _comp.Valor = C.Comp; _supressor.Valor = C.Supressor;
            _mono.IsChecked = C.Mono; _solo.IsChecked = C.Solo; _mudo.IsChecked = C.Mudo;
            _som.Atualizar();
        }

        public override void Quadro(double dt)
        {
            var l = C.Medidor.Ler();
            _ganho.Alimentar(Math.Max(l.PicoE, l.PicoD)); _gate.Alimentar(l.Gate); _comp.Alimentar(l.Comp); _supressor.Alimentar(l.Ruido);
            _ganho.Quadro(dt); _gate.Quadro(dt); _comp.Quadro(dt); _supressor.Quadro(dt);
        }
    }
}
