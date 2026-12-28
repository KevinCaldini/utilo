using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>As peças pequenas da tela, sempre nas cores do escuro: no claro, quem converte é o Utilo.</summary>
    static class Peca
    {
        public static readonly FontFamily Icones = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly Dictionary<string, SolidColorBrush> Cores = new();

        public static SolidColorBrush Cor(string hex)
        {
            if (!Cores.TryGetValue(hex, out var b)) Cores[hex] = b = Tokens.Pincel((Color)ColorConverter.ConvertFromString(hex));
            return b;
        }

        /// <summary>A cor de um perfil: é dado, não muda com o tema.</summary>
        public static SolidColorBrush Fixa(Color c) => ThemeKit.Fixa(Tokens.Pincel(c));

        public static TextBlock Texto(string t, double tamanho = 13, string cor = "#F2F2F2") => new()
        {
            Text = t, FontSize = tamanho, Foreground = Cor(cor), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };

        public static TextBlock Nota(string t) => new() { Text = t, FontSize = 12, Foreground = Cor("#A8A8A8"), TextWrapping = TextWrapping.Wrap, LineHeight = 17 };

        /// <summary>O motivo de um valor não servir, logo embaixo dele. Sem texto, não ocupa lugar.</summary>
        public static TextBlock Erro() => new() { FontSize = 12, Foreground = Cor("#FF99A4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        public static void Dizer(TextBlock t, string texto) { t.Text = texto ?? ""; t.Visibility = texto == null ? Visibility.Collapsed : Visibility.Visible; }

        public static Grid Colunas(params string[] larguras)
        {
            var g = new Grid(); var c = new GridLengthConverter();
            foreach (var l in larguras) g.ColumnDefinitions.Add(new ColumnDefinition { Width = (GridLength)c.ConvertFromInvariantString(l) });
            return g;
        }

        public static T Na<T>(T e, int coluna) where T : UIElement { Grid.SetColumn(e, coluna); return e; }

        /// <summary>Um campo com o nome em cima.</summary>
        public static StackPanel ComNome(string nome, UIElement campo, string explica = null)
        {
            var s = new StackPanel();
            var l = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(1, 0, 0, 6) };
            l.Children.Add(Texto(nome, 12, "#A8A8A8"));
            if (explica != null) l.Children.Add(PecasDoPainel.Explica(explica));
            s.Children.Add(l); s.Children.Add(campo);
            return s;
        }

        /// <summary>Dois campos do mesmo tamanho, com 8 px no meio.</summary>
        public static Grid Par(UIElement a, UIElement b)
        {
            var g = Colunas("*", "8", "*"); g.Margin = new Thickness(0, 12, 0, 0);
            g.Children.Add(a); g.Children.Add(Na(b, 2));
            return g;
        }

        public static Button BotaoDeIcone(string glifo, double tamanho, string dica, Action clique)
        {
            var b = new Button { Width = 28, Height = 28, ToolTip = dica, Content = new TextBlock { Text = glifo, FontFamily = Icones, FontSize = tamanho }, Cursor = Cursors.Hand };
            b.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
            b.Click += (_, __) => clique();
            return b;
        }

        /// <summary>O quadrado do perfil: o ícone por cima da cor dele.</summary>
        public static Border Quadro(string icone, Color cor, double lado) => new()
        {
            Width = lado, Height = lado, CornerRadius = Tokens.Raio, Background = Fixa(cor), Child = Desenhos.Fazer(icone, Math.Round(lado * .56), Fixa(Paleta.Letra(cor))), Tag = "cor-fixa",
        };

        /// <summary>A página de uma tela que rola, nas medidas dos painéis da direita (CLAUDE.md).</summary>
        public static ScrollViewer Rolagem(FrameworkElement pagina, double emCima = 0)
        {
            pagina.Margin = new Thickness(12, emCima, 12, 24); RecorteArredondado.SetEmCima(pagina, true);
            var s = new ScrollViewer { Content = pagina, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            s.SetResourceReference(FrameworkElement.StyleProperty, "OverlayScroll");
            return s;
        }

        /// <summary>Clicável: o fundo muda em 150 ms com o mouse em cima, e o clique só vale se começou aqui.</summary>
        public static T Clicavel<T>(T b, Func<string> parado, string sobre, Action clique) where T : Border
        {
            bool apertado = false;
            b.Cursor = Cursors.Hand; b.Background = Cor(parado());
            b.MouseEnter += (_, __) => Hover.Fundo(b, Cor(sobre));
            b.MouseLeave += (_, __) => { apertado = false; Hover.Fundo(b, Cor(parado())); };
            b.MouseLeftButtonDown += (_, __) => apertado = true;
            b.MouseLeftButtonUp += (_, e) => { if (!apertado) return; apertado = false; e.Handled = true; clique(); };
            return b;
        }

        public const string Nada = "#00FFFFFF";

        /// <summary>A nova entra e a atual sai, com o deslize de sempre: avançar vem da direita, voltar vem da esquerda. Só há duas em cena.</summary>
        public static void Trocar(Panel palco, FrameworkElement nova, int lado)
        {
            while (palco.Children.Count > 1) palco.Children.RemoveAt(0);
            var sai = palco.Children.Count > 0 ? (FrameworkElement)palco.Children[0] : null;
            if (sai == nova) return;
            nova.IsHitTestVisible = true; nova.RenderTransform = Transform.Identity;
            palco.Children.Add(nova);
            if (sai == null) return;
            if (lado == 0) { palco.Children.Remove(sai); return; }
            sai.IsHitTestVisible = false;
            double w = Math.Max(1, palco.ActualWidth);
            var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
            DoubleAnimation De(double de, double ate) => new(de, ate, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = suave };
            var saindo = new TranslateTransform(); var entrando = new TranslateTransform(w * lado, 0);
            sai.RenderTransform = saindo; nova.RenderTransform = entrando;
            var fim = De(0, -w * lado); fim.Completed += (_, __) => { if (sai.RenderTransform == saindo) palco.Children.Remove(sai); };
            saindo.BeginAnimation(TranslateTransform.XProperty, fim);
            entrando.BeginAnimation(TranslateTransform.XProperty, De(w * lado, 0));
        }
    }

    /// <summary>As abas do alto, da largura toda: a escolhida em azul.</summary>
    sealed class Abas : Border
    {
        readonly List<(string Id, Border B, TextBlock T)> _todas = new();
        public string Atual { get; private set; }

        public Abas((string Id, string Nome)[] itens, string atual, Action<string> escolher)
        {
            CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); this.Borda = Bordas.Cartao; Background = Peca.Cor("#0FFFFFFF"); Height = 36; Padding = new Thickness(2);
            var g = new UniformGrid { Rows = 1 };
            foreach (var (id, nome) in itens)
            {
                var t = Peca.Texto(nome, 12.5); t.HorizontalAlignment = HorizontalAlignment.Center;
                var b = new Border { Child = t, CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand, Background = Peca.Cor(Peca.Nada), Margin = new Thickness(1, 0, 1, 0) };
                b.MouseEnter += (_, __) => { if (id != Atual) Hover.Fundo(b, Peca.Cor("#14FFFFFF")); };
                b.MouseLeave += (_, __) => Pintar();
                b.MouseLeftButtonUp += (_, __) => { if (id == Atual) return; Atual = id; Pintar(); escolher(id); };
                _todas.Add((id, b, t)); g.Children.Add(b);
            }
            Atual = atual; Child = g; Pintar();
        }

        void Pintar()
        {
            foreach (var (id, b, t) in _todas)
            {
                bool sim = id == Atual;
                Hover.Fundo(b, Peca.Cor(sim ? "#4CC2FF" : Peca.Nada));
                Hover.Texto(t, Peca.Cor(sim ? "#000000" : "#C8C8C8"));
            }
        }
    }

    /// <summary>
    /// Um número inteiro com limites: digitado, pelas setinhas, pelas setas do teclado ou, com o foco nele, pela roda. Passou do máximo, vira o máximo na hora. Abaixo do
    /// mínimo (ou vazio) fica <see cref="Invalido"/> enquanto se digita e volta para o mínimo ao sair.
    /// </summary>
    sealed class CampoNumero : Grid
    {
        readonly TextBox _caixa;
        readonly int _min, _max; readonly string _formato; readonly bool _volta;
        int _valor; bool _escrevendo;

        public bool Invalido { get; private set; }
        public event Action Mudou;

        /// <param name="volta">Do último passa para o primeiro (horas e minutos de um relógio).</param>
        public CampoNumero(int min, int max, int valor, string dica, string formato = "0", bool volta = false)
        {
            _min = min; _max = max; _formato = formato; _volta = volta; _valor = Math.Clamp(valor, min, max);
            _caixa = new TextBox { Height = 36, MaxLength = max.ToString().Length, TextAlignment = TextAlignment.Center, FontSize = 14, Padding = new Thickness(8, 6, 20, 6), Text = _valor.ToString(_formato) };
            _caixa.SetResourceReference(StyleProperty, "FieldBox");
            System.Windows.Automation.AutomationProperties.SetName(_caixa, dica);
            _caixa.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
            _caixa.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Space) e.Handled = true;
                else if (e.Key is Key.Up or Key.Down) { e.Handled = true; Passo(e.Key == Key.Up ? 1 : -1); }
                else if (e.Key == Key.Enter) { e.Handled = true; Acertar(); _caixa.SelectAll(); }
            };
            DataObject.AddPastingHandler(_caixa, (_, e) => { if ((e.DataObject.GetData(typeof(string)) as string)?.All(char.IsAsciiDigit) != true) e.CancelCommand(); });
            _caixa.TextChanged += (_, __) => Digitou();
            // a roda só mexe no número que está com o foco: rolar a página por cima dele não pode mudar um horário
            _caixa.GotKeyboardFocus += (_, __) => { SmoothWheel.SetOwnWheel(this, true); Dispatcher.BeginInvoke(_caixa.SelectAll); };
            _caixa.LostKeyboardFocus += (_, __) => { SmoothWheel.SetOwnWheel(this, false); Acertar(); };
            MouseWheel += (_, e) => { if (!_caixa.IsKeyboardFocused) return; e.Handled = true; Passo(e.Delta > 0 ? 1 : -1); };
            Children.Add(_caixa);
            var setas = new Grid { Width = 18, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 3, 3, 3) };
            setas.RowDefinitions.Add(new RowDefinition()); setas.RowDefinitions.Add(new RowDefinition());
            setas.Children.Add(Seta("\uE70E", 1)); var baixo = Seta("\uE70D", -1); SetRow(baixo, 1); setas.Children.Add(baixo);
            Children.Add(setas);
            IsEnabledChanged += (_, __) => Opacity = IsEnabled ? 1 : .4;
        }

        public int Valor { get => _valor; set { _valor = Math.Clamp(value, _min, _max); Invalido = false; Escrever(); } }

        // repete enquanto o botão do mouse fica apertado
        FrameworkElement Seta(string glifo, int d)
        {
            var fundo = new Border { CornerRadius = new CornerRadius(4), Background = Peca.Cor(Peca.Nada), Child = PecasDoPainel.Glifo(glifo, 7.5, Peca.Cor("#A8A8A8")) };
            fundo.MouseEnter += (_, __) => Hover.Fundo(fundo, Peca.Cor("#1FFFFFFF")); fundo.MouseLeave += (_, __) => Hover.Fundo(fundo, Peca.Cor(Peca.Nada));
            var b = new RepeatButton { Content = fundo, Focusable = false, Delay = 380, Interval = 55, Template = new ControlTemplate(typeof(RepeatButton)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) } };
            b.Click += (_, __) => Passo(d);
            return b;
        }

        void Passo(int d)
        {
            int v = Invalido ? _min : _valor + d;
            v = _volta ? v > _max ? _min : v < _min ? _max : v : Math.Clamp(v, _min, _max);
            if (v == _valor && !Invalido) return;
            Valor = v; Mudou?.Invoke();
        }

        void Digitou()
        {
            if (_escrevendo) return;
            bool numero = int.TryParse(_caixa.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int v);
            if (numero && v > _max) { _valor = _max; Invalido = false; Escrever(); _caixa.CaretIndex = _caixa.Text.Length; }
            else { Invalido = !numero || v < _min; if (!Invalido) _valor = v; }
            Mudou?.Invoke();
        }

        void Acertar()
        {
            bool era = Invalido;
            if (era) { _valor = _min; Invalido = false; }
            Escrever();
            if (era) Mudou?.Invoke();
        }

        void Escrever() { _escrevendo = true; _caixa.Text = _valor.ToString(_formato); _escrevendo = false; }
    }

    /// <summary>Horas e minutos, nunca segundos.</summary>
    sealed class CampoHora : Grid
    {
        readonly CampoNumero _h, _m;
        public event Action Mudou;
        public bool Invalido => _h.Invalido || _m.Invalido;

        public CampoHora(int minuto)
        {
            _h = new CampoNumero(0, 23, minuto / 60, "Horas", "00", true); _m = new CampoNumero(0, 59, minuto % 60, "Minutos", "00", true);
            foreach (var l in new[] { new GridLength(1, GridUnitType.Star), new GridLength(14), new GridLength(1, GridUnitType.Star) }) ColumnDefinitions.Add(new ColumnDefinition { Width = l });
            var dois = Peca.Texto(":", 14, "#C8C8C8"); dois.HorizontalAlignment = HorizontalAlignment.Center; dois.Margin = new Thickness(0, 0, 0, 2);
            Children.Add(_h); Children.Add(Peca.Na(dois, 1)); Children.Add(Peca.Na(_m, 2));
            _h.Mudou += () => Mudou?.Invoke(); _m.Mudou += () => Mudou?.Invoke();
        }

        public int Minuto { get => _h.Valor * 60 + _m.Valor; set { _h.Valor = value / 60; _m.Valor = value % 60; } }
    }

    /// <summary>O campo que abre alguma coisa embaixo dele: transparente, sem sombra, 8 px por dentro.</summary>
    class CampoQueAbre : Border
    {
        readonly Popup _p;
        DateTime _fechou;
        protected readonly TextBlock Rotulo = Peca.Texto("");

        protected CampoQueAbre(string glifo, string seta)
        {
            var g = Peca.Colunas("Auto", "*", "Auto");
            if (glifo != null) { var i = PecasDoPainel.Glifo(glifo, 14, Peca.Cor("#C8C8C8")); i.Margin = new Thickness(0, 0, 9, 0); g.Children.Add(i); }
            Rotulo.Margin = new Thickness(0, 0, 0, 1); g.Children.Add(Peca.Na(Rotulo, 1));
            g.Children.Add(Peca.Na(PecasDoPainel.Glifo(seta, 9, Peca.Cor("#A8A8A8")), 2));
            Child = g; Height = 36; CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); this.Borda = Bordas.Cartao; Padding = new Thickness(10, 0, 10, 0);
            Peca.Clicavel(this, () => "#0FFFFFFF", "#1FFFFFFF", Abrir);
            _p = SemSombra.Vestir(new Popup { PlacementTarget = this, Placement = PlacementMode.Bottom, VerticalOffset = 4, AllowsTransparency = true, StaysOpen = false });
            _p.Closed += (_, __) => { _fechou = DateTime.Now; _p.Child = null; };
            Unloaded += (_, __) => _p.IsOpen = false;
        }

        protected virtual UIElement Dentro() => null;
        protected void Fechar() => _p.IsOpen = false;

        void Abrir()
        {
            // o clique no campo com a lista aberta já a fechou: não abre de novo
            if ((DateTime.Now - _fechou).TotalMilliseconds < 200) return;
            var desce = new TranslateTransform();
            var caixa = new Border
            {
                Child = Dentro(), MinWidth = ActualWidth, Padding = new Thickness(Tokens.Respiro), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Janela, Background = Peca.Cor("#2C2C2C"),
                UseLayoutRounding = true, SnapsToDevicePixels = true, RenderTransform = desce, Opacity = 0, Focusable = true, FocusVisualStyle = null,
            };
            System.Windows.Documents.TextElement.SetFontFamily(caixa, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            System.Windows.Documents.TextElement.SetForeground(caixa, Peca.Cor("#F2F2F2"));
            caixa.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Fechar(); } };
            _p.Child = caixa; _p.IsOpen = true;
            caixa.Focus();
            var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
            caixa.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = suave });
            desce.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-4, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = suave });
        }
    }

    /// <summary>Uma lista suspensa curta. A escolhida leva a barra azul.</summary>
    sealed class Lista : CampoQueAbre
    {
        readonly (string Id, string Nome)[] _itens; readonly Action<string> _escolher;
        string _atual;

        public Lista((string Id, string Nome)[] itens, string atual, Action<string> escolher) : base(null, "\uE70D") { _itens = itens; _escolher = escolher; Por(atual); }

        void Por(string id) { _atual = id; Rotulo.Text = _itens.First(i => i.Id == id).Nome; }

        protected override UIElement Dentro()
        {
            var l = new StackPanel();
            foreach (var (id, nome) in _itens)
            {
                bool sim = id == _atual;
                var g = new Grid();
                if (sim) g.Children.Add(new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), Background = Peca.Cor("#4CC2FF"), HorizontalAlignment = HorizontalAlignment.Left });
                var t = Peca.Texto(nome); t.Margin = new Thickness(12, 0, 12, 1); g.Children.Add(t);
                l.Children.Add(Peca.Clicavel(new Border { Child = g, Height = 34, CornerRadius = Tokens.Raio }, () => sim ? "#14FFFFFF" : Peca.Nada, "#1FFFFFFF", () => { Fechar(); if (id == _atual) return; Por(id); _escolher(id); }));
            }
            return l;
        }
    }

    /// <summary>Um dia, escolhido no calendário do Utilo. Vale também o que ainda não chegou.</summary>
    sealed class CampoData : CampoQueAbre
    {
        readonly Action<DateTime> _escolher;
        DateTime _dia;

        public CampoData(DateTime dia, Action<DateTime> escolher) : base("\uE787", "\uE70D") { _escolher = escolher; Por(dia); }

        void Por(DateTime d) { _dia = d.Date; Rotulo.Text = Agenda.Data(_dia); }

        protected override UIElement Dentro()
        {
            var c = new CalendarioDoMes(futuro: true) { Width = 252, Margin = new Thickness(0) };
            c.Escolheu += d => { Fechar(); Por(d); _escolher(d); };
            c.Mostrar(_dia);
            return c;
        }
    }
}
