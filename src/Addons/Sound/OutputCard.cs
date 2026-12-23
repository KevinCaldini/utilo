using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>Dispositivo de Saída (S1, S2...): ocupa as duas colunas, com nível, equalizador, modo e o que ele monitora.</summary>
    sealed class CartaoSaida : Cartao
    {
        readonly RotaryDial _ganho;
        readonly CirculoDial _graves, _medios, _agudos;
        readonly ToggleButton _mudo, _eq, _mono;
        const double Barra = 30, VaoDasBarras = 6, VaoDoSelo = 8, Vao = 10;
        readonly BarrasDeNivel _barras = new(true) { Vao = VaoDasBarras };
        readonly TextBlock _estado = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _pico = Kit.Fixos(new TextBlock { Text = Kit.SemSom, FontSize = 12, Width = 64, VerticalAlignment = VerticalAlignment.Center });
        readonly CaixaDoLimitador _teto = new();
        readonly Button _modo, _monitorar;
        readonly Grid _bandas;
        TextBlock _info;
        float _maior, _reduz, _doWindows; double _desde;
        bool _windowsToca;

        static readonly (ModoSaida Modo, string Nome, string Explica)[] Modos =
        {
            (ModoSaida.Normal, "Normal", "Estéreo, cada lado no seu lugar"),
            (ModoSaida.MixDown, "Mix Down", "Soma os dois lados e toca igual em ambos"),
            (ModoSaida.StereoRepeat, "Stereo Repeat", "Repete o estéreo em todas as caixas"),
            (ModoSaida.UpMix, "Up Mix", "Espalha o estéreo para 5.1 ou 7.1"),
            (ModoSaida.InverterLR, "L/R Reverse", "Troca o lado esquerdo pelo direito"),
            (ModoSaida.Composite, "Composite", "Cada entrada sozinha em um canal"),
        };

        public CartaoSaida(SoundView v, Canal c) : base(v, c)
        {
            _ganho = DialGanho();
            // mexer no equalizador já o liga
            void Ligar() { if (!C.Eq) { C.Eq = true; Atualizar(); } }
            _graves = Graves(x => { C.Graves = x; Ligar(); }); _medios = Medios(x => { C.Medios = x; Ligar(); }); _agudos = Agudos(x => { C.Agudos = x; Ligar(); });
            _mudo = Mudo("desta saída", s => C.Mudo = s);
            _eq = Kit.Dica(Alternar("EQ", Kit.Glifo(Icone.Eq), s => { C.Eq = s; Atualizar(); }), "Equalizador", "Liga ou desliga os Graves, Médios e Agudos desta saída. Desligado, os valores ficam guardados.");
            _mono = Mono(s => C.Mono = s);

            // o estado, as duas barras deitadas e os números numa caixa só, que ocupa o meio do cartão
            // o rodapé: o Pico na linha dos selos L e R, o Limitador na ponta das barras. As larguras são fixas, então nada anda
            // quando o número muda
            var numeros = Kit.Colunas("Auto", "*", "Auto");
            numeros.Margin = new Thickness(0, Vao, 0, 0);
            numeros.Children.Add(Rotulado("Pico", _pico)); numeros.Children.Add(Kit.Em(Rotulado("Limitador", _teto), 2));
            var rodape = new StackPanel(); rodape.Children.Add(Kit.Divisor()); rodape.Children.Add(numeros);
            _teto.Mudou += x => { C.Teto = x; Mudou(); };
            // cada barra com o selo do lado dela; em janela baixa, são elas que cedem altura
            var barras = Kit.Colunas("Auto", "*");
            barras.MaxHeight = 2 * Barra + VaoDasBarras; barras.Margin = new Thickness(0, Vao, 0, Vao);
            foreach (var h in new[] { new GridLength(1, GridUnitType.Star), new GridLength(VaoDasBarras), new GridLength(1, GridUnitType.Star) }) barras.RowDefinitions.Add(new RowDefinition { Height = h });
            barras.Children.Add(Selo("L", "Lado esquerdo do fone")); barras.Children.Add(Kit.Em(Selo("R", "Lado direito do fone"), 0, 2));
            Grid.SetRowSpan(_barras, 3); barras.Children.Add(Kit.Em(_barras, 1));
            // a soma exata das três linhas: em janela alta a caixa para aqui, com a mesma folga em volta de tudo
            _estado.Height = 17;
            const double Alto = 17 + Vao + 2 * Barra + VaoDasBarras + Vao + 1 + Vao + 24;
            var dentro = new Grid { MaxHeight = Alto };
            foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) dentro.RowDefinitions.Add(new RowDefinition { Height = h });
            dentro.Children.Add(_estado); dentro.Children.Add(Kit.Em(barras, 0, 1)); dentro.Children.Add(Kit.Em(rodape, 0, 2));
            var nivel = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(14, 10, 14, 14), Margin = new Thickness(20, 0, 20, 0), MaxHeight = Alto + 26, Child = dentro };
            Cores.Pintar(nivel, BackgroundProperty, Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)); Cores.Pintar(nivel, BorderBrushProperty, Tokens.CartaoBorda);

            // três círculos iguais, encostados na direita como o dial de ganho na esquerda
            _bandas = Kit.Colunas("*", "10", "*", "10", "*");
            _bandas.Width = 3 * 124 + 20;
            _bandas.Children.Add(_graves); _bandas.Children.Add(Kit.Em(_medios, 2)); _bandas.Children.Add(Kit.Em(_agudos, 4));

            _modo = Kit.Botao("Caixa", "", null, () => Suspensa.Abrir(_modo, 270, s =>
            {
                foreach (var x in Modos) s.Item(x.Nome, C.Modo == x.Modo, () => { C.Modo = x.Modo; Mudou(); V.Sincronizar(null); }, x.Explica);
            }, true));
            _monitorar = Kit.Botao("Caixa", "", null, () => Suspensa.Abrir(_monitorar, 270, s =>
            {
                var cat = Motor.Catalogo;
                if (cat.HiFi?.Saida != null || C.OuvirHiFi)
                    s.Marcar(null, HiFiNome, C.OuvirHiFi, sim => { C.OuvirHiFi = sim; Mudou(); V.Sincronizar(null); },
                        C.AparelhoId == null ? "Escolha antes o aparelho deste card" : cat.WindowsNoHiFi ? "O som do Windows, separado da sua voz" : "Defina a saída de som em Configurações para ouvir aqui",
                        C.OuvirHiFi || C.AparelhoId != null && Aparelho?.Cabo == null);
                s.Marcar(null, PcNome, C.OuvirPc, sim => { C.OuvirPc = sim; Mudou(); V.Sincronizar(null); },
                    JaTocaOPc ? JaToca : C.AparelhoId == null ? "Escolha antes o aparelho deste card" : cat.WindowsNoHiFi ? "É o mesmo som da opção de cima" : "Tudo o que toca em " + (Nomes.Curto(Motor.Catalogo.PadraoDoWindows(false)?.Nome) ?? "nenhuma saída"),
                    C.OuvirPc || !JaTocaOPc && C.AparelhoId != null && !cat.WindowsNoHiFi);
                bool algum = false;
                foreach (var (tipo, titulo) in new[] { (TipoCanal.Entrada, Pagina.Rotulo(TipoCanal.Entrada).Nome), (TipoCanal.Virtual, Pagina.Rotulo(TipoCanal.Virtual).Nome) })
                {
                    // só o que está em uso (mais o que já estiver marcado, para dar para desmarcar)
                    var ativos = Store.Mesa.Ativos(tipo).Where(f => f.TemFonte || C.Monitora.Contains(f.Id)).ToList();
                    if (ativos.Count == 0) continue;
                    algum = true;
                    s.Titulo(titulo);
                    foreach (var f in ativos) s.Marcar(f.Id, V.NomeDe(f), C.Monitora.Contains(f.Id), sim =>
                    {
                        C.Monitora.Remove(f.Id);
                        if (sim) C.Monitora.Add(f.Id);
                        // na ordem dos cartões: é ela que decide o canal de cada um no Composite
                        C.Monitora = Store.Mesa.De(TipoCanal.Entrada).Concat(Store.Mesa.De(TipoCanal.Virtual)).Select(x => x.Id).Where(C.Monitora.Contains).ToList();
                        Mudou(); V.Sincronizar(null);
                    });
                }
                if (!algum) s.Nota("Nenhuma entrada em uso.");
            }, true));
            Kit.Dica(_monitorar, "Monitorar", "Escolha quais microfones ou entradas virtuais você quer ouvir neste fone ou caixa.",
                "Marque E1 para ouvir o retorno da sua voz.", "Marque EV1 para ouvir, por exemplo, um MP3 em looping.",
                $"Marque \"{HiFiNome}\" para ouvir o PC. Dá para marcar em quantas saídas quiser.", $"Sem o HI-FI Cable, use \"{PcNome}\" para ouvir aqui o que o Windows toca em outro aparelho.", "Desmarque para parar de ouvir. O som continua indo para o Utilo Sound.");
            // a barra de baixo: cinco botões da mesma largura, alinhados entre si
            var barra = Kit.Colunas("*", "6", "*", "6", "*", "6", "*", "6", "*");
            barra.Margin = new Thickness(0, 12, 0, 0);
            var itens = new FrameworkElement[] { _mudo, _eq, _mono, _modo, _monitorar };
            for (int i = 0; i < itens.Length; i++) { itens[i].Height = 34; barra.Children.Add(Kit.Em(itens[i], i * 2)); }

            var cima = Kit.Colunas("Auto", "*", "Auto");
            cima.Children.Add(new GrupoDeDials(_ganho)); cima.Children.Add(Kit.Em(nivel, 1)); cima.Children.Add(Kit.Em(_bandas, 2));

            var corpo = new Grid();
            corpo.RowDefinitions.Add(new RowDefinition()); corpo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            corpo.Children.Add(cima); corpo.Children.Add(Kit.Em(barra, 0, 1));
            Montar(corpo);
        }

        protected override UIElement[] Extras() => new UIElement[] { _info = Info(V) };

        /// <summary>O som do PC pelo HI-FI Cable: uma captura só, dividida por todas as saídas que marcarem.</summary>
        internal const string HiFiNome = "Saída do PC (HI-FI Cable)";
        /// <summary>O som do PC direto do Windows, sem cabo virtual nem cartão de Entrada Virtual.</summary>
        internal const string PcNome = "Todo o áudio do PC (WASAPI)";
        const string JaToca = "Já está tocando como saída padrão do Windows";

        /// <summary>Este aparelho é a saída padrão do Windows: o som do PC já sai nele, e tocá-lo de novo daria eco.</summary>
        bool JaTocaOPc => Aparelho is { } a && Motor.Catalogo.PadraoDoWindows(false)?.Id == a.Id;

        /// <summary>"Modo  Normal": o nome apagado e a escolha na mesma linha.</summary>
        static TextBlock Escolha(string nome, string valor)
        {
            var t = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            t.Inlines.Add(Cores.Pintar(new System.Windows.Documents.Run(nome + "   "), Tokens.TextoFraco));
            t.Inlines.Add(new System.Windows.Documents.Run(valor));
            return t;
        }

        /// <summary>O quadradinho ao lado da barra, no tom dos botões.</summary>
        static Border Selo(string letra, string dica)
        {
            var b = new Border
            {
                Width = Barra, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, VaoDoSelo, 0), ToolTip = dica,
                Child = new TextBlock { Text = letra, FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            Cores.Pintar(b, BackgroundProperty, Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)); Cores.Pintar(b, BorderBrushProperty, Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
            return b;
        }

        static StackPanel Rotulado(string nome, UIElement valor)
        {
            var r = Kit.Texto(nome, "Rotulo"); r.FontSize = 12; r.Margin = new Thickness(0, 0, 8, 0); r.VerticalAlignment = VerticalAlignment.Center;
            // a mesma altura nos dois, a da caixinha: os quatro textos ficam na mesma linha, sem meio pixel de diferença
            var f = Kit.Fila(r, valor); f.Height = 24;
            return f;
        }

        protected override string Nome()
        {
            var a = Motor.Catalogo.Resolver(C.AparelhoId, C.AparelhoNome, false);
            return Nomes.Curto(a?.Nome ?? C.AparelhoNome) ;
        }

        Aparelho Aparelho => Motor.Catalogo.Resolver(C.AparelhoId, C.AparelhoNome, false);

        protected override (string, bool) Situacao()
        {
            var bt = NoBluetooth();
            if (bt is (_, true)) return bt.Value;
            if (Aparelho is { HiFi: true }) return ("Este é o cabo do som do PC: escolha o seu fone", true);
            if (Aparelho?.Cabo != null && (C.Monitora.Count > 0 || C.OuvirPc)) return ("Vai para quem ouve o microfone virtual", true);
            bool ouveHiFi = C.OuvirHiFi || C.OuvirPc && Motor.Catalogo.WindowsNoHiFi;
            if (ouveHiFi && Motor.Catalogo.TaxasDiferentes) return ("HI-FI Cable com taxas diferentes: veja Configurações", true);
            if (ouveHiFi && Motor.MedidorDoHiFi.Situacao is Sound.Situacao.Erro or Sound.Situacao.Desconectado) return ("O Windows não liberou o HI-FI Cable", true);
            if (ouveHiFi && Motor.SaidaDoPcMuda) return ("O volume do Windows está mudo", true);
            if (C.OuvirPc && JaTocaOPc) return (JaToca, false);
            if (C.OuvirPc && Motor.MedidorDoPc.Situacao == Sound.Situacao.Erro) return ("O Windows não liberou o áudio do PC", true);
            // o som do PC entra no cabo e não sai em lugar nenhum: o silêncio tem de dizer por quê
            if (!ouveHiFi && Aparelho != null && Motor.Catalogo.AlgoNoHiFi && !Store.Mesa.AlguemOuveOPc(Motor.Catalogo)) return ("Para ouvir o PC, marque a Saída do PC em Monitorar", true);
            return bt ?? (null, false);
        }

        (string, bool)? NoBluetooth() => C.Medidor.Situacao != Sound.Situacao.Ativo ? null
            : Bluetooth.Avisar(Aparelho, C.Medidor.Taxa, Store.Mesa.Ativos(TipoCanal.Entrada).Where(e => C.Monitora.Contains(e.Id) || Aparelho?.Bluetooth == true)
                .Select(e => (Motor.Catalogo.Resolver(e.AparelhoId, e.AparelhoNome, true), e.Medidor.Taxa, e.Id)));

        protected override object Explicacao() => NoBluetooth() is (_, true) ? Bluetooth.Porque
            : Aparelho is { Cabo: not null, HiFi: false } ? "Este aparelho é o próprio cabo virtual: o que estiver marcado no Monitorar\nsai no microfone virtual, mesmo com o botão Utilo Sound desligado." : null;

        protected override void EscolherOrigem(FrameworkElement alvo) => _lista = Suspensa.Abrir(alvo, 320, Listar);

        Suspensa _lista;
        string _listado;

        /// <summary>As saídas livres e a deste cartão: um aparelho só fica num cartão por vez. Para trocar de cartão, o dono volta para "Nenhum".</summary>
        List<Aparelho> Livres() => Motor.Catalogo.Saidas.Where(a => !a.Interno && Store.Mesa.DonoDaSaida(a.Id, C, Motor.Catalogo) == null).OrderBy(a => a.Cabo != null).ToList();
        static string Resumo(List<Aparelho> livres) => string.Join("|", livres.Select(a => a.Id + a.Nome));

        void Listar(Suspensa s)
        {
            var livres = Livres(); _listado = Resumo(livres);
            if (livres.Count == 0) s.Nota(Motor.Catalogo.Saidas.Any(a => !a.Interno) ? "Todas as saídas já estão em outros cards." : "Nenhuma saída ligada.");
            foreach (var a in livres) s.Item(a.Nome, Aparelho?.Id == a.Id, () => Usar(a.Id, a.Nome));
            s.Item("Nenhum", C.AparelhoId == null, () => Usar(null, null));
        }

        void Usar(string id, string nome) { if (Store.Mesa.PorSaida(C, id, nome, Motor.Catalogo)) Mudou(); V.Sincronizar(null); }

        public override void Atualizar()
        {
            base.Atualizar();
            _ganho.Valor = C.Ganho; _graves.Valor = C.Graves; _medios.Valor = C.Medios; _agudos.Valor = C.Agudos;
            _mudo.IsChecked = C.Mudo; _eq.IsChecked = C.Eq; _mono.IsChecked = C.Mono;
            _bandas.Opacity = C.Eq ? 1 : 0.5; _teto.Valor = C.Teto;
            _modo.Content = Escolha("Modo", Modos.First(m => m.Modo == C.Modo).Nome);
            GuiaDoCabo.Dica(_info, C, Motor.Catalogo.ResolverCabo(null));
            // um aparelho entrou, saiu ou mudou de cartão com a lista aberta
            if (_lista is { Aberta: true } l && _listado != Resumo(Livres())) { l.Limpar(); Listar(l); }
            var daMesa = C.Monitora.Where(id => Store.Mesa.Achar(id) is { } f && Store.Mesa.Ativo(f));
            var ouve = C.OuvirHiFi ? daMesa.Prepend("Saída do PC") : C.OuvirPc ? daMesa.Prepend("Áudio do PC") : daMesa;
            _monitorar.Content = Escolha("Monitorar", ouve.Any() ? string.Join(", ", ouve) : "Nada");
            Estado();
        }

        void Estado()
        {
            // o som do Windows aparece mesmo sem nada do mixer indo para este aparelho
            var t = _windowsToca && C.Medidor.Situacao is not Sound.Situacao.Ativo ? "Som do Windows" : C.Medidor.Situacao switch
            {
                Sound.Situacao.Ativo => C.Mudo ? "Mudo" : "Tocando",
                Sound.Situacao.Desconectado => "Desconectado",
                Sound.Situacao.Erro => "Aparelho ocupado",
                Sound.Situacao.SemFonte => "Sem aparelho",
                _ => "Em espera",
            };
            if (_estado.Text != t) _estado.Text = t;
        }

        public override void Quadro(double dt)
        {
            var l = C.Medidor.Ler();
            float p = Math.Max(l.PicoE, l.PicoD);
            _ganho.Alimentar(p);
            _ganho.Quadro(dt); _graves.Quadro(dt); _medios.Quadro(dt); _agudos.Quadro(dt);
            _barras.Quadro(dt, Kit.Altura(l.PicoE), Kit.Altura(l.PicoD));
            // os números trocam 4 vezes por segundo, com o maior valor do período (dá para ler)
            _maior = Math.Max(_maior, p); _reduz = Math.Max(_reduz, l.Limite); _doWindows = Math.Max(_doWindows, l.Fisico);
            if ((_desde += dt) < 0.25) return;
            _desde = 0;
            string t = _maior <= 0.001f ? Kit.SemSom : Kit.Decibeis(Db.De(_maior), "0.0");
            if (_pico.Text != t) _pico.Text = t;
            _teto.Agindo = _reduz > 0.01f;
            if (_windowsToca != _doWindows > 0.001f) { _windowsToca = !_windowsToca; Estado(); }
            _maior = _reduz = _doWindows = 0;
        }
    }
}
