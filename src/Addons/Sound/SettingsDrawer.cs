using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Utilo.Addons.Sound
{
    /// <summary>Configurações: os aparelhos padrão do Windows, vistos e trocados sem sair da mesa.</summary>
    sealed class GavetaDeConfiguracoes : Gaveta
    {
        readonly TextBlock _mic = Valor(), _som = Valor(), _aviso;
        readonly Button _porMic, _porSom, _voltar;
        bool _ocupada;

        public GavetaDeConfiguracoes()
        {
            var p = new StackPanel { Margin = new Thickness(12, 0, 12, 0) };
            var tit = Kit.Texto("Dispositivos padrão do Windows", "Section"); tit.Margin = new Thickness(4, 2, 0, 6);
            p.Children.Add(tit);

            var agora = Kit.Estilo(new Border(), "Card");
            var linhas = new StackPanel(); agora.Child = linhas;
            linhas.Children.Add(Linha(Icone.Microfone, "Microfone de comunicação", _mic));
            var risco = Kit.Divisor(); risco.Margin = new Thickness(0, 10, 0, 10); linhas.Children.Add(risco);
            linhas.Children.Add(Linha(Icone.Saida, "Saída de som", _som));
            p.Children.Add(agora);

            _porMic = Acao("Definir microfone como padrão de comunicação", () => Fazer(PadroesDoWindows.Microfone, "Pronto. As chamadas passam a ouvir o microfone virtual."));
            _porSom = Acao("Definir saída de som como padrão", () => Fazer(PadroesDoWindows.Saida, TemFone() ? "Pronto. O som do PC passa pelo Utilo Sound até o seu Dispositivo de Saída." : "Pronto. Para ouvir o PC, escolha o seu fone no Dispositivo de Saída."));
            _voltar = Acao("Restaurar padrão anterior", () => Fazer(PadroesDoWindows.Restaurar, "Pronto. O Windows voltou aos aparelhos de antes."));
            _aviso = Kit.Texto("", "Aviso"); _aviso.FontSize = 11.5; _aviso.TextWrapping = TextWrapping.Wrap; _aviso.Margin = new Thickness(2, 2, 2, 10); _aviso.Visibility = Visibility.Collapsed;

            var trocar = Kit.Estilo(new Border(), "Card");
            var c = new StackPanel(); trocar.Child = c;
            c.Children.Add(_porMic); c.Children.Add(_porSom);
            c.Children.Add(Cores.Pintar(new TextBlock
            {
                Text = "O cabo gratuito é um só. Com o Utilo Sound ligado no microfone, a sua voz entra também no som do PC e pode sair dobrada nas gravações.\n"
                     + $"O mais seguro é deixar a saída no seu fone e marcar \"{CartaoSaida.PcNome}\" no Monitorar do Dispositivo de Saída.",
                FontSize = 11.5, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 2, 2, 12),
            }, TextBlock.ForegroundProperty, Tokens.TextoFraco));
            c.Children.Add(_voltar);
            c.Children.Add(_aviso);
            var abrir = Acao("Abrir configurações de som do Windows", () => Externo.Abrir("ms-settings:sound")); abrir.Margin = new Thickness(0);
            c.Children.Add(abrir);
            p.Children.Add(trocar);

            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            g.Children.Add(Topo("Configurações")); g.Children.Add(Kit.Em(Rolagem(p), 0, 1));
            Child = g;
        }

        static TextBlock Valor() => new() { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis };

        static Grid Linha(string icone, string nome, TextBlock valor)
        {
            var g = Kit.Colunas("28", "*");
            var i = Kit.Glifo(icone, 15); i.HorizontalAlignment = HorizontalAlignment.Left;
            var t = new StackPanel();
            t.Children.Add(Cores.Pintar(new TextBlock { Text = nome, FontSize = 11.5 }, TextBlock.ForegroundProperty, Tokens.TextoFraco));
            t.Children.Add(valor);
            g.Children.Add(i); g.Children.Add(Kit.Em(t, 1));
            return g;
        }

        static Button Acao(string texto, Action clique)
        {
            var b = Kit.Botao("Pill", new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, null, clique);
            b.MinHeight = 34; b.Margin = new Thickness(0, 0, 0, 8);
            return b;
        }

        static bool TemFone() => Store.Mesa.De(TipoCanal.Saida).Any(s => Motor.Catalogo.Resolver(s.AparelhoId, s.AparelhoNome, false) is { Cabo: null });

        async void Fazer(Func<Task<PadroesDoWindows.Resultado>> oque, string pronto)
        {
            if (_ocupada) return;
            _ocupada = true; Avisar(null); Atualizar();
            var r = PadroesDoWindows.Resultado.Recusado;
            try { r = await oque(); }
            catch (Exception ex) { Falha.Registrar(ex); }
            _ocupada = false;
            Avisar(r switch
            {
                PadroesDoWindows.Resultado.Pronto => pronto,
                PadroesDoWindows.Resultado.SemCabo => "O microfone virtual não está no Windows agora. Ative-o pela faixa no alto da mesa ou confira nas configurações de som.",
                PadroesDoWindows.Resultado.SemAparelho => "O aparelho de antes não está ligado. Conecte-o e tente de novo, ou escolha outro nas configurações de som.",
                _ => "O Windows não deixou trocar por aqui. Dá para escolher nas configurações de som.",
            }, r != PadroesDoWindows.Resultado.Pronto);
            Atualizar();
        }

        void Avisar(string t, bool atencao = false)
        {
            _aviso.Text = t ?? ""; _aviso.Tag = atencao ? "atencao" : null;
            _aviso.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
        }

        protected override void Abrindo() { Avisar(null); Atualizar(); }

        public override void Atualizar()
        {
            if (!Aberta) return;
            var cat = Motor.Catalogo;
            Aparelho mic = cat.MicrofoneDeChamada, som = cat.PadraoDoWindows(false);
            _mic.Text = Nomes.Curto(mic?.Nome) ?? "Nenhum"; _mic.ToolTip = mic?.Nome;
            _som.Text = Nomes.Curto(som?.Nome) ?? "Nenhuma"; _som.ToolTip = som?.Nome;
            // já é o padrão: não há o que fazer. Sem o cabo o botão continua vivo e explica o que falta
            _porMic.IsEnabled = !_ocupada && !(mic != null && mic.Id == PadroesDoWindows.Ponta(cat, true)?.Id);
            _porSom.IsEnabled = !_ocupada && !(som != null && som.Id == PadroesDoWindows.Ponta(cat, false)?.Id);
            _voltar.IsEnabled = !_ocupada && !Store.Mesa.Antes.Vazio;
        }
    }
}
