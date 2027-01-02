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

namespace Utilo.Addons
{
    /// <summary>
    /// O filtro de datas padrão do Utilo (toda tela que filtra ou escolhe datas usa este; regra no CLAUDE.md).
    /// Um botão em pílula abre uma lista curta: Todos os dias, Hoje, Ontem, Anteontem, Últimos 7, 15 e 30 dias e
    /// "Escolher data…", que desliza para um calendário do mês no estilo do Windows 11 (os dias com registros ganham um
    /// pontinho, hoje tem anel azul, o escolhido fica azul). O período escolhido é [De, Ate) — Ate exclusivo; null é aberto.
    /// Quem usa só reage a <see cref="Mudou"/> e faz a consulta fora da linha da interface.
    /// </summary>
    public sealed class FiltroDeData
    {
        static readonly CultureInfo PtBr = new("pt-BR");
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly Brush Fundo = Tokens.Pincel(Color.FromRgb(0x2C, 0x2C, 0x2C));
        static readonly Brush Acento = Tokens.Pincel(Tokens.Acento);
        static readonly Brush AcentoHover = Tokens.Pincel(Tokens.AcentoHover);
        static readonly Brush Texto = Tokens.Pincel(Tokens.Texto);
        static readonly Brush Cinza = Tokens.Pincel(Tokens.TextoFraco);

        readonly ToggleButton _botao;
        readonly TextBlock _texto;
        readonly Func<IEnumerable<DateTime>> _dias;
        readonly Popup _popup;
        readonly Grid _palco = new() { ClipToBounds = true };
        readonly StackPanel _lista = new();
        readonly CalendarioDoMes _calendario;
        DateTime _fechou;
        string _preset = "todos";

        /// <summary>Início do período (inclusivo), ou null.</summary>
        public DateTime? De { get; private set; }
        /// <summary>Fim do período (exclusivo), ou null.</summary>
        public DateTime? Ate { get; private set; }
        public event Action Mudou;

        /// <param name="botao">A pílula que abre o filtro (o estilo é o da tela).</param>
        /// <param name="texto">O texto dentro da pílula.</param>
        /// <param name="diasComRegistro">Datas dos registros (lido só ao abrir o calendário).</param>
        public FiltroDeData(ToggleButton botao, TextBlock texto, Func<IEnumerable<DateTime>> diasComRegistro)
        {
            _botao = botao; _texto = texto; _dias = diasComRegistro;
            var caixa = new Border
            {
                CornerRadius = new CornerRadius(8), Background = Fundo, Borda = Bordas.Janela, BorderThickness = new Thickness(1),
                Padding = new Thickness(4), Width = 268, Child = _palco
            };
            _palco.Children.Add(_lista);
            _calendario = new CalendarioDoMes(IrParaLista) { Visibility = Visibility.Collapsed };
            _calendario.Escolheu += d => Escolher("dia", Nome(d), d, d.AddDays(1));
            _palco.Children.Add(_calendario);
            _popup = SemSombra.Vestir(new Popup
            {
                PlacementTarget = botao, Placement = PlacementMode.Bottom, VerticalOffset = 6, AllowsTransparency = true,
                StaysOpen = false, PopupAnimation = PopupAnimation.Fade, Child = caixa
            });
            // alinhado pela direita do botão (o filtro fica no canto direito das telas)
            _popup.Opened += (_, __) => _popup.HorizontalOffset = botao.ActualWidth - caixa.ActualWidth;
            _popup.Closed += (_, __) => _fechou = DateTime.Now;
            botao.Click += (_, __) => Abrir();
        }

        /// <summary>
        /// O período escolhido, para guardar nas configurações da tela: "todos", "hoje", "ontem", "anteontem", "7",
        /// "15", "30" ou "dia:aaaa-mm-dd". Os relativos (hoje, últimos dias) são recalculados a partir de hoje em
        /// <see cref="Definir"/>, então "Hoje" amanhã é amanhã.
        /// </summary>
        public string Preset => _preset == "dia" && De is DateTime d ? "dia:" + d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : _preset;

