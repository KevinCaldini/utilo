using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>Os desenhos dos guias, em vetores de 260 x 96 e nas cores do tema. Parados: só existem com o guia aberto.</summary>
    static class GuideScenes
    {
        const double L = 260, A = 96;
        static readonly Color Traco = Color.FromRgb(0xA8, 0xA8, 0xA8), Verde = Color.FromRgb(0x5E, 0xD8, 0x7A), Vermelho = Color.FromRgb(0xE8, 0x48, 0x3F);
        static readonly Color Caixa = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF), Marfim = Color.FromRgb(0xE9, 0xE9, 0xE9), Ebano = Color.FromRgb(0x1E, 0x1E, 0x1E);

        static Canvas Cena(params UIElement[] itens) { var c = new Canvas { Width = L, Height = A }; foreach (var i in itens) if (i != null) c.Children.Add(i); return c; }
        static T Em<T>(T el, double x, double y) where T : UIElement { Canvas.SetLeft(el, x); Canvas.SetTop(el, y); return el; }

        static Border Bloco(double x, double y, double w, double h, Color fundo, double raio = 6, string borda = null)
        {
            var b = Cores.Pintar(new Border { Width = w, Height = h, CornerRadius = new CornerRadius(raio) }, Border.BackgroundProperty, fundo);
            if (borda != null) { b.BorderThickness = new Thickness(1); Cores.Pintar(b, Border.BorderBrushProperty, borda); }
            return Em(b, x, y);
        }

        static TextBlock Letra(string t, double x, double y, double tam = 11, Color? cor = null, bool forte = false) =>
            Em(Cores.Pintar(new TextBlock { Text = t, FontSize = tam, FontWeight = forte ? FontWeights.SemiBold : FontWeights.Normal }, TextBlock.ForegroundProperty, cor ?? Tokens.Texto), x, y);

        static TextBlock Glifo(string g, double x, double y, double tam, Color? cor = null) { var t = Kit.Glifo(g, tam); Cores.Pintar(t, TextBlock.ForegroundProperty, cor ?? Tokens.Texto); return Em(t, x, y); }

        static Path Linha(string d, Color cor, double grossura = 2) =>
            Cores.Pintar(new Path { Data = Geometry.Parse(d), StrokeThickness = grossura, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round }, Shape.StrokeProperty, cor);

        static Ellipse Ponto(double x, double y, double d, Color cor) => Em(Cores.Pintar(new Ellipse { Width = d, Height = d }, Shape.FillProperty, cor), x, y);

        /// <summary>Um pedaço de teclado, com as teclas brancas pedidas acesas. As cores do piano não mudam com o tema.</summary>
        static Canvas Piano(double x, double y, int brancas, double w, double h, params int[] acesas)
        {
            var c = new Canvas { Width = brancas * w, Height = h };
            for (int i = 0; i < brancas; i++)
            {
                bool a = System.Array.IndexOf(acesas, i) >= 0;
                var t = new Border { Width = w - 1.5, Height = h, CornerRadius = new CornerRadius(0, 0, 3, 3) };
                if (a) Cores.Pintar(t, Border.BackgroundProperty, Tokens.Acento); else t.Background = Tokens.Pincel(Marfim);
                c.Children.Add(Em(t, i * w, 0));
            }
            for (int i = 0; i < brancas - 1; i++)
                if (i % 7 is not (2 or 6)) c.Children.Add(Em(new Border { Width = w * 0.58, Height = h * 0.6, CornerRadius = new CornerRadius(0, 0, 2, 2), Background = Tokens.Pincel(Ebano) }, (i + 1) * w - w * 0.29 - 0.75, 0));
            return Em(c, x, y);
        }

        /// <summary>Uma lista suspensa fechada, como as da tela.</summary>
        static UIElement[] Lista(double x, double y, double w, string texto) => new UIElement[] { Bloco(x, y, w, 26, Caixa, 8, Bordas.Cartao), Letra(texto, x + 10, y + 5), Linha($"M{x + w - 18},{y + 11} l4,4 l4,-4", Tokens.Texto, 1.2) };

        static Path Ponteiro(double x, double y)
        {
            var p = new Path { Data = Geometry.Parse("M0,0 L0,14.5 L3.6,11.3 L6,16.8 L8.6,15.7 L6.2,10.4 L11,10.2 Z"), Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round };
            return Em(p, x, y);
        }

        static Canvas Com(UIElement[] antes, params UIElement[] depois) { var c = Cena(antes); foreach (var d in depois) c.Children.Add(d); return c; }

        // ---------------- como usar ----------------

        public static FrameworkElement Ligar() => Cena(
            Bloco(6, 30, 112, 54, Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF), 6, Bordas.Destaque), Piano(12, 44, 10, 10, 34),
            Linha("M118,50 C146,50 134,72 162,72 L176,72", Tokens.Acento, 2.4),
            Bloco(176, 14, 78, 54, Caixa, 6, Bordas.Destaque), Bloco(168, 70, 90, 6, Traco, 3), Glifo("\uE8D6", 203, 27, 24, Tokens.Acento));

        public static FrameworkElement Luz() => Com(Lista(30, 46, 200, "Meu teclado"),
            Glifo("\uE765", 30, 19, 15), Letra("Entrada (MIDI)", 54, 17, 12.5, null, true), Ponto(143, 17, 17, Color.FromArgb(0x40, 0x5E, 0xD8, 0x7A)), Ponto(147, 21, 9, Verde));

        public static FrameworkElement Ouvir() => Com(Lista(30, 10, 200, "Fone de ouvido"),
            Letra("Volume", 30, 45), Bloco(84, 51, 146, 4, Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF), 2), Bloco(84, 51, 104, 4, Tokens.Acento, 2), Ponto(182, 46, 14, Tokens.Acento),
            Letra("Baixa latência", 30, 70), Bloco(194, 69, 36, 18, Tokens.Acento, 9), Ponto(216, 73, 10, Colors.Black));

        public static FrameworkElement Tocar() => Cena(Piano(25, 14, 14, 15, 68, 2, 4, 8), Ponteiro(151, 60));

        public static FrameworkElement Gravar() => Cena(
            Bloco(24, 24, 48, 48, Caixa, 8, Bordas.Cartao), Bloco(39, 39, 18, 18, Vermelho, 4), Letra("0:12", 84, 32, 22, null, true),
            Letra("WAV", 178, 16), Letra("MP3", 178, 40), Letra("MIDI", 178, 64), Glifo(Icone.Salvar, 214, 17, 13, Tokens.Acento), Glifo(Icone.Salvar, 214, 41, 13, Tokens.Acento), Glifo(Icone.Salvar, 214, 65, 13, Tokens.Acento),
            Linha("M150,48 L166,24 M150,48 L166,48 M150,48 L166,72", Traco, 1.4));

        public static FrameworkElement Avancado() => Cena(
            Bloco(48, 8, 164, 30, Caixa, 8, Bordas.Cartao), Letra("Modo avançado", 60, 15, 11.5, null, true), Bloco(166, 14, 36, 18, Tokens.Acento, 9), Ponto(188, 18, 10, Colors.Black),
            Bloco(10, 54, 72, 28, Tokens.Acento, 8), Letra("Utilo", 33, 60, 11, Colors.Black), Bloco(88, 54, 78, 28, Caixa, 8, Bordas.Cartao), Letra("SoundFont", 101, 60), Bloco(172, 54, 78, 28, Caixa, 8, Bordas.Cartao), Letra("Plugin VST3", 181, 60));

        // ---------------- Splice INSTRUMENT ----------------

        static UIElement[] Janela(string titulo) => new UIElement[] { Bloco(20, 6, 220, 84, Caixa, 8, Bordas.Destaque), Letra(titulo, 32, 11, 10.5, Traco), Glifo(Icone.Fechar, 222, 14, 8, Traco) };

        public static FrameworkElement Baixar() => Com(Janela("splice.com/instrument"),
            Bloco(72, 42, 116, 28, Tokens.Acento, 8), Letra("Download", 104, 48, 11.5, Colors.Black, true), Ponteiro(172, 58));

        public static FrameworkElement Instalar() => Com(Janela("Instalador"),
            Glifo(Icone.Pasta, 34, 38, 18, Tokens.Acento), Letra("Common Files", 62, 32), Letra("VST3", 62, 48, 11, null, true),
            Bloco(34, 74, 192, 5, Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF), 2.5), Bloco(34, 74, 132, 5, Tokens.Acento, 2.5));

        public static FrameworkElement Entrar() => Com(Janela("Splice INSTRUMENT"),
            Glifo("\uE77B", 36, 42, 26, Tokens.Acento), Bloco(78, 32, 146, 20, Caixa, 5, Bordas.Destaque), Letra("seu e-mail", 86, 34, 10.5, Traco), Bloco(78, 58, 146, 20, Tokens.Acento, 5), Letra("Entrar", 135, 60, 10.5, Colors.Black, true));

        public static FrameworkElement Som() => Com(Janela("Discover"),
            Bloco(32, 32, 58, 46, Caixa, 6, Bordas.Cartao), Bloco(100, 32, 58, 46, Caixa, 6, Bordas.Escolhida), Bloco(168, 32, 58, 46, Caixa, 6, Bordas.Cartao),
            Glifo("\uE8D6", 52, 45, 17, Traco), Glifo("\uE896", 120, 45, 17, Tokens.Acento), Glifo("\uE8D6", 188, 45, 17, Traco));

        public static FrameworkElement Procurar() => Com(Lista(20, 46, 180, "Procurando…"),
            Bloco(20, 12, 70, 24, Caixa, 8, Bordas.Cartao), Letra("SoundFont", 29, 16, 10.5), Bloco(96, 12, 84, 24, Tokens.Acento, 8), Letra("Plugin VST3", 108, 16, 10.5, Colors.Black),
            Bloco(208, 46, 26, 26, Caixa, 8, Bordas.Escolhida), Glifo(Icone.Recarregar, 214, 52, 13), Ponteiro(225, 62));

        public static FrameworkElement Escolher() => Com(Lista(20, 12, 184, "Splice INSTRUMENT"),
            Bloco(212, 12, 28, 26, Caixa, 8, Bordas.Escolhida), Glifo(Icone.Soltar, 219, 18, 13), Bloco(20, 48, 130, 26, Caixa, 8, Bordas.Cartao), Letra("Soft Piano", 31, 54, 10.5), Piano(160, 48, 8, 10, 34, 1, 3, 5));
    }
}
