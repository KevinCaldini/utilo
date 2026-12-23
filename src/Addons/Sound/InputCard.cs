using System;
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
            _gate = Circulo("Noise Gate", 0, Canal.GateMax, x => C.Gate = x);
            _comp = Circulo("Comp", 0, Canal.CompMax, x => C.Comp = x);
            _mono = Mono(s => C.Mono = s);
            _solo = Solo(s => C.Solo = s);
            _mudo = Mudo("deste microfone", s => C.Mudo = s);
            _som = new BotaoUtiloSound(this);
            Montar(ComBotoes(new GrupoDeDials(_ganho) { Reserva = LarguraDosDials, Embaixo = true }.Com(_gate, 0.47, -0.265).Com(_comp, 0.47, 0.265), new[] { _mono, _solo, _mudo }, _som));
        }

        protected override string Nome()
        {
            var a = Motor.Catalogo.Resolver(C.AparelhoId, C.AparelhoNome, true);
            return Nomes.Curto(a?.Nome ?? C.AparelhoNome) ?? (C.AparelhoId == null ? null : "Microfone padrão");
        }

        protected override (string, bool) Situacao() => C.Medidor.Situacao switch
        {
            Sound.Situacao.Desconectado => ("Desconectado", true),
            Sound.Situacao.Erro => ("O Windows não liberou este microfone", true),
            Sound.Situacao.Parado when C.Medidor.Detalhe == "reservado" => ("Bluetooth: abre quando for usado", false),
            Sound.Situacao.Ativo when Bluetooth.NoModoDeChamada(Aparelho, C.Medidor.Taxa) => ("Bluetooth: o fone passa para som de chamada", true),
            _ => (null, false),
        };

        Aparelho Aparelho => Motor.Catalogo.Resolver(C.AparelhoId, C.AparelhoNome, true);
        protected override string Explicacao() => Aparelho is { Bluetooth: true } ? Bluetooth.Porque : null;

        protected override void EscolherOrigem(FrameworkElement alvo) => Suspensa.Abrir(alvo, 300, s =>
        {
            var cat = Motor.Catalogo;
            var padrao = cat.Resolver(Catalogo.Padrao, null, true);
            s.Item("Padrão do Windows", C.AparelhoId == Catalogo.Padrao, () => Usar(Catalogo.Padrao, null), Nomes.Curto(padrao?.Nome) ?? "Nenhum microfone ligado");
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