        /// <summary>Põe o filtro num período guardado (sem avisar). Valor desconhecido: "Todos os dias".</summary>
        public void Definir(string preset)
        {
            var hoje = DateTime.Today;
            (string id, string nome, DateTime? de, DateTime? ate) v = preset switch
            {
                "hoje" => ("hoje", "Hoje", hoje, null),
                "ontem" => ("ontem", "Ontem", hoje.AddDays(-1), hoje),
                "anteontem" => ("anteontem", "Anteontem", hoje.AddDays(-2), hoje.AddDays(-1)),
                "7" => ("7", "Últimos 7 dias", hoje.AddDays(-6), null),
                "15" => ("15", "Últimos 15 dias", hoje.AddDays(-14), null),
                "30" => ("30", "Últimos 30 dias", hoje.AddDays(-29), null),
                _ when preset != null && preset.StartsWith("dia:", StringComparison.Ordinal)
                       && DateTime.TryParseExact(preset.Substring(4), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
                       => ("dia", Nome(d), d, d.AddDays(1)),
                _ => ("todos", "Todos os dias", null, null),
            };
            _preset = v.id; De = v.de; Ate = v.ate;
            _texto.Text = v.nome;
            _botao.Tag = v.de == null ? null : "on";
        }

        /// <summary>Volta para "Todos os dias" (sem avisar).</summary>
        public void Limpar() { De = Ate = null; _preset = "todos"; _texto.Text = "Todos os dias"; _botao.Tag = null; }

        void Abrir()
        {
            _botao.IsChecked = false;
            if ((DateTime.Now - _fechou).TotalMilliseconds < 250) return; // o clique que fechou a lista
            MontarLista();
            _lista.Visibility = Visibility.Visible; _lista.RenderTransform = null; _lista.Opacity = 1;
            _calendario.Visibility = Visibility.Collapsed;
            _popup.IsOpen = true;
        }

        // ---------------- lista de atalhos ----------------

        void MontarLista()
        {
            _lista.Children.Clear();
            var hoje = DateTime.Today;
            Opcao("todos", "Todos os dias", null, null);
            Opcao("hoje", "Hoje", hoje, null);
            Opcao("ontem", "Ontem", hoje.AddDays(-1), hoje);
            Opcao("anteontem", "Anteontem", hoje.AddDays(-2), hoje.AddDays(-1));
            Opcao("7", "Últimos 7 dias", hoje.AddDays(-6), null);
            Opcao("15", "Últimos 15 dias", hoje.AddDays(-14), null);
            Opcao("30", "Últimos 30 dias", hoje.AddDays(-29), null);
            _lista.Children.Add(new Border { Height = 1, Risco = Bordas.Divisor, Margin = new Thickness(8, 4, 8, 4) });
            var escolher = new RadioButton { GroupName = "Utilo.FiltroDeData", IsChecked = _preset == "dia" };
            escolher.SetResourceReference(FrameworkElement.StyleProperty, "OptionRow");
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = Simbolo.Calendario, FontFamily = IconFont, FontSize = 14, Foreground = Acento, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            var t = new TextBlock { Text = _preset == "dia" && De is DateTime d ? Nome(d) : "Escolher data…", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(t, 1); g.Children.Add(t);
            var seta = new TextBlock { Text = Simbolo.Depois, FontFamily = IconFont, FontSize = 10, Foreground = Cinza, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(seta, 2); g.Children.Add(seta);
            escolher.Content = g;
            escolher.Click += (_, __) => { escolher.IsChecked = _preset == "dia"; IrParaCalendario(); };
            _lista.Children.Add(escolher);
        }

        void Opcao(string id, string nome, DateTime? de, DateTime? ate)
        {
            var r = new RadioButton { Content = nome, GroupName = "Utilo.FiltroDeData", IsChecked = _preset == id };
            r.SetResourceReference(FrameworkElement.StyleProperty, "OptionRow");
            r.Click += (_, __) => Escolher(id, nome, de, ate);
            _lista.Children.Add(r);
        }

        void Escolher(string id, string nome, DateTime? de, DateTime? ate)
        {
            _preset = id; De = de; Ate = ate;
            _texto.Text = nome;
            _botao.Tag = de == null ? null : "on";
            _popup.IsOpen = false;
            Mudou?.Invoke();
        }

        /// <summary>"Segunda-feira, 21 de dezembro" (com o ano só se não for o atual).</summary>
        public static string Nome(DateTime d)
        {
            var hoje = DateTime.Today;
            if (d == hoje) return "Hoje";
            if (d == hoje.AddDays(-1)) return "Ontem";
            if (d == hoje.AddDays(-2)) return "Anteontem";
            var s = d.ToString(d.Year == hoje.Year ? "dddd, d 'de' MMMM" : "d 'de' MMMM 'de' yyyy", PtBr);
            return char.ToUpper(s[0]) + s.Substring(1);
        }

        // ---------------- calendário ----------------

        void IrParaCalendario()
        {
            HashSet<DateTime> comRegistro;
            try { comRegistro = new HashSet<DateTime>(_dias?.Invoke()?.Select(d => d.Date) ?? Enumerable.Empty<DateTime>()); }
            catch (InvalidOperationException ex) { Falha.Registrar(ex); comRegistro = new(); }
            _calendario.Mostrar(_preset == "dia" ? De : null, comRegistro);
            Deslizar(_lista, _calendario, 1);
        }

        void IrParaLista() => Deslizar(_calendario, _lista, -1);

        /// <summary>Avançar: a atual sai para a esquerda e a nova entra pela direita; voltar: o inverso.</summary>
        static void Deslizar(FrameworkElement sai, FrameworkElement entra, int dir)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(Tokens.TrocaDePagina);
            entra.Visibility = Visibility.Visible;
            var te = new TranslateTransform(40 * dir, 0); entra.RenderTransform = te;
            var ts = new TranslateTransform(0, 0); sai.RenderTransform = ts;
            te.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(40 * dir, 0, dur) { EasingFunction = ease });
            entra.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
            var fora = new DoubleAnimation(0, -40 * dir, dur) { EasingFunction = ease };
            var some = new DoubleAnimation(1, 0, dur) { EasingFunction = ease };
            some.Completed += (_, __) => { sai.Visibility = Visibility.Collapsed; sai.BeginAnimation(UIElement.OpacityProperty, null); sai.Opacity = 1; ts.BeginAnimation(TranslateTransform.XProperty, null); };
            ts.BeginAnimation(TranslateTransform.XProperty, fora);
            sai.BeginAnimation(UIElement.OpacityProperty, some);
        }
    }

