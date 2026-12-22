using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Utilo.Addons.Animacoes
{
    /// <summary>
    /// Opções das animações. Na lista, um card por gatilho: a prévia em miniatura da animação escolhida, o nome do
    /// gatilho, a animação escolhida embaixo e o liga/desliga. Clicar no card abre (deslizando da direita) a tela do
    /// gatilho, com o liga/desliga, o "Testar" e a lista de animações. As miniaturas só rodam com a lista na tela.
    /// </summary>
    sealed class AnimView : UserControl
    {
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly Duration Deslize = new(TimeSpan.FromMilliseconds(260));

        /// <summary>Uma animação de um gatilho.</summary>
        sealed record Preset(string Id, string Nome, Func<FrameworkElement> Icone);

        /// <summary>Um gatilho (lixeira, captura, minimizar...). Para um gatilho novo basta uma entrada em Gatilhos().</summary>
        sealed class Gatilho
        {
            public string Id, Nome, Ligar;
            public Func<bool> Ligado;
            public Action<bool> Definir;
            public Func<string> Atual;
            public Action<string> Escolher;
            public Preset[] Presets;
            public Action Testar;
            /// <summary>O que vem depois da lista de animações (quando animar, duração).</summary>
            public Action<StackPanel> Mais;
        }

        Gatilho[] Gatilhos()
        {
            var c = Settings.Current;
            return new[]
            {
                new Gatilho
                {
                    Id = "minimizar", Nome = "Minimizar e restaurar", Ligar = "Animar ao minimizar e restaurar",
                    Ligado = () => c.MinRestore, Definir = on => { c.MinRestore = on; Settings.Touch(); MinWatch.Current?.Refresh(); },
                    Atual = () => c.MinPreset, Escolher = id => { c.MinPreset = id; Settings.Touch(); if (_duracao != null) Refazer(_duracao, DuracaoMinimizar); },
                    Presets = new[] { new Preset(Minimizar.Papel, "Papel amassado", PaperIcon), new Preset(Minimizar.Tecido, "Pinça de tecido", PinchIcon), new Preset(Minimizar.Genio, "Gênio", GenieIcon), new Preset(Minimizar.Beelzebub, "Beelzebub", StarIcon) },
                    Testar = Previa.Tocar, Mais = MaisMinimizar,
                },
                new Gatilho
                {
                    Id = "lixeira", Nome = "Mover para a lixeira", Ligar = "Animar ao mover para a lixeira",
                    Ligado = () => c.Trash, Definir = on => { c.Trash = on; Settings.Touch(); },
                    Atual = () => c.TrashPreset, Escolher = id => { c.TrashPreset = id; Settings.Touch(); },
                    Presets = new[] { new Preset("gravidade", "Lixeira com gravidade", () => Glyph("\uE74D", 15, "#4CC2FF")), new Preset("buraconegro", "Buraco negro", HoleIcon) },
                    Testar = TestTrash, Mais = MaisLixeira,
                },
                new Gatilho
                {
                    Id = "captura", Nome = "Captura de tela", Ligar = "Animar ao capturar a tela",
                    Ligado = () => c.Shot, Definir = on => { c.Shot = on; Settings.Touch(); },
                    Atual = () => c.ShotPreset, Escolher = id => { c.ShotPreset = id; Settings.Touch(); },
                    Presets = new[] { new Preset("iniciar", "Voar até o Iniciar", StartIcon), new Preset("flash", "Flash e encolher", () => Glyph("\uE722", 15, "#FCD34D")) },
                    Testar = TestShot,
                },
            };
        }

        readonly PanelWindow _panel;
        readonly StackPanel _page = new() { Margin = new Thickness(12, 0, 12, 24) };
        readonly StackPanel _sub = new() { Margin = new Thickness(12, 0, 12, 24) };
        readonly ScrollViewer _scroll, _subScroll;
        readonly Grid _host = new() { ClipToBounds = true };
        readonly Button _back;
        readonly FrameworkElement _headIcon;
        readonly TextBlock _title = new() { Margin = new Thickness(12, 0, 8, 1) };
        readonly List<Mini> _minis = new();
        readonly DispatcherTimer _relogio = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        readonly System.Diagnostics.Stopwatch _tempo = System.Diagnostics.Stopwatch.StartNew();
        Gatilho _aberto;
        StackPanel _duracao; // as durações na tela de minimizar (mudam com a animação escolhida)
        Action _backAct;

        public AnimView(PanelWindow panel)
        {
            _panel = panel;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Animacoes;component/Theme.xaml") });
            Resources["Slider"] = Deslizante.Estilo();
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());

            var head = new Grid { Margin = new Thickness(18, 14, 14, 10), MinHeight = 28 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            _headIcon = AppIcon();
            head.Children.Add(_headIcon);
            _back = new Button { Width = 28, Height = 28, Margin = new Thickness(-6, -4, -4, -4), ToolTip = "Voltar", Visibility = Visibility.Collapsed, Content = Glyph("\uE72B", 12, null) };
            _back.SetResourceReference(StyleProperty, "IconButton");
            _back.Click += (_, __) => GoBack();
            head.Children.Add(_back);
            _title.SetResourceReference(StyleProperty, "PageTitle");
            Grid.SetColumn(_title, 1);
            head.Children.Add(_title);
            root.Children.Add(head);

            _scroll = Rolagem(_page);
            _subScroll = Rolagem(_sub);
            _subScroll.Visibility = Visibility.Collapsed;
            _host.Children.Add(_scroll);
            _host.Children.Add(_subScroll);
            Grid.SetRow(_host, 1);
            root.Children.Add(_host);
            Content = root;
            Cabecalho();

            _relogio.Tick += (_, __) => { double s = _tempo.Elapsed.TotalSeconds; foreach (var m in _minis) m.Quadro(s); };
            IsVisibleChanged += (_, __) => Previas();
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; GoBack(); } };
        }

        static ScrollViewer Rolagem(UIElement conteudo)
        {
            var sv = new ScrollViewer { Content = conteudo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, RenderTransform = new TranslateTransform() };
            sv.SetResourceReference(StyleProperty, "OverlayScroll");
            return sv;
        }

        public void Prepare(Action back)
        {
            _backAct = back;
            _aberto = null;
            Posicionar();
            Fill();
            _scroll.ScrollToTop();
        }

        void GoBack()
        {
            if (_aberto != null) { Ir(null); return; }
            if (_backAct == null) { _panel.HidePanel(); return; }
            _backAct();
            _panel.HideNow();
        }

        void Cabecalho()
        {
            _title.Text = _aberto?.Nome ?? "Animações";
            bool voltar = _aberto != null || _backAct != null;
            _back.Visibility = voltar ? Visibility.Visible : Visibility.Collapsed;
            _headIcon.Visibility = voltar ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>As miniaturas só andam com a lista na tela (painel aberto e fora da tela de um gatilho).</summary>
        void Previas()
        {
            bool on = IsVisible && _aberto == null && _scroll.Visibility == Visibility.Visible;
            if (on && !_relogio.IsEnabled) _relogio.Start();
            else if (!on && _relogio.IsEnabled) _relogio.Stop();
        }

        /// <summary>Abre a tela de um gatilho (entra pela direita) ou volta para a lista (null: entra pela esquerda).</summary>
        void Ir(Gatilho g)
        {
            bool avancar = g != null;
            if (avancar) { MontarSub(g); _subScroll.ScrollToTop(); }
            else Fill(); // o card mostra o que mudou lá dentro (liga/desliga e animação)
            _aberto = g;
            Cabecalho();
            Previas();
            var entra = avancar ? _subScroll : _scroll;
            var sai = avancar ? _scroll : _subScroll;
            if (!IsVisible || _host.ActualWidth <= 0) { Posicionar(); return; }
            double w = _host.ActualWidth, dir = avancar ? 1 : -1;
            entra.Visibility = Visibility.Visible;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ((TranslateTransform)entra.RenderTransform).BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dir * w, 0, Deslize) { EasingFunction = ease });
            entra.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Deslize) { EasingFunction = ease });
            var fora = new DoubleAnimation(0, -dir * w, Deslize) { EasingFunction = ease };
            fora.Completed += (_, __) => { if (_aberto == g) Posicionar(); };
            ((TranslateTransform)sai.RenderTransform).BeginAnimation(TranslateTransform.XProperty, fora);
            sai.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, Deslize) { EasingFunction = ease });
        }

        void Posicionar()
        {
            Cabecalho();
            foreach (var v in new[] { _scroll, _subScroll })
            {
                bool on = v == (_aberto != null ? _subScroll : _scroll);
                ((TranslateTransform)v.RenderTransform).BeginAnimation(TranslateTransform.XProperty, null);
                ((TranslateTransform)v.RenderTransform).X = 0;
                v.BeginAnimation(OpacityProperty, null);
                v.Opacity = 1;
                v.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            }
            Previas();
        }

        /// <summary>A lista: um card por gatilho e, no fim, a opção geral.</summary>
        void Fill()
        {
            var c = Settings.Current;
            _page.Children.Clear();
            _minis.Clear();
            foreach (var g in Gatilhos()) _page.Children.Add(CardGatilho(g));
            var geral = Card(SwitchRow("Também sobre jogos e tela cheia", c.Fullscreen, on => { c.Fullscreen = on; Settings.Touch(); }));
            geral.Margin = new Thickness(0, 6, 0, 6);
            _page.Children.Add(geral);
            if (_relogio.IsEnabled) foreach (var m in _minis) m.Quadro(_tempo.Elapsed.TotalSeconds);
        }

        FrameworkElement CardGatilho(Gatilho g)
        {
            var preset = g.Presets.FirstOrDefault(p => p.Id == g.Atual()) ?? g.Presets[0];
            var normal = new SolidColorBrush(Tokens.Cartao);
            var hover = new SolidColorBrush(Tokens.CartaoHover);
            var card = new Border
            {
                CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                Background = normal.Clone(), BorderBrush = new SolidColorBrush(Tokens.CartaoBorda),
                Padding = new Thickness(10, 10, 14, 10), Margin = Tokens.CartaoMargem,
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var mini = new Mini(preset.Id);
            _minis.Add(mini);
            grid.Children.Add(mini);

            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 10, 0) };
            txt.Children.Add(new TextBlock { Text = g.Nome, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var linha = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            var ic = new Viewbox { Width = 14, Height = 14, Child = preset.Icone(), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            linha.Children.Add(ic);
            linha.Children.Add(new TextBlock { Text = preset.Nome, FontSize = 12, Foreground = Hex("#B0B0B0"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            txt.Children.Add(linha);
            Grid.SetColumn(txt, 1); grid.Children.Add(txt);

            var sw = new CheckBox { IsChecked = g.Ligado(), VerticalAlignment = VerticalAlignment.Center };
            sw.SetResourceReference(StyleProperty, "Switch");
            sw.Checked += (_, __) => g.Definir(true);
            sw.Unchecked += (_, __) => g.Definir(false);
            Grid.SetColumn(sw, 2); grid.Children.Add(sw);
            card.Child = grid;

            card.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(card, hover);
            card.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(card, normal);
            // o clique no liga/desliga fica só nele (não abre a tela do gatilho)
            card.MouseLeftButtonUp += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject d && Dentro(d, sw)) return;
                e.Handled = true;
                Ir(g);
            };
            return card;
        }

        /// <summary>A tela de um gatilho: liga/desliga, testar e as animações.</summary>
        void MontarSub(Gatilho g)
        {
            _sub.Children.Clear();
            var topo = new StackPanel();
            topo.Children.Add(SwitchRow(g.Ligar, g.Ligado(), on => g.Definir(on)));
            topo.Children.Add(TestButton(() => g.Testar()));
            _sub.Children.Add(Card(topo));

            _sub.Children.Add(Section("Animação"));
            var lista = Options("preset-" + g.Id, g.Atual(), id => g.Escolher(id), g.Presets.Select(p => (p.Id, p.Nome, p.Icone())).ToArray());
            lista.Margin = new Thickness(-8, 0, -8, 0);
            _sub.Children.Add(Card(lista));
            g.Mais?.Invoke(_sub);
        }

        /// <summary>Lixeira e buraco negro: uma duração só, do começo ao fim da animação.</summary>
        void MaisLixeira(StackPanel sub)
        {
            var c = Settings.Current;
            sub.Children.Add(Section("Duração"));
            sub.Children.Add(Card(Deslizante.Linha("Duração total", Config.TrashMin, Config.TrashMax, 0.5, c.TrashDur, v => { c.TrashDur = v; Settings.Touch(); })));
        }

        /// <summary>Minimizar e restaurar: em que sentido animar e quanto dura (vale para todas as animações do gatilho).</summary>
        void MaisMinimizar(StackPanel sub)
        {
            var c = Settings.Current;
            var duracao = _duracao = new StackPanel();
            sub.Children.Add(Section("Quando animar"));
            var modos = Options("modo", c.MinModo, id =>
            {
                c.MinModo = id;
                Settings.Touch();
                MinWatch.Current?.Refresh();
                Refazer(duracao, DuracaoMinimizar);
            },
                ("abrir", "Abrir (Fade In)", Glyph("\uE74A", 14, "#4CC2FF")),
                ("fechar", "Fechar (Fade Out)", Glyph("\uE74B", 14, "#4CC2FF")),
                ("ambos", "Abrir e fechar (Fade In Out)", Glyph("\uE8CB", 14, "#4CC2FF")));
            modos.Margin = new Thickness(-8, 0, -8, 0);
            sub.Children.Add(Card(modos));

            sub.Children.Add(Section("Duração"));
            DuracaoMinimizar(duracao);
            sub.Children.Add(Card(duracao));
        }

        /// <summary>Nos dois sentidos dá para usar a mesma duração ou uma para cada; num sentido só, aparece só a dele.</summary>
        void DuracaoMinimizar(StackPanel sp)
        {
            var c = Settings.Current;
            sp.Children.Clear();
            void Linha(string texto, double valor, Action<double> set) =>
                sp.Children.Add(Deslizante.Linha(texto, Config.MinMin, Config.MinMax, 0.1, valor, v => { set(v); Settings.Touch(); }, sp.Children.Count == 0 ? 0 : 8));
            void Abrir(double v) { c.DurAbrir = v; if (c.MinIgual) c.DurFechar = v; }
            void Fechar(double v) { c.DurFechar = v; if (c.MinIgual) c.DurAbrir = v; }

            if (c.AnimaAbrir && c.AnimaFechar)
            {
                sp.Children.Add(SwitchRow("Mesma duração para abrir e fechar", c.MinIgual, on =>
                {
                    c.MinIgual = on;
                    if (on) { c.MinFechar = c.MinAbrir; c.BeelFechar = c.BeelAbrir; }
                    Settings.Touch();
                    Refazer(sp, DuracaoMinimizar);
                }));
                if (c.MinIgual) { Linha("Duração", c.DurAbrir, Abrir); return; }
            }
            if (c.AnimaAbrir) Linha("Duração ao abrir", c.DurAbrir, Abrir);
            if (c.AnimaFechar) Linha("Duração ao fechar", c.DurFechar, Fechar);
        }

        /// <summary>Refaz um pedaço da página depois do clique (nunca arranca da tela o controle que está avisando).</summary>
        void Refazer(StackPanel sp, Action<StackPanel> montar) => Dispatcher.BeginInvoke(new Action(() =>
        {
            montar(sp);
            sp.BeginAnimation(OpacityProperty, new DoubleAnimation(0.3, 1, new Duration(TimeSpan.FromMilliseconds(Tokens.Hover))));
        }), DispatcherPriority.Background);

        static bool Dentro(DependencyObject d, DependencyObject alvo)
        {
            for (; d != null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d == alvo) return true;
            return false;
        }

        static void TestTrash()
        {
            var at = Native.Cursor();
            BitmapSource icon = null;
            try { icon = ShellImage.Get(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), 96); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Efeitos.Trash(at, icon != null ? new List<BitmapSource> { icon } : null, 1, Settings.Current.TrashPreset, test: true);
        }

        static void TestShot()
        {
            var at = Native.Cursor();
            try
            {
                // uma captura de verdade do monitor onde o mouse está
                var m = Native.MonitorAt(at).Full;
                using var bmp = new System.Drawing.Bitmap(m.W, m.H, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(m.L, m.T, 0, 0, new System.Drawing.Size(m.W, m.H));
                Efeitos.Screenshot(at, ShotWatch.Shrink(bmp, 720), Settings.Current.ShotPreset, test: true);
            }
            catch (Exception ex) { Shell.Log("testar captura: " + ex.Message); }
        }

        FrameworkElement SwitchRow(string text, bool on, Action<bool> set)
        {
            var line = new Grid { MinHeight = 32 };
            line.ColumnDefinitions.Add(new ColumnDefinition()); line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var sw = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            sw.SetResourceReference(StyleProperty, "Switch");
            sw.Checked += (_, __) => set(true);
            sw.Unchecked += (_, __) => set(false);
            Grid.SetColumn(sw, 1); line.Children.Add(sw);
            return line;
        }

        FrameworkElement Options(string group, string current, Action<string> pick, params (string id, string text, FrameworkElement icon)[] list)
        {
            var sp = new StackPanel { Margin = new Thickness(-8, 10, -8, 0) };
            string gname = group + Guid.NewGuid().ToString("N");
            for (int i = 0; i < list.Length; i++)
            {
                var (id, text, icon) = list[i];
                var rb = new RadioButton { GroupName = gname, IsChecked = current == id, Margin = new Thickness(0, 0, 0, i == list.Length - 1 ? 0 : 2) };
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

        static FrameworkElement TestButton(Action run)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = "\uE768", FontFamily = IconFont, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) });
            sp.Children.Add(new TextBlock { Text = "Testar", VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = sp, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 2) };
            b.SetResourceReference(StyleProperty, "Pill");
            b.Click += (_, __) => run();
            return b;
        }

        /// <summary>O mesmo ícone da extensão no Utilo (as duas estrelas do catálogo, na cor dela).</summary>
        static FrameworkElement AppIcon()
        {
            var c = (Color)ColorConverter.ConvertFromString("#A78BFA");
            Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
            var g = new LinearGradientBrush(Mix(c, Colors.White, 0.32), c, 90); g.Freeze();
            var d = new SolidColorBrush(Mix(c, Colors.Black, 0.22)); d.Freeze();
            var canvas = new Canvas { Width = 20, Height = 20 };
            canvas.Children.Add(new Path { Data = Geometry.Parse("M9.5,2 Q10.5,7.8 16.2,9 Q10.5,10.2 9.5,16 Q8.5,10.2 2.8,9 Q8.5,7.8 9.5,2 Z"), Fill = g });
            canvas.Children.Add(new Path { Data = Geometry.Parse("M15.6,12.6 Q16,14.8 18.2,15.3 Q16,15.8 15.6,18 Q15.2,15.8 13,15.3 Q15.2,14.8 15.6,12.6 Z"), Fill = d });
            return new Viewbox { Width = 18, Height = 18, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
        }

        static FrameworkElement HoleIcon()
        {
            var g = new Grid { Width = 20, Height = 20 };
            g.Children.Add(new Ellipse { Width = 18, Height = 18, Fill = Hex("#08080A"), Stroke = Hex("#D6DAE0"), StrokeThickness = 1.6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            g.Children.Add(new Path { Data = Geometry.Parse("M6.2,12.5 A4.6,4.6 0 0 1 8.5,6.4"), Stroke = Hex("#80848C"), StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            return g;
        }

        static FrameworkElement PaperIcon()
        {
            var g = new Grid { Width = 20, Height = 20 };
            g.Children.Add(new Path { Data = Geometry.Parse("M10,2.2 L14.6,3.6 L17.6,7.4 L17.2,12.6 L14.2,16.6 L9.4,17.8 L5,15.8 L2.6,11.4 L3.4,6.4 L6.6,3.2 Z"), Fill = Hex("#F1F5F9"), Stroke = Hex("#94A3B8"), StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round });
            g.Children.Add(new Path { Data = Geometry.Parse("M6.6,3.2 L9,9 L14.6,3.6 M9,9 L2.6,11.4 M9,9 L9.4,17.8 M9,9 L17.2,12.6"), Stroke = Hex("#94A3B8"), StrokeThickness = 0.9, StrokeLineJoin = PenLineJoin.Round });
            return g;
        }

        static FrameworkElement PinchIcon()
        {
            var g = new Grid { Width = 20, Height = 20 };
            g.Children.Add(new Path { Data = Geometry.Parse("M2.5,3.5 Q10,8 17.5,3.5 Q12,10 17.5,16.5 Q10,12 2.5,16.5 Q8,10 2.5,3.5 Z"), Fill = Hex("#5EEAD4"), Opacity = 0.9 });
            g.Children.Add(new Ellipse { Width = 3.4, Height = 3.4, Fill = Hex("#0F766E"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            return g;
        }

        static FrameworkElement GenieIcon()
        {
            var g = new Grid { Width = 20, Height = 20 };
            g.Children.Add(new Path { Data = Geometry.Parse("M2.5,2.5 H17.5 V6.5 C17.5,11 12.2,12 11.4,17.5 H8.6 C7.8,12 2.5,11 2.5,6.5 Z"), Fill = Hex("#A78BFA") });
            g.Children.Add(new Rectangle { Width = 8, Height = 1.6, RadiusX = 0.8, RadiusY = 0.8, Fill = Hex("#A78BFA"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 0.6) });
            return g;
        }

        static FrameworkElement StarIcon()
        {
            var g = new Grid { Width = 20, Height = 20 };
            g.Children.Add(new Ellipse { Width = 18, Height = 18, Fill = Hex("#6D28D9"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            g.Children.Add(new Path { Data = Geometry.Parse("M10,2.6 Q10.6,9.4 17.4,10 Q10.6,10.6 10,17.4 Q9.4,10.6 2.6,10 Q9.4,9.4 10,2.6 Z"), Fill = Hex("#FFE4F5") });
            return g;
        }

        static FrameworkElement StartIcon()
        {
            var g = new Canvas { Width = 20, Height = 20 };
            foreach (var (x, y) in new[] { (2.5, 2.5), (10.5, 2.5), (2.5, 10.5), (10.5, 10.5) })
            {
                var r = new Rectangle { Width = 7, Height = 7, RadiusX = 1, RadiusY = 1, Fill = Hex("#4CC2FF") };
                Canvas.SetLeft(r, x); Canvas.SetTop(r, y);
                g.Children.Add(r);
            }
            return g;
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
            if (color != null) t.Foreground = Hex(color);
            return t;
        }

        static SolidColorBrush Hex(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }
    }
}
