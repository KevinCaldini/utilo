using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>Um passo a passo dentro da janela: seis cartões numerados, cada um com um desenho pequeno do que fazer.</summary>
    sealed class Guide : Border
    {
        sealed record Passo(string Titulo, string Texto, FrameworkElement Desenho);

        Guide(string titulo, Action voltar, Button acao, params Passo[] passos)
        {
            CornerRadius = new CornerRadius(0, 0, 8, 8);
            Cores.Pintar(this, BackgroundProperty, Tokens.SuperficieSolida);
            var topo = Kit.Colunas("*", "Auto"); topo.Margin = new Thickness(Tokens.Respiro, Tokens.Respiro, Tokens.Respiro, 0); topo.MinHeight = 32;
            topo.Children.Add(Kit.Fila(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Voltar, 13), "Voltar", voltar),
                new TextBlock { Text = titulo, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center }));
            if (acao != null) topo.Children.Add(Kit.Em(acao, 1));

            // a margem de cada cartão dá metade do vão, e a da página completa os 8 px da beirada
            const double meio = Tokens.Respiro / 2;
            var grade = new UniformGrid { Columns = 3, Margin = new Thickness(meio) };
            for (int i = 0; i < passos.Length; i++) grade.Children.Add(Cartao(i + 1, passos[i], meio));
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            g.Children.Add(topo); g.Children.Add(Kit.Em(grade, 0, 1));
            Child = g;
            Kit.FecharDicas(this);
        }

        static Border Cartao(int n, Passo p, double margem)
        {
            var numero = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 8, 0), Child = new TextBlock { Text = n.ToString(), FontSize = 11.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            Cores.Pintar(numero, BackgroundProperty, Tokens.Acento); Cores.Pintar((TextBlock)numero.Child, TextBlock.ForegroundProperty, System.Windows.Media.Colors.Black);
            var titulo = Kit.Fila(numero, new TextBlock { Text = p.Titulo, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }); titulo.Margin = new Thickness(0, 10, 0, 4);
            var texto = Peca.Fraco(p.Texto); texto.FontSize = 12; texto.LineHeight = 17;
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 56 });
            // o desenho ocupa o que sobra do cartão, em vetores: cresce sem perder nitidez
            var quadro = new Border { CornerRadius = Tokens.Raio, Child = new Viewbox { Child = p.Desenho, Margin = new Thickness(12) } };
            Cores.Pintar(quadro, BackgroundProperty, System.Windows.Media.Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF));
            g.Children.Add(quadro); g.Children.Add(Kit.Em(titulo, 0, 1)); g.Children.Add(Kit.Em(texto, 0, 2));
            return Card.Moldura(g, new Thickness(12), new Thickness(margem));
        }

        public static Guide Uso(Action voltar) => new("Como usar o Utilo Synth", voltar, null,
            new("Ligue o teclado", "Conecte o cabo USB. O Utilo Synth acha o teclado sozinho, sem instalar nada.", GuideScenes.Ligar()),
            new("Confira a luz", "Toque uma tecla: a luz verde de Entrada (MIDI) acende. Com mais de um teclado, escolha na lista.", GuideScenes.Luz()),
            new("Escolha onde ouvir", "Em Saída (Áudio), escolha o fone ou a caixa. Com a Baixa latência, o som sai quase junto com a tecla.", GuideScenes.Ouvir()),
            new("Toque", "O piano já vem pronto. As teclas acendem na tela e também funcionam com o mouse.", GuideScenes.Tocar()),
            new("Grave e salve", "Um clique no botão vermelho começa, outro para. Salve em WAV, MP3 ou MIDI. No Reprodutor, as músicas .mid tocam no PC ou no seu piano.", GuideScenes.Gravar()),
            new("Vá além do piano", "O Modo avançado tem outros sons, SoundFonts, plugins VST3, pedal e transposição.", GuideScenes.Avancado()));

        public static Guide Splice(Action voltar) => new("Splice INSTRUMENT no Utilo Synth", voltar,
            Peca.Botao("BotaoPrincipal", "Baixar no site oficial", "Abre splice.com no navegador", () => Externo.Abrir(Externo.Splice)),
            new("Baixe", "No site oficial, crie a conta grátis com o seu e-mail e baixe o instalador para Windows.", GuideScenes.Baixar()),
            new("Instale", "Siga o instalador e não mude a pasta do VST3: é a padrão, onde o Utilo Synth procura.", GuideScenes.Instalar()),
            new("Entre na conta", "Abra o Splice INSTRUMENT uma vez pelo menu Iniciar e entre com o mesmo e-mail.", GuideScenes.Entrar()),
            new("Baixe um som", "Na aba Discover, baixe um instrumento. A pasta dos sons fica em Account, Preferences, Content.", GuideScenes.Som()),
            new("Procure aqui", "No Modo avançado, abra Plugin VST3 e clique em Procurar de novo.", GuideScenes.Procurar()),
            new("Escolha e toque", "Selecione o Splice INSTRUMENT na lista. Os sons baixados aparecem logo embaixo, e o botão ao lado abre a tela dele.", GuideScenes.Escolher()));
    }
}
