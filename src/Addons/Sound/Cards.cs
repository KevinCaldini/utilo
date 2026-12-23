using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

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
        readonly Button _botaoNome;
        readonly ToggleButton _estrela;
        readonly StackPanel _acoes;
        string _recado;
        DateTime _recadoAte;

        protected Cartao(SoundView v, Canal c)
        {
            V = v; C = c;
            Kit.Estilo(this, "SoundCard");

            var linha = Kit.Colunas("Auto", "*", "Auto");
            linha.Children.Add(new TextBlock { Text = c.Id + "  •  ", FontSize = 13, FontWeight = FontWeights.SemiBold });
            linha.Children.Add(Kit.Em(_nome, 1));
            var seta = Kit.Glifo(Icone.Baixo, 8); seta.Margin = new Thickness(7, 2, 0, 0);
            linha.Children.Add(Kit.Em(seta, 2));
            _aviso = Kit.Texto("", "Aviso"); _aviso.Visibility = Visibility.Collapsed;
            var pilha = new StackPanel(); pilha.Children.Add(linha); pilha.Children.Add(_aviso);
            _botaoNome = Kit.Botao("Nome", pilha, null, () => EscolherOrigem(_botaoNome));
            _botaoNome.Margin = new Thickness(-7, 0, 6, 0);
            _botaoNome.Height = 32;

            _acoes = Kit.Fila();
            foreach (var x in Extras()) _acoes.Children.Add(x);
            _acoes.Children.Add(Kit.Botao("BotaoIcone", Icone.Redefinir, "Redefinir", () => { C.Redefinir(); Mudou(); Atualizar(); }));
            _estrela = Kit.Chave("ChaveIcone", null, null, sim => { C.Favorito = sim; Store.Touch(); V.FavoritosMudaram(); Atualizar(); });
            _acoes.Children.Add(_estrela);
            if (!c.Permanente) _acoes.Children.Add(Kit.Botao("BotaoPerigo", Icone.Lixeira, "Apagar", () => V.Apagar(C)));
        }

        /// <summary>Cabeçalho fino, a linha de ponta a ponta e o corpo, que ocupa o resto da altura.</summary>
        protected void Montar(UIElement corpo)
        {
            var cab = Kit.Colunas("*", "Auto");
            cab.Margin = new Thickness(16, 4, 10, 4); cab.Height = 32;
            cab.Children.Add(_botaoNome); cab.Children.Add(Kit.Em(_acoes, 1));
            var g = new Grid();
            foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) }) g.RowDefinitions.Add(new RowDefinition { Height = h });
            g.Children.Add(cab);
            g.Children.Add(Kit.Em(Kit.Divisor(), 0, 1));
            g.Children.Add(Kit.Em(new Border { Padding = new Thickness(16), Child = corpo }, 0, 2));
            Content = g;
            Atualizar();
        }

        protected virtual UIElement[] Extras() => Array.Empty<UIElement>();
        protected abstract void EscolherOrigem(FrameworkElement alvo);
        /// <summary>Nome do que está no cartão agora (nulo: nada escolhido).</summary>
        protected abstract string Nome();
        protected abstract (string Texto, bool Atencao) Situacao();
        /// <summary>O porquê da situação, na dica dela (nulo: ela já diz tudo).</summary>
        protected virtual string Explicacao() => null;
        /// <summary>Um passo dos medidores (~30 por segundo, só na tela).</summary>
        public abstract void Quadro(double dt);

        protected void Mudou() => V.Mudou();

        /// <summary>Recado passageiro na linha de situação (arquivo recusado...).</summary>
        protected void Recado(string t) { _recado = t; _recadoAte = DateTime.Now.AddSeconds(5); Atualizar(); }

        /// <summary>Acerta tudo com o estado do canal e do motor.</summary>
        public virtual void Atualizar()
        {
            var nome = Nome();
            _nome.Text = nome ?? "Escolher";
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

        /// <summary>Botão de ligar com ícone, nome no meio e um "i" apagado na ponta: a dica diz em uma frase o que ele faz.</summary>
        protected ToggleButton Alternar(string texto, FrameworkElement icone, string dica, Action<bool> mudou)
        {
            icone.Margin = new Thickness(0, 0, 8, 0);
            var meio = Kit.Fila(icone, new TextBlock { Text = texto, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
            meio.HorizontalAlignment = HorizontalAlignment.Center;
            var i = Kit.Glifo(Icone.Info, 12); i.HorizontalAlignment = HorizontalAlignment.Right; i.Opacity = 0.55;
            var g = new Grid(); g.Children.Add(meio); g.Children.Add(i);
            var b = Kit.Chave("Chave", g, dica, sim => { mudou(sim); Mudou(); V.Sincronizar(this); });
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            return b;
        }

        protected ToggleButton Mono(Action<bool> mudou) => Alternar("Mono", Icone.Mono(), "Junta os lados esquerdo e direito e toca o mesmo som nos dois.", mudou);
        protected ToggleButton Solo(Action<bool> mudou) => Alternar("Solo", Kit.Glifo(Icone.Solo), "Toca só esta entrada e cala as outras.", mudou);
        protected ToggleButton Mudo(string oque, Action<bool> mudou) => Alternar("Mudo", Kit.Glifo(Icone.Mudo), $"Corta o som {oque} sem mexer no ganho.", mudou);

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
        protected static TextBlock Info()
        {
            var i = Kit.Glifo(Icone.Info, 14);
            i.Width = 28; i.Height = 28; i.Padding = new Thickness(7); i.Background = System.Windows.Media.Brushes.Transparent;
            i.Foreground = Tokens.Pincel(Tokens.TextoFraco); i.Cursor = System.Windows.Input.Cursors.Hand;
            i.MouseLeftButtonDown += (_, e) => e.Handled = true;
            i.MouseLeftButtonUp += (_, e) => { e.Handled = true; GuiaDoCabo.Abrir(i); };
            return i;
        }

        /// <summary>
        /// "Utilo Sound": manda o canal para o microfone virtual. Sem o VB-CABLE, ligar mostra em cima o botão que o ativa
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
                var som = Kit.Glifo(Icone.Som, 15); som.Margin = new Thickness(0, 1, 8, 0);
                _b = Kit.Chave("Chave", Kit.Fila(som, new TextBlock { Text = "Utilo Sound", FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }), null,
                    sim =>
                    {
                        dono.C.UtiloSound = sim; dono.Mudou(); dono.V.Sincronizar(dono); dono.Atualizar();
                        if (sim && !Motor.Catalogo.TemCabo) dono.V.ConvidarCabo();
                    });
                _b.Height = 36;
                Children.Add(Kit.Em(_b, 0, 1));
                // o "i" fica por cima do botão, na ponta direita
                _info = Info(); _info.HorizontalAlignment = HorizontalAlignment.Right; _info.Margin = new Thickness(0, 0, 4, 0);
                Children.Add(Kit.Em(_info, 0, 1));
            }

            public void Atualizar()
            {
                var cat = Motor.Catalogo; var c = _d.C;
                _b.IsChecked = c.UtiloSound;
                _info.Foreground = Tokens.Pincel(ThemeKit.Map(c.UtiloSound ? Color.FromRgb(0, 0, 0) : Tokens.TextoFraco));
                var cabo = cat.ResolverCabo(c.CaboId);
                _info.ToolTip = GuiaDoCabo.Texto(cabo);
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
    /// O microfone virtual tem o nome da VB-Audio no Windows. O guia mostra o que é cada ponta e deixa o nome novo pronto para
    /// colar: quem renomeia é a pessoa, nas Configurações do Windows (o driver e o registro não são tocados).
    /// </summary>
    static class GuiaDoCabo
    {
        public const string Entrada = "Utilo Sound - Entrada", Saida = "Utilo Sound - Saída";

        /// <summary>O nosso nome para esta ponta do cabo principal; nulo se não é dele ou se já foi renomeada.</summary>
        public static string Nosso(Aparelho a)
        {
            var c = Motor.Catalogo.ResolverCabo(null);
            string n = a == null || c == null ? null : a.Id == c.Entrada?.Id ? Entrada : a.Id == c.Saida?.Id ? Saida : null;
            return n == null || a.Nome.StartsWith("Utilo Sound", StringComparison.OrdinalIgnoreCase) ? null : n;
        }

        /// <summary>"CABLE Output (VB-Audio Virtual Cable)" sem o que está entre parênteses.</summary>
        static string Ponta(Aparelho a, string padrao)
        {
            if (a == null) return padrao;
            int i = a.Nome.LastIndexOf(" (", StringComparison.Ordinal);
            return i > 0 ? a.Nome[..i] : a.Nome;
        }

        public static string Texto(Cabo c) => c == null
            ? "Jogos, Discord e chamadas recebem a mixagem por um microfone virtual (VB-CABLE).\nAtive em \"Ativar microfone virtual\"."
            : $"Jogos, Discord e chamadas recebem a mixagem:\nneles, escolha o microfone \"{Ponta(c.Saida, "CABLE Output")}\"."
              + (Nosso(c.Saida) == null ? "" : "\nClique para ver como dar a ele o nome Utilo Sound.");

        public static void Abrir(FrameworkElement alvo) => Suspensa.Abrir(alvo, 312, s =>
        {
            var c = Motor.Catalogo.ResolverCabo(null);
            s.Titulo("No Windows e no Discord");
            s.Par(Ponta(c?.Entrada, "CABLE Input"), Entrada);
            s.Par(Ponta(c?.Saida, "CABLE Output"), Saida);
            s.Nota("No Discord, em Dispositivo de entrada, escolha a Saída: é por ela que a mixagem sai.");
            if (c == null) return;
            if (Nosso(c.Entrada) == null && Nosso(c.Saida) == null) return;
            s.Titulo("Trocar o nome no Windows");
            s.Nota("Em Som, abra o aparelho, clique em Renomear e cole o nome.");
            s.Item("Copiar o nome da Entrada", false, () => Copiar(Entrada), null, Kit.Glifo(Icone.Copiar, 14));
            s.Item("Copiar o nome da Saída", false, () => Copiar(Saida), null, Kit.Glifo(Icone.Copiar, 14));
            s.Item("Abrir Som no Windows", false, () => Externo.Abrir("ms-settings:sound"), null, Kit.Glifo(Icone.Ajustes, 14));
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