    /// <summary>
    /// O calendário do mês no estilo do Windows 11: hoje com anel azul, o escolhido em azul, a roda do mouse troca o mês. Mora no filtro de datas e também serve sozinho,
    /// dentro de um popup, para escolher um dia (a data de início de uma escala, por exemplo).
    /// </summary>
    public sealed class CalendarioDoMes : Grid
    {
        static readonly CultureInfo PtBr = new("pt-BR");
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly Brush Acento = Tokens.Pincel(Tokens.Acento);
        static readonly Brush AcentoHover = Tokens.Pincel(Tokens.AcentoHover);
        static readonly Brush Hover = Tokens.Pincel(Tokens.CartaoHover);
        static readonly Brush Fraco = Tokens.Pincel(Color.FromRgb(0x6E, 0x6E, 0x6E));
        static readonly Brush Texto = Tokens.Pincel(Tokens.Texto);
        static readonly Brush Cinza = Tokens.Pincel(Tokens.TextoFraco);
        static readonly Brush Preto = Tokens.Pincel(Colors.Black);

        readonly UniformGrid _grade = new() { Columns = 7, Rows = 6 };
        readonly TextBlock _mesTexto = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        readonly bool _futuro;
        DateTime _mes;
        DateTime? _escolhido;
        HashSet<DateTime> _comRegistro = new();

        public event Action<DateTime> Escolheu;

