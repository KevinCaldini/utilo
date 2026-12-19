using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>
    /// Painel da extensão (sobe da barra de tarefas, como os outros do Utilo): tema, lado a lado, fechar todos, novo,
    /// sincronização, os cartões quadrados dos aparelhos salvos, o detalhe de cada cartão e os padrões para novos.
    /// </summary>
    sealed class PainelView : UserControl
    {
        readonly PanelWindow _panel;
        Action _backAct;
        Salvo _detail;
        TextBlock _badge, _title;
        Button _back, _gear;
        Grid _bar;
        ScrollViewer _configScroll;
        FrameworkElement _headIcon;
        Grid _pages;
        ScrollViewer _listScroll, _detailScroll;
        UniformGrid _cards;
        Border _aviso;
        TextBlock _avisoText;
        DispatcherTimer _avisoHide;
        // detalhe
        Border _detailCard;
        Button _launch;
        TextBlock _launchText;
        Opcoes _detailOpts;
        TextBlock _detailAviso;

        public PainelView(PanelWindow panel)
        {
            _panel = panel;
            Gerente.Mudou += () => { if (IsVisible) Atualizar(); };
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && !(Keyboard.FocusedElement is TextBox)) { e.Handled = true; GoBack(); } };
            Construir();
        }

        public void Prepare(Action back)
        {
            _backAct = back;
            if (_detail != null && !Settings.Current.Salvos.Contains(_detail)) _detail = null;
            MostrarLista(false);
            _listScroll.ScrollToTop();
        }

        /// <summary>Monta tudo de novo (troca de tema).</summary>
        public void Construir()
        {
            Resources.MergedDictionaries.Clear();
            Resources.MergedDictionaries.Add(Tema.Estilos());
            Foreground = Tema.B("#F2F2F2");
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());

            // cabeçalho: ícone (ou voltar), título e quantos estão abertos
            var head = new Grid { Margin = new Thickness(18, 14, 14, 6), MinHeight = 28 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _headIcon = Ui.Glyph("\uE8EA", 17, Tema.B("#4CC2FF"));
            head.Children.Add(_headIcon);
            _back = new Button { Width = 28, Height = 28, Margin = new Thickness(-6, -4, -4, -4), ToolTip = "Voltar", Visibility = Visibility.Collapsed, Content = Ui.Glyph("\uE72B", 12), Focusable = false };
            _back.SetResourceReference(StyleProperty, "IconButton");
            _back.Click += (_, __) => GoBack();
            head.Children.Add(_back);
            _title = new TextBlock { Text = "Prévia de Dispositivos", Margin = new Thickness(12, 0, 8, 1), TextTrimming = TextTrimming.CharacterEllipsis };
            _title.SetResourceReference(StyleProperty, "PageTitle");
            Grid.SetColumn(_title, 1); head.Children.Add(_title);
            _gear = new Button { Width = 28, Height = 28, Margin = new Thickness(0, -4, -4, -4), ToolTip = "Configurações", Content = Ui.Glyph("\uE713", 14), Focusable = false };
            _gear.SetResourceReference(StyleProperty, "IconButton");
            _gear.Click += (_, __) => AbrirConfig();
            Grid.SetColumn(_gear, 2); head.Children.Add(_gear);
            root.Children.Add(head);

            // barra: ações para os aparelhos na tela à esquerda, quantos estão abertos à direita
            _bar = new Grid { Margin = new Thickness(12, 0, 14, 6) };
            _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _bar.ColumnDefinitions.Add(new ColumnDefinition());
            _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var acts = new StackPanel { Orientation = Orientation.Horizontal };
            acts.Children.Add(Ui.IconButton("\uE72C", "Recarregar todos os aparelhos", Gerente.RecarregarTodos));
            var arrange = Ui.IconButton("", "Organizar lado a lado na tela", Gerente.LadoALado);
            arrange.Content = Ui.ArrangeIcon();
            arrange.Margin = new Thickness(2, 0, 2, 0);
            acts.Children.Add(arrange);
            acts.Children.Add(Ui.IconButton("\uE711", "Fechar todos os aparelhos", () => Gerente.FecharTodos()));
            _bar.Children.Add(acts);
            _badge = new TextBlock { FontFamily = Ui.Mono, FontSize = 11.5, Foreground = Tema.B("#A8A8A8"), VerticalAlignment = VerticalAlignment.Center };
            var badge = new Border { CornerRadius = new CornerRadius(10), Background = Tema.B("#0FFFFFFF"), BorderBrush = Tema.B("#17FFFFFF"), BorderThickness = new Thickness(1), Padding = new Thickness(9, 2, 9, 3), Child = _badge, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(badge, 2); _bar.Children.Add(badge);
            Grid.SetRow(_bar, 1); root.Children.Add(_bar);

            _pages = new Grid { ClipToBounds = true };
            Grid.SetRow(_pages, 2);
            root.Children.Add(_pages);
            _listScroll = Scroll();
            _detailScroll = Scroll();
            _detailScroll.Visibility = Visibility.Collapsed;
            _configScroll = Scroll();
            _configScroll.Visibility = Visibility.Collapsed;
            _pages.Children.Add(_listScroll);
            _pages.Children.Add(_detailScroll);
            _pages.Children.Add(_configScroll);
            Content = root;
            Lista();
            Config();
            if (_detail != null) Detalhe(_detail);
            Atualizar();
        }

        ScrollViewer Scroll()
        {
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            sv.SetResourceReference(StyleProperty, "OverlayScroll");
            return sv;
        }

        // ---------------- lista ----------------

        void Lista()
        {
            var page = new StackPanel { Margin = new Thickness(12, 0, 12, 24) };

            _avisoText = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            var ag = new Grid();
            ag.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); ag.ColumnDefinitions.Add(new ColumnDefinition());
            var warn = Ui.Glyph("\uE7BA", 15, Tema.B("#FCE100", "#9D5D00"));
            warn.Margin = new Thickness(0, 0, 10, 0); warn.VerticalAlignment = VerticalAlignment.Top;
            ag.Children.Add(warn);
            Grid.SetColumn(_avisoText, 1); ag.Children.Add(_avisoText);
            _aviso = new Border { CornerRadius = new CornerRadius(6), Background = Tema.B("#1AFCE100", "#FFF4CE"), BorderBrush = Tema.B("#33FCE100", "#33000000"), BorderThickness = new Thickness(1), Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 0, 0, 8), Child = ag, Visibility = Visibility.Collapsed };
            page.Children.Add(_aviso);

            page.Children.Add(Section("Dispositivos salvos"));
            _cards = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -10, 0) };
            page.Children.Add(_cards);
            _listScroll.Content = page;
            Cartoes();
        }

        // ---------------- configurações (engrenagem) ----------------

        void Config()
        {
            var page = new StackPanel { Margin = new Thickness(12, 0, 12, 24) };
            page.Children.Add(Section("Aparência"));
            var tema = Ui.OptionRow("\uE790", "Tema", null, out var temaHost);
            temaHost.Child = Ui.Segment(new[] { ("claro", "Claro"), ("escuro", "Escuro"), ("auto", "Automático") }, Settings.Current.Tema, Tema.Escolher, 28);
            page.Children.Add(Card(tema));

            page.Children.Add(Section("Sincronização"));
            var sync = new StackPanel();
            var su = Ui.OptionRow("\uE71B", "Sincronizar endereço", "Ao abrir outra página em um aparelho, os outros aparelhos na tela abrem a mesma página.", out var suHost);
            suHost.Child = Ui.Switch(Settings.Current.SyncUrl, on => { Settings.Current.SyncUrl = on; Settings.Touch(); });
            sync.Children.Add(su);
            var sr = Ui.OptionRow("\uE8CB", "Sincronizar rolagem", "Ao rolar a página em um aparelho, os outros rolam até o mesmo ponto, na proporção do tamanho de cada página.", out var srHost);
            srHost.Child = Ui.Switch(Settings.Current.SyncRolagem, on => { Settings.Current.SyncRolagem = on; Settings.Touch(); });
            sync.Children.Add(sr);
            page.Children.Add(Card(sync));

            page.Children.Add(Section("Padrões para novos dispositivos"));
            page.Children.Add(Card(Padroes()));

            page.Children.Add(Section("Navegação"));
            var nav = new StackPanel();
            var status = new TextBlock { FontSize = 12, Foreground = Tema.B("#A8A8A8"), Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
            var clear = Ui.Pill("Limpar dados de navegação", "\uE74D", async () =>
            {
                await Web.Limpar(Gerente.Abertos.FirstOrDefault(d => d.Core != null)?.Core);
                status.Text = "Cookies, logins e cache dos aparelhos foram apagados.";
                status.Visibility = Visibility.Visible;
            });
            clear.HorizontalAlignment = HorizontalAlignment.Left;
            nav.Children.Add(clear);
            nav.Children.Add(status);
            page.Children.Add(Card(nav));
            _configScroll.Content = page;
        }

        void Cartoes()
        {
            _cards.Children.Clear();
            _cards.Children.Add(NovoCartao());
            foreach (var s in Settings.Current.Salvos) _cards.Children.Add(Cartao(s));
        }

        const double CardSize = 200;

        FrameworkElement Cartao(Salvo s)
        {
            bool open = Gerente.EstaAberto(s);
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            top.ColumnDefinitions.Add(new ColumnDefinition()); top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.Children.Add(new TextBlock { Text = s.Titulo, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = s.Titulo.Length > 18 ? s.Titulo : null });
            if (open)
            {
                bool vis = Gerente.De(s)?.Visivel == true;
                var dot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(3.5), Background = vis ? Tema.B("#6CCB5F", "#0F7B0F") : Tema.B("#8A8A8A"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 1, 0, 0), ToolTip = vis ? "Na tela" : "Escondido (aparece pela bandeja)" };
                Grid.SetColumn(dot, 1); top.Children.Add(dot);
            }
            g.Children.Add(top);
            var art = Ui.DeviceArt(s.Ficha, s.Paisagem, s.Desdobrado, CardSize - 60, CardSize - 92);
            art.HorizontalAlignment = HorizontalAlignment.Center; art.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(art, 1); g.Children.Add(art);
            var L = Layout.Of(s, Gerente.EscalaDe(s));
            var foot = new TextBlock { Text = L.Leitura, FontFamily = Ui.Mono, FontSize = 11, Foreground = Tema.B("#A8A8A8"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
            Grid.SetRow(foot, 2); g.Children.Add(foot);
            var b = Tile(g);
            b.MouseLeftButtonUp += (_, __) => AbrirDetalhe(s);
            return b;
        }

        FrameworkElement NovoCartao()
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(Ui.Glyph("\uE710", 20, Tema.B("#A8A8A8")));
            sp.Children.Add(new TextBlock { Text = "Criar dispositivo", FontSize = 12.5, Foreground = Tema.B("#A8A8A8"), Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
            // borda tracejada no lugar da borda comum
            var dash = new System.Windows.Shapes.Rectangle { RadiusX = 8, RadiusY = 8, Stroke = Tema.B("#40FFFFFF"), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 }, IsHitTestVisible = false };
            var holder = new Grid();
            holder.Children.Add(dash);
            holder.Children.Add(sp);
            var b = Tile(holder);
            b.BorderThickness = new Thickness(0);
            b.Padding = new Thickness(0);
            b.MouseEnter += (_, __) => dash.Stroke = Tema.Accent;
            b.MouseLeave += (_, __) => dash.Stroke = Tema.B("#40FFFFFF");
            b.MouseLeftButtonUp += (_, __) => Novo();
            return b;
        }

        Border Tile(UIElement child)
        {
            var b = new Border
            {
                Height = CardSize, Margin = new Thickness(0, 0, 10, 10), CornerRadius = new CornerRadius(8),
                Background = Tema.B("#0DFFFFFF"), BorderBrush = Tema.B("#17FFFFFF"), BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 11, 12, 10), Child = child, Cursor = Cursors.Hand
            };
            // sempre quadrado, na largura que a coluna der
            b.SizeChanged += (_, e) => { if (e.WidthChanged && e.NewSize.Width > 40 && Math.Abs(b.Height - e.NewSize.Width) > 0.5) b.Height = e.NewSize.Width; };
            b.MouseEnter += (_, __) => { if (b.BorderThickness.Left > 0) b.BorderBrush = Tema.Accent; b.Background = Tema.B("#15FFFFFF"); };
            b.MouseLeave += (_, __) => { if (b.BorderThickness.Left > 0) b.BorderBrush = Tema.B("#17FFFFFF"); b.Background = Tema.B("#0DFFFFFF"); };
            return b;
        }

        FrameworkElement Padroes()
        {
            var p = Settings.Current.Padroes;
            var sp = new StackPanel();
            var inner = new StackPanel { Visibility = p.Ligado ? Visibility.Visible : Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
            sp.Children.Add(Ui.SwitchRow("Aplicar aos novos dispositivos", p.Ligado, on =>
            {
                p.Ligado = on; Settings.Touch();
                inner.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                if (on) { inner.Opacity = 0; inner.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160))); }
            }));
            inner.Children.Add(Ui.Label("Aparelho"));
            var picker = new AparelhoPicker(p.Aparelho);
            picker.Escolheu += id => { p.Aparelho = id; Settings.Touch(); };
            inner.Children.Add(picker);
            inner.Children.Add(Ui.Label("Página"));
            inner.Children.Add(Ui.UrlRow(() => p.Url, v => { var u = Navegador.Normalizar(v); p.Url = u == "about:blank" ? "" : u; Settings.Touch(); }));
            var aba = Ui.SwitchRow("Usar a aba aberta no navegador", p.PegarAba, on => { p.PegarAba = on; Settings.Touch(); });
            aba.Margin = new Thickness(0, 6, 0, 0);
            inner.Children.Add(aba);
            inner.Children.Add(Ui.Label("Escala"));
            var esc = new EscalaBox();
            esc.Set(p.Escala, p.EscalaAuto);
            esc.Mudou += (v, auto) => { p.EscalaAuto = auto; if (!auto) p.Escala = v; Settings.Touch(); esc.Set(auto ? p.Escala : v, auto); };
            inner.Children.Add(esc);
            var f = Ui.SwitchRow("Fixar na tela", p.Fixo, on => { p.Fixo = on; Settings.Touch(); });
            f.Margin = new Thickness(0, 8, 0, 0);
            inner.Children.Add(f);
            inner.Children.Add(Ui.SwitchRow("Sempre por cima", p.PorCima, on => { p.PorCima = on; Settings.Touch(); }));
            inner.Children.Add(Ui.SwitchRow("Começar em paisagem", p.Paisagem, on => { p.Paisagem = on; Settings.Touch(); }));
            inner.Children.Add(Ui.SwitchRow("Dobráveis começam abertos", p.Desdobrado, on => { p.Desdobrado = on; Settings.Touch(); }));
            sp.Children.Add(inner);
            return sp;
        }

        // ---------------- detalhe ----------------

        void AbrirDetalhe(Salvo s)
        {
            _detail = s;
            Detalhe(s);
            MostrarDetalhe();
        }

        void Detalhe(Salvo s)
        {
            var page = new StackPanel { Margin = new Thickness(12, 0, 12, 24) };
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition());
            _detailCard = new Border { Width = 132, Height = 132, CornerRadius = new CornerRadius(8), Background = Tema.B("#0DFFFFFF"), BorderBrush = Tema.B("#17FFFFFF"), BorderThickness = new Thickness(1), Padding = new Thickness(10, 9, 10, 8) };
            top.Children.Add(_detailCard);
            var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            _launchText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            var lsp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            lsp.Children.Add(new TextBlock { Text = "\uE8EA", FontFamily = Ui.Icons, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) });
            lsp.Children.Add(_launchText);
            _launch = new Button { Content = lsp, Cursor = Cursors.Hand, Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            _launch.SetResourceReference(StyleProperty, "AccentPill");
            _launch.Click += (_, __) =>
            {
                if (Gerente.De(s) is DeviceWindow dw && dw.Visivel) Gerente.Fechar(s);
                else
                {
                    var why = Gerente.Abrir(s);
                    _detailAviso.Text = why ?? "";
                    _detailAviso.Visibility = why != null ? Visibility.Visible : Visibility.Collapsed;
                }
                Atualizar();
            };
            col.Children.Add(_launch);
            Button del = null;
            bool armed = false;
            del = Ui.Pill("Excluir modelo", "\uE74D", () =>
            {
                if (!armed)
                {
                    armed = true;
                    ((TextBlock)((StackPanel)del.Content).Children[1]).Text = "Confirmar exclusão";
                    var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                    t.Tick += (_, __) => { t.Stop(); armed = false; try { ((TextBlock)((StackPanel)del.Content).Children[1]).Text = "Excluir modelo"; } catch { } };
                    t.Start();
                    return;
                }
                Gerente.Fechar(s);
                Settings.Current.Salvos.Remove(s);
                Settings.Touch();
                _detail = null;
                Cartoes();
                MostrarLista(true);
            }, "DangerPill");
            del.Margin = new Thickness(0, 6, 0, 0);
            col.Children.Add(del);
            Grid.SetColumn(col, 1);
            top.Children.Add(col);
            page.Children.Add(top);
            _detailAviso = new TextBlock { FontSize = 12, Foreground = Tema.B("#FF99A4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 8, 0, 0), Visibility = Visibility.Collapsed };
            page.Children.Add(_detailAviso);

            page.Children.Add(Ui.Label("Título"));
            page.Children.Add(Ui.Field(s.Titulo, "Nome do dispositivo", v =>
            {
                s.Titulo = string.IsNullOrWhiteSpace(v) ? s.Ficha.Nome : v.Trim();
                _title.Text = s.Titulo;
                Settings.Touch();
                Gerente.Notify();
            }));
            page.Children.Add(Ui.Label("Observações"));
            var notes = new TextBox { Text = s.Notas, Tag = "Anotações sobre este dispositivo", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 86, VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            notes.SetResourceReference(StyleProperty, "MultiBox");
            notes.TextChanged += (_, __) => { s.Notas = notes.Text; Settings.Touch(); };
            page.Children.Add(notes);

            _detailOpts = new Opcoes(s, false);
            page.Children.Add(_detailOpts);
            _detailScroll.Content = page;
            AtualizarDetalhe();
        }

        void AtualizarDetalhe()
        {
            var s = _detail;
            if (s == null || _detailCard == null) return;
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var t = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            t.ColumnDefinitions.Add(new ColumnDefinition()); t.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            t.Children.Add(new TextBlock { Text = s.Titulo, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            if (Gerente.EstaAberto(s))
            {
                var dot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(3.5), Background = Tema.B("#6CCB5F", "#0F7B0F"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 1, 0, 0) };
                Grid.SetColumn(dot, 1); t.Children.Add(dot);
            }
            g.Children.Add(t);
            var art = Ui.DeviceArt(s.Ficha, s.Paisagem, s.Desdobrado, 96, 62);
            art.HorizontalAlignment = HorizontalAlignment.Center; art.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(art, 1); g.Children.Add(art);
            var L = Layout.Of(s, Gerente.EscalaDe(s));
            var foot = new TextBlock { Text = L.Leitura, FontFamily = Ui.Mono, FontSize = 10.5, Foreground = Tema.B("#A8A8A8"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
            Grid.SetRow(foot, 2); g.Children.Add(foot);
            _detailCard.Child = g;
            bool open = Gerente.EstaAberto(s);
            bool shown = Gerente.De(s)?.Visivel == true;
            _launchText.Text = shown ? "Fechar na tela" : open ? "Mostrar na tela" : "Abrir na tela";
            _launch.IsEnabled = open || Gerente.Count < Gerente.Limite;
            if (!open && Gerente.Count >= Gerente.Limite)
            {
                _detailAviso.Text = $"Já há {Gerente.Limite} aparelhos na tela. Feche um para abrir este.";
                _detailAviso.Visibility = Visibility.Visible;
            }
            else if (_detailAviso.Text.StartsWith("Já há")) _detailAviso.Visibility = Visibility.Collapsed;
            _detailOpts?.Atualizar();
        }

        // ---------------- navegação entre as páginas ----------------

        void MostrarDetalhe() => Pagina(_detailScroll, _detail?.Titulo ?? "", 1);

        void AbrirConfig() => Pagina(_configScroll, "Configurações", 1);

        // troca de página deslizando: avançar entra pela direita, voltar entra pela esquerda
        void Pagina(ScrollViewer page, string title, int dir)
        {
            foreach (var p in new[] { _listScroll, _detailScroll, _configScroll }) p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
            page.ScrollToTop();
            bool list = page == _listScroll;
            bool fromUtilo = _backAct != null;
            _back.Visibility = !list || fromUtilo ? Visibility.Visible : Visibility.Collapsed;
            _headIcon.Visibility = _back.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            _gear.Visibility = list ? Visibility.Visible : Visibility.Collapsed;
            _bar.Visibility = list ? Visibility.Visible : Visibility.Collapsed;
            _title.Text = title;
            if (dir != 0) PanelWindow.PageIn(page, dir);
        }

        void MostrarLista(bool animate)
        {
            _detail = null;
            Pagina(_listScroll, "Prévia de Dispositivos", animate ? -1 : 0);
            Atualizar();
        }

        void GoBack()
        {
            if (_listScroll.Visibility != Visibility.Visible) { MostrarLista(true); return; }
            if (_backAct == null) { _panel.HidePanel(); return; }
            _backAct();
            _panel.HideNow();
        }

        void Novo()
        {
            var s = Settings.Novo();
            Cartoes();
            AbrirDetalhe(s);
        }

        /// <summary>Contador, cartões, aviso e detalhe com o estado de agora.</summary>
        public void Atualizar()
        {
            if (_badge == null) return;
            _badge.Text = $"{Gerente.Count} / {Gerente.Limite} ativos";
            if (_listScroll.Visibility == Visibility.Visible) Cartoes();
            else if (_detailScroll.Visibility == Visibility.Visible) AtualizarDetalhe();
            var aviso = Gerente.Aviso;
            if (aviso == null && Web.Versao() == null) aviso = "Falta o WebView2 Runtime da Microsoft para mostrar as páginas. Instale pelo site da Microsoft (Microsoft Edge WebView2) e abra de novo.";
            if (aviso != null)
            {
                _avisoText.Text = aviso;
                _aviso.Visibility = Visibility.Visible;
                if (Gerente.Aviso != null)
                {
                    Gerente.Aviso = null;
                    _avisoHide ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
                    _avisoHide.Stop();
                    _avisoHide.Tick -= HideAviso; _avisoHide.Tick += HideAviso;
                    _avisoHide.Start();
                }
            }
        }

        void HideAviso(object s, EventArgs e) { _avisoHide.Stop(); if (Web.Versao() != null) _aviso.Visibility = Visibility.Collapsed; }

        static Border Card(UIElement child)
        {
            var b = new Border { Child = child };
            b.SetResourceReference(StyleProperty, "Card");
            return b;
        }

        static TextBlock Section(string text)
        {
            var t = new TextBlock { Text = text, Margin = new Thickness(6, 12, 0, 8) };
            t.SetResourceReference(StyleProperty, "Section");
            return t;
        }
    }
}
