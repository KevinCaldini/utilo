using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Base dos cartões do mixer: cabeçalho (número, nome com a lista de aparelhos, redefinir, favorito e lixeira) e a
    /// linhazinha de situação. O cartão só mexe no <see cref="Canal"/>; quem avisa o motor e grava é a tela.
    /// </summary>
    abstract class Cartao : ContentControl
    {
        protected readonly SoundView V;
        public readonly Canal C;
        readonly TextBlock _nome = new() { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _aviso;
        readonly ContentPresenter _icone = new() { VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        readonly Button _botaoNome;
        readonly ToggleButton _estrela;
        readonly StackPanel _acoes;
        string _recado;
        DateTime _recadoAte;

        protected Cartao(SoundView v, Canal c)
        {
            V = v; C = c;
            Kit.Estilo(this, "SoundCard");
            // trocou de página ou fechou a janela com a pergunta aberta: vale como Cancelar
            IsVisibleChanged += (_, __) => { if (!IsVisible) Perguntar(false); };

            var linha = Kit.Colunas("Auto", "Auto", "*", "Auto");
            linha.HorizontalAlignment = HorizontalAlignment.Left;     // a seta fica junto do nome, também com um aviso mais largo embaixo
            linha.Children.Add(new TextBlock { Text = c.Id + "  •  ", FontSize = 13, FontWeight = FontWeights.SemiBold });
            linha.Children.Add(Kit.Em(_icone, 1)); linha.Children.Add(Kit.Em(_nome, 2));
            var seta = SinalDoNome(); seta.Margin = new Thickness(7, 2, 0, 0);
            linha.Children.Add(Kit.Em(seta, 3));
            _aviso = Kit.Texto("", "Aviso"); _aviso.Visibility = Visibility.Collapsed; ToolTipService.SetShowDuration(_aviso, 120000);
            var pilha = new StackPanel(); pilha.Children.Add(linha); pilha.Children.Add(_aviso);
            _botaoNome = Kit.Botao("Nome", pilha, null, () => EscolherOrigem(_botaoNome));
            _botaoNome.Margin = new Thickness(-7, 0, 6, 0);
            _botaoNome.Height = 32;

            _acoes = Kit.Fila();
            foreach (var x in Extras()) _acoes.Children.Add(x);
            _acoes.Children.Add(Kit.Botao("BotaoIcone", Icone.Redefinir, "Redefinir", () => { C.Redefinir(); Mudou(); Atualizar(); }));
            _estrela = Kit.Chave("ChaveIcone", null, null, sim => { C.Favorito = sim; Store.Touch(); V.FavoritosMudaram(); Atualizar(); });
            _acoes.Children.Add(_estrela);
            if (!c.Permanente) _acoes.Children.Add(Kit.Botao("BotaoPerigo", Icone.Lixeira, "Excluir", () => Perguntar(true)));
        }

        /// <summary>Cabeçalho fino, a linha de ponta a ponta e o corpo, que ocupa o resto da altura.</summary>
        protected void Montar(UIElement corpo)
        {
            var cab = Kit.Colunas("*", "Auto");
            cab.Margin = new Thickness(16, 4, 10, 4); cab.Height = 32;
            LugarDoNome.Children.Add(_botaoNome);
            cab.Children.Add(LugarDoNome); cab.Children.Add(Kit.Em(_acoes, 1));
            var g = new Grid();
            foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star) }) g.RowDefinitions.Add(new RowDefinition { Height = h });
            // o mesmo tom e a mesma linha da faixa de cima da janela; raio 7: por dentro da borda de 1 px do cartão
            var faixa = new Border { Child = cab, CornerRadius = new CornerRadius(7, 7, 0, 0), BorderThickness = new Thickness(0, 0, 0, 1) };
            Cores.Pintar(faixa, Border.BackgroundProperty, Cores.VeuDoCartao); Cores.Pintar(faixa, Border.BorderBrushProperty, Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
            g.Children.Add(faixa);
            g.Children.Add(Kit.Em(new Border { Padding = new Thickness(16), Child = corpo }, 0, 1));
            _tudo.Children.Add(g);
            Content = _tudo;
            Atualizar();
        }

        // ---------------- excluir: pergunta dentro do próprio cartão ----------------

        readonly Grid _tudo = new();
        Border _pergunta;

        void Perguntar(bool sim)
        {
            Suspensa.Fechar();
            if (!sim)
            {
                if (_pergunta is not { } sai) return;
                _pergunta = null;
                sai.IsHitTestVisible = false;
                var some = new DoubleAnimation(0, TimeSpan.FromMilliseconds(Tokens.Hover)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                some.Completed += (_, __) => _tudo.Children.Remove(sai);
                sai.BeginAnimation(OpacityProperty, some);
                return;
            }
            if (_pergunta != null) return;
            var titulo = new TextBlock { Text = "Excluir este card?", FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            var qual = Cores.Pintar(new TextBlock { Text = C.Id + "  •  " + (Nome() ?? V.NomeDe(C)), FontSize = 12, Margin = new Thickness(0, 4, 0, 16), TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center }, TextBlock.ForegroundProperty, Tokens.TextoFraco);
            var nao = Kit.Botao("Pill", Kit.Meio("Cancelar"), null, () => Perguntar(false));
            var exclui = Kit.Botao("DangerPill", Kit.Meio("Excluir"), null, () => V.Apagar(C));
            foreach (var b in new[] { nao, exclui }) { b.Height = 32; b.Width = 112; }
            ((TextBlock)exclui.Content).Foreground = Brushes.White;   // sobre o vermelho, nos dois temas
            exclui.Margin = new Thickness(8, 0, 0, 0);
            var botoes = Kit.Fila(nao, exclui); botoes.HorizontalAlignment = HorizontalAlignment.Center;
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16) };
            p.Children.Add(titulo); p.Children.Add(qual); p.Children.Add(botoes);
            // tampa o cartão inteiro: nada embaixo recebe o clique enquanto a pergunta está aberta
            _pergunta = Cores.Pintar(new Border { CornerRadius = new CornerRadius(7), Child = p, Opacity = 0 }, Border.BackgroundProperty, Tampa);
            _tudo.Children.Add(_pergunta);
            _pergunta.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(Tokens.Hover)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        static readonly Color Tampa = Color.FromArgb(0xF5, 0x2B, 0x2B, 0x2B);

        protected virtual UIElement[] Extras() => Array.Empty<UIElement>();
        protected abstract void EscolherOrigem(FrameworkElement alvo);
        /// <summary>O que aparece depois do nome para dizer o que o clique nele faz.</summary>
        protected virtual TextBlock SinalDoNome() => Kit.Glifo(Icone.Baixo, 8);
        /// <summary>O que aparece no lugar do nome enquanto não há um.</summary>
        protected virtual string SemNome => "Escolher";
        /// <summary>Onde o nome fica no cabeçalho: quem deixa digitar põe a caixa de texto por cima.</summary>
        protected Grid LugarDoNome { get; } = new();
        /// <summary>Nome do que está no cartão agora (nulo: nada escolhido).</summary>
        protected abstract string Nome();
        protected abstract (string Texto, bool Atencao) Situacao();
        /// <summary>O porquê da situação, na dica dela (nulo: ela já diz tudo).</summary>
        protected virtual object Explicacao() => null;
        /// <summary>O ícone antes do nome (nulo: nenhum).</summary>
        protected void MostrarIcone(FrameworkElement i)
        {
            if (i != null) i.Margin = new Thickness(0, 0, 7, 0);
            _icone.Content = i; _icone.Visibility = i == null ? Visibility.Collapsed : Visibility.Visible;
        }
        /// <summary>Um passo dos medidores (~30 por segundo, só na tela).</summary>
        public abstract void Quadro(double dt);

        protected void Mudou() => V.Mudou();

        /// <summary>Recado passageiro na linha de situação (arquivo recusado...).</summary>
        protected void Recado(string t) { _recado = t; _recadoAte = DateTime.Now.AddSeconds(5); Atualizar(); }

        protected void SemRecado() => _recado = null;

        /// <summary>Acerta tudo com o estado do canal e do motor.</summary>
        public virtual void Atualizar()
        {
            var nome = Nome();
            _nome.Text = nome ?? SemNome;
            _botaoNome.ToolTip = nome;
            if (_recado != null && DateTime.Now > _recadoAte) _recado = null;
            var (t, at) = _recado != null ? (_recado, true) : Situacao();
            _aviso.Text = t ?? ""; _aviso.Tag = at ? "atencao" : null;
            _aviso.ToolTip = _recado != null ? null : Explicacao();
            _aviso.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
            _estrela.IsChecked = C.Favorito;
            _estrela.Content = Kit.Glifo(C.Favorito ? Icone.EstrelaCheia : Icone.Estrela);
            _estrela.ToolTip = C.Favorito ? "Tirar dos favoritos" : "Favorito";
            _estrela.Visibility = V.Avancado ? Visibility.Visible : Visibility.Collapsed;
            Recentes();
        }

        bool RecadoVencido => _recado != null && DateTime.Now > _recadoAte;
        /// <summary>Uma vez por segundo com a tela aberta.</summary>
        public virtual void Segundo() { if (RecadoVencido) Atualizar(); }
        protected virtual void Recentes() { }

        // ---------------- peças ----------------

        protected RotaryDial DialGanho()
        {
            var d = new RotaryDial(Canal.GanhoMin, Canal.GanhoMax) { Passo = 1, Texto = Sinal };
            d.Mudou += v => { C.Ganho = v; Mudou(); };
            return d;
        }

        protected CirculoDial Circulo(string nome, double min, double max, Action<double> mudou)
        {
            var d = new CirculoDial(nome, min, max) { Texto = min < 0 ? Sinal : v => v.ToString("0.#", DialBase.PtBr) };
            d.Mudou += v => { mudou(v); Mudou(); };
            return d;
        }

        protected static string Sinal(double v) => v == 0 ? "0" : (v > 0 ? "+" : "−") + Math.Abs(v).ToString("0.#", DialBase.PtBr);

        /// <summary>Botão de ligar com ícone, nome no meio e um "i" apagado na ponta, que lembra que há uma dica.</summary>
        protected ToggleButton Alternar(string texto, FrameworkElement icone, Action<bool> mudou)
        {
            icone.Margin = new Thickness(0, 0, 8, 0);
            var meio = Kit.Fila(icone, new TextBlock { Text = texto, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
            meio.HorizontalAlignment = HorizontalAlignment.Center;
            var i = Kit.Glifo(Icone.Info, 12); i.HorizontalAlignment = HorizontalAlignment.Right; i.Opacity = 0.55;
            var g = new Grid(); g.Children.Add(meio); g.Children.Add(i);
            var b = Kit.Chave("Chave", g, null, sim => { mudou(sim); Mudou(); V.Sincronizar(this); });
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            return b;
        }

        protected ToggleButton Mono(Action<bool> mudou) => Kit.Dica(Alternar("Mono", Icone.Mono(), mudou), "Mono",
            "Alguns microfones e interfaces USB mandam dois canais (esquerdo e direito), e a voz pode sair só de um lado do fone.",
            "Ligue o Mono: os dois lados viram um canal só, no centro.", "Fale: a voz toca igual nos dois ouvidos.");

        protected ToggleButton Solo(Action<bool> mudou) => Kit.Dica(Alternar("Solo", Kit.Glifo(Icone.Solo), mudou), "Solo",
            $"É o contrário do Mudo: por um tempo, só {C.Id} toca e os outros canais se calam.",
            C.Tipo == TipoCanal.Entrada ? $"Ligue o Solo para ouvir só {C.Id}, sem calar os outros um por um." : $"Ligue o Solo para ouvir só {C.Id}, sem calar os microfones um por um.",
            C.Tipo == TipoCanal.Entrada ? "Ajuste o Noise Gate, o Comp, o Supressor ou o volume com calma." : "Ajuste o volume e o equalizador com calma.",
            "Desligue: todos os outros voltam como estavam.");

        protected ToggleButton Mudo(string oque, Action<bool> mudou) => Kit.Dica(Alternar("Mudo", Kit.Glifo(Icone.Mudo), mudou), "Mudo",
            $"Corta o som {oque}, sem mexer no volume nem nos efeitos.",
            "Ligue para ninguém ouvir, por exemplo ao tossir ou falar com alguém na sala.", "Desligue: tudo volta como estava.");

        // o que cada dial faz, igual em todos os cartões em que ele aparece
        protected CirculoDial NoiseGate(Action<double> mudou) => Kit.Dica(Circulo("Noise Gate", 0, Canal.GateMax, mudou), "Noise Gate",
            "Corta o ruído de fundo (teclado, ventoinha, chiado do quarto) enquanto você não fala. Entre uma frase e outra, o microfone fica em silêncio.",
            "Fique em silêncio e aumente até o ruído sumir.", "Fale normalmente. Se o começo das palavras for cortado, diminua um pouco.");

        protected CirculoDial Compressor(Action<double> mudou) => Kit.Dica(Circulo("Comp", 0, Canal.CompMax, mudou), "Comp (compressor)",
            "Deixa o volume da voz constante: segura gritos e picos e levanta a fala mais baixa.",
            "Comece com 3 ou 4.", "Fale baixo e depois alto: quem ouve deve notar pouca diferença.", "Se o ruído de fundo subir junto, diminua ou use o Supressor.");

        protected CirculoDial SupressorDeRuido(Action<double> mudou)
        {
            var d = new CirculoDial("Supressor", 0, Canal.SupressorMax) { Passo = 5, Texto = v => Math.Round(v) + "%" };
            d.Mudou += v => { mudou(v); Mudou(); };
            return Kit.Dica(d, "Supressor de ruído",
                "Usa inteligência artificial no processador para tirar chiado, ventoinha e barulho de fundo também enquanto você fala. O Noise Gate só silencia as pausas.",
                "Comece entre 40% e 80%: a voz fica natural, sem cortar palavras.", "Em 0% ele fica desligado e não usa o processador.");
        }

        protected CirculoDial Graves(Action<double> mudou) => Kit.Dica(Circulo("Graves", -Canal.EqMax, Canal.EqMax, mudou), "Graves",
            "Aumenta ou diminui os sons baixos: o corpo e o calor da voz, o grave da música.",
            "Aumente para encorpar.", "Diminua se o som ficar embolado ou estourado.");

        protected CirculoDial Medios(Action<double> mudou) => Kit.Dica(Circulo("Médios", -Canal.EqMax, Canal.EqMax, mudou), "Médios",
            "Aumenta ou diminui os sons do meio: é onde fica a clareza e a presença da fala.",
            "Aumente se a voz soar abafada ou distante.", "Diminua se ela soar anasalada ou cansar o ouvido.");

        protected CirculoDial Agudos(Action<double> mudou) => Kit.Dica(Circulo("Agudos", -Canal.EqMax, Canal.EqMax, mudou), "Agudos",
            "Aumenta ou diminui os sons altos: o brilho, o ar e o som do \"s\".",
            "Aumente para um som mais nítido e aberto.", "Diminua se o \"s\" chiar ou o som ficar estridente.");

        /// <summary>A largura do grupo mais largo, em diâmetros do dial grande: assim o de ganho sai do mesmo tamanho na Entrada e na Entrada Virtual.</summary>
        protected const double LarguraDosDials = 1.47;

        /// <summary>Os dials à esquerda e a coluna dos botões à direita, com "Utilo Sound" no canto de baixo.</summary>
        protected static Grid ComBotoes(GrupoDeDials dials, ToggleButton[] botoes, params UIElement[] embaixo)
        {
            var pilha = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            for (int i = 0; i < botoes.Length; i++) { botoes[i].Margin = new Thickness(0, i == 0 ? 0 : 6, 0, 0); botoes[i].Height = 32; pilha.Children.Add(botoes[i]); }
            var coluna = new Grid();
            coluna.RowDefinitions.Add(new RowDefinition());
            coluna.Children.Add(pilha);
            for (int i = 0; i < embaixo.Length; i++)
            {
                coluna.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                coluna.Children.Add(Kit.Em(embaixo[i], 0, i + 1));
            }
            var g = Kit.Colunas("*", "16", "168");
            g.Children.Add(dials); g.Children.Add(Kit.Em(coluna, 2));
            // o primeiro botão começa na altura do topo dos dials e o último termina na base deles
            g.LayoutUpdated += (_, __) =>
            {
                double cima = Math.Round(Math.Clamp(dials.Sobra, 0, Math.Max(0, coluna.RowDefinitions[0].ActualHeight - pilha.ActualHeight)));
                if (Math.Abs(pilha.Margin.Top - cima) >= 1) pilha.Margin = new Thickness(0, cima, 0, 0);
            };
            return g;
        }

        /// <summary>O "i" ao lado do Utilo Sound: por onde jogos e chamadas recebem a mixagem.</summary>
        protected static TextBlock Info(SoundView v)
        {
            var i = Kit.Glifo(Icone.Info, 14);
            i.Width = 28; i.Height = 28; i.Padding = new Thickness(7); i.Background = System.Windows.Media.Brushes.Transparent;
            Cores.Pintar(i, TextBlock.ForegroundProperty, Tokens.TextoFraco); i.Cursor = System.Windows.Input.Cursors.Hand;
            i.MouseLeftButtonDown += (_, e) => e.Handled = true;
            i.MouseLeftButtonUp += (_, e) => { e.Handled = true; GuiaDoCabo.Abrir(i, v); };
            return i;
        }

        /// <summary>
        /// "Utilo Sound": manda o canal para o microfone virtual. Sem o VB-CABLE, ligar mostra em cima o botão que o instala
        /// (sem travar nada); com mais de um cabo, uma lista escolhe qual.
        /// </summary>
        protected sealed class BotaoUtiloSound : Grid
        {
            readonly Cartao _d; readonly ToggleButton _b; readonly Button _qual; readonly TextBlock _info;

            public BotaoUtiloSound(Cartao dono)
            {
                _d = dono;
                Margin = new Thickness(0, 8, 0, 0);
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                _qual = Kit.Botao("Caixa", "", "Cabo virtual usado", () => Suspensa.Abrir(_qual, 220, s =>
                {
                    s.Titulo("Cabo virtual");
                    var atual = Motor.Catalogo.ResolverCabo(dono.C.CaboId);
                    foreach (var c in Motor.Catalogo.Cabos)
                        s.Item(c.Nome, c.Nome == atual?.Nome, () => { dono.C.CaboId = c.Nome; dono.Mudou(); dono.Atualizar(); });
                }, true));
                _qual.Height = 30; _qual.Margin = new Thickness(0, 0, 0, 6);
                Children.Add(_qual);
                var som = Kit.Glifo(Icone.Som, 15); som.Margin = new Thickness(0, 0, 8, 0);
                _b = Kit.Chave("Chave", Kit.Fila(som, new TextBlock { Text = "Utilo Sound", FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }), null,
                    sim =>
                    {
                        dono.C.UtiloSound = sim; dono.Mudou(); dono.V.Sincronizar(dono); dono.Atualizar();
                        if (sim && !Motor.Catalogo.TemCabo) dono.V.ConvidarCabo();
                    });
                _b.Height = 36;
                Children.Add(Kit.Em(_b, 0, 1));
                // o "i" fica por cima do botão, na ponta direita
                _info = Info(dono.V); _info.HorizontalAlignment = HorizontalAlignment.Right; _info.Margin = new Thickness(0, 0, 4, 0);
                Children.Add(Kit.Em(_info, 0, 1));
            }

            public void Atualizar()
            {
                var cat = Motor.Catalogo; var c = _d.C;
                _b.IsChecked = c.UtiloSound;
                Cores.Pintar(_info, TextBlock.ForegroundProperty, c.UtiloSound ? Color.FromRgb(0, 0, 0) : Tokens.TextoFraco);
                var cabo = cat.ResolverCabo(c.CaboId);
                GuiaDoCabo.Dica(_info, c, cabo);
                _qual.Visibility = c.UtiloSound && cat.Cabos.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                _qual.Content = new TextBlock { Text = cabo?.Nome ?? "", TextTrimming = TextTrimming.CharacterEllipsis };
            }
        }
    }

    static class Nomes
    {
        static readonly Regex ComParenteses = new(@"^(.*?)\s*\((?:\d+-\s*)?(.+)\)$", RegexOptions.Compiled);
        static readonly string[] Genericos = { "microfone", "microphone", "alto-falantes", "speakers", "fones de ouvido", "headphones", "headset", "headset microphone", "fone de ouvido", "digital output", "line", "linha", "entrada", "saída", "realtek" };

        /// <summary>"Microfone (HyperX Quadcast)" vira "HyperX Quadcast"; nomes próprios ficam como estão.</summary>
        public static string Curto(string nome)
        {
            if (nome == null) return null;
            var m = ComParenteses.Match(nome);
            return m.Success && Genericos.Any(g => m.Groups[1].Value.Trim().Equals(g, StringComparison.OrdinalIgnoreCase)) ? m.Groups[2].Value : nome;
        }
    }

    /// <summary>
    /// Os cabos da VB-Audio no Windows e os nomes deles. A troca pelos nomes "Utilo Sound" é do <see cref="NomesDoCabo"/>:
    /// sozinha, uma vez, quando um cabo é visto com o nome de fábrica (ou com o de uma versão antiga), e pelos botões daqui.
    /// </summary>
    static class GuiaDoCabo
    {
        static string _tentado = "";
        static bool _trocando, _negado;

        static Cabo Principal() => Motor.Catalogo.Cabos.FirstOrDefault(c => c.Nome == Catalogo.NomeDoVbCable);
        static bool Renomeado(Aparelho a) => a != null && a.Nome.StartsWith("Utilo Sound", StringComparison.OrdinalIgnoreCase);

        /// <summary>As pontas do VB-CABLE e do HI-FI Cable que estão no Windows agora.</summary>
        static Aparelho[] Pontas()
        {
            var c = Principal(); var h = Motor.Catalogo.HiFi;
            return new[] { c?.Saida, c?.Entrada, h?.Entrada, h?.Saida }.Where(a => a is { De16Canais: false }).ToArray();
        }
        static bool Falta(Aparelho a) => NomesDoCabo.FaltaTrocar(Ponta(a, null), a.Captura, a.HiFi);

        /// <summary>"CABLE Output (VB-Audio Virtual Cable)" sem o que está entre parênteses.</summary>
        public static string Ponta(Aparelho a, string padrao)
        {
            if (a == null) return padrao;
            int i = a.Nome.LastIndexOf(" (", StringComparison.Ordinal);
            return i > 0 ? a.Nome[..i] : a.Nome;
        }

        /// <summary>A dica do "i" de um cartão, no mesmo modelo da do Solo e do Mudo. Só é refeita quando o texto muda (pode estar aberta).</summary>
        public static void Dica(FrameworkElement i, Canal canal, Cabo c)
        {
            var hifi = Motor.Catalogo.HiFi;
            bool saida = canal.Tipo == TipoCanal.Saida;
            string texto = saida ? "O som do PC chega aqui pelo HI-FI Cable, separado da sua voz." : $"Manda o som de {canal.Id} para o microfone virtual, que jogos, Discord e chamadas escutam.";
            var passos = saida ? (hifi == null ? new[] { "Em Configurações, no alto da mesa, instale o HI-FI Cable.", $"Sem ele, marque \"{CartaoSaida.PcNome}\" em Monitorar para ouvir o PC neste aparelho." }
                    : new[] { $"Em Configurações, defina \"{Ponta(hifi.Entrada, NomesDoCabo.Reproducao)}\" como a saída do Windows.", $"Em Monitorar, marque \"{CartaoSaida.HiFiNome}\" em cada saída que deve tocar o PC." })
                : c == null ? new[] { "Clique em \"Configurar\", no alto da tela, para instalar o microfone virtual.", "Ligue o Utilo Sound neste card." }
                : new[] { "Ligue o Utilo Sound neste card.", $"No Discord ou no jogo, escolha o microfone \"{Ponta(c.Saida, "CABLE Output")}\"." };
            string chave = texto + string.Concat(passos);
            if (Equals(i.Tag, chave)) return;
            i.Tag = chave;
            Kit.Dica(i, "Utilo Sound", texto, passos);
        }

        /// <summary>Um cabo está no Windows com o nome de fábrica ou de uma versão antiga, ou a CABLE In 16ch está ativa sem o aviso no nome: acerta, uma vez por aparelho, sem perguntar nada.</summary>
        public static void Conferir()
        {
            var falta = Pontas().Where(Falta).Select(a => a.Id).ToList();
            if (Motor.Catalogo.Todos.FirstOrDefault(a => a.De16Canais) is { } extra && NomesDoCabo.Falta16(Ponta(extra, null))) falta.Add(extra.Id);
            string chave = string.Join("|", falta);
            if (falta.Count == 0 || _trocando || chave == _tentado) return;
            _tentado = chave;
            _ = Trocar(NomesDoCabo.Pedido.Automatico, null);
        }

        /// <summary>Com a tela informada, pode pedir a confirmação de administrador, se o Windows exigir.</summary>
        public static async Task Trocar(NomesDoCabo.Pedido pedido, SoundView v)
        {
            if (_trocando) return;
            _trocando = true;
            try
            {
                var r = await Task.Run(() => NomesDoCabo.Pedir(pedido, false, CancellationToken.None));
                if (v != null && r is NomesDoCabo.Resultado.SemPermissao or NomesDoCabo.Resultado.Falhou)
                {
                    v.Segurar(true);
                    try { r = await Task.Run(() => NomesDoCabo.Pedir(pedido, true, CancellationToken.None)); }
                    finally { v.Segurar(false); }
                }
                _negado = r is NomesDoCabo.Resultado.SemPermissao or NomesDoCabo.Resultado.Falhou;
                Motor.Reler();
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally { _trocando = false; }
        }

        public static void Abrir(FrameworkElement alvo, SoundView v) => Suspensa.Abrir(alvo, 320, s =>
        {
            var pontas = Pontas(); var hifi = Motor.Catalogo.HiFi;
            s.Titulo("No Windows e no Discord");
            foreach (var (nome, ehHiFi, captura) in new[] { (NomesDoCabo.Microfone, false, true), (NomesDoCabo.Interna, false, false), (NomesDoCabo.Reproducao, true, false) })
                if (!ehHiFi || hifi != null) s.Par(nome, NomesDoCabo.Nomes(captura, ehHiFi).Original);
            s.Nota($"No Discord e nos jogos, em Dispositivo de entrada, escolha \"{Ponta(Principal()?.Saida, NomesDoCabo.Microfone)}\".");
            s.Nota($"\"{NomesDoCabo.Interna}\" é por onde o Utilo manda a sua voz. Não a escolha como saída de som do Windows." + (hifi == null ? "" : $" A saída certa é \"{Ponta(hifi.Entrada, NomesDoCabo.Reproducao)}\"."));
            if (pontas.Length == 0) return;
            if (pontas.Any(Falta))
            {
                s.Titulo("Nomes no Windows");
                s.Item("Usar os nomes do Utilo Sound", false, () => _ = Trocar(NomesDoCabo.Pedido.Utilo, v), "O Windows pode pedir uma confirmação. Reabra o Discord depois.", Kit.Glifo(Icone.Ajustes, 14));
                if (_negado)
                {
                    s.Nota("O Windows não deixou trocar. Dá para renomear em Som: abra o aparelho, clique em Renomear e cole o nome.");
                    foreach (var a in pontas.Where(Falta))
                    {
                        string novo = NomesDoCabo.Nomes(a.Captura, a.HiFi).Nosso;
                        s.Item($"Copiar \"{novo}\"", false, () => Copiar(novo), "Para " + Ponta(a, null), Kit.Glifo(Icone.Copiar, 14));
                    }
                    s.Item("Abrir Som no Windows", false, () => Externo.Abrir("ms-settings:sound"), null, Kit.Glifo(Icone.Ajustes, 14));
                }
            }
            else if (pontas.Any(Renomeado))
                s.Item("Voltar aos nomes da VB-Audio", false, () => _ = Trocar(NomesDoCabo.Pedido.Originais, v), null, Kit.Glifo(Icone.Voltar, 14));
        }, true);

        static void Copiar(string t)
        {
            // outro programa pode estar com a área de transferência presa
            try { Clipboard.SetDataObject(t, true); }
            catch (System.Runtime.InteropServices.ExternalException ex) { Falha.Registrar(ex); }
        }
    }

    /// <summary>Por que o som piora num fone Bluetooth, e quando avisar.</summary>
    static class Bluetooth
    {
        public const string Porque = "Com o microfone do fone ligado, o Bluetooth comum troca o som estéreo pelo de chamada\n(mono, 8 ou 16 kHz). Para manter a qualidade, use outro microfone.";
        /// <summary>Taxas de chamada: nenhuma saída de música trabalha tão baixo.</summary>
        const int Chamada = 24000;

        /// <summary>Este microfone aberto derruba o fone? Os de LE Audio trabalham em taxa alta e não derrubam.</summary>
        public static bool NoModoDeChamada(Aparelho mic, int taxa) => mic is { Bluetooth: true } && taxa <= Chamada;

        /// <summary>O aviso do cartão de saída (nulo: nada a dizer). "Mics" são os microfones abertos agora e as taxas deles.</summary>
        public static (string Texto, bool Atencao)? Avisar(Aparelho saida, int taxa, System.Collections.Generic.IEnumerable<(Aparelho Mic, int Taxa, string Id)> mics)
        {
            if (saida == null || taxa <= 0) return null;
            var abertos = mics.Where(m => m.Mic != null && m.Taxa > 0).ToList();
            var doFone = abertos.FirstOrDefault(m => saida.Bluetooth && m.Mic.Equipamento != null && m.Mic.Equipamento == saida.Equipamento && NoModoDeChamada(m.Mic, m.Taxa));
            if (doFone.Mic != null) return ($"Som de chamada: {doFone.Id} usa o microfone deste fone", true);
            if (taxa <= Chamada) return ($"Som de chamada ({KHz(taxa)}): algum programa usa o microfone do fone", true);
            var outra = abertos.FirstOrDefault(m => m.Taxa != taxa);
            return outra.Mic == null ? null : ($"{outra.Id} em {KHz(outra.Taxa)}, saída em {KHz(taxa)}: convertido", false);
        }

        public static string KHz(int taxa) => (taxa / 1000.0).ToString("0.#", DialBase.PtBr) + " kHz";
    }

    static class Externo
    {
        /// <summary>Abre um site ou arquivo no programa padrão, sem prender a interface.</summary>
        public static void Abrir(string alvo, string args = null) => System.Threading.Tasks.Task.Run(() =>
        {
            try { using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(alvo, args ?? "") { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception ex) { Falha.Registrar(ex); }
        });
    }
}