        /// <param name="voltar">A seta que volta para a lista de onde ele veio; nulo: sem seta.</param>
        /// <param name="futuro">Deixa escolher um dia que ainda não chegou.</param>
        public CalendarioDoMes(Action voltar = null, bool futuro = false)
        {
            _futuro = futuro;
            Margin = new Thickness(6, 4, 6, 6);
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var topo = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.ColumnDefinitions.Add(new ColumnDefinition());
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (voltar != null) topo.Children.Add(Botao(Simbolo.Voltar, "Voltar", voltar));
            else { _mesTexto.HorizontalAlignment = HorizontalAlignment.Left; _mesTexto.Margin = new Thickness(8, 0, 0, 1); }
            Grid.SetColumn(_mesTexto, 1); topo.Children.Add(_mesTexto);
            var ant = Botao(Simbolo.Cima, "Mês anterior", () => TrocarMes(-1));
            Grid.SetColumn(ant, 2); topo.Children.Add(ant);
            var prox = Botao(Simbolo.Baixo, "Próximo mês", () => TrocarMes(1));
            Grid.SetColumn(prox, 3); topo.Children.Add(prox);
            Children.Add(topo);
            var semana = new UniformGrid { Columns = 7, Margin = new Thickness(0, 0, 0, 4) };
            foreach (var n in new[] { "D", "S", "T", "Q", "Q", "S", "S" })
                semana.Children.Add(new TextBlock { Text = n, FontSize = 11.5, Foreground = Cinza, HorizontalAlignment = HorizontalAlignment.Center });
            Grid.SetRow(semana, 1); Children.Add(semana);
            var moldura = new Grid { ClipToBounds = true };
            moldura.Children.Add(_grade);
            Grid.SetRow(moldura, 2); Children.Add(moldura);
            PreviewMouseWheel += (_, e) => { e.Handled = true; TrocarMes(e.Delta > 0 ? -1 : 1); };
            SmoothWheel.SetOwnWheel(this, true);
        }

        Button Botao(string glifo, string dica, Action clique)
        {
            var b = new Button { Width = 28, Height = 28, ToolTip = dica, Content = new TextBlock { Text = glifo, FontFamily = IconFont, FontSize = Tokens.Icone } };
            b.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
            b.Click += (_, __) => clique();
            return b;
        }

        /// <summary>Abre no mês do dia escolhido ou, sem um, no de hoje.</summary>
        /// <param name="comRegistro">Os dias que ganham um pontinho.</param>
        public void Mostrar(DateTime? escolhido, HashSet<DateTime> comRegistro = null)
        {
            _escolhido = escolhido?.Date; _comRegistro = comRegistro ?? new();
            var d = _escolhido ?? DateTime.Today;
            _mes = new DateTime(d.Year, d.Month, 1);
            PreencherMes();
        }

        void TrocarMes(int d)
        {
            var novo = _mes.AddMonths(d);
            if (!_futuro && novo > new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)) return; // o futuro não tem registros
            if (novo.Year is < 2000 or > 2100) return;
            _mes = novo;
            PreencherMes();
            var tt = new TranslateTransform(24 * d, 0);
            _grade.RenderTransform = tt;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(24 * d, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            _grade.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(180)));
        }

        void PreencherMes()
        {
            var s = _mes.ToString("MMMM 'de' yyyy", PtBr);
            _mesTexto.Text = char.ToUpper(s[0]) + s.Substring(1);
            _grade.Children.Clear();
            var hoje = DateTime.Today;
            var inicio = _mes.AddDays(-(int)_mes.DayOfWeek);
            for (int i = 0; i < 42; i++)
            {
                var dia = inicio.AddDays(i);
                bool doMes = dia.Month == _mes.Month, futuro = !_futuro && dia > hoje;
                bool escolhido = _escolhido == dia;
                bool tem = _comRegistro.Contains(dia);
                var normal = escolhido ? Acento : Brushes.Transparent;
                var cel = new HoverBorder
                {
                    Height = 32, Margin = new Thickness(1), CornerRadius = new CornerRadius(8), Background = normal,
                    BorderThickness = new Thickness(dia == hoje && !escolhido ? 1 : 0), BorderBrush = Acento,
                    Cursor = futuro ? null : Cursors.Hand,
                };
                var sp = new Grid();
                sp.Children.Add(new TextBlock
                {
                    Text = dia.Day.ToString(), FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 3),
                    Foreground = escolhido ? Preto : futuro || !doMes ? Fraco : Texto, FontWeight = escolhido ? FontWeights.SemiBold : FontWeights.Normal,
                });
                if (tem && !futuro)
                    sp.Children.Add(new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Background = escolhido ? Preto : Acento, Opacity = doMes ? 0.9 : 0.4, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });
                cel.Child = sp;
                if (!futuro)
                {
                    var hover = escolhido ? AcentoHover : Hover;
                    cel.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(cel, hover);
                    cel.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(cel, normal);
                    var d = dia;
                    cel.MouseLeftButtonUp += (_, e) => { e.Handled = true; Escolheu?.Invoke(d); };
                }
                _grade.Children.Add(cel);
            }
        }
    }
}
