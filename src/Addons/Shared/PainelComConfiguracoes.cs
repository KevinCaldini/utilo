using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons
{
    /// <summary>
    /// Um painel da barra mais a tela de configurações dele, para os que não tinham uma: a engrenagem do cabeçalho (<see cref="Aparencia.Engrenagem"/>)
    /// chama <see cref="Abrir"/>, a tela sai para a esquerda e as configurações entram pela direita. Esc e a seta voltam.
    /// Uso: <c>painel.Body = new PainelComConfiguracoes(painel, tela)</c>.
    /// </summary>
    sealed class PainelComConfiguracoes : Grid
    {
        static readonly Duration Tempo = TimeSpan.FromMilliseconds(Tokens.TrocaDePagina);
        readonly Border _tela;
        readonly FrameworkElement _conteudo;
        Grid _config;
        IInputElement _foco;

        public bool Aberta { get; private set; }

        public PainelComConfiguracoes(PanelWindow painel, FrameworkElement tela)
        {
            _conteudo = tela;
            _tela = new Border { Child = tela, RenderTransform = new TranslateTransform() };
            ClipToBounds = true;
            Children.Add(_tela);
            // antes da tela de trás: lá o Esc fecharia o painel inteiro
            PreviewKeyDown += (_, e) => { if (Aberta && e.Key == Key.Escape) { e.Handled = true; Voltar(); } };
            painel.Hidden += () => { Aberta = false; Assentar(); };     // reabre sempre na tela principal
        }

        /// <summary>A engrenagem de uma tela que mora num painel destes.</summary>
        public static Button Engrenagem(Grid cabecalho, PanelWindow painel) => Aparencia.Engrenagem(cabecalho, () => (painel.Body as PainelComConfiguracoes)?.Abrir());

        public void Abrir()
        {
            if (Aberta) return;
            _foco = Keyboard.FocusedElement;
            if (_config == null) { _config = Montar(); Children.Add(_config); }
            Ir(true);
            _config.Focus();        // o teclado não continua mexendo na tela que saiu
        }

        public void Voltar()
        {
            if (!Aberta) return;
            Ir(false);
            if (_foco is UIElement { IsVisible: true } f) f.Focus();
            _foco = null;
        }

        Grid Montar()
        {
            var g = new Grid { Focusable = true, FocusVisualStyle = null, Background = Brushes.Transparent, RenderTransform = new TranslateTransform() };
            g.Resources.MergedDictionaries.Add(_conteudo.Resources);       // os mesmos estilos da tela
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition());
            var topo = new Grid { Margin = Tokens.Cabecalho, MinHeight = 28 };
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.ColumnDefinitions.Add(new ColumnDefinition());
            var volta = new Button { Width = 28, Height = 28, Margin = new Thickness(-6, -4, -4, -4), ToolTip = "Voltar", Focusable = false };
            volta.SetResourceReference(StyleProperty, "IconButton");
            var seta = PecasDoPainel.Glifo(Simbolo.Voltar, Tokens.Icone);
            seta.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = volta });
            volta.Content = seta;
            volta.Click += (_, __) => Voltar();
            topo.Children.Add(volta);
            var titulo = new TextBlock { Text = "Configurações", Margin = new Thickness(12, 0, 8, 1) };
            titulo.SetResourceReference(StyleProperty, "PageTitle");
            SetColumn(titulo, 1); topo.Children.Add(titulo);
            g.Children.Add(topo);
            var rola = new ScrollViewer
            {
                Content = new StackPanel { Margin = Tokens.Pagina, Children = { Aparencia.Secao(true) } }, Focusable = false,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            rola.SetResourceReference(StyleProperty, "OverlayScroll8");
            SetRow(rola, 1); g.Children.Add(rola);
            return g;
        }

        void Ir(bool abrir)
        {
            Aberta = abrir;
            FrameworkElement entra = abrir ? _config : _tela, sai = abrir ? _tela : _config;
            if (!IsVisible || ActualWidth <= 0) { Assentar(); return; }
            double w = ActualWidth, lado = abrir ? 1 : -1;
            entra.Visibility = Visibility.Visible;
            var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
            void Mover(FrameworkElement e, double de, double ate, double some, double aparece, Action fim)
            {
                var x = new DoubleAnimation(de, ate, Tempo) { EasingFunction = suave };
                if (fim != null) x.Completed += (_, __) => fim();
                ((TranslateTransform)e.RenderTransform).BeginAnimation(TranslateTransform.XProperty, x);
                e.BeginAnimation(OpacityProperty, new DoubleAnimation(some, aparece, Tempo) { EasingFunction = suave });
            }
            Mover(entra, lado * w, 0, 0, 1, null);
            Mover(sai, 0, -lado * w, 1, 0, () => { if (Aberta == abrir) Assentar(); });
        }

        /// <summary>Só a tela da vez, inteira e no lugar: nada fica pela metade se o painel se esconde no meio do deslize.</summary>
        void Assentar()
        {
            foreach (var e in new FrameworkElement[] { _tela, _config })
            {
                if (e == null) continue;
                var x = (TranslateTransform)e.RenderTransform;
                x.BeginAnimation(TranslateTransform.XProperty, null); x.X = 0;
                e.BeginAnimation(OpacityProperty, null); e.Opacity = 1;
                e.Visibility = e == _config == Aberta ? Visibility.Visible : Visibility.Collapsed;
            }
        }
    }
}
