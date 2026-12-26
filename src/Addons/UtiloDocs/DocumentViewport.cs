using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    enum Modo { LadoALado, Original, Resultado }

    /// <summary>
    /// A área de documento: Original e Resultado lado a lado ou um só, a pílula de zoom no canto e, sem nada aberto, a área que espera um
    /// arquivo. Os dois lados andam juntos no zoom.
    /// </summary>
    sealed class DocumentViewport : Grid
    {
        const double Vao = 8;
        readonly ViewportState _vista = new();
        readonly OriginalPane _original;
        readonly ResultPane _resultado;
        readonly Border _ladoA, _ladoB, _pilula, _aviso, _espera;
        readonly TextBlock _porcento, _motivo;
        readonly Button _vazia, _tirar;
        readonly Grid _paginas = new();
        readonly RotateTransform _gira = new();
        Pagina _p;
        Modo _modo = Modo.LadoALado;

        public OriginalPane Original => _original;
        public ResultPane Resultado => _resultado;
        public event Action PedirArquivo, TirarPagina;
        public event Action<int> Girar;

        public DocumentViewport()
        {
            _original = new OriginalPane(_vista); _resultado = new ResultPane(_vista) { AllowDrop = true };
            _ladoA = Lado(_original, "Original"); _ladoB = Lado(_resultado, "Resultado");
            _paginas.ColumnDefinitions.Add(new ColumnDefinition()); _paginas.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Vao) }); _paginas.ColumnDefinitions.Add(new ColumnDefinition());
            _paginas.Children.Add(_ladoA); _paginas.Children.Add(Kit.Em(_ladoB, 2));

            // ---- zoom e giro ----
            _porcento = Kit.Fixos(new TextBlock { Text = "100%", FontSize = 12, Width = 42, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            Button B(string glifo, double tam, Action faz) => Kit.Botao("BotaoIcone", Kit.Glifo(glifo, tam), null, faz);
            var risco = new Func<Border>(() => Cores.Pintar(new Border { Width = 1, Height = 16, Margin = new Thickness(6, 0, 6, 0) }, Border.BackgroundProperty, Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)));
            var ajustar = Peca.Botao("BotaoTexto", "Ajustar", null, _vista.Ajustar); var cem = Peca.Botao("BotaoTexto", "100%", null, Cem);
            ajustar.Height = cem.Height = 28;
            _pilula = Flutuante(Kit.Fila(UtiloDocsTooltips.Ajustar(ajustar), UtiloDocsTooltips.Cem(cem), risco(),
                UtiloDocsTooltips.Afastar(B(Icone.Nada, 11, () => Aproximar(1 / 1.25))), _porcento, UtiloDocsTooltips.Aproximar(B(Icone.Mais, 11, () => Aproximar(1.25))), risco(),
                UtiloDocsTooltips.GirarEsquerda(Kit.Botao("BotaoIcone", Espelhado("\uE7AD"), null, () => Girar?.Invoke(-1))), UtiloDocsTooltips.GirarDireita(B("\uE7AD", 13, () => Girar?.Invoke(1)))));
            _pilula.HorizontalAlignment = HorizontalAlignment.Right; _pilula.VerticalAlignment = VerticalAlignment.Bottom; _pilula.Margin = new Thickness(0, 0, 8, 8);

            // ---- trabalhando ----
            var aro = new System.Windows.Shapes.Path { Data = Geometry.Parse("M8,1.5 A6.5,6.5 0 0 1 14.5,8"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Width = 16, Height = 16, RenderTransform = _gira, RenderTransformOrigin = new Point(0.5, 0.5) };
            Cores.Pintar(aro, System.Windows.Shapes.Shape.StrokeProperty, Tokens.Acento);
            _espera = Flutuante(aro); _espera.Padding = new Thickness(6); _espera.HorizontalAlignment = HorizontalAlignment.Right; _espera.VerticalAlignment = VerticalAlignment.Top; _espera.Margin = new Thickness(0, 8, 8, 0);
            _espera.Visibility = Visibility.Collapsed; _espera.IsHitTestVisible = false;

            // ---- página que não abre ----
            _motivo = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 420, Margin = new Thickness(0, 12, 0, 14) };
            _tirar = Peca.Botao("BotaoLargo", "Tirar da fila", null, () => TirarPagina?.Invoke()); _tirar.HorizontalAlignment = HorizontalAlignment.Center;
            var alerta = Cores.Pintar(Kit.Glifo("\uE7BA", 28), TextBlock.ForegroundProperty, Color.FromRgb(0xF2, 0xC6, 0x61));
            _aviso = Cartao(new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { alerta, _motivo, _tirar } });
            _aviso.Visibility = Visibility.Collapsed;

            // ---- nada aberto ----
            var folha = Cores.Pintar(Kit.Glifo("\uE8A5", 40), TextBlock.ForegroundProperty, Tokens.TextoFraco);
            var chamada = new TextBlock { Text = "Arraste fotos de documentos ou PDFs escaneados aqui — ou clique para abrir", FontSize = 15, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 660, Margin = new Thickness(0, 18, 0, 20) };
            // só parece um botão: a área inteira já é um. O Click de um botão de verdade aqui dentro sobe para o de fora, e a janela de escolher
            // arquivo abria de novo assim que a primeira fechava
            var abrir = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(18, 8, 18, 9), HorizontalAlignment = HorizontalAlignment.Center, Child = new TextBlock { Text = "Abrir arquivo", FontSize = 12.5, FontWeight = FontWeights.SemiBold } };
            Cores.Pintar(abrir, Border.BackgroundProperty, Tokens.Acento); Cores.Pintar((TextBlock)abrir.Child, TextBlock.ForegroundProperty, Color.FromRgb(0, 0, 0));
            _vazia = Kit.Botao("ZonaDeSoltar", new StackPanel { Children = { folha, chamada, abrir } }, null, () => PedirArquivo?.Invoke());

            Children.Add(_paginas); Children.Add(_aviso); Children.Add(_pilula); Children.Add(_espera); Children.Add(_vazia);
            _vista.Mudou += Porcento;
            SizeChanged += (_, __) => Porcento();
            Loaded += (_, __) => Densidade();
            Mostrar(null);
        }

        static Border Cartao(UIElement dentro)
        {
            var b = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = dentro };
            Cores.Pintar(b, Border.BackgroundProperty, Tokens.Cartao); Cores.Pintar(b, Border.BorderBrushProperty, Tokens.CartaoBorda);
            return b;
        }

        static Border Lado(DocumentPane dentro, string nome)
        {
            var t = Cores.Pintar(new TextBlock { Text = nome, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 7, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false }, TextBlock.ForegroundProperty, Tokens.TextoFraco);
            dentro.Margin = new Thickness(0, 28, 0, 0);
            var g = new Grid { Children = { dentro, t } };
            // ampliada, a página vai até a beirada: a curva do cartão continua inteira
            g.SizeChanged += (_, __) => g.Clip = new RectangleGeometry(new Rect(g.RenderSize), 7, 7);
            return Cartao(g);
        }

        static Border Flutuante(UIElement dentro)
        {
            var b = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(3), Child = dentro, UseLayoutRounding = true };
            Cores.Pintar(b, Border.BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C)); Cores.Pintar(b, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            return b;
        }

        static TextBlock Espelhado(string g) { var t = Kit.Glifo(g, 13); t.RenderTransformOrigin = new Point(0.5, 0.5); t.RenderTransform = new ScaleTransform(-1, 1); return t; }

        // ---------------- o que está à vista ----------------

        public Modo Modo
        {
            get => _modo;
            set
            {
                if (_modo == value) return;
                _modo = value;
                var c = _paginas.ColumnDefinitions;
                c[0].Width = value == Modo.Resultado ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
                c[1].Width = new GridLength(value == Modo.LadoALado ? Vao : 0);
                c[2].Width = value == Modo.Original ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
                _ladoA.Visibility = value == Modo.Resultado ? Visibility.Collapsed : Visibility.Visible;
                _ladoB.Visibility = value == Modo.Original ? Visibility.Collapsed : Visibility.Visible;
                _vista.Ir(1, 0.5, 0.5, false);
                Dispatcher.BeginInvoke(Porcento, System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }

        /// <summary>Outra página (nula: nada aberto). As imagens chegam depois, uma de cada vez.</summary>
        public void Mostrar(Pagina p)
        {
            bool outra = p != _p; _p = p;
            if (outra) { _original.Quadro = null; _resultado.Quadro = null; _vista.Ir(1, 0.5, 0.5, false); }
            _original.Pagina = p; _resultado.Pagina = p;
            _vazia.Visibility = Se(p == null); _pilula.Visibility = Se(p is { Erro: null }); _paginas.Visibility = Se(p is { Erro: null }); _aviso.Visibility = Se(p is { Erro: not null });
            if (p?.Erro != null) { _motivo.Text = p.Nome + "\n" + p.Erro; Ocupado(false); }
            if (p == null) Ocupado(false);
        }
        static Visibility Se(bool sim) => sim ? Visibility.Visible : Visibility.Collapsed;

        public void Soltando(bool sim) => _vazia.Tag = sim ? "soltar" : null;

        /// <summary>A imagem de um dos lados chegou.</summary>
        public void Chegou(Quadro original, Quadro resultado)
        {
            if (original != null) _original.Quadro = original;
            if (resultado != null) _resultado.Quadro = resultado;
            Porcento();
        }

        /// <summary>A página girou ou os cantos mudaram fora daqui.</summary>
        public void Atualizar() { if (_p != null) _original.Giro = _p.Giro; _original.InvalidateVisual(); _resultado.InvalidateVisual(); }

        public void Ocupado(bool sim)
        {
            if (sim == (_espera.Visibility == Visibility.Visible)) return;
            _espera.Visibility = Se(sim);
            _gira.BeginAnimation(RotateTransform.AngleProperty, sim ? new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(850)) { RepeatBehavior = RepeatBehavior.Forever } : null);
            // o que acaba num instante não pisca
            _espera.BeginAnimation(OpacityProperty, sim ? new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { BeginTime = TimeSpan.FromMilliseconds(250), FillBehavior = FillBehavior.HoldEnd } : null);
            _espera.Opacity = 0;
        }

        /// <summary>A janela sumiu: nenhuma imagem, animação ou quadro fica.</summary>
        public void Parar() { _vista.Parar(); Ocupado(false); _original.Quadro = null; _resultado.Quadro = null; }

        // ---------------- zoom ----------------

        DocumentPane Vivo => _modo == Modo.Original ? _original : _modo == Modo.Resultado || !_original.IsMouseOver ? _resultado : _original;

        /// <summary>Largura, em pixels da foto inteira, do que o lado principal mostra.</summary>
        double Pixels()
        {
            if (_p == null || _p.Largura == 0) return 0;
            if (_modo == Modo.Original) return _p.Giro % 2 == 0 ? _p.Largura : _p.Altura;
            return PerspectiveService.Tamanho(_p.Largura, _p.Altura, _p.Cantos, _p.Giro).W;
        }

        void Densidade()
        {
            if (!IsLoaded || PresentationSource.FromVisual(this) is not { CompositionTarget: { } t } fonte || fonte.RootVisual is not { } raiz) return;
            var a = TransformToAncestor(raiz).TransformBounds(new Rect(0, 0, 100, 100));
            _original.Densidade = _resultado.Densidade = a.Width / 100 * t.TransformToDevice.M11;
        }

        double Escala => (_modo == Modo.Original ? (DocumentPane)_original : _resultado).EscalaDeCaber(Pixels()) * _resultado.Densidade;

        void Porcento()
        {
            Densidade();
            if (Pixels() > 0) _porcento.Text = Math.Round(Math.Max(1, _vista.Zoom * Escala * 100)) + "%";
        }

        public void Cem() { if (Pixels() > 0) _vista.Ir(Math.Max(1, 1 / Escala), _vista.Cx, _vista.Cy); }
        public void Aproximar(double vezes) => Vivo.Aproximar(vezes);
        public void Ajustar() => _vista.Ajustar();

        public void Espaco(bool sim)
        {
            if (DocumentPane.Espaco == sim) return;
            DocumentPane.Espaco = sim;
            _original.Cursor = _resultado.Cursor = sim ? Cursors.SizeAll : null;
        }
    }
}
