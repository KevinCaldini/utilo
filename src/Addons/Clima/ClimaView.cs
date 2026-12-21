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
        string _pagina = "geral";   // a página de ajustes aberta: o id de um efeito, ou "geral" (engrenagem)

        public ClimaView(PanelWindow panel)
        {
            _panel = panel;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Clima;component/Theme.xaml") });
            if (panel == null)
            {
                // dentro do Utilo: tudo numa página só (lista, ajustes do efeito escolhido e os gerais)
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
                    if (_sub) { Voltar(); return; }
                    if (_back == null) _panel.HidePanel(); else { _back(); _panel.HideNow(); }
                };
                head.Children.Add(_backBtn);
                _title = new TextBlock { Text = "Clima na Tela", Margin = new Thickness(12, 0, 8, 1), TextTrimming = TextTrimming.CharacterEllipsis };
                _title.SetResourceReference(StyleProperty, "PageTitle");
                Grid.SetColumn(_title, 1); head.Children.Add(_title);
                // canto direito: recomeçar o efeito e as configurações gerais (que entram deslizando aqui mesmo)
                var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -4, -4, -4) };
                acts.Children.Add(IconBtn("\uE72C", "Resetar efeito", Clima.Reiniciar));
                _gear = IconBtn("\uE713", "Configurações", () => Abrir("geral"));
                acts.Children.Add(_gear);
                Grid.SetColumn(acts, 2); head.Children.Add(acts);
                root.Children.Add(head);

                _paginas = new Grid { ClipToBounds = true };
                SmoothWheel.SetNoCache(_lista, true); // as miniaturas se animam: sem imagem em cache da lista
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
            _title.Text = !_sub ? "Clima na Tela" : _pagina == "geral" ? "Configurações" : "Ajustes de " + Nome(_pagina);
        }

        static string Nome(string id) => Efeitos.Registro.TryGetValue(id ?? "", out var e) ? e.Nome : id;

        /// <summary>
        /// Abre uma página de ajustes (de um efeito, mesmo que não seja o escolhido, ou a geral) deslizando no
        /// padrão da Arca: a lista sai pela esquerda e os ajustes entram pela direita. As miniaturas param.
        /// </summary>
        void Abrir(string pagina)
        {
            if (_paginas == null || _sub) return;
            _pagina = pagina;
            _sub = true;
            Cabecalho();
            FillAjustes();
            _scrollAjustes.ScrollToTop();
            double w = Math.Max(1, _paginas.ActualWidth);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _scrollLista.Visibility = _scrollAjustes.Visibility = Visibility.Visible;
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

        /// <summary>De volta para a lista: o inverso (os ajustes saem pela direita, a lista volta pela esquerda).</summary>
        void Voltar()
        {
            if (_paginas == null || !_sub) return;
            _sub = false;
            Cabecalho();
            double w = Math.Max(1, _paginas.ActualWidth);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _scrollLista.Visibility = _scrollAjustes.Visibility = Visibility.Visible;
            foreach (var m in _minis) m.Ativa = true;
            var sai = new DoubleAnimation(0, w, Desliza) { EasingFunction = ease };
            sai.Completed += (_, __) => { if (!_sub) _scrollAjustes.Visibility = Visibility.Collapsed; };
            _tAjustes.BeginAnimation(TranslateTransform.XProperty, sai);
            _tLista.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-w, 0, Desliza) { EasingFunction = ease });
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
                // nunca deixa o painel em branco: mostra o aviso no lugar e grava o erro no registro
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
                var linha = new Grid { Margin = new Thickness(0, 0, 0, 2) };
                linha.ColumnDefinitions.Add(new ColumnDefinition());
                linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                // a linha escolhe o efeito; a seta ao lado abre os ajustes dele (mesmo sem escolher)
                var rb = new RadioButton { GroupName = group, IsChecked = c.Efeito == id };
                rb.SetResourceReference(StyleProperty, "OptionRow");
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var mini = new Miniatura(id) { Margin = new Thickness(-2, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Ativa = !_sub };
                _minis.Add(mini);
                row.Children.Add(mini);
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                txt.Children.Add(new TextBlock { Text = nome, FontSize = 13.5 });
                txt.Children.Add(new TextBlock { Text = sub, FontSize = 12, Margin = new Thickness(0, 1, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)), TextTrimming = TextTrimming.CharacterEllipsis });
                Grid.SetColumn(txt, 1); row.Children.Add(txt);
                rb.Content = row;
                rb.Checked += (_, __) => { c.Efeito = id; Save(true); };
                linha.Children.Add(rb);
                if (_panel != null)
                {
                    var seta = new Button { Width = 30, Height = 30, Margin = new Thickness(4, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Configurar efeito", Content = Glyph("\uE76C", 11, null), Cursor = Cursors.Hand };
                    seta.SetResourceReference(StyleProperty, "IconButton");
                    seta.Click += (_, __) => Abrir(id);
                    Grid.SetColumn(seta, 1); linha.Children.Add(seta);
                }
                sp.Children.Add(linha);
            }
            _lista.Children.Add(Card(sp));
        }

        // ---------------- ajustes ----------------

        bool _refazerPendente;

        /// <summary>
        /// Refaz a página de ajustes depois que o clique (ou o interruptor) terminou o próprio evento: o controle clicado
        /// não é arrancado da tela no meio do clique, com o mouse ainda preso nele.
        /// </summary>
        void RefazerAjustes()
        {
            if (_refazerPendente) return;
            _refazerPendente = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _refazerPendente = false;
                try { FillAjustes(); }
                catch (InvalidOperationException ex) { global::Utilo.Addons.Falha.Registrar(ex); }
                catch (ArgumentException ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            }), System.Windows.Threading.DispatcherPriority.Normal);
        }

        void FillAjustes()
        {
            _ajustes.Children.Clear();
            if (_panel == null)
            {
                // dentro do Utilo: os ajustes do efeito escolhido e os gerais, um embaixo do outro
                var c = Settings.Current;
                _ajustes.Children.Add(Section("Ajustes de " + Nome(c.Efeito)));
                AjustesDe(c.Efeito);
                Gerais();
                return;
            }
            if (_pagina == "geral") Gerais();
            else AjustesDe(_pagina);
        }

        /// <summary>Os ajustes de um efeito: movimento num cartão, o acúmulo na barra em outro, as cores no último.</summary>
        void AjustesDe(string id)
        {
            var c = Settings.Current;
            var mov = new StackPanel();
            var barra = new StackPanel();
            switch (id)
            {
                case "neve":
                    mov.Children.Add(Intensidade(() => c.NeveQtd, v => c.NeveQtd = v));
                    mov.Children.Add(Velocidade(c.NeveVelocidade, v => c.NeveVelocidade = v));
                    mov.Children.Add(Tamanho("Tamanho dos flocos", c.NeveTamanho, v => c.NeveTamanho = v));
                    mov.Children.Add(Detalhe());
                    barra.Children.Add(SwitchRow("Acumular monte de neve", c.NeveAcumular, on => { c.NeveAcumular = on; Save(false); RefazerAjustes(); }));
                    if (c.NeveAcumular)
                    {
                        barra.Children.Add(SwitchRow("Esvaziar ao encher", c.NeveEsvaziar, on => { c.NeveEsvaziar = on; Save(false); }));
                        barra.Children.Add(Altura("Altura do monte", c.NeveAltura, 20, 150, v => c.NeveAltura = v));
                        if (id == c.Efeito) barra.Children.Add(Testar());
                    }
                    break;
                case "chuva":
                    mov.Children.Add(Intensidade(() => c.ChuvaQtd, v => c.ChuvaQtd = v));
                    mov.Children.Add(Velocidade(c.ChuvaVelocidade, v => c.ChuvaVelocidade = v));
                    mov.Children.Add(Tamanho("Espessura das gotas", c.ChuvaEspessura, v => c.ChuvaEspessura = v));
                    mov.Children.Add(new Barra("Vento", -30, 30, 1, c.ChuvaVento, v => v == 0 ? "Sem vento" : (v < 0 ? "\u2190 " : "\u2192 ") + Math.Abs(v).ToString("0") + "\u00B0",
                        v => { c.ChuvaVento = (int)Math.Round(v); Settings.Touch(); }));
                    barra.Children.Add(SwitchRow("Acumular poça de água", c.ChuvaPoca, on => { c.ChuvaPoca = on; Save(false); RefazerAjustes(); }));
                    if (c.ChuvaPoca)
                    {
                        barra.Children.Add(SwitchRow("Esvaziar ao encher", c.ChuvaEsvaziar, on => { c.ChuvaEsvaziar = on; Save(false); }));
                        barra.Children.Add(Altura("Altura máxima da poça", c.ChuvaAltura, 10, 80, v => c.ChuvaAltura = v));
                        if (id == c.Efeito) barra.Children.Add(Testar());
                    }
                    break;
                case "folhas":
                    mov.Children.Add(Intensidade(() => c.FolhasQtd, v => c.FolhasQtd = v));
                    mov.Children.Add(Velocidade(c.FolhasVelocidade, v => c.FolhasVelocidade = v));
                    mov.Children.Add(Tamanho("Tamanho das folhas", c.FolhasTamanho, v => c.FolhasTamanho = v));
                    barra.Children.Add(SwitchRow("Acumular folhas", c.FolhasAcumular, on => { c.FolhasAcumular = on; Save(false); RefazerAjustes(); }));
                    if (c.FolhasAcumular)
                    {
                        barra.Children.Add(SwitchRow("Esvaziar ao encher", c.FolhasEsvaziar, on => { c.FolhasEsvaziar = on; Save(false); }));
                        barra.Children.Add(Altura("Altura do monte", c.FolhasAltura, 10, 80, v => c.FolhasAltura = v));
                        if (id == c.Efeito) barra.Children.Add(Testar());
                    }
                    break;
                default:
                    mov.Children.Add(Intensidade(() => c.VagalumesQtd, v => c.VagalumesQtd = v));
                    mov.Children.Add(Velocidade(c.VagalumesVelocidade, v => c.VagalumesVelocidade = v));
                    mov.Children.Add(Tamanho("Tamanho dos vaga-lumes", c.VagalumesTamanho, v => c.VagalumesTamanho = v));
                    break;
            }
            if (_panel != null) _ajustes.Children.Add(Section("Quantidade e movimento"));
            _ajustes.Children.Add(Card(mov));
            if (barra.Children.Count > 0)
            {
                _ajustes.Children.Add(Section("Na barra de tarefas"));
                _ajustes.Children.Add(Card(barra));
            }
            if (id == "folhas")
            {
                _ajustes.Children.Add(Section("Cores das folhas"));
                _ajustes.Children.Add(Card(Options(c.FolhasPaleta, v => { c.FolhasPaleta = v; Save(true); },
                    ("outono", "Outono", Amostras(FolhasImg.Amostra("outono"))),
                    ("verde", "Verde", Amostras(FolhasImg.Amostra("verde"))),
                    ("secas", "Folhas secas", Amostras(FolhasImg.Amostra("secas"))))));
            }
            else if (id == "vagalumes")
            {
                _ajustes.Children.Add(Section("Cor da luz"));
                _ajustes.Children.Add(Card(Options(c.VagalumesCor, v => { c.VagalumesCor = v; Save(true); },
                    ("verde", "Verde", Luz("verde")),
                    ("dourado", "Dourado", Luz("dourado")),
                    ("windows", "Cor do Windows", Luz("windows")),
                    ("gelo", "Azul gelo", Luz("gelo")))));
            }
        }

        /// <summary>Configurações gerais (engrenagem): onde aparece e o modo desempenho.</summary>
        void Gerais()
        {
            var c = Settings.Current;
            _ajustes.Children.Add(Section("Onde aparece"));
            _ajustes.Children.Add(Card(Options(c.Visibilidade, id => { c.Visibilidade = id; Save(true); RefazerAjustes(); },
                ("todas", "Todas as telas (incluindo tela cheia / F11)", Glyph("\uE740", 15, "#A78BFA")),
                ("maximizadas", "Apenas janelas maximizadas e Área de Trabalho", Glyph("\uE922", 15, "#5EEAD4")),
                ("desktop", "Apenas a Área de Trabalho do Windows", Glyph("\uE7F4", 15, "#FCD34D")))));

            // modo desempenho: não combina com "todas as telas" (que mostra o efeito justamente na tela cheia)
            _ajustes.Children.Add(Section("Desempenho"));
            var perf = new StackPanel();
            bool todas = c.Visibilidade == "todas";
            var r1 = SwitchRow("Modo desempenho: pausar com tela cheia e jogos", c.Desempenho && !todas, on => { c.Desempenho = on; Save(false); Clima.Aplicar(); RefazerAjustes(); });
            r1.IsEnabled = !todas; if (todas) r1.Opacity = 0.45;
            perf.Children.Add(r1);
            if (c.Desempenho && !todas)
                perf.Children.Add(SwitchRow("Pausar também com janela maximizada", c.DesempenhoMaximizadas, on => { c.DesempenhoMaximizadas = on; Save(false); Clima.Aplicar(); }));
            if (todas) perf.Children.Add(Aviso("Para ligar o modo desempenho, troque \u201cTodas as telas\u201d em Onde aparece por outra opção.", true));
            _ajustes.Children.Add(Card(perf));

            // modo leve: menos quadros e partículas em GPUs integradas, por software ou na bateria
            _ajustes.Children.Add(Section("Modo leve (GPUs integradas / bateria)"));
            _ajustes.Children.Add(Card(Options(c.ModoLeve, id => { c.ModoLeve = id; Save(false); Motor.Perfil.Conferir(); },
                ("auto", "Automático", Glyph("\uE945", 15, "#5EEAD4")),
                ("ligado", "Ligado", Glyph("\uEBAA", 15, "#FCD34D")),
                ("desligado", "Desligado", Glyph("\uE7E8", 15, "#A78BFA")))));
        }

        static TextBlock Aviso(string texto, bool forte) => new()
        {
            Text = texto, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6),
            Foreground = new SolidColorBrush(forte ? Color.FromRgb(0xFC, 0xD3, 0x4D) : Color.FromRgb(0xC8, 0xB8, 0x8A)),
        };

        FrameworkElement Testar()
        {
            var b = PillV("Testar queda", Vetor(IconeQueda, null, true, 13), Clima.Resetar);
            b.Margin = new Thickness(0, 8, 0, 2); b.HorizontalAlignment = HorizontalAlignment.Left;
            return b;
        }

        /// <summary>A intensidade de 1 a 100%: muda o efeito na hora; gravar no disco espera o arraste acabar.</summary>
        static FrameworkElement Intensidade(Func<int> get, Action<int> set) =>
            new Barra("Intensidade", get(), v => { set(v); Settings.Touch(); });

        /// <summary>
        /// Tamanho das partículas, 1 a 100% (70% = o tamanho original). Vale na hora: a escala vai na matriz de cada
        /// sprite na placa de vídeo, sem refazer imagem nenhuma; a gravação no disco espera o valor parar.
        /// </summary>
        static FrameworkElement Tamanho(string rotulo, int atual, Action<int> set) =>
            new Barra(rotulo, atual, v => { set(v); Settings.Touch(); });

        /// <summary>Velocidade de 0,25x a 2x, na hora (sem recomeçar o efeito).</summary>
        static FrameworkElement Velocidade(double atual, Action<double> set) =>
            new Barra("Velocidade", 0.25, 2, 0.05, atual, v => v.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + "\u00D7", v => { set(v); Settings.Touch(); });

        /// <summary>Altura em px (monte ou poça), na hora.</summary>
        static FrameworkElement Altura(string rotulo, int atual, int min, int max, Action<int> set) =>
            new Barra(rotulo, min, max, 5, atual, v => v.ToString("0") + " px", v => { set((int)Math.Round(v)); Settings.Touch(); });

        /// <summary>
        /// Detalhe dos flocos de 1 a 128 px. A nova série de imagens é feita em segundo plano quando o valor para de
        /// mudar (o arraste nunca trava). Valores altos mostram um aviso de desempenho logo abaixo.
        /// </summary>
        FrameworkElement Detalhe()
        {
            var c = Settings.Current;
            var sp = new StackPanel();
            var aviso = Aviso("", false);
            void Mostrar(int v)
            {
                aviso.Visibility = v > 48 ? Visibility.Visible : Visibility.Collapsed;
                bool forte = v > 96;
                aviso.Text = forte
                    ? "Detalhe muito alto: pode reduzir os quadros por segundo e usar bem mais memória de vídeo."
                    : "Detalhe alto: pode pesar um pouco mais na placa de vídeo.";
                aviso.Foreground = new SolidColorBrush(forte ? Color.FromRgb(0xFC, 0xD3, 0x4D) : Color.FromRgb(0xC8, 0xB8, 0x8A));
            }
            sp.Children.Add(new Barra("Detalhe dos flocos", 1, 128, 1, c.NeveResolucao, v => v.ToString("0") + " px", v =>
            {
                c.NeveResolucao = (int)Math.Round(v);
                Mostrar(c.NeveResolucao);
                Settings.Touch();
            }));
            Mostrar(c.NeveResolucao);
            sp.Children.Add(aviso);
            return sp;
        }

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

        /// <summary>A luz do vaga-lume na cor escolhida.</summary>
        static FrameworkElement Luz(string cor) =>
            new Image { Source = Vagalumes.Brilho(cor, 32), Width = 22, Height = 22, Margin = new Thickness(-1), IsHitTestVisible = false };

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
                b.Click += (_, __) => { pick(v); RefazerAjustes(); };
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
            var nuvem = new System.Windows.Shapes.Path { Data = Geometry.Parse(IconeNuvem), Fill = g };
            canvas.Children.Add(nuvem);
            var flocos = new System.Collections.Generic.List<UIElement>();
            foreach (var d in IconePixels)
            {
                var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(d), Fill = Brushes.White };
                canvas.Children.Add(p); flocos.Add(p);
            }
            var vb = new Viewbox { Width = 18, Height = 18, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
            NeveNoIcone.Ligar(vb, flocos, new UIElement[] { nuvem });
            return vb;
        }


        public const string IconeNuvem = "M6,12 A3.5,3.5 0 0 1 5.6,5.1 A4.6,4.6 0 0 1 14.4,4.4 A3.8,3.8 0 0 1 14.5,12 Z";
        public static readonly string[] IconePixels = { "M6.75,13.4 C7.05,14.65 6.65,16.05 5.8,16.35 C5.1,16.55 4.75,15.85 5.15,15.25 Z", "M10.95,14.5 C11.25,15.75 10.85,17.15 10,17.45 C9.3,17.65 8.95,16.95 9.35,16.35 Z", "M15.15,13.3 C15.45,14.55 15.05,15.95 14.2,16.25 C13.5,16.45 13.15,15.75 13.55,15.15 Z" };
    }
}
