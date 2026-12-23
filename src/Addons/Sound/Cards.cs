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
            _botaoNome.Height = 30;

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
            cab.Margin = new Thickness(14, 3, 8, 3); cab.Height = 30;
            cab.Children.Add(_botaoNome); cab.Children.Add(Kit.Em(_acoes, 1));
            var g = new Grid();
            foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) }) g.RowDefinitions.Add(new RowDefinition { Height = h });
            g.Children.Add(cab);
            g.Children.Add(Kit.Em(Kit.Divisor(), 0, 1));
            g.Children.Add(Kit.Em(new Border { Padding = new Thickness(14, 12, 14, 14), Child = corpo }, 0, 2));
            Content = g;
            Atualizar();
        }

        protected virtual UIElement[] Extras() => Array.Empty<UIElement>();
        protected abstract void EscolherOrigem(FrameworkElement alvo);
        /// <summary>Nome do que está no cartão agora (nulo: nada escolhido).</summary>
        protected abstract string Nome();
        protected abstract (string Texto, bool Atencao) Situacao();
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
            var d = new RotaryDial(Canal.GanhoMin, Canal.GanhoMax) { Passo = 1, Texto = Sinal, Unidade = "dB" };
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

        protected ToggleButton Alternar(string texto, Action<bool> mudou) => Kit.Chave("Chave", texto, null, sim => { mudou(sim); Mudou(); V.Sincronizar(this); });

        /// <summary>Os dials à esquerda e a coluna dos botões à direita, com "Utilo Sound" no canto de baixo.</summary>
        protected static Grid ComBotoes(GrupoDeDials dials, ToggleButton[] botoes, params UIElement[] embaixo)
        {
            var pilha = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < botoes.Length; i++) { botoes[i].Margin = new Thickness(12, i == 0 ? 0 : 8, 12, 0); botoes[i].Height = 34; pilha.Children.Add(botoes[i]); }
            var coluna = new Grid();
            coluna.RowDefinitions.Add(new RowDefinition());
            coluna.Children.Add(pilha);
            for (int i = 0; i < embaixo.Length; i++)
            {
                coluna.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                coluna.Children.Add(Kit.Em(embaixo[i], 0, i + 1));
            }
            var g = Kit.Colunas("*", "16", "184");
            g.Children.Add(dials); g.Children.Add(Kit.Em(coluna, 2));
            return g;
        }

        /// <summary>O "i" ao lado do Utilo Sound: por onde jogos e chamadas recebem a mixagem.</summary>
        protected static TextBlock Info()
        {
            var i = Kit.Glifo(Icone.Info, 14);
            i.Width = 26; i.Height = 30; i.Padding = new Thickness(6, 8, 0, 0); i.Background = System.Windows.Media.Brushes.Transparent;
            i.Foreground = Tokens.Pincel(Tokens.TextoFraco);
            return i;
        }

        protected static string TextoDoCabo(Cabo c) => c == null
            ? "Jogos, Discord e chamadas recebem a mixagem por um microfone virtual (VB-CABLE).\nAtive em \"Ativar microfone virtual\"."
            : $"Jogos, Discord e chamadas recebem a mixagem:\nneles, escolha o microfone \"{c.Saida?.Nome ?? "CABLE Output"}\".";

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
                _b.Height = 38;
                Children.Add(Kit.Em(_b, 0, 1));
                // o "i" fica por cima do botão, na ponta direita
                _info = Info(); _info.HorizontalAlignment = HorizontalAlignment.Right; _info.Margin = new Thickness(0, 0, 6, 0);
                _info.MouseLeftButtonDown += (_, e) => { e.Handled = true; _b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); };
                Children.Add(Kit.Em(_info, 0, 1));
            }

            public void Atualizar()
            {
                var cat = Motor.Catalogo; var c = _d.C;
                _b.IsChecked = c.UtiloSound;
                _info.Foreground = Tokens.Pincel(ThemeKit.Map(c.UtiloSound ? Color.FromRgb(0, 0, 0) : Tokens.TextoFraco));
                var cabo = cat.ResolverCabo(c.CaboId);
                _info.ToolTip = TextoDoCabo(cabo);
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
