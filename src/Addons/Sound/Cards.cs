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
            _botaoNome.Height = 34;

            _acoes = Kit.Fila();
            foreach (var x in Extras()) _acoes.Children.Add(x);
            _acoes.Children.Add(Kit.Botao("BotaoIcone", Icone.Redefinir, "Redefinir", () => { C.Redefinir(); Mudou(); Atualizar(); }));
            _estrela = Kit.Chave("ChaveIcone", null, null, sim => { C.Favorito = sim; Store.Touch(); V.FavoritosMudaram(); Atualizar(); });
            _acoes.Children.Add(_estrela);
            if (!c.Permanente) _acoes.Children.Add(Kit.Botao("BotaoPerigo", Icone.Lixeira, "Apagar", () => V.Apagar(C)));

            Cabecalho = Kit.Colunas("*", "Auto");
            Cabecalho.Height = 34;
            Cabecalho.Children.Add(_botaoNome);
            Cabecalho.Children.Add(Kit.Em(_acoes, 1));
        }

        protected Grid Cabecalho { get; }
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

        protected RotaryDial Dial(double tam, double min, double max, RotaryDial.Liquido liq, double passo, Func<double, string> texto, string unidade, Action<double> mudou)
        {
            var d = new RotaryDial(tam, min, max, liq) { Passo = passo, Texto = texto, Unidade = unidade };
            d.Mudou += v => { mudou(v); Mudou(); };
            return d;
        }

        protected static string Sinal(double v) => v == 0 ? "0" : (v > 0 ? "+" : "−") + Math.Abs(v).ToString("0.#", RotaryDial.PtBr);

        protected RotaryDial DialGanho(double tam) =>
            Dial(tam, Canal.GanhoMin, Canal.GanhoMax, RotaryDial.Liquido.Nivel, 1, v => v <= Canal.GanhoMin ? "−∞" : Sinal(v), "dB", v => C.Ganho = v);

        protected static StackPanel ComRotulo(RotaryDial d, string rotulo)
        {
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(d); s.Children.Add(Kit.Texto(rotulo, "Rotulo"));
            return s;
        }

        protected ToggleButton Alternar(string texto, Action<bool> mudou) => Kit.Chave("Chave", texto, null, sim => { mudou(sim); Mudou(); V.Sincronizar(this); });

        protected static StackPanel Pilha(params ToggleButton[] b)
        {
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < b.Length; i++) { b[i].Margin = new Thickness(0, i == 0 ? 0 : 10, 0, 0); b[i].Height = 34; s.Children.Add(b[i]); }
            return s;
        }

        /// <summary>
        /// "Utilo Sound": manda o canal para o microfone virtual. Sem o VB-CABLE instalado, ligar mostra ao lado o caminho
        /// para baixá-lo (sem travar nada); com mais de um cabo, uma seta escolhe qual.
        /// </summary>
        protected sealed class BotaoUtiloSound : Grid
        {
            readonly Cartao _d; readonly ToggleButton _b; readonly Button _baixar, _qual;

            public BotaoUtiloSound(Cartao dono)
            {
                _d = dono;
                foreach (var l in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) ColumnDefinitions.Add(new ColumnDefinition { Width = l });
                var som = Kit.Glifo(Icone.Som, 14); som.Margin = new Thickness(0, 1, 8, 0);
                _b = Kit.Chave("Chave", Kit.Fila(som, new TextBlock { Text = "Utilo Sound", VerticalAlignment = VerticalAlignment.Center }), null,
                    sim => { dono.C.UtiloSound = sim; dono.Mudou(); dono.V.Sincronizar(dono); dono.Atualizar(); });
                _b.Height = 34;
                Children.Add(_b);
                _baixar = Kit.Botao("Caixa", "x", "O microfone virtual usa o VB-CABLE, gratuito. Abre o site oficial.", () => Externo.Abrir("https://vb-audio.com/Cable/"));
                _baixar.SetResourceReference(StyleProperty, "Pill");
                _baixar.Content = Kit.Meio("Instalar VB-CABLE"); _baixar.Height = 34; _baixar.Margin = new Thickness(6, 0, 0, 0);
                Children.Add(Kit.Em(_baixar, 1));
                _qual = Kit.Botao("Caixa", "", "Cabo virtual usado", () => Suspensa.Abrir(_qual, 220, s =>
                {
                    s.Titulo("Cabo virtual");
                    var atual = Motor.Catalogo.ResolverCabo(dono.C.CaboId);
                    foreach (var c in Motor.Catalogo.Cabos)
                        s.Item(c.Nome, c.Nome == atual?.Nome, () => { dono.C.CaboId = c.Nome; dono.Mudou(); dono.Atualizar(); });
                }, true));
                _qual.Height = 34; _qual.Margin = new Thickness(6, 0, 0, 0);
                Children.Add(Kit.Em(_qual, 2));
            }

            public void Atualizar()
            {
                var cat = Motor.Catalogo; var c = _d.C;
                _b.IsChecked = c.UtiloSound;
                var cabo = cat.ResolverCabo(c.CaboId);
                _b.ToolTip = cabo == null ? "Envia para o microfone virtual" : "Nos outros programas, escolha o microfone " + (cabo.Saida?.Nome ?? cabo.Nome);
                _baixar.Visibility = c.UtiloSound && !cat.TemCabo ? Visibility.Visible : Visibility.Collapsed;
                _qual.Visibility = c.UtiloSound && cat.Cabos.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                _qual.Content = new TextBlock { Text = cabo?.Nome ?? "", TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 84 };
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
