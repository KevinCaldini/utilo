using System;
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
        readonly BarrasDeNivel _barras = new(false) { Width = 24 };
        readonly TextBlock _estado = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _pico = new() { FontSize = 12 }, _limite = new() { FontSize = 12 };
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

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0), Width = 132 };
            info.Children.Add(_estado);
            info.Children.Add(Rotulado("Pico", _pico)); info.Children.Add(Rotulado("Limitador", _limite));
            var dentro = Kit.Fila(_barras, info); dentro.VerticalAlignment = VerticalAlignment.Stretch;
            // as barras e os números numa caixa só, da altura do dial de ganho
            var nivel = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(14, 12, 14, 12), MaxHeight = 236, Child = dentro };
            Cores.Pintar(nivel, BackgroundProperty, Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)); Cores.Pintar(nivel, BorderBrushProperty, Tokens.CartaoBorda);

            // três círculos iguais, do tamanho que a altura deixar
            _bandas = Kit.Colunas("*", "10", "*", "10", "*");
            _bandas.MaxWidth = 3 * 124 + 20;
            _bandas.Children.Add(_graves); _bandas.Children.Add(Kit.Em(_medios, 2)); _bandas.Children.Add(Kit.Em(_agudos, 4));

            _modo = Kit.Botao("Caixa", "", null, () => Suspensa.Abrir(_modo, 270, s =>
            {
                foreach (var x in Modos) s.Item(x.Nome, C.Modo == x.Modo, () => { C.Modo = x.Modo; Mudou(); V.Sincronizar(null); }, x.Explica);
            }, true));
            _monitorar = Kit.Botao("Caixa", "", null, () => Suspensa.Abrir(_monitorar, 270, s =>
            {
                bool algum = false;
                foreach (var (tipo, titulo) in new[] { (TipoCanal.Entrada, Pagina.Rotulo(TipoCanal.Entrada).Nome), (TipoCanal.Virtual, Pagina.Rotulo(TipoCanal.Virtual).Nome) })
                {
                    // só o que está em uso (mais o que já estiver marcado, para dar para desmarcar)
                    var ativos = Store.Mesa.De(tipo).Where(f => f.TemFonte || C.Monitora.Contains(f.Id)).ToList();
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
                "Marque E1 para ouvir o retorno da sua voz.", "Marque EV1 para ouvir, por exemplo, um MP3 em looping.", "Desmarque para parar de ouvir. O som continua indo para o Utilo Sound.");
            // a barra de baixo: cinco botões da mesma largura, alinhados entre si
            var barra = Kit.Colunas("*", "6", "*", "6", "*", "6", "*", "6", "*");
            barra.Margin = new Thickness(0, 12, 0, 0);
            var itens = new FrameworkElement[] { _mudo, _eq, _mono, _modo, _monitorar };
            for (int i = 0; i < itens.Length; i++) { itens[i].Height = 34; barra.Children.Add(Kit.Em(itens[i], i * 2)); }

            var cima = Kit.Colunas("*", "Auto", "1.35*");
            cima.Children.Add(new GrupoDeDials(_ganho)); cima.Children.Add(Kit.Em(nivel, 1)); cima.Children.Add(Kit.Em(_bandas, 2));

            var corpo = new Grid();
            corpo.RowDefinitions.Add(new RowDefinition()); corpo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            corpo.Children.Add(cima); corpo.Children.Add(Kit.Em(barra, 0, 1));
            Montar(corpo);
        }

        protected override UIElement[] Extras() => new UIElement[] { _info = Info(V) };

        /// <summary>"Modo  Normal": o nome apagado e a escolha na mesma linha.</summary>
        static TextBlock Escolha(string nome, string valor)
        {
            var t = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            t.Inlines.Add(Cores.Pintar(new System.Windows.Documents.Run(nome + "   "), Tokens.TextoFraco));
            t.Inlines.Add(new System.Windows.Documents.Run(valor));
            return t;
        }

        static Grid Rotulado(string nome, TextBlock valor)
        {
            var g = Kit.Colunas("60", "*"); g.Margin = new Thickness(0, 8, 0, 0);
            var r = Kit.Texto(nome, "Rotulo"); r.HorizontalAlignment = HorizontalAlignment.Left; r.Margin = new Thickness(0);
            g.Children.Add(r); g.Children.Add(Kit.Em(valor, 1));
            return g;
        }

        protected override string Nome()
        {
            var a = Motor.Catalogo.Resolver(C.AparelhoId, C.AparelhoNome, false);
            return Nomes.Curto(a?.Nome ?? C.AparelhoNome) ?? (C.AparelhoId == null ? null : "Saída padrão");
        }

        Aparelho Aparelho => Motor.Catalogo.Resolver(C.AparelhoId, C.AparelhoNome, false);

        protected override (string, bool) Situacao() => C.Medidor.Situacao != Sound.Situacao.Ativo ? (null, false)
            : Bluetooth.Avisar(Aparelho, C.Medidor.Taxa, Store.Mesa.De(TipoCanal.Entrada).Where(e => C.Monitora.Contains(e.Id) || Aparelho?.Bluetooth == true)
                .Select(e => (Motor.Catalogo.Resolver(e.AparelhoId, e.AparelhoNome, true), e.Medidor.Taxa, e.Id))) ?? (null, false);

        protected override string Explicacao() => Situacao() is (_, true) ? Bluetooth.Porque : null;

        protected override void EscolherOrigem(FrameworkElement alvo) => Suspensa.Abrir(alvo, 320, s =>
        {
            var cat = Motor.Catalogo;
            s.Item("Padrão do Windows", C.AparelhoId == Catalogo.Padrao, () => Usar(Catalogo.Padrao, null), Nomes.Curto(cat.Resolver(Catalogo.Padrao, null, false)?.Nome) ?? "Nenhuma saída ligada");
            foreach (var a in cat.Saidas.OrderBy(a => a.Cabo != null)) s.Item(a.Nome, C.AparelhoId == a.Id, () => Usar(a.Id, a.Nome), GuiaDoCabo.Nosso(a));
            s.Item("Nenhum", C.AparelhoId == null, () => Usar(null, null));
        });

        void Usar(string id, string nome) { C.AparelhoId = id; C.AparelhoNome = nome; Mudou(); V.Sincronizar(null); }

        public override void Atualizar()
        {
            base.Atualizar();
            _ganho.Valor = C.Ganho; _graves.Valor = C.Graves; _medios.Valor = C.Medios; _agudos.Valor = C.Agudos;
            _mudo.IsChecked = C.Mudo; _eq.IsChecked = C.Eq; _mono.IsChecked = C.Mono;
            _bandas.Opacity = C.Eq ? 1 : 0.5;
            _modo.Content = Escolha("Modo", Modos.First(m => m.Modo == C.Modo).Nome);
            _info.ToolTip = GuiaDoCabo.Texto(Motor.Catalogo.ResolverCabo(null));
            var n = C.Monitora.Count;
            _monitorar.Content = Escolha("Monitorar", n == 0 ? "Nada" : string.Join(", ", C.Monitora));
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
            string r = _reduz <= 0.01f ? Kit.SemSom : Kit.Decibeis(Db.De(1 - _reduz), "0.0");
            if (_pico.Text != t) _pico.Text = t;
            if (_limite.Text != r) _limite.Text = r;
            if (_windowsToca != _doWindows > 0.001f) { _windowsToca = !_windowsToca; Estado(); }
            _maior = _reduz = _doWindows = 0;
        }
    }
}
