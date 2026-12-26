using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>Uma das telas internas do painel. "Sair" solta o que ela ouvia.</summary>
    interface IPagina { string Titulo { get; } void Sair(); }

    /// <summary>
    /// O painel: o cabeçalho fixo e, embaixo, uma tela por vez (os cartões, as configurações de uma tela ou as gerais), sempre com deslize. Voltar faz o
    /// caminho inverso.
    /// </summary>
    sealed class BrilhoView : UserControl
    {
        readonly PanelWindow _painel;
        readonly Grid _paginas = new() { ClipToBounds = true };
        FrameworkElement _icone;
        Button _voltar, _engrenagem;
        TextBlock _titulo;
        Grid _raiz;
        Pergunta _pergunta;
        Action _deVolta;            // aberto pelo card do Utilo: a seta da primeira tela volta para lá
        IPagina _atual;
        ScrollViewer _rolagem;
        /// <summary>A tela cujas configurações estão abertas (a identidade: o objeto muda quando as telas mudam).</summary>
        string _tela;

        public BrilhoView(PanelWindow painel)
        {
            _painel = painel; Focusable = true; FocusVisualStyle = null;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            PreviewKeyDown += Tecla;
            PreviewMouseDown += (_, e) => Capturador.CliqueFora(e.OriginalSource as DependencyObject);
            painel.Deactivated += (_, __) => Capturador.Cancelar();
            painel.Hidden += () => { Capturador.Cancelar(); Largar(false); Central.Fechou(); };
            Central.Mudaram += Telas;
            Construir();
        }

        public void Sair() { Central.Mudaram -= Telas; Capturador.Cancelar(); Largar(true); }
        // escondido, o painel para de ouvir as telas; o desenho fica até a próxima abertura montar outro
        void Largar(bool limpar) { _pergunta?.Fechar(); _atual?.Sair(); _atual = null; if (limpar) { _paginas.Children.Clear(); _rolagem = null; } }

        /// <summary>Vai aparecer: começa sempre nos cartões.</summary>
        public void Preparar(Action deVolta)
        {
            _deVolta = deVolta; _tela = null;
            Mostrar(new PaginaPrincipal(this), 0);
            Central.Abriu();
            Focus();
        }

        /// <summary>A altura do painel: a dos cartões, para uma tela só não deixar metade vazia, sem passar de 720 (daí em diante rola).</summary>
        public double Altura()
        {
            Measure(new Size(Tokens.Largura - 2, double.PositiveInfinity));
            double h = Math.Ceiling(DesiredSize.Height) + 2;    // o risco de 1 px da janela, em cima e embaixo
            InvalidateMeasure();
            return Math.Clamp(h, 460, 720);
        }

        /// <summary>Monta tudo de novo nas cores do tema, sem sair de onde se está.</summary>
        public void Construir()
        {
            Resources.MergedDictionaries.Clear(); Resources.MergedDictionaries.Add(Tema.Estilos());
            Foreground = Tema.Texto;
            var onde = _atual; double altura = _rolagem?.VerticalOffset ?? 0;
            Largar(true);
            _raiz?.Children.Clear();
            _raiz = new Grid();
            _raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); _raiz.RowDefinitions.Add(new RowDefinition());

            var topo = Peca.Colunas("Auto", "*", "Auto"); topo.Margin = new Thickness(18, 14, 14, 2); topo.MinHeight = 28;
            _icone = PanelWindow.IconeDaLoja(); topo.Children.Add(_icone);
            _voltar = Botao("\uE72B", 12, "Voltar", Voltar); _voltar.Margin = new Thickness(-6, -4, -4, -4); topo.Children.Add(_voltar);
            _titulo = new TextBlock { Margin = new Thickness(12, 0, 8, 1), Foreground = Tema.Texto }; _titulo.SetResourceReference(StyleProperty, "PageTitle");
            topo.Children.Add(Peca.Na(_titulo, 1));
            _engrenagem = Botao("\uE713", 14, "Configurações", () => { if (_atual is PaginaGeral) Voltar(); else Mostrar(new PaginaGeral(this), 1); });
            _engrenagem.Margin = new Thickness(0, -4, -4, -4); topo.Children.Add(Peca.Na(_engrenagem, 2));
            _raiz.Children.Add(topo);
            Grid.SetRow(_paginas, 1); _raiz.Children.Add(_paginas);
            Content = _raiz;

            if (onde == null) return;
            Mostrar(onde is PaginaGeral ? new PaginaGeral(this) : Aberta() is { } t ? new PaginaDaTela(this, t) : new PaginaPrincipal(this), 0);
            _rolagem.ScrollToVerticalOffset(altura);
        }

        static Button Botao(string glifo, double tamanho, string dica, Action clique)
        {
            var b = new Button { Width = 28, Height = 28, ToolTip = dica, Content = new TextBlock { Text = glifo, FontFamily = Peca.Icones, FontSize = tamanho }, Cursor = Cursors.Hand };
            b.SetResourceReference(StyleProperty, "IconButton");
            b.Click += (_, __) => clique();
            return b;
        }

        // ---------------- navegação ----------------

        Tela Aberta() => _tela == null ? null : Central.Ligadas.FirstOrDefault(t => t.Id == _tela);

        public void Abrir(Tela t) { _tela = t.Id; Mostrar(new PaginaDaTela(this, t), 1); }

        /// <summary>A mesma tela de novo, com os valores de agora.</summary>
        public void Refazer(Tela t) { if (_atual is PaginaDaTela) Mostrar(new PaginaDaTela(this, t), 0); }

        void Voltar()
        {
            if (_atual is not PaginaPrincipal) { _tela = null; Mostrar(new PaginaPrincipal(this), -1); return; }
            if (_deVolta == null) { _painel.HidePanel(); return; }
            _deVolta(); _painel.HideNow();
        }

        /// <summary>
        /// Troca de tela com deslize. Pedida no meio de outra troca, a que ainda andava termina na hora: nunca há mais de duas em cena, por mais rápido que
        /// se clique.
        /// </summary>
        /// <param name="lado">1 avança (a nova entra pela direita), -1 volta, 0 troca sem animar.</param>
        void Mostrar(FrameworkElement nova, int lado)
        {
            Capturador.Cancelar(); _pergunta?.Fechar();
            while (_paginas.Children.Count > 1) _paginas.Children.RemoveAt(0);
            var sai = _rolagem; _atual?.Sair();
            if (sai != null) sai.IsHitTestVisible = false;
            _atual = (IPagina)nova;
            // 8 px dos quatro lados por dentro da rolagem, com o recorte arredondado também em cima
            nova.Margin = new Thickness(Tokens.Respiro); RecorteArredondado.SetEmCima(nova, true);
            _rolagem = new ScrollViewer { Content = nova, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            _rolagem.SetResourceReference(StyleProperty, "OverlayScroll8");
            _paginas.Children.Add(_rolagem);

            bool dentro = _atual is not PaginaPrincipal, seta = dentro || _deVolta != null;
            _titulo.Text = _atual.Titulo; _titulo.ToolTip = null;
            _voltar.Visibility = seta ? Visibility.Visible : Visibility.Collapsed; _icone.Visibility = seta ? Visibility.Collapsed : Visibility.Visible;

            if (sai == null || lado == 0) { if (sai != null) _paginas.Children.Remove(sai); return; }
            double w = Math.Max(1, _paginas.ActualWidth);
            var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
            DoubleAnimation De(double de, double ate) => new(de, ate, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = suave };
            var saindo = new TranslateTransform(); var entrando = new TranslateTransform(w * lado, 0);
            sai.RenderTransform = saindo; _rolagem.RenderTransform = entrando;
            var fim = De(0, -w * lado); fim.Completed += (_, __) => _paginas.Children.Remove(sai);
            saindo.BeginAnimation(TranslateTransform.XProperty, fim);
            entrando.BeginAnimation(TranslateTransform.XProperty, De(w * lado, 0));
        }

        // entrou ou saiu uma tela com o painel aberto
        void Telas()
        {
            if (_atual is null or PaginaGeral) return;
            if (_tela != null && Aberta() is { } t) { double y = _rolagem.VerticalOffset; Mostrar(new PaginaDaTela(this, t), 0); _rolagem.ScrollToVerticalOffset(y); }
            else { _tela = null; Mostrar(new PaginaPrincipal(this), _atual is PaginaPrincipal ? 0 : -1); }
        }

        void Tecla(object s, KeyEventArgs e)
        {
            if (Capturador.Gravando) { e.Handled = true; return; }      // as teclas vêm pelo gancho
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (_pergunta != null) _pergunta.Fechar(); else Voltar();
        }

        // ---------------- pergunta ----------------

        /// <summary>Uma pergunta por cima do painel. O foco começa no Cancelar, e clicar fora também cancela.</summary>
        public void Perguntar(string texto, string sim, Action fazer)
        {
            _pergunta?.Fechar();
            var p = _pergunta = new Pergunta(texto, sim, fazer);
            p.Fechou += () => { _raiz.Children.Remove(p); if (_pergunta == p) _pergunta = null; };
            Grid.SetRowSpan(p, 2); _raiz.Children.Add(p);
        }
    }

    sealed class Pergunta : Grid
    {
        public event Action Fechou;

        public Pergunta(string texto, string sim, Action fazer)
        {
            // o véu acompanha a curva da janela
            var veu = new Border { CornerRadius = new CornerRadius(7), Background = Tema.B("#99000000", "#59000000") };
            veu.MouseLeftButtonUp += (_, e) => { e.Handled = true; Fechar(); };
            Children.Add(veu);
            var pilha = new StackPanel();
            var t = Peca.Texto(texto, 13.5); t.TextWrapping = TextWrapping.Wrap; t.LineHeight = 20; pilha.Children.Add(t);
            var botoes = Peca.Colunas("*", "8", "*"); botoes.Margin = new Thickness(0, 18, 0, 0);
            Button B(string nome, string estilo, Action a)
            {
                var b = new Button { Content = nome, Focusable = true, FocusVisualStyle = null, Height = 32, VerticalAlignment = VerticalAlignment.Center };
                b.SetResourceReference(FrameworkElement.StyleProperty, estilo); b.Focusable = true;
                b.Click += (_, __) => { Fechar(); a?.Invoke(); };
                return b;
            }
            var nao = B("Cancelar", "Pill", null);
            botoes.Children.Add(nao); botoes.Children.Add(Peca.Na(B(sim, "AccentPill", fazer), 2)); pilha.Children.Add(botoes);
            Children.Add(new Border
            {
                Child = pilha, Width = 340, Padding = new Thickness(20, 18, 20, 18), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Janela, Background = Tema.B("#2C2C2C", "#F9F9F9"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)));
            Loaded += (_, __) => nao.Focus();
        }

        public void Fechar() => Fechou?.Invoke();
    }

    /// <summary>A primeira tela: um cartão por tela ligada, um embaixo do outro.</summary>
    sealed class PaginaPrincipal : StackPanel, IPagina
    {
        public string Titulo => "Brilho e Tela";
        readonly List<CartaoDaTela> _cartoes = new();

        public PaginaPrincipal(BrilhoView v)
        {
            var l = Central.Ligadas;
            foreach (var t in l) { var c = new CartaoDaTela(t, l.Count == 1 ? 254 : 124, () => v.Abrir(t)); _cartoes.Add(c); Children.Add(c); }
            if (l.Count == 0) Children.Add(Peca.Cartao(Peca.Nota("Procurando as telas ligadas ao PC…")));
        }

        public void Sair() { foreach (var c in _cartoes) c.Sair(); }
    }
}
