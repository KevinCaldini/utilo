using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Utilo.Addons.Sound
{
    /// <summary>Hardware Input (E1, E2...): microfone com ganho, Noise Gate, Comp, apertar para falar e envio ao Utilo Sound.</summary>
    sealed class CartaoEntrada : Cartao
    {
        readonly RotaryDial _ganho, _gate, _comp;
        readonly ToggleButton _mono, _solo, _mudo;
        readonly BotaoUtiloSound _som;
        readonly Button _tecla;
        bool _gravando;
        DateTime _parou;

        public CartaoEntrada(SoundView v, Canal c) : base(v, c)
        {
            _ganho = DialGanho(150);
            _gate = Dial(80, 0, Canal.GateMax, RotaryDial.Liquido.Azul, 0.5, x => x.ToString("0.#", RotaryDial.PtBr), null, x => C.Gate = x);
            _comp = Dial(58, 0, Canal.CompMax, RotaryDial.Liquido.Azul, 0.5, x => x.ToString("0.#", RotaryDial.PtBr), null, x => C.Comp = x);
            _mono = Alternar("Mono", s => C.Mono = s);
            _solo = Alternar("Solo", s => C.Solo = s);
            _mudo = Alternar("Mudo", s => C.Mudo = s);

            var meio = new Grid();
            meio.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); meio.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            meio.VerticalAlignment = VerticalAlignment.Center;
            meio.HorizontalAlignment = HorizontalAlignment.Center;
            var g = ComRotulo(_gate, "Noise Gate"); g.Margin = new Thickness(18, 0, 0, 2);
            var k = ComRotulo(_comp, "Comp"); k.HorizontalAlignment = HorizontalAlignment.Left;
            meio.Children.Add(g); meio.Children.Add(Kit.Em(k, 0, 1));

            var corpo = Kit.Colunas("Auto", "*", "84");
            corpo.Height = 172;
            corpo.Children.Add(_ganho);
            corpo.Children.Add(Kit.Em(meio, 1));
            corpo.Children.Add(Kit.Em(Pilha(_mono, _solo, _mudo), 2));

            _som = new BotaoUtiloSound(this);
            _tecla = Kit.Botao("Pill", Icone.Tecla, "Apertar para falar", Tecla);
            _tecla.Height = 34; _tecla.Margin = new Thickness(6, 0, 0, 0);
            var pe = Kit.Colunas("*", "Auto");
            pe.Children.Add(_som); pe.Children.Add(Kit.Em(_tecla, 1));

            var tudo = new StackPanel();
            tudo.Children.Add(Cabecalho); corpo.Margin = new Thickness(0, 2, 0, 6); tudo.Children.Add(corpo); tudo.Children.Add(pe);
            Content = tudo;
            Atualizar();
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
            _ => (null, false),
        };

        protected override void EscolherOrigem(FrameworkElement alvo) => Suspensa.Abrir(alvo, 300, s =>
        {
            var cat = Motor.Catalogo;
            var padrao = cat.Resolver(Catalogo.Padrao, null, true);
            s.Item("Padrão do Windows", C.AparelhoId == Catalogo.Padrao, () => Usar(Catalogo.Padrao, null), Nomes.Curto(padrao?.Nome) ?? "Nenhum microfone ligado");
            foreach (var a in cat.Microfones) s.Item(a.Nome, C.AparelhoId == a.Id, () => Usar(a.Id, a.Nome));
            s.Item("Nenhum", C.AparelhoId == null, () => Usar(null, null));
        });

        void Usar(string id, string nome) { C.AparelhoId = id; C.AparelhoNome = nome; Mudou(); V.Sincronizar(null); }

        // ---------------- apertar para falar ----------------

        void Tecla()
        {
            // o clique que cancelou a gravação da tecla não começa outra
            if ((DateTime.Now - _parou).TotalMilliseconds < 250) return;
            if (C.TeclaFalar == 0) { GravarTecla(); return; }
            Suspensa.Abrir(_tecla, 200, s =>
            {
                s.Titulo("Apertar para falar: " + Teclado.Texto(C.TeclaFalarMods, C.TeclaFalar));
                s.Item("Trocar tecla", false, GravarTecla);
                s.Item("Desligar", false, () => { C.TeclaFalar = C.TeclaFalarMods = 0; Mudou(); V.Sincronizar(null); });
            }, true);
        }

        void GravarTecla()
        {
            _gravando = true;
            _tecla.ToolTip = null;
            Gravador.Iniciar(_ => _tecla.Content = Kit.Meio("Aperte a tecla…"),
                (mods, vk) => { _gravando = false; C.TeclaFalarMods = mods; C.TeclaFalar = vk; Mudou(); V.Sincronizar(null); Atualizar(); },
                () => { _gravando = false; _parou = DateTime.Now; Atualizar(); });
        }

        public override void Atualizar()
        {
            base.Atualizar();
            _ganho.Valor = C.Ganho; _gate.Valor = C.Gate; _comp.Valor = C.Comp;
            _mono.IsChecked = C.Mono; _solo.IsChecked = C.Solo; _mudo.IsChecked = C.Mudo;
            _som.Atualizar();
            if (_gravando) return;
            _tecla.Content = C.TeclaFalar == 0 ? Kit.Glifo(Icone.Tecla) : Kit.Meio(Teclado.Texto(C.TeclaFalarMods, C.TeclaFalar));
            _tecla.ToolTip = "Apertar para falar";
            // com o convite do VB-CABLE na mesma linha, a tecla dá o lugar
            _tecla.Visibility = C.UtiloSound && !Motor.Catalogo.TemCabo && C.TeclaFalar == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        public override void Quadro(double dt)
        {
            var l = C.Medidor.Ler();
            _ganho.Alimentar(Kit.Altura(Math.Max(l.PicoE, l.PicoD))); _gate.Alimentar(l.Gate); _comp.Alimentar(l.Comp);
            _ganho.Quadro(dt); _gate.Quadro(dt); _comp.Quadro(dt);
        }
    }
}
