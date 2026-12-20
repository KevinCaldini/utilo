using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Clima
{
    /// <summary>Configurações do Clima na Tela: dentro da tela da extensão no Utilo ou no painel que sobe da barra.</summary>
    sealed class ClimaView : UserControl
    {
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly Duration Desliza = new(TimeSpan.FromMilliseconds(220));

        /// <summary>Os efeitos na lista: id, nome e uma linha curta embaixo.</summary>
        static readonly (string id, string nome, string sub)[] Lista =
        {
            ("neve", "Neve", "Flocos e monte na barra"),
            ("chuva", "Chuva", "Gotas, respingos e poça"),
            ("folhas", "Folhas", "Folhas caindo e girando"),
            ("vagalumes", "Vaga-lumes", "Luzinhas piscando devagar"),
        };

        readonly StackPanel _lista = new(), _ajustes = new();
        readonly PanelWindow _panel;
        readonly System.Collections.Generic.List<Miniatura> _minis = new();
        readonly TranslateTransform _tLista = new(), _tAjustes = new();
        Action _back;
        Button _backBtn, _gear;
        FrameworkElement _headIcon;
        TextBlock _title;
        ScrollViewer _scrollLista, _scrollAjustes;
        Grid _paginas;
        bool _sub;

        public ClimaView(PanelWindow panel)
        {
            _panel = panel;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Clima;component/Theme.xaml") });
            if (panel == null)
            {
                // dentro do Utilo: tudo numa página só (lista e ajustes)
                var all = new StackPanel();
                all.Children.Add(_lista);
                all.Children.Add(_ajustes);
                Content = all;
            }
            else
            {
                _lista.Margin = _ajustes.Margin = new Thickness(12, 0, 12, 24);
                var root = new Grid();
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                root.RowDefinitions.Add(new RowDefinition());
                var head = new Grid { Margin = new Thickness(18, 14, 14, 10), MinHeight = 28 };
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                head.ColumnDefinitions.Add(new ColumnDefinition());
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                _headIcon = AppIcon();
                head.Children.Add(_headIcon);
                _backBtn = new Button { Width = 28, Height = 28, Margin = new Thickness(-6, -4, -4, -4), ToolTip = "Voltar", Visibility = Visibility.Collapsed, Content = Glyph("\uE72B", 12, null), Cursor = Cursors.Hand };
                _backBtn.SetResourceReference(StyleProperty, "IconButton");
                _backBtn.Click += (_, __) =>
                {
                    if (_sub) { Ir(false); return; }
                    if (_back == null) _panel.HidePanel(); else { _back(); _panel.HideNow(); }
                };
                head.Children.Add(_backBtn);
                _title = new TextBlock { Text = "Clima na Tela", Margin = new Thickness(12, 0, 8, 1), TextTrimming = TextTrimming.CharacterEllipsis };
                _title.SetResourceReference(StyleProperty, "PageTitle");
                Grid.SetColumn(_title, 1); head.Children.Add(_title);
                // canto direito: recomeçar o efeito e os ajustes (que entram deslizando aqui mesmo)
                var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -4, -4, -4) };
                acts.Children.Add(IconBtn("\uE72C", "Resetar efeito", Clima.Reiniciar));
                _gear = IconBtn("\uE713", "Ajustes", () => Ir(true));
                acts.Children.Add(_gear);
                Grid.SetColumn(acts, 2); head.Children.Add(acts);
                root.Children.Add(head);

                _paginas = new Grid { ClipToBounds = true };
                _scrollLista = Rolagem(_lista, _tLista);
                _scrollAjustes = Rolagem(_ajustes, _tAjustes);
                _scrollAjustes.Visibility = Visibility.Collapsed;
                _paginas.Children.Add(_scrollLista);
                _paginas.Children.Add(_scrollAjustes);
                Grid.SetRow(_paginas, 1); root.Children.Add(_paginas);
                Content = root;
            }
            Fill();
        }

        ScrollViewer Rolagem(UIElement page, TranslateTransform t)
        {
            var sv = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, RenderTransform = t };
            sv.SetResourceReference(StyleProperty, "OverlayScroll");
            return sv;
        }

        /// <summary>Abriu o painel: sempre começa na lista (sem animação).</summary>
        public void Prepare(Action back)
        {
            _back = back;
            _sub = false;
            if (_paginas != null)
            {
                _tLista.BeginAnimation(TranslateTransform.XProperty, null); _tLista.X = 0;
                _tAjustes.BeginAnimation(TranslateTransform.XProperty, null); _tAjustes.X = 0;
                _scrollLista.Visibility = Visibility.Visible;
                _scrollAjustes.Visibility = Visibility.Collapsed;
            }
            Cabecalho();
            Fill();
            _scrollLista?.ScrollToTop();
        }

        void Cabecalho()
        {
            if (_backBtn == null) return;
            bool voltar = _sub || _back != null;
            _backBtn.Visibility = voltar ? Visibility.Visible : Visibility.Collapsed;
            _headIcon.Visibility = voltar ? Visibility.Collapsed : Visibility.Visible;
            _gear.Visibility = _sub ? Visibility.Collapsed : Visibility.Visible;
            _title.Text = _sub ? "Ajustes de " + Nome(Settings.Current.Efeito) : "Clima na Tela";
        }

        static string Nome(string id) => Efeitos.Registro.TryGetValue(id ?? "", out var e) ? e.Nome : id;

        /// <summary>
        /// Lista ⇄ ajustes, deslizando no padrão da Arca: avançando, a lista sai pela esquerda e os ajustes entram
        /// pela direita; voltando, o inverso. As miniaturas param enquanto os ajustes estão na frente.
        /// </summary>
        void Ir(bool ajustes)
        {
            if (_paginas == null || ajustes == _sub) return;
            _sub = ajustes;
            Cabecalho();
            double w = Math.Max(1, _paginas.ActualWidth);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _scrollLista.Visibility = _scrollAjustes.Visibility = Visibility.Visible;
            if (ajustes)
            {
                FillAjustes();
                _scrollAjustes.ScrollToTop();
                var sai = new DoubleAnimation(0, -w, Desliza) { EasingFunction = ease };
                sai.Completed += (_, __) =>
                {
                    if (!_sub) return;
                    _scrollLista.Visibility = Visibility.Collapsed;
                    foreach (var m in _minis) m.Ativa = false;
                };
                _tLista.BeginAnimation(TranslateTransform.XProperty, sai);
                _tAjustes.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(w, 0, Desliza) { EasingFunction = ease });
            }
            else
            {
                foreach (var m in _minis) m.Ativa = true;
                var sai = new DoubleAnimation(0, w, Desliza) { EasingFunction = ease };
                sai.Completed += (_, __) => { if (!_sub) _scrollAjustes.Visibility = Visibility.Collapsed; };
                _tAjustes.BeginAnimation(TranslateTransform.XProperty, sai);
                _tLista.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-w, 0, Desliza) { EasingFunction = ease });
            }
        }

        static void Save(bool rebuild)
        {
            Settings.Touch();
            if (rebuild) Clima.Aplicar();
        }

        void Fill()
        {
            try
            {
                FillLista();
                FillAjustes();
            }
            catch (Exception ex)
            {
                // nunca deixa o painel em branco: mostra o erro no lugar e grava no registro
                Shell.Log("montar painel: " + ex);
                _lista.Children.Clear();
                _lista.Children.Add(new TextBlock { Text = "Não foi possível montar as opções. Feche e abra o painel de novo.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 8, 6, 0) });
            }
        }

        // ---------------- lista ----------------

        void FillLista()
        {
            var c = Settings.Current;
            foreach (var m in _minis) m.Ativa = false;
            _minis.Clear();
            _lista.Children.Clear();

            _lista.Children.Add(Card(SwitchRow("Mostrar o efeito na tela", c.Ligado, on => { c.Ligado = on; Save(true); })));

            _lista.Children.Add(Section("Efeito"));
            var sp = new StackPanel { Margin = new Thickness(-8, -4, -8, -4) };
            string group = Guid.NewGuid().ToString("N");
            foreach (var (id, nome, sub) in Lista)
            {
                var rb = new RadioButton { GroupName = group, IsChecked = c.Efeito == id, Margin = new Thickness(0, 0, 0, 2) };
                rb.SetResourceReference(StyleProperty, "OptionRow");
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var mini = new Miniatura(id) { Margin = new Thickness(-2, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Ativa = !_sub };
                _minis.Add(mini);
                row.Children.Add(mini);
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                txt.Children.Add(new TextBlock { Text = nome, FontSize = 13.5 });
                txt.Children.Add(new TextBlock { Text = sub, FontSize = 12, Margin = new Thickness(0, 1, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)), TextTrimming = TextTrimming.CharacterEllipsis });
                Grid.SetColumn(txt, 1); row.Children.Add(txt);
                rb.Content = row;
                rb.Checked += (_, __) => { c.Efeito = id; Save(true); Cabecalho(); FillAjustes(); };
                sp.Children.Add(rb);
            }
            _lista.Children.Add(Card(sp));
        }

        // ---------------- ajustes ----------------

        void FillAjustes()
        {
            var c = Settings.Current;
            _ajustes.Children.Clear();
            var sp = new StackPanel();
            switch (c.Efeito)
            {
                case "neve":
                    sp.Children.Add(Intensidade(() => c.NeveQtd, v => c.NeveQtd = v));
                    sp.Children.Add(Velocidade(() => c.NeveVelocidade, v => c.NeveVelocidade = v));
                    sp.Children.Add(Choice("Detalhe dos flocos", new[] { ("16 px", 16.0), ("32 px", 32.0), ("64 px", 64.0) }, c.NeveResolucao, v => { c.NeveResolucao = (int)v; Save(true); }));
                    sp.Children.Add(Stepper("Altura do monte", () => c.NeveAltura, v => { c.NeveAltura = v; Save(true); }, 20, 150, 10));
                    sp.Children.Add(Testar());
                    break;
                case "chuva":
                    sp.Children.Add(Intensidade(() => c.ChuvaQtd, v => c.ChuvaQtd = v));
                    sp.Children.Add(Velocidade(() => c.ChuvaVelocidade, v => c.ChuvaVelocidade = v));
                    sp.Children.Add(Choice("Vento", new[] { ("\u2190", -20.0), ("Sem", 0.0), ("\u2192", 8.0), ("\u2192\u2192", 22.0) }, c.ChuvaVento, v => { c.ChuvaVento = (int)v; Save(true); }));
                    sp.Children.Add(SwitchRow("Acumular poça de água", c.ChuvaPoca, on => { c.ChuvaPoca = on; Save(false); FillAjustes(); }));
                    if (c.ChuvaPoca)
                    {
                        sp.Children.Add(SwitchRow("Esvaziar ao encher", c.ChuvaEsvaziar, on => { c.ChuvaEsvaziar = on; Save(false); }));
                        sp.Children.Add(Stepper("Altura máxima da poça", () => c.ChuvaAltura, v => { c.ChuvaAltura = v; Save(true); }, 10, 80, 10));
                        sp.Children.Add(Testar());
                    }
                    break;
                case "folhas":
                    sp.Children.Add(Intensidade(() => c.FolhasQtd, v => c.FolhasQtd = v));
                    sp.Children.Add(Velocidade(() => c.FolhasVelocidade, v => c.FolhasVelocidade = v));
                    sp.Children.Add(SwitchRow("Acumular folhas na barra", c.FolhasAcumular, on => { c.FolhasAcumular = on; Save(false); FillAjustes(); }));
                    if (c.FolhasAcumular)
                    {
                        sp.Children.Add(SwitchRow("Esvaziar ao encher", c.FolhasEsvaziar, on => { c.FolhasEsvaziar = on; Save(false); }));
                        sp.Children.Add(Testar());
                    }
                    break;
                default:
                    sp.Children.Add(Intensidade(() => c.VagalumesQtd, v => c.VagalumesQtd = v));
                    sp.Children.Add(Velocidade(() => c.VagalumesVelocidade, v => c.VagalumesVelocidade = v));
                    break;
            }
            _ajustes.Children.Add(Section(_panel == null ? "Ajustes de " + Nome(c.Efeito) : Nome(c.Efeito)));
            _ajustes.Children.Add(Card(sp));

            if (c.Efeito == "folhas")
            {
                _ajustes.Children.Add(Section("Cores das folhas"));
                _ajustes.Children.Add(Card(Options(c.FolhasPaleta, id => { c.FolhasPaleta = id; Save(true); },
                    ("outono", "Outono", Amostras(FolhasImg.Amostra("outono"))),
                    ("verde", "Verde", Amostras(FolhasImg.Amostra("verde"))),
                    ("secas", "Folhas secas", Amostras(FolhasImg.Amostra("secas"))))));
            }
            else if (c.Efeito == "vagalumes")
            {
                _ajustes.Children.Add(Section("Cor da luz"));
                _ajustes.Children.Add(Card(Options(c.VagalumesCor, id => { c.VagalumesCor = id; Save(true); },
                    ("dourado", "Dourado", Luz("dourado")),
                    ("windows", "Cor do Windows", Luz("windows")),
                    ("gelo", "Azul gelo", Luz("gelo")))));
            }

            _ajustes.Children.Add(Section("Onde aparece"));
            _ajustes.Children.Add(Card(Options(c.Visibilidade, id => { c.Visibilidade = id; Save(true); FillAjustes(); },
                ("todas", "Todas as telas (incluindo tela cheia / F11)", Glyph("\uE740", 15, "#A78BFA")),
                ("maximizadas", "Apenas janelas maximizadas e Área de Trabalho", Glyph("\uE922", 15, "#5EEAD4")),
                ("desktop", "Apenas a Área de Trabalho do Windows", Glyph("\uE7F4", 15, "#FCD34D")))));

            // modo desempenho: não combina com "todas as telas" (que mostra o efeito justamente na tela cheia)
            _ajustes.Children.Add(Section("Desempenho"));
            var perf = new StackPanel();
            bool todas = c.Visibilidade == "todas";
            var r1 = SwitchRow("Modo desempenho: pausar com tela cheia e jogos", c.Desempenho && !todas, on => { c.Desempenho = on; Save(false); Clima.Aplicar(); FillAjustes(); });
            r1.IsEnabled = !todas; if (todas) r1.Opacity = 0.45;
            perf.Children.Add(r1);
            if (c.Desempenho && !todas)
                perf.Children.Add(SwitchRow("Pausar também com janela maximizada", c.DesempenhoMaximizadas, on => { c.DesempenhoMaximizadas = on; Save(false); Clima.Aplicar(); }));
            if (todas)
                perf.Children.Add(new TextBlock
                {
                    Text = "Para ligar o modo desempenho, troque \u201cTodas as telas\u201d em Onde aparece por outra opção.",
                    FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4),
                    Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xD3, 0x4D)),
                });
            _ajustes.Children.Add(Card(perf));
        }

        FrameworkElement Testar()
        {
            var b = PillV("Testar queda", Vetor(IconeQueda, null, true, 13), Clima.Resetar);
            b.Margin = new Thickness(0, 10, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Left;
            return b;
        }

        /// <summary>A intensidade de 1 a 100%: muda o efeito na hora; gravar no disco espera o arraste acabar.</summary>
        static FrameworkElement Intensidade(Func<int> get, Action<int> set) =>
            new Barra("Intensidade", get(), v => { set(v); Settings.Touch(); });

        FrameworkElement Velocidade(Func<double> get, Action<double> set) =>
            Choice("Velocidade", new[] { ("Lenta", 0.6), ("Normal", 1.0), ("Rápida", 1.6) }, get(), v => { set(v); Save(false); });

        /// <summary>Três bolinhas com as cores da paleta.</summary>
        static FrameworkElement Amostras(Color[] cores)
        {
            var c = new Canvas { Width = 20, Height = 20 };
            for (int i = 0; i < cores.Length; i++)
            {
                var e = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(cores[i]), Stroke = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)), StrokeThickness = 0.8 };
                Canvas.SetLeft(e, i switch { 0 => 1, 1 => 10, _ => 5.5 });
                Canvas.SetTop(e, i == 2 ? 10 : 2.5);
                c.Children.Add(e);
            }
            return c;
        }

        /// <summary>O brilho do vaga-lume na cor escolhida.</summary>
        static FrameworkElement Luz(string cor) =>
            new Image { Source = Vagalumes.Brilho(cor), Width = 22, Height = 22, Margin = new Thickness(-1), IsHitTestVisible = false };

        // ---------------- peças ----------------

        FrameworkElement Choice(string label, (string text, double v)[] items, double current, Action<double> pick)
        {
            var g = new Grid { MinHeight = 36 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = label, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            // botões de largura igual, e o grupo com a mesma largura em todas as linhas (bordas alinhadas)
            var sp = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = items.Length, Width = 216, VerticalAlignment = VerticalAlignment.Center };
            int best = 0;
            for (int i = 1; i < items.Length; i++) if (Math.Abs(items[i].v - current) < Math.Abs(items[best].v - current)) best = i;
            for (int i = 0; i < items.Length; i++)
            {
                var (text, v) = items[i];
                var b = new Button { Content = new TextBlock { Text = text, FontSize = 12 }, Cursor = Cursors.Hand, Margin = new Thickness(i == 0 ? 0 : 2, 0, i == items.Length - 1 ? 0 : 2, 0), Padding = new Thickness(4, 3, 4, 4), MinHeight = 26, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
                b.SetResourceReference(StyleProperty, i == best ? "AccentPill" : "Pill");
                b.Click += (_, __) => { pick(v); FillAjustes(); };
                sp.Children.Add(b);
            }
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            return g;
        }

        static FrameworkElement Stepper(string label, Func<int> get, Action<int> set, int min, int max, int step)
        {
            var g = new Grid { MinHeight = 36 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = label, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var val = new TextBlock { FontSize = 13, MinWidth = 60, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            void Show() => val.Text = get() + " px";
            sp.Children.Add(IconBtn("\uE738", "Menos", () => { set(Math.Max(min, get() - step)); Show(); }));
            sp.Children.Add(val);
            sp.Children.Add(IconBtn("\uE710", "Mais", () => { set(Math.Min(max, get() + step)); Show(); }));
            Show();
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            return g;
        }

        static FrameworkElement SwitchRow(string text, bool on, Action<bool> set)
        {
            var line = new Grid { MinHeight = 34 };
            line.ColumnDefinitions.Add(new ColumnDefinition()); line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var sw = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            sw.SetResourceReference(StyleProperty, "Switch");
            sw.Checked += (_, __) => set(true);
            sw.Unchecked += (_, __) => set(false);
            Grid.SetColumn(sw, 1); line.Children.Add(sw);
            return line;
        }

        static FrameworkElement Options(string current, Action<string> pick, params (string id, string text, FrameworkElement icon)[] list)
        {
            var sp = new StackPanel { Margin = new Thickness(-8, 0, -8, 0) };
            string group = Guid.NewGuid().ToString("N");
            for (int i = 0; i < list.Length; i++)
            {
                var (id, text, icon) = list[i];
                var rb = new RadioButton { GroupName = group, IsChecked = current == id, Margin = new Thickness(0, 0, 0, i == list.Length - 1 ? 0 : 2) };
                rb.SetResourceReference(StyleProperty, "OptionRow");
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var holder = new Grid { Width = 20, Height = 20, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                holder.Children.Add(icon);
                row.Children.Add(holder);
                row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
                rb.Content = row;
                rb.Checked += (_, __) => pick(id);
                sp.Children.Add(rb);
            }
            return sp;
        }

        static Button Pill(string text, string glyph, Action click)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) });
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = sp, Cursor = Cursors.Hand };
            b.SetResourceReference(StyleProperty, "Pill");
            b.Click += (_, __) => click();
            return b;
        }

        static Button PillV(string text, FrameworkElement icon, Action click)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            icon.Margin = new Thickness(0, 1, 8, 0);
            sp.Children.Add(icon);
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = sp, Cursor = Cursors.Hand };
            b.SetResourceReference(StyleProperty, "Pill");
            b.Click += (_, __) => click();
            return b;
        }

        /// <summary>Ícone desenhado (não depende de fonte): traço ou preenchimento, na cor dada (ou na do texto).</summary>
        static FrameworkElement Vetor(string data, string color, bool stroke, double size = 16)
        {
            var path = new System.Windows.Shapes.Path { Data = Geometry.Parse(data), Stretch = Stretch.Uniform, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            Brush br = color != null ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)) : null;
            if (stroke)
            {
                path.StrokeThickness = 1.5; path.StrokeStartLineCap = PenLineCap.Round; path.StrokeEndLineCap = PenLineCap.Round; path.StrokeLineJoin = PenLineJoin.Round;
                if (br != null) path.Stroke = br;
                else path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Control), 1) });
            }
            else path.Fill = br;
            return path;
        }

        // floco de seis pontas, gota, e "queda até a linha" (flocos descendo até a beira)
        const string IconeFloco = "M10,1.5 V18.5 M2.6,5.75 L17.4,14.25 M2.6,14.25 L17.4,5.75 M8,3 L10,5 L12,3 M8,17 L10,15 L12,17 M3.3,8.4 L5.9,7.8 L5.1,5.2 M16.7,11.6 L14.1,12.2 L14.9,14.8 M3.3,11.6 L5.9,12.2 L5.1,14.8 M16.7,8.4 L14.1,7.8 L14.9,5.2";
        const string IconeGota = "M10,1.8 C10,1.8 4.2,8.6 4.2,12.6 A5.8,5.8 0 0 0 15.8,12.6 C15.8,8.6 10,1.8 10,1.8 Z";
        const string IconeQueda = "M10,2.5 V12.5 M6.5,9 L10,12.5 L13.5,9 M3,17 H17 M4,3.5 V4.5 M16,5.5 V6.5";

        static Button IconBtn(string glyph, string tip, Action click)
        {
            var b = new Button { Width = 28, Height = 28, ToolTip = tip, Content = Glyph(glyph, 11, null), Cursor = Cursors.Hand };
            b.SetResourceReference(StyleProperty, "IconButton");
            b.Click += (_, __) => click();
            return b;
        }

        static Border Card(UIElement child)
        {
            var b = new Border { Child = child };
            b.SetResourceReference(StyleProperty, "Card");
            return b;
        }

        static TextBlock Section(string text)
        {
            var t = new TextBlock { Text = text, Margin = new Thickness(6, 8, 0, 6) };
            t.SetResourceReference(StyleProperty, "Section");
            return t;
        }

        static TextBlock Glyph(string g, double size, string color)
        {
            var t = new TextBlock { Text = g, FontFamily = IconFont, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            if (color != null) t.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            return t;
        }

        /// <summary>O ícone da extensão (a nuvem com a neve), igual ao do Utilo.</summary>
        static FrameworkElement AppIcon()
        {
            var c = (Color)ColorConverter.ConvertFromString("#60A5FA");
            Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
            var g = new LinearGradientBrush(Mix(c, Colors.White, 0.32), c, 90); g.Freeze();
            var canvas = new Canvas { Width = 20, Height = 20 };
            canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(IconeNuvem), Fill = g });
            foreach (var d in IconePixels) canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(d), Fill = Brushes.White });
            return new Viewbox { Width = 18, Height = 18, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
        }

        public const string IconeNuvem = "M6,12 A3.5,3.5 0 0 1 5.6,5.1 A4.6,4.6 0 0 1 14.4,4.4 A3.8,3.8 0 0 1 14.5,12 Z";
        public static readonly string[] IconePixels = { "M5,14.5 H6.6 V16.1 H5 Z", "M9.2,15.6 H10.8 V17.2 H9.2 Z", "M13.4,14.3 H15 V15.9 H13.4 Z" };
    }
}
