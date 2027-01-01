using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>O Tutorial: seis passos dentro da janela, cada um com um desenho feito das mesmas peças da tela.</summary>
    sealed class Guide : Border
    {
        static readonly Color Caixa = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);

        public Guide(Action voltar)
        {
            CornerRadius = new CornerRadius(0, 0, 8, 8); Cores.Pintar(this, BackgroundProperty, Tokens.SuperficieSolida);
            var topo = Kit.Fila(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Voltar, 13), "Voltar", voltar), new TextBlock { Text = "Como usar o Utilo Gamepad", FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center });
            topo.Margin = new Thickness(Tokens.Respiro, Tokens.Respiro, Tokens.Respiro, 0); topo.MinHeight = 32;
            // a margem de cada cartão dá metade do vão, e a da página completa os 8 px da beirada
            const double meio = Tokens.Respiro / 2;
            var grade = new UniformGrid { Columns = 3, Margin = new Thickness(meio) };
            void P(string t, string x, FrameworkElement d) => grade.Children.Add(Cartao(grade.Children.Count + 1, t, x, d, meio));
            P("Ligue o controle", "Pelo cabo USB ou pelo Bluetooth. Ele aparece sozinho, com a ligação e a bateria em cima do desenho.", Dois());
            P("Clique num botão", "Passe o mouse para ver o nome e clique para abrir os ajustes dele no cartão da direita.", Controle(Familia.Xbox, Botao.A));
            P("Troque o que ele faz", "Em Mapa, escolha uma tecla, um clique do mouse ou uma tecla de mídia. O jogo continua recebendo o botão.", Troca());
            P("Confira os analógicos", "Solte os dois e veja o desvio. A zona morta interna deve ficar um pouco acima dele.", Analogicos());
            P("Teste os gatilhos", "As barras mostram a pressão ao vivo. Testar vibração liga os motores na força escolhida.", Gatilhos());
            P("Um perfil por controle", "Em Perfis, prenda um perfil ao seu controle: ele entra sozinho quando você o conectar.", Perfis());
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            g.Children.Add(topo); g.Children.Add(Kit.Em(grade, 0, 1)); Child = g;
            Kit.FecharDicas(this);
        }

        static Border Cartao(int n, string t, string x, FrameworkElement desenho, double margem)
        {
            var numero = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 8, 0), Child = new TextBlock { Text = n.ToString(), FontSize = 11.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            Cores.Pintar(numero, BackgroundProperty, Tokens.Acento); Cores.Pintar((TextBlock)numero.Child, TextBlock.ForegroundProperty, Colors.Black);
            var titulo = Kit.Fila(numero, new TextBlock { Text = t, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }); titulo.Margin = new Thickness(0, 10, 0, 4);
            var texto = Peca.Fraco(x); texto.FontSize = 12; texto.LineHeight = 17;
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 56 });
            var quadro = new Border { CornerRadius = Tokens.Raio, Child = new Viewbox { Child = desenho, Margin = new Thickness(12) } }; Cores.Pintar(quadro, BackgroundProperty, Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF));
            g.Children.Add(quadro); g.Children.Add(Kit.Em(titulo, 0, 1)); g.Children.Add(Kit.Em(texto, 0, 2));
            return Moldura(g, new Thickness(12), new Thickness(margem));
        }

        static Border Moldura(UIElement c, Thickness dentro, Thickness fora, bool azul = false)
        {
            var b = new Border { Child = c, CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Padding = dentro, Margin = fora };
            Cores.Pintar(b, BackgroundProperty, Tokens.Cartao); if (azul) Cores.Pintar(b, BorderBrushProperty, Tokens.Acento); else Cores.Pintar(b, BorderBrushProperty, Bordas.Cartao);
            return b;
        }

        // ---------------- desenhos ----------------

        static FrameworkElement Controle(Familia f, Botao? aceso = null)
        {
            var c = new ControllerCanvasControl { Width = 200, Height = 144, IsHitTestVisible = false }; c.Mostrar(f, false); c.Marcar(aceso);
            return c;
        }
        static FrameworkElement Dois() { var d = Controle(Familia.DualSense); d.Margin = new Thickness(12, 0, 0, 0); return Kit.Fila(Controle(Familia.Xbox), d); }

        static Border Tecla(string t) { var b = Moldura(new TextBlock { Text = t, FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, new Thickness(16, 8, 16, 9), new Thickness()); Cores.Pintar(b, BackgroundProperty, Caixa); return b; }
        static FrameworkElement Troca()
        {
            var seta = Kit.Glifo("\uE72A", 16); seta.Margin = new Thickness(14, 0, 14, 0); Cores.Pintar(seta, TextBlock.ForegroundProperty, Tokens.Acento);
            return Kit.Fila(Tecla("A"), seta, Tecla("Espaço"));
        }

        static FrameworkElement Analogicos()
        {
            StickVisualizerControl V(float x, float y, double m) { var v = new StickVisualizerControl { Width = 84, Height = 84, Margin = new Thickness(m, 0, 0, 0) }; v.Ajustar(new Analogico { Interna = 14, Externa = 8 }, false); v.Por(x, y, true); return v; }
            return Kit.Fila(V(0.07f, 0.05f, 0), V(0.55f, 0.5f, 18));
        }

        static FrameworkElement Gatilhos()
        {
            StackPanel L(string n, double v) { var b = new TriggerBar { Width = 190, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; b.Por(v, 12); var t = Kit.Meio(n); t.Width = 20; var f = Kit.Fila(t, b); f.Margin = new Thickness(0, 5, 0, 5); return f; }
            return new StackPanel { Children = { L("LT", 0.72), L("RT", 0.35) } };
        }

        static FrameworkElement Perfis()
        {
            Border L(string n, string q, bool esta) { var s = Peca.Fraco(q); s.FontSize = 10.5; var b = Moldura(new StackPanel { Width = 150, Children = { new TextBlock { Text = n, FontSize = 12, FontWeight = FontWeights.SemiBold }, s } }, new Thickness(10, 5, 10, 6), new Thickness(0, 3, 0, 3), esta); return b; }
            return new StackPanel { Children = { L("Corrida", "DualSense", true), L("Filmes", "Xbox", false) } };
        }
    }
}
