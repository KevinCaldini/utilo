using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>Um ajuste: o nome, o valor à direita e a barra. Dois cliques no nome ou na bolinha voltam ao padrão.</summary>
    sealed class Regua : StackPanel
    {
        readonly Slider _s; readonly TextBlock _valor; readonly Func<double, string> _escreve; bool _quieto;
        /// <summary>A mão largou a barra: a próxima mexida é outro passo do desfazer.</summary>
        public static event Action Largou;

        public Regua(string nome, double de, double ate, double padrao, Action<double> mudou, Func<double, string> escreve = null, Brush trilho = null)
        {
            _escreve = escreve ?? (de < 0 ? ComSinal : v => Math.Round(v).ToString("0"));
            _valor = Kit.Fixos(Peca.Fraco(_escreve(padrao))); _valor.TextAlignment = TextAlignment.Right; _valor.TextWrapping = TextWrapping.NoWrap;
            _s = Kit.Estilo(new Slider { Minimum = de, Maximum = ate, Value = padrao, LargeChange = (ate - de) / 20 }, trilho == null ? "Deslizante" : "DeslizanteDeCor"); if (trilho != null) _s.Background = trilho; _s.Margin = new Thickness(-1, 0, -1, 0);
            _s.ValueChanged += (_, e) => { _valor.Text = _escreve(e.NewValue); if (!_quieto) mudou(e.NewValue); }; _s.MouseDoubleClick += (_, e) => { _s.Value = padrao; Largou?.Invoke(); e.Handled = true; };
            _s.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, __) => Largou?.Invoke())); _s.PreviewMouseLeftButtonDown += (_, e) => { if (e.ClickCount == 1) Largou?.Invoke(); };
            var topo = Kit.Colunas("*", "Auto"); topo.Background = Brushes.Transparent; topo.Children.Add(new TextBlock { Text = nome, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis }); topo.Children.Add(Kit.Em(_valor, 1));
            topo.MouseLeftButtonDown += (_, e) => { if (e.ClickCount != 2) return; e.Handled = true; Largou?.Invoke(); _s.Value = padrao; Largou?.Invoke(); }; Children.Add(topo); Children.Add(_s);
        }
        public static string ComSinal(double v) => Math.Round(v) == 0 ? "0" : Math.Round(v).ToString("+0;−0");
        public static string Porcento(double v) => Math.Round(v) + "%";
        /// <summary>Mostra este valor sem avisar.</summary>
        public void Por(double v) { if (_s.IsMouseCaptureWithin && Math.Abs(_s.Value - v) < 0.5) return; _quieto = true; _s.Value = v; _quieto = false; }
        public static Regua Junto(Regua r, double cima = 6) { r.Margin = new Thickness(0, cima, 0, 0); return r; }
    }

    /// <summary>Um número que se digita e só vale ao terminar: no meio dele, "120" passaria por 1 e por 12. Setas para cima e para baixo somam 1.</summary>
    sealed class CaixaDeNumero : Grid
    {
        static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR"); readonly TextBox _c; string _havia;
        public CaixaDeNumero(string unidade, Func<double> agora, Action<double> usa)
        {
            _c = Kit.Estilo(new TextBox { Height = 30, MaxLength = 7, FontSize = 12, Padding = new Thickness(8, 2, unidade == null ? 6 : 24, 3) }, "FieldBox"); System.Windows.Documents.Typography.SetNumeralAlignment(_c, FontNumeralAlignment.Tabular); Children.Add(_c);
            if (unidade != null) { var u = Peca.Fraco(unidade); u.HorizontalAlignment = HorizontalAlignment.Right; u.VerticalAlignment = VerticalAlignment.Center; u.Margin = new Thickness(0, 0, 9, 1); u.IsHitTestVisible = false; Children.Add(u); }
            void Usar() { if (_c.Text == _havia || Ler(_c.Text) is not { } v) return; usa(v); _havia = _c.Text = Escrever(agora()); }
            _c.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Usar(); _c.SelectAll(); } else if (e.Key is Key.Up or Key.Down) { e.Handled = true; usa(agora() + (e.Key == Key.Up ? 1 : -1) * (Keyboard.Modifiers == ModifierKeys.Shift ? 10 : 1)); _havia = _c.Text = Escrever(agora()); _c.SelectAll(); } };
            _c.GotKeyboardFocus += (_, __) => { _havia = _c.Text; _c.Dispatcher.BeginInvoke(_c.SelectAll); }; _c.LostKeyboardFocus += (_, __) => { Usar(); _c.Text = Escrever(agora()); };
        }
        public static string Escrever(double v) => Math.Round(v, 1).ToString("0.#", Pt);
        static double? Ler(string t) => double.TryParse(t.Trim().Replace('.', ','), NumberStyles.Float, Pt, out var v) && double.IsFinite(v) ? v : null;
        public void Por(double v) { if (!_c.IsKeyboardFocused) _c.Text = Escrever(v); }
    }

    /// <summary>O quadradinho com a cor da vez. O clique abre as 16 prontas e o seletor livre, sem sombra.</summary>
    sealed class BotaoDeCor : ContentControl
    {
        readonly Border _tinta, _xadrez; readonly Button _b; string _cor;
        public event Action<string> Mudou;
        public event Action Fechou;
        public BotaoDeCor(string dica, bool podeSem = false, double lado = 28)
        {
            Focusable = false; _tinta = new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Width = lado - 10, Height = lado - 10 }; Cores.Pintar(_tinta, Border.BorderBrushProperty, Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
            _xadrez = new Border { CornerRadius = new CornerRadius(4), Margin = new Thickness(1) }; _b = Kit.Botao("BotaoQuadrado", new Grid { Children = { _xadrez, _tinta } }, dica, () => Abrir(podeSem)); _b.Width = _b.Height = lado; Content = _b;
        }
        public void Por(string cor) { _cor = cor; _xadrez.Background = Xadrez.Pincel; _tinta.Background = CorDoBotao.Ler(cor) is { } c ? Tokens.Pincel(c) : Brushes.Transparent; }
        void Escolher(string c) { Por(c); Mudou?.Invoke(c); }
        void Abrir(bool podeSem)
        {
            var s = Suspensa.Abrir(_b, 332, s =>
            {
                var previa = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), MinHeight = 24 }; Cores.Pintar(previa, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)); var de = CorDoBotao.Ler(_cor) ?? Color.FromRgb(0x17, 0x69, 0xC4);
                CoresProntas prontas = null; var sel = new SeletorDeCor(previa) { Height = 158, Margin = new Thickness(8, 4, 8, 8) }; sel.Por(de); previa.Background = Tokens.Pincel(de);
                sel.Mudou += c => { previa.Background = Tokens.Pincel(c); prontas.Marcar(c); Escolher(CorDoBotao.Texto(c)); };
                prontas = new CoresProntas(c => { sel.Por(c); previa.Background = Tokens.Pincel(c); prontas.Marcar(c); Escolher(CorDoBotao.Texto(c)); Regua_(); }) { Margin = new Thickness(5.5, 8, 0, 6) }; prontas.Marcar(CorDoBotao.Ler(_cor));
                if (podeSem) { var sem = Peca.Botao("PilulaCurta", "Sem cor", null, () => { Suspensa.Fechar(); Escolher(null); }); sem.Height = 26; sem.HorizontalAlignment = HorizontalAlignment.Left; sem.Margin = new Thickness(8, 8, 8, 0); s.Por(sem); }
                s.Por(prontas); s.Por(sel);
            }, direita: true); if (s != null) s.Fechou += () => Fechou?.Invoke();
        }
        void Regua_() => Fechou?.Invoke();
    }

    /// <summary>
    /// Uma gaveta: o título abre e fecha o corpo. No hover só o contorno clareia. A altura volta a ser a do conteúdo depois da animação, então ele
    /// pode crescer.
    /// </summary>
    sealed class Sanfona : Border
    {
        static readonly Color NoHover = Color.FromArgb(0x58, 0xFF, 0xFF, 0xFF); readonly ToggleButton _topo; readonly Border _corpo; readonly FrameworkElement _dentro; readonly Action _abriu; bool _crescendo;
        public bool Aberta => _topo.IsChecked == true;

        public Sanfona(string nome, bool aberta, FrameworkElement dentro, Action abriu = null, bool avancada = false)
        {
            _dentro = dentro; _abriu = abriu; dentro.Margin = new Thickness(8, 0, 8, 8); _corpo = new Border { ClipToBounds = true, Child = new Grid { VerticalAlignment = VerticalAlignment.Top, Children = { dentro } }, Height = aberta ? double.NaN : 0 }; object titulo = nome;
            if (avancada)
            {
                var selo = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = Cores.Pintar(new TextBlock { Text = "Avançado", FontSize = 10.5, FontWeight = FontWeights.SemiBold }, TextBlock.ForegroundProperty, Tokens.Acento) };
                Cores.Pintar(selo, BackgroundProperty, Color.FromArgb(0x26, Tokens.Acento.R, Tokens.Acento.G, Tokens.Acento.B)); titulo = Kit.Fila(Kit.Meio(nome), selo);
            }
            _topo = Kit.Estilo(new ToggleButton { Content = titulo, IsChecked = aberta }, "TopoDaGaveta"); _topo.Click += (_, __) => Andar(Aberta);
            // o contorno é uma peça à parte, por cima, e é só ele que clareia com o mouse no título
            var risco = new HoverBorder { AnimaBorda = true, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), IsHitTestVisible = false }; Cores.Pintar(risco, BorderBrushProperty, Tokens.CartaoBorda);
            // aberta perto do fim da lista, a rolagem acompanha o que vai aparecendo
            _corpo.SizeChanged += (_, __) => { if (_crescendo) BringIntoView(); };
            _topo.MouseEnter += (_, __) => Cores.Pintar(risco, BorderBrushProperty, NoHover); _topo.MouseLeave += (_, __) => Cores.Pintar(risco, BorderBrushProperty, Tokens.CartaoBorda);
            CornerRadius = new CornerRadius(8); Margin = new Thickness(0, 0, 0, Tokens.Respiro); Child = new Grid { Children = { new StackPanel { Children = { _topo, _corpo } }, risco } }; Cores.Pintar(this, BackgroundProperty, Tokens.Cartao);
        }
        public void Abrir() { if (!Aberta) { _topo.IsChecked = true; Andar(true); } BringIntoView(); }
        void Andar(bool sim)
        {
            _crescendo = sim; if (sim) _abriu?.Invoke(); _dentro.Measure(new Size(Math.Max(0, _corpo.ActualWidth), double.PositiveInfinity)); double de = _corpo.ActualHeight, ate = sim ? _dentro.DesiredSize.Height : 0;
            var a = new DoubleAnimation(de, ate, TimeSpan.FromMilliseconds(sim ? Tokens.TrocaDePagina : 160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            a.Completed += (_, __) => { if (Aberta != sim) return; _corpo.BeginAnimation(HeightProperty, null); _corpo.Height = sim ? double.NaN : 0; _crescendo = false; }; _corpo.BeginAnimation(HeightProperty, a);
        }
    }

    /// <summary>A miniatura de uma moldura sobre o xadrez.</summary>
    sealed class Miniatura : Border
    {
        readonly Image _i = new() { Stretch = Stretch.Uniform };
        public Miniatura(double raio = 8) { CornerRadius = new CornerRadius(raio); BorderThickness = new Thickness(1); Cores.Pintar(this, BorderBrushProperty, Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)); RenderOptions.SetBitmapScalingMode(_i, BitmapScalingMode.HighQuality); Child = _i; Refazer(); ClipToBounds = true; Cores.Mudou += Refazer; Unloaded += (_, __) => Cores.Mudou -= Refazer; Loaded += (_, __) => { Cores.Mudou -= Refazer; Cores.Mudou += Refazer; Refazer(); }; }
        void Refazer() => Background = Xadrez.Pincel;
        public ImageSource Foto { set { if (_i.Source != value) _i.Source = value; } }
    }

    static class Montar
    {
        public static DuasColunas Grade(int n, params UIElement[] l) { var g = new DuasColunas { Colunas = n }; foreach (var x in l) g.Children.Add(x); return g; }
        /// <summary>Ferramenta: ícone em cima do nome.</summary>
        public static ToggleButton Ferramenta(object icone, string nome, Action<bool> faz)
        {
            var i = icone as FrameworkElement ?? Kit.Glifo((string)icone, 16); i.HorizontalAlignment = HorizontalAlignment.Center; i.Height = 18; var cabe = new Viewbox { Child = new TextBlock { Text = nome, FontSize = 11, TextAlignment = TextAlignment.Center }, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 5, 0, 0) };
            return Kit.Chave("Peca", new StackPanel { Children = { i, cabe } }, null, faz);
        }
        public static Button Icone(string g, string dica, Action faz, double lado = 30) { var b = Kit.Botao("BotaoIcone", Kit.Glifo(g, 13), dica, faz); b.Width = b.Height = lado; b.Margin = new Thickness(0, 0, 2, 0); return b; }
        public static T Com<T>(T el, double cima, double baixo = 0) where T : FrameworkElement { el.Margin = new Thickness(0, cima, 0, baixo); return el; }
        public static TextBlock Rotulo(string t, double cima = 10) { var x = Peca.Titulo(t); x.FontWeight = FontWeights.Normal; x.Margin = new Thickness(0, cima, 0, 5); return x; }
        /// <summary>O nome à esquerda e um controle pequeno à direita.</summary>
        public static Grid Linha(string nome, FrameworkElement direita, double cima = 8) { var g = Kit.Colunas("*", "Auto"); g.MinHeight = 28; g.Margin = new Thickness(0, cima, 0, 0); g.Children.Add(new TextBlock { Text = nome, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center }); g.Children.Add(Kit.Em(direita, 1)); return g; }
        public static string Nome(Mistura m) => m switch { Mistura.Multiplicar => "Multiplicar", Mistura.Tela => "Tela", Mistura.Sobrepor => "Sobrepor", Mistura.Escurecer => "Escurecer", Mistura.Clarear => "Clarear", Mistura.LuzSuave => "Luz suave", Mistura.Diferenca => "Diferença", _ => "Normal" };
        public static string Nome(TipoDeCamada t) => t switch { TipoDeCamada.Foto => "Foto", TipoDeCamada.Cor => "Cor sólida", TipoDeCamada.Gradiente => "Gradiente", TipoDeCamada.Texto => "Texto", _ => "Moldura" };
        public static void Surgir(UIElement el, bool sim) { el.IsHitTestVisible = sim; el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(sim ? 1 : 0, Hover.Duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); }
        public static string Tamanho(long b) => b < 1 << 20 ? Math.Max(1, b / 1024) + " KB" : b < 1L << 30 ? (b / 1048576.0).ToString("0.#", CultureInfo.GetCultureInfo("pt-BR")) + " MB" : (b / 1073741824.0).ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + " GB";
    }
}
