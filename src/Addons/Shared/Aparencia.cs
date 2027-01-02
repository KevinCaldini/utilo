using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons
{
    /// <summary>
    /// O tema de cada janela (CLAUDE.md, "Tema e engrenagem em todo menu"): Automático, Escuro ou Claro, sempre nesta ordem e com estes nomes. A escolha
    /// vale para as janelas da extensão, o Utilo guarda (<see cref="ThemeKit.Escolher"/>) e as cores trocam com elas abertas. Aqui estão o seletor, a
    /// linha e a seção prontas para as configurações, a engrenagem do cabeçalho e a janelinha dela nas janelas pequenas.
    /// </summary>
    static class Aparencia
    {
        /// <summary>Num Utilo antigo, que não guarda a escolha de cada extensão, não há o que mostrar.</summary>
        public static bool Tem => ThemeKit.PodeEscolher;

        /// <summary>As três escolhas lado a lado.</summary>
        public static FrameworkElement Seletor()
        {
            var lugar = new Border();
            string mostra = null;
            void Montar()
            {
                mostra = ThemeKit.Choice;
                lugar.Child = PecasDoPainel.Escolha(ThemeKit.Temas, mostra, t => { mostra = t; ThemeKit.AoClicar(t); });
            }
            Montar();
            lugar.IsVisibleChanged += (_, __) => { if (lugar.IsVisible && mostra != ThemeKit.Choice) Montar(); };     // trocado em outro lugar: a tela da extensão no Utilo
            return lugar;
        }

        public static Grid Linha()
        {
            var g = PecasDoPainel.Linha("\uE790", "Tema", null, out var controle);
            controle.Child = Seletor();
            return g;
        }

        /// <summary>A seção "Aparência" das configurações de um painel: o título e o cartão.</summary>
        public static FrameworkElement Secao(bool primeira = false)
        {
            var titulo = PecasDoPainel.Secao("Aparência", primeira);
            return new StackPanel { Children = { titulo, PecasDoPainel.Cartao(Linha()) }, Visibility = Tem ? Visibility.Visible : Visibility.Collapsed };
        }

        /// <summary>Põe a seção na frente do que uma tela de configurações já tem (o primeiro de lá é um título de seção).</summary>
        public static void Primeira(ScrollViewer pagina)
        {
            if (!Tem || pagina.Content is not StackPanel itens) return;
            if (itens.Children.Count > 0 && itens.Children[0] is TextBlock titulo) titulo.Margin = new Thickness(6, 12, 0, 8);
            itens.Children.Insert(0, Secao(true));
        }

        /// <summary>A engrenagem na ponta direita de um cabeçalho de colunas.</summary>
        public static Button Engrenagem(Grid cabecalho, Action clique)
        {
            var b = new Button { Width = 28, Height = 28, Margin = Tokens.BotaoDaPonta, ToolTip = "Configurações", Focusable = false, Visibility = Tem ? Visibility.Visible : Visibility.Collapsed };
            b.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
            var g = PecasDoPainel.Glifo(Simbolo.Engrenagem, Tokens.Icone);
            g.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { Source = b });
            b.Content = g;
            b.Click += (_, __) => clique();
            cabecalho.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(b, cabecalho.ColumnDefinitions.Count - 1);
            cabecalho.Children.Add(b);
            return b;
        }

        /// <summary>A mesma engrenagem para uma janela pequena, que não tem os estilos do painel: abre a janelinha embaixo dela.</summary>
        public static Border Icone(double lado = 28, params Func<UIElement>[] mais)
        {
            var g = PecasDoPainel.Glifo(Simbolo.Engrenagem, Tokens.Icone, PecasDoPainel.Cor(Simbolo.Cor, null));
            var b = new Border
            {
                Child = g, Width = lado, Height = lado, CornerRadius = Tokens.Raio, Background = Brushes.Transparent, ToolTip = "Configurações", Visibility = Tem ? Visibility.Visible : Visibility.Collapsed,
            };
            b.MouseEnter += (_, __) => { Hover.Fundo(b, PecasDoPainel.Cor("#14FFFFFF", null)); Hover.Texto(g, PecasDoPainel.Cor(Simbolo.CorNoMouse, null)); };
            b.MouseLeave += (_, __) => { Hover.Fundo(b, Brushes.Transparent); Hover.Texto(g, PecasDoPainel.Cor(Simbolo.Cor, null)); };
            b.MouseLeftButtonDown += (_, e) => e.Handled = true;        // não arrasta a janela
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Abrir(b, Array.ConvertAll(mais, m => m())); };
            return b;
        }

        /// <summary>Uma linha clicável da janelinha: leva a outro lugar.</summary>
        public static UIElement Ir(string glifo, string texto, Action acao)
        {
            var l = PecasDoPainel.Linha(glifo, texto, null, out _);
            var b = new Border { Child = l, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(-6, 0, 0, 0), CornerRadius = Tokens.Raio, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            b.MouseEnter += (_, __) => Hover.Fundo(b, PecasDoPainel.Cor("#14FFFFFF", null));
            b.MouseLeave += (_, __) => Hover.Fundo(b, Brushes.Transparent);
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Fechar(); acao(); };
            return b;
        }

        // ---------------- a janelinha da engrenagem, nas janelas pequenas ----------------

        static Popup _aberta;
        static DateTime _fechou;

        public static bool Aberta => _aberta != null;
        public static void Fechar() { if (_aberta != null) _aberta.IsOpen = false; }

        /// <summary>
        /// As configurações de uma janela pequena, embaixo da engrenagem dela: o tema e, se houver, o que mais a janela tem para escolher. Clicar de novo
        /// na engrenagem, fora dela ou no Esc fecha.
        /// </summary>
        public static void Abrir(FrameworkElement engrenagem, params UIElement[] mais)
        {
            // o mesmo clique que fecha a janelinha (por ser fora dela) chega aqui em seguida
            if (Aberta || (DateTime.Now - _fechou).TotalMilliseconds < 250) { Fechar(); return; }
            var itens = new StackPanel { Margin = new Thickness(14, 6, 8, 6) };
            itens.Children.Add(Linha());
            foreach (var m in mais) itens.Children.Add(m);
            var entra = new TranslateTransform();
            var caixa = new Border
            {
                Child = itens, MinWidth = 330, CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Janela, Background = PecasDoPainel.Cor("#2C2C2C", null),
                UseLayoutRounding = true, SnapsToDevicePixels = true, RenderTransform = entra, Opacity = 0,
            };
            System.Windows.Documents.TextElement.SetForeground(caixa, PecasDoPainel.Cor("#F2F2F2", null));
            System.Windows.Documents.TextElement.SetFontFamily(caixa, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            var p = SemSombra.Vestir(new Popup
            {
                PlacementTarget = engrenagem, Placement = PlacementMode.Bottom, VerticalOffset = 6, AllowsTransparency = true, StaysOpen = false, Child = caixa,
            });
            var janela = Window.GetWindow(engrenagem);
            // antes de qualquer janela: na maioria delas o Esc fecharia a janela inteira
            void Tecla(object s, PreProcessInputEventArgs e)
            {
                if (e.StagingItem.Input is KeyEventArgs { Key: Key.Escape } k && k.RoutedEvent == Keyboard.PreviewKeyDownEvent) { e.Cancel(); p.IsOpen = false; }
            }
            void Saiu(object s, EventArgs e) => p.IsOpen = false;
            // numa janela que não fica com o foco (o cartão do Explorador, a barra do PiP) o Windows não conta os cliques em outro programa
            var vigia = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            vigia.Tick += (_, __) =>
            {
                const int Esc = 0x1B;
                if (!Apertada(1) && !Apertada(2) && !Apertada(Esc)) return;
                if (Apertada(Esc) || !caixa.IsMouseOver && !engrenagem.IsMouseOver) p.IsOpen = false;
            };
            void Sumiu(object s, DependencyPropertyChangedEventArgs e) => p.IsOpen = false;
            p.Opened += (_, __) =>
            {
                var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
                caixa.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = suave });
                entra.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-4, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = suave });
            };
            p.Closed += (_, __) =>
            {
                vigia.Stop();
                InputManager.Current.PreProcessInput -= Tecla;
                if (janela != null) { janela.Deactivated -= Saiu; janela.LocationChanged -= Saiu; janela.IsVisibleChanged -= Sumiu; }
                if (_aberta == p) { _aberta = null; _fechou = DateTime.Now; }
            };
            InputManager.Current.PreProcessInput += Tecla;
            if (janela != null) { janela.Deactivated += Saiu; janela.LocationChanged += Saiu; janela.IsVisibleChanged += Sumiu; }
            _aberta = p;
            p.IsOpen = true;
            if (janela is not { IsActive: true }) vigia.Start();
        }

        static bool Apertada(int tecla) => (GetAsyncKeyState(tecla) & 0x8000) != 0;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    }
}
