using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Utilo.Addons.Sound
{
    /// <summary>Hardware Output (S1, S2...): ocupa as duas colunas, com nível, equalizador, modo e o que ele monitora.</summary>
    sealed class CartaoSaida : Cartao
    {
        readonly RotaryDial _ganho, _graves, _medios, _agudos;
        readonly ToggleButton _mudo, _eq, _mono;
        readonly BarrasDeNivel _barras = new(false) { Width = 26, Height = 128 };
        readonly TextBlock _estado = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _pico = new() { FontSize = 12 }, _limite = new() { FontSize = 12 };
        readonly Button _modo, _monitorar;
        readonly StackPanel _bandas;
        float _maior; double _desde; float _reduz;

        static readonly (ModoSaida Modo, string Nome, string Explica)[] Modos =
        {
            (ModoSaida.Normal, "Normal Mode", "Estéreo, cada lado no seu lugar"),
            (ModoSaida.MixDown, "Mix Down", "Soma os dois lados e toca igual em ambos"),
            (ModoSaida.StereoRepeat, "Stereo Repeat", "Repete o estéreo em todas as caixas"),
            (ModoSaida.UpMix, "Up Mix", "Espalha o estéreo para 5.1 ou 7.1"),
            (ModoSaida.InverterLR, "L/R Reverse", "Troca o lado esquerdo pelo direito"),
            (ModoSaida.Composite, "Composite", "Cada entrada sozinha em um canal"),
        };

        public CartaoSaida(SoundView v, Canal c) : base(v, c)
        {
            _ganho = DialGanho(150);
            RotaryDial Banda(Action<double> m) => Dial(56, -Canal.EqMax, Canal.EqMax, RotaryDial.Liquido.Azul, 0.5, Sinal, null, x =>
            {
                m(x);
                if (!C.Eq) { C.Eq = true; Atualizar(); }   // mexer no equalizador já o liga
            });
            _graves = Banda(x => C.Graves = x); _medios = Banda(x => C.Medios = x); _agudos = Banda(x => C.Agudos = x);
            _mudo = Alternar("Mudo", s => C.Mudo = s);
            _eq = Alternar("EQ", s => { C.Eq = s; Atualizar(); });
            _mono = Alternar("Mono", s => C.Mono = s);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            info.Children.Add(_estado);
            info.Children.Add(Rotulado("Pico", _pico)); info.Children.Add(Rotulado("Limitador", _limite));
            var nivel = Kit.Colunas("Auto", "*");
            nivel.Children.Add(_barras); nivel.Children.Add(Kit.Em(info, 1));

            var g = ComRotulo(_graves, "Graves"); var m = ComRotulo(_medios, "Médios"); var a = ComRotulo(_agudos, "Agudos");
            m.Margin = new Thickness(8, 0, 8, 0);
            _bandas = Kit.Fila(g, m, a); _bandas.HorizontalAlignment = HorizontalAlignment.Center;

            _modo = Kit.Botao("Caixa", "", "Modo de saída", () => Suspensa.Abrir(_modo, 270, s =>
            {
                foreach (var x in Modos) s.Item(x.Nome, C.Modo == x.Modo, () => { C.Modo = x.Modo; Mudou(); V.Sincronizar(null); }, x.Explica);
            }, true));
            _monitorar = Kit.Botao("Caixa", "", null, () => Suspensa.Abrir(_monitorar, 270, s =>
            {
                bool algum = false;
                foreach (var (tipo, titulo) in new[] { (TipoCanal.Entrada, "Hardware Input"), (TipoCanal.Virtual, "Entrada Virtual") })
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
            _modo.Height = _monitorar.Height = 34;
            var escolhas = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            escolhas.Children.Add(Titulo("Modo", 0)); escolhas.Children.Add(_modo);
            escolhas.Children.Add(Titulo("Monitorar", 12)); escolhas.Children.Add(_monitorar);

            var corpo = Kit.Colunas("Auto", "16", "142", "*", "84", "14", "150");
            corpo.Height = 154; corpo.Margin = new Thickness(0, 2, 0, 0);
            corpo.Children.Add(_ganho);
            corpo.Children.Add(Kit.Em(nivel, 2));
            corpo.Children.Add(Kit.Em(_bandas, 3));
            corpo.Children.Add(Kit.Em(Pilha(_mudo, _eq, _mono), 4));
            corpo.Children.Add(Kit.Em(escolhas, 6));

            var tudo = new StackPanel();
            tudo.Children.Add(Cabecalho); tudo.Children.Add(corpo);
            Content = tudo;
            Atualizar();
        }

        static TextBlock Titulo(string t, double cima)
        {
            var x = Kit.Texto(t, "Rotulo");
            x.HorizontalAlignment = HorizontalAlignment.Left; x.Margin = new Thickness(1, cima, 0, 5);
            return x;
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

        protected override (string, bool) Situacao() => (null, false);

        protected override void EscolherOrigem(FrameworkElement alvo) => Suspensa.Abrir(alvo, 320, s =>
        {
            var cat = Motor.Catalogo;
            s.Item("Padrão do Windows", C.AparelhoId == Catalogo.Padrao, () => Usar(Catalogo.Padrao, null), Nomes.Curto(cat.Resolver(Catalogo.Padrao, null, false)?.Nome) ?? "Nenhuma saída ligada");
            foreach (var a in cat.Saidas.OrderBy(a => a.Cabo != null)) s.Item(a.Nome, C.AparelhoId == a.Id, () => Usar(a.Id, a.Nome));
            s.Item("Nenhum", C.AparelhoId == null, () => Usar(null, null));
        });

        void Usar(string id, string nome) { C.AparelhoId = id; C.AparelhoNome = nome; Mudou(); V.Sincronizar(null); }

        public override void Atualizar()
        {
            base.Atualizar();
            _ganho.Valor = C.Ganho; _graves.Valor = C.Graves; _medios.Valor = C.Medios; _agudos.Valor = C.Agudos;
            _mudo.IsChecked = C.Mudo; _eq.IsChecked = C.Eq; _mono.IsChecked = C.Mono;
            _bandas.Opacity = C.Eq ? 1 : 0.5;
            _modo.Content = Modos.First(m => m.Modo == C.Modo).Nome;
            var n = C.Monitora.Count;
            _monitorar.Content = new TextBlock { Text = n == 0 ? "Nada" : string.Join(", ", C.Monitora), TextTrimming = TextTrimming.CharacterEllipsis };
            _monitorar.ToolTip = n == 0 ? null : string.Join("\n", C.Monitora.Select(id => id + "  " + V.NomeDe(Store.Mesa.Achar(id))));
            _estado.Text = C.Medidor.Situacao switch
            {
                Sound.Situacao.Ativo => C.Mudo ? "Mudo" : "Tocando",
                Sound.Situacao.Desconectado => "Desconectado",
                Sound.Situacao.Erro => "Aparelho ocupado",
                Sound.Situacao.SemFonte => "Sem aparelho",
                _ => "Em espera",
            };
        }

        public override void Quadro(double dt)
        {
            var l = C.Medidor.Ler();
            float p = Math.Max(l.PicoE, l.PicoD);
            _ganho.Alimentar(Kit.Altura(p));
            _ganho.Quadro(dt); _graves.Quadro(dt); _medios.Quadro(dt); _agudos.Quadro(dt);
            _barras.Quadro(dt, Kit.Altura(l.PicoE), Kit.Altura(l.PicoD));
            // os números trocam 4 vezes por segundo, com o maior valor do período (dá para ler)
            _maior = Math.Max(_maior, p); _reduz = Math.Max(_reduz, l.Limite);
            if ((_desde += dt) < 0.25) return;
            _desde = 0;
            string t = _maior <= 0.001f ? "—" : Db.De(_maior).ToString("0.0", RotaryDial.PtBr).Replace('-', '−') + " dB";
            string r = _reduz <= 0.01f ? "—" : "−" + (-Db.De(1 - _reduz)).ToString("0.0", RotaryDial.PtBr) + " dB";
            if (_pico.Text != t) _pico.Text = t;
            if (_limite.Text != r) _limite.Text = r;
            _maior = _reduz = 0;
        }
    }
}
