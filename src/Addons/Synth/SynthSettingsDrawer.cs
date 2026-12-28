using System;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>Configurações: o tema, o que fazer quando o teclado não aparece e onde procurar plugins.</summary>
    sealed class SynthSettingsDrawer : Gaveta
    {
        /// <summary>A partir desta compilação do Windows 11 (24H2) a própria Korg pede para não instalar o driver dela.</summary>
        const int SemDriverDaKorg = 26100;
        readonly UtiloSynthView _v;
        readonly TextBlock _pasta;
        readonly Button _tirar;

        public SynthSettingsDrawer(UtiloSynthView v) : base(esquerda: true)
        {
            _v = v;
            var intro = Peca.Fraco("Quase todo teclado USB dos últimos anos funciona sem instalar nada: é só ligar o cabo. O driver só faz falta se o teclado está ligado, com um cabo que passa dados, e mesmo assim não aparece em Entrada (MIDI).");
            intro.LineHeight = 17;
            bool semKorg = Environment.OSVersion.Version.Build >= SemDriverDaKorg;
            var drivers = Peca.Cartao(Peca.Titulo("O teclado não apareceu?"), intro,
                Marca("Yamaha", "Só se o manual do teclado pedir o Yamaha USB-MIDI Driver. O site pede um cadastro.", Externo.Yamaha),
                Marca("Casio", "Só modelos antigos, como o CTK-710 e o CTK-720.", Externo.Casio),
                Marca("Roland", "Procure pelo modelo. Se a página disser Standard Driver, o Windows já tem o que precisa.", Externo.Roland),
                Marca("Korg", semKorg ? "Não instale neste PC: a Korg avisa que o driver dela dá problema nesta versão do Windows. O teclado funciona sem ele." : "Só para os recursos extras da marca. Para tocar, o teclado funciona sem ele.", Externo.Korg));

            _pasta = Peca.Fraco(); _pasta.Margin = new Thickness(0, 0, 0, 10); _pasta.LineHeight = 17;
            var escolher = Peca.Botao("BotaoLargo", "Escolher outra pasta", null, Escolher);
            _tirar = Peca.Botao("BotaoLargo", "Usar só a pasta padrão", null, () => Pasta(null)); _tirar.Margin = new Thickness(0, 8, 0, 0);
            var splice = Peca.Botao("BotaoLargo", "Como instalar o Splice INSTRUMENT", null, () => v.Guiar(Guide.Splice(v.FecharGuia))); splice.Margin = new Thickness(0, 8, 0, 0);
            var plugins = Peca.Cartao(Peca.Titulo("Plugins VST3"), _pasta, escolher, _tirar, splice);

            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            var topo = Topo("Configurações"); topo.Margin = new Thickness(16, 8, 8, 8);
            g.Children.Add(topo); g.Children.Add(Kit.Em(Peca.Rolagem(Peca.Pagina(Peca.Aparencia(), drivers, plugins)), 0, 1));
            Child = g;
        }

        /// <summary>Uma marca: quando o driver dela faz falta e o caminho até a página oficial.</summary>
        static FrameworkElement Marca(string nome, string quando, string onde)
        {
            var g = Kit.Colunas("*", "Auto"); g.Margin = new Thickness(0, 12, 0, 0);
            var texto = Peca.Fraco(quando); texto.Margin = new Thickness(0, 2, 10, 0);
            g.Children.Add(new StackPanel { Children = { new TextBlock { Text = nome, FontSize = 12.5, FontWeight = FontWeights.SemiBold }, texto } });
            var b = Kit.Botao("PilulaCurta", Kit.Meio("Site oficial"), "Abre a página da " + nome + " no navegador", () => Externo.Abrir(onde)); b.Height = 26; b.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(Kit.Em(b, 1));
            return g;
        }

        void Escolher()
        {
            var d = new Microsoft.Win32.OpenFolderDialog { Title = "Onde estão os plugins VST3" };
            if (SynthSettings.Valor.PastaDeVst is { } p) d.InitialDirectory = p;
            if (_v.Dialogo(d)) Pasta(d.FolderName);
        }

        void Pasta(string p) { SynthSettings.Valor.PastaDeVst = p; SynthSettings.Touch(); Atualizar(); _v.MudouPasta(); }

        protected override void Abrindo() => Atualizar();

        public override void Atualizar()
        {
            var p = SynthSettings.Valor.PastaDeVst;
            _pasta.Text = "O Utilo Synth procura em " + Vst3HostService.PastaComum + (p == null ? ", onde quase todos os plugins se instalam." : " e em " + p + ".");
            _tirar.Visibility = Peca.Se(p != null);
        }
    }
}
