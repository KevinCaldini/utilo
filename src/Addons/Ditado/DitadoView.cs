using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Utilo.Addons.Ditado
{
    /// <summary>As opções do Ditado, na tela dele em Meus Apps.</summary>
    sealed class DitadoView : UserControl
    {
        static readonly string[] Estilos = { "Natural (com pontuação e acentos)", "Direto (mais seco)" };
        readonly StackPanel _linhas = new();
        readonly DispatcherTimer _relogio = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
        TextBlock _quanto;

        public DitadoView()
        {
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Ditado;component/Theme.xaml") });
            Content = PecasDoPainel.Cartao(_linhas);
            Montar();
            _relogio.Tick += (_, __) => Contar();
            Loaded += (_, __) => { DitadoModelo.Mudou -= Montar; DitadoModelo.Mudou += Montar; _relogio.IsEnabled = DitadoModelo.Baixando; };
            Unloaded += (_, __) => { DitadoModelo.Mudou -= Montar; _relogio.Stop(); };
        }

        void Contar() { if (_quanto != null) _quanto.Text = DitadoModelo.Andamento.ToString("P0"); }

        void Montar()
        {
            _linhas.Children.Clear();
            _relogio.IsEnabled = DitadoModelo.Baixando;
            var c = Config.Agora;
            if (!DitadoModelo.Instalado) Motor();

            // a caixa do atalho é a mesma de toda extensão; quem a faz e guarda a tecla é o Utilo, que refaz esta tela quando ela muda
            if (AppDomain.CurrentDomain.GetData("Utilo.CaixaDeAtalho") is Func<string, FrameworkElement> caixa) Linha("\uE92E", "Tecla de atalho", null, caixa("ditado"));
            bool tem = (AppDomain.CurrentDomain.GetData("Utilo.TemAtalho") as Func<string, bool>)?.Invoke("ditado") == true;
            var modo = Linha("\uE765", "Modo do atalho", null, PecasDoPainel.Escolha(new[] { ("apertar", "Apertar para ligar e desligar"), ("segurar", "Segurar para falar") }, c.Segurar ? "segurar" : "apertar", id => { c.Segurar = id == "segurar"; Config.Gravar(); }));
            modo.IsEnabled = tem; modo.Opacity = tem ? 1 : 0.45;

            Linha("\uE720", "Microfone", null, Microfones());
            var (estilo, nome) = BotaoDeLista(Estilos[c.Direto ? 1 : 0]);
            estilo.Click += (_, __) => AbrirLista(estilo, Estilos, c.Direto ? 1 : 0, i => { c.Direto = i == 1; Config.Gravar(); nome.Text = Estilos[i]; });
            Linha("\uE8D2", "Estilo do texto", null, estilo);
            if (DitadoModelo.Instalado) Motor();
        }

        Grid Linha(string glifo, string texto, string explica, UIElement controle)
        {
            var l = PecasDoPainel.Linha(glifo, texto, explica, out var lugar);
            l.MinHeight = 44;
            lugar.Child = controle;
            _linhas.Children.Add(l);
            return l;
        }

        /// <summary>O motor de voz: faltando, baixando ou no disco.</summary>
        void Motor()
        {
            const string Nome = "Motor de voz", Explica = "É ele que transforma a fala em texto, aqui no PC, sem internet. Baixa uma vez só.";
            _quanto = null;
            var direita = new StackPanel { Orientation = Orientation.Horizontal };
            var diz = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 1), Foreground = Tokens.Pincel(Tokens.TextoFraco) };
            direita.Children.Add(diz);
            if (DitadoModelo.Baixando)
            {
                _quanto = diz; Contar();
                direita.Children.Add(PecasDoPainel.Botao("Cancelar", null, DitadoModelo.Cancelar));
            }
            else if (DitadoModelo.Instalado)
            {
                diz.Text = DitadoModelo.Peso + " no disco";
                direita.Children.Add(PecasDoPainel.Botao("Apagar", Simbolo.Lixeira, DitadoModelo.Apagar));
            }
            else
            {
                diz.Text = DitadoModelo.Peso;
                direita.Children.Add(PecasDoPainel.Botao("Baixar", "\uE896", () => _ = DitadoModelo.Baixar(), "AccentPill"));
            }
            Linha("\uE950", Nome, Explica, direita);
            if (DitadoModelo.Erro != null && !DitadoModelo.Baixando)
                _linhas.Children.Add(new TextBlock { Text = DitadoModelo.Erro, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(28, 0, 0, 8), Foreground = Tokens.Pincel(Tokens.TextoFraco) });
        }

        static FrameworkElement Microfones()
        {
            const string Padrao = "Padrão do Windows";
            var c = Config.Agora;
            var (botao, nome) = BotaoDeLista(Padrao);
            async Task<List<(string Id, string Nome)>> Ler()
            {
                var l = new List<(string Id, string Nome)> { (null, Padrao) };
                try { l.AddRange(await Task.Run(DitadoMicrofone.Listar)); }
                catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException) { Falha.Registrar(ex); }
                // o escolhido que não está ligado agora: vale o padrão até ele voltar
                nome.Text = l.FirstOrDefault(m => m.Id == c.Microfone).Nome ?? Padrao;
                return l;
            }
            if (c.Microfone != null) _ = Ler();
            botao.Click += async (_, __) =>
            {
                var l = await Ler();
                if (!botao.IsLoaded) return;
                AbrirLista(botao, l.Select(m => m.Nome).ToArray(), Math.Max(0, l.FindIndex(m => m.Id == c.Microfone)), i => { c.Microfone = l[i].Id; Config.Gravar(); nome.Text = l[i].Nome; });
            };
            return botao;
        }

        static (Button Botao, TextBlock Nome) BotaoDeLista(string agora)
        {
            var nome = new TextBlock { Text = agora, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var seta = PecasDoPainel.Glifo(Simbolo.Baixo, 10); seta.Margin = new Thickness(10, 1, 0, 0);
            DockPanel.SetDock(seta, Dock.Right);
            // largura fixa: a lista abre embaixo sem passar da janela, seja qual for a opção escolhida
            var b = new Button { Content = new DockPanel { Width = 250, Children = { seta, nome } } };
            b.SetResourceReference(StyleProperty, "Pill");
            return (b, nome);
        }

        static void AbrirLista(Button dono, string[] opcoes, int agora, Action<int> escolheu) =>
            MenuDeContexto.Abrir(dono, opcoes.Select((o, i) => new MenuDeContexto.Item(i == agora ? "\uE73E" : "", o, () => escolheu(i))), noPonteiro: false);
    }
}
