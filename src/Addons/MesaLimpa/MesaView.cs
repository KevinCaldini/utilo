using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// Configurações da Tela de Descanso. A mesma tela vai dentro do Utilo (tela da extensão) e no painel que sobe da
    /// barra de tarefas. Compacta: na principal só o fundo e os widgets; o resto (quando aparece, como sair e a
    /// animação) fica na engrenagem, numa tela que entra deslizando da direita.
    /// </summary>
    sealed class MesaView : UserControl
    {
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly Duration Deslize = new(TimeSpan.FromMilliseconds(260));
        readonly StackPanel _page = new();
        readonly StackPanel _cfg = new();
        readonly PanelWindow _panel;
        readonly Grid _host = new() { ClipToBounds = true };
        readonly FrameworkElement _mainView, _cfgView;
        readonly TextBlock _title = new() { Margin = new Thickness(12, 0, 8, 1) };
        Action _back;
        Button _backBtn, _play, _gear;
        FrameworkElement _headIcon;
        bool _naConfig;
        bool _recording;
        Button _rec;
        TextBlock _hkWarn;

        /// <param name="panel">null: dentro do Utilo (sem título e sem rolagem própria).</param>
        public MesaView(PanelWindow panel)
        {
            _panel = panel;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.MesaLimpa;component/Theme.xaml") });
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = panel == null ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });

            // ---- cabeçalho: ícone e título à esquerda; ativar e engrenagem à direita
            var head = new Grid { Margin = panel == null ? new Thickness(0, 0, 0, 8) : new Thickness(18, 14, 12, 10), MinHeight = 28 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _headIcon = AppIcon();
            _backBtn = new Button { Width = 28, Height = 28, Margin = new Thickness(-6, -4, -4, -4), ToolTip = "Voltar", Visibility = Visibility.Collapsed, Content = Glyph("\uE72B", 12, null) };
            _backBtn.SetResourceReference(StyleProperty, "IconButton");
            _backBtn.Click += (_, __) => GoBack();
            if (panel != null) head.Children.Add(_headIcon);
            head.Children.Add(_backBtn);
            _title.SetResourceReference(StyleProperty, "PageTitle");
            Grid.SetColumn(_title, 1); head.Children.Add(_title);
            _play = IconBtn("\uE768", "Ativar Tela de Descanso", Alternar);
            _play.Width = _play.Height = 32;
            ((TextBlock)_play.Content).FontSize = 13;
            Grid.SetColumn(_play, 2); head.Children.Add(_play);
            _gear = IconBtn("\uE713", "Configurações", () => Ir(true));
            _gear.Width = _gear.Height = 32;
            ((TextBlock)_gear.Content).FontSize = 13;
            _gear.Margin = new Thickness(2, 0, 0, 0);
            Grid.SetColumn(_gear, 3); head.Children.Add(_gear);
            root.Children.Add(head);

            // ---- as duas telas, uma de cada vez, deslizando
            _page.Margin = _cfg.Margin = panel == null ? new Thickness(0) : new Thickness(12, 0, 12, 24);
            _mainView = Tela(_page, panel != null);
            _cfgView = Tela(_cfg, panel != null);
            _cfgView.Visibility = Visibility.Collapsed;
            _host.Children.Add(_mainView);
            _host.Children.Add(_cfgView);
            Grid.SetRow(_host, 1); root.Children.Add(_host);
            Content = root;
            Cabecalho();

            PreviewKeyDown += OnKey;
            // gravando o atalho: clicar em qualquer outro lugar (no painel ou fora dele) cancela e mantém o atual
            PreviewMouseDown += (_, e) => { if (_recording && !(e.OriginalSource is DependencyObject d && Dentro(d, _rec))) Cancelar(); };
            IsVisibleChanged += (_, __) => { if (!IsVisible) Cancelar(); else EstadoPlay(); };
            Loaded += (_, __) =>
            {
                SoltarJanela();
                _janela = Window.GetWindow(this); if (_janela != null) _janela.Deactivated += OnDeactivated;
                Mesa.Fechou -= EstadoPlay; Mesa.Fechou += EstadoPlay;
                EstadoPlay();
            };
            Unloaded += (_, __) => { Mesa.Fechou -= EstadoPlay; SoltarJanela(); };
            Fill();
        }

        static FrameworkElement Tela(StackPanel conteudo, bool rolagem)
        {
            FrameworkElement v = conteudo;
            if (rolagem)
            {
                var sv = new ScrollViewer { Content = conteudo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
                sv.SetResourceReference(StyleProperty, "OverlayScroll");
                v = sv;
            }
            v.RenderTransform = new TranslateTransform();
            v.VerticalAlignment = VerticalAlignment.Top;
            return v;
        }

        public void Prepare(Action back)
        {
            _back = back;
            Ir(false, animar: false);
            Fill();
            (_mainView as ScrollViewer)?.ScrollToTop();
        }

        void GoBack()
        {
            if (_naConfig) { Ir(false); return; }
            if (_back == null) { _panel?.HidePanel(); return; }
            _back();
            _panel?.HideNow();
        }

        void Cabecalho()
        {
            _title.Text = _naConfig ? "Configurações" : _panel != null ? "Tela de Descanso" : "";
            bool voltar = _naConfig || _back != null;
            _backBtn.Visibility = voltar ? Visibility.Visible : Visibility.Collapsed;
            _headIcon.Visibility = voltar ? Visibility.Collapsed : Visibility.Visible;
            _gear.Visibility = _naConfig ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// Troca entre a tela principal e a da engrenagem: ao avançar a atual sai para a esquerda e a nova entra pela
        /// direita; ao voltar, o inverso.
        /// </summary>
        void Ir(bool config, bool animar = true)
        {
            Cancelar();
            if (_naConfig == config) { if (!animar) Posicionar(); return; }
            _naConfig = config;
            Cabecalho();
            var entra = config ? _cfgView : _mainView;
            var sai = config ? _mainView : _cfgView;
            if (!animar || !IsVisible || _host.ActualWidth <= 0) { Posicionar(); return; }
            double w = _host.ActualWidth, dir = config ? 1 : -1;
            (entra as ScrollViewer)?.ScrollToTop();
            entra.Visibility = Visibility.Visible;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ((TranslateTransform)entra.RenderTransform).BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dir * w, 0, Deslize) { EasingFunction = ease });
            entra.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Deslize) { EasingFunction = ease });
            var fora = new DoubleAnimation(0, -dir * w, Deslize) { EasingFunction = ease };
            fora.Completed += (_, __) => { if (_naConfig == config) Posicionar(); };
            ((TranslateTransform)sai.RenderTransform).BeginAnimation(TranslateTransform.XProperty, fora);
            sai.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, Deslize) { EasingFunction = ease });
        }

        /// <summary>Sem animação: só a tela certa aparece, no lugar.</summary>
        void Posicionar()
        {
            Cabecalho();
            foreach (var v in new[] { _mainView, _cfgView })
            {
                bool on = v == (_naConfig ? _cfgView : _mainView);
                ((TranslateTransform)v.RenderTransform).BeginAnimation(TranslateTransform.XProperty, null);
                ((TranslateTransform)v.RenderTransform).X = 0;
                v.BeginAnimation(OpacityProperty, null);
                v.Opacity = 1;
                v.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        void Fill()
        {
            try { Montar(); MontarConfig(); }
            catch (Exception ex)
            {
                // nunca deixa o painel em branco: mostra o aviso no lugar e grava no registro
                Shell.Log("montar painel: " + ex);
                _page.Children.Clear();
                _page.Children.Add(new TextBlock { Text = "Não foi possível montar as opções. Feche e abra o painel de novo.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 8, 6, 0) });
            }
        }

        /// <summary>Tela principal: o fundo e os widgets.</summary>
        void Montar()
        {
            var c = Settings.Current;
            _page.Children.Clear();

            // ---- fundo
            _page.Children.Add(Section("Fundo"));
            var bg = new StackPanel();
            var tiles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-3) };
            foreach (var (id, text, glyph, cor) in new[]
            {
                ("papel", "Papel de parede atual", "\uE91B", "#5EEAD4"),
                ("tela", "Tela atual", "\uE7F4", "#4CC2FF"),
                ("imagem", "Imagem", "\uEB9F", "#FCD34D"),
                ("gif", "GIF animado", "\uE8B2", "#F472B6"),
            })
                tiles.Children.Add(Tile(text, glyph, cor, c.Fundo == id, () => { if (c.Fundo == id) return; c.Fundo = id; Save(); Fill(); }));
            bg.Children.Add(tiles);
            if (c.Fundo == "imagem") bg.Children.Add(FileRow(c.Imagem, "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.webp", p => { c.Imagem = p; Save(); Fill(); }));
            if (c.Fundo == "gif") bg.Children.Add(FileRow(c.Gif, "GIF animado|*.gif", p => { c.Gif = p; Save(); Fill(); }));
            bg.Children.Add(Divider());
            bg.Children.Add(SwitchRow("Vidro fosco", c.Vidro, on => { c.Vidro = on; Save(); }));
            _page.Children.Add(Card(bg));

            // ---- widgets
            _page.Children.Add(Section("Widgets"));
            var wl = new StackPanel();
            var ordered = c.Widgets.OrderBy(w => w.Ordem).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                var wc = ordered[i];
                var def = WidgetRegistry.Find(wc.Id);
                if (def == null) continue;
                if (wl.Children.Count > 0) wl.Children.Add(Divider());
                wl.Children.Add(WidgetRow(def, wc, i, ordered.Count));
            }
            _page.Children.Add(Card(wl));
        }

        /// <summary>Tela da engrenagem: quando aparece, como sair e a animação.</summary>
        void MontarConfig()
        {
            var c = Settings.Current;
            _cfg.Children.Clear();

            // "Quando aparece" em quatro cartões curtos, cada um com o seu título pequeno (antes era um cartão só com
            // tudo empilhado, difícil de ler)
            _cfg.Children.Add(Section("Quando aparece"));

            var auto = Grupo("Ativação automática");
            auto.Children.Add(SwitchRow("Quando o PC ficar parado", c.Ocioso, on => { c.Ocioso = on; Save(); MontarConfigDepois(); }));
            var tempo = Tempo();
            Apagado(tempo, !c.Ocioso);
            auto.Children.Add(tempo);
            _cfg.Children.Add(Card(auto));

            var exc = Grupo("Exceções");
            exc.Children.Add(SwitchRow("Não aparecer sobre jogos e tela cheia", c.RespeitarTelaCheia, on => { c.RespeitarTelaCheia = on; Save(); }));
            exc.Children.Add(SwitchRow("Ignorar enquanto um vídeo estiver tocando", c.IgnorarVideo, on => { c.IgnorarVideo = on; Save(); MontarConfigDepois(); }));
            var audio = SwitchRow("Incluir música e áudio (ex.: Spotify, abas minimizadas)", c.IncluirAudio, on => { c.IncluirAudio = on; Save(); });
            audio.Margin = new Thickness(24, 0, 0, 0);
            Apagado(audio, !c.IgnorarVideo);
            exc.Children.Add(audio);
            _cfg.Children.Add(Card(exc));

            var atalho = Grupo("Atalho manual");
            atalho.Children.Add(SwitchRow("Atalho de teclado", c.AtalhoLigado, on => { c.AtalhoLigado = on; Save(); ShowWarn(); }));
            atalho.Children.Add(HotkeyRow());
            _cfg.Children.Add(Card(atalho));

            var bloq = Grupo("Bloqueio do Windows");
            bloq.Children.Add(BloqueioRows());
            _cfg.Children.Add(Card(bloq));

            _cfg.Children.Add(Section("Como sair"));
            _cfg.Children.Add(Card(Segmentos(c.Saida, new[] { ("teclado", "Teclado ou clique na tela"), ("mouse", "Mover o mouse") }, id => { c.Saida = id; Save(); MontarConfig(); }, new Thickness(0))));

            _cfg.Children.Add(Section("Widgets"));
            _cfg.Children.Add(Card(EspacamentoRow()));

            _cfg.Children.Add(Section("Animação"));
            _cfg.Children.Add(Card(Segmentos(c.Animacao, Animacoes.Presets.Select(kv => (kv.Key, kv.Value.Nome)).ToArray(), id => { c.Animacao = id; Save(); MontarConfig(); }, new Thickness(0))));
        }

        /// <summary>Um quadrado do fundo: ícone colorido em cima e o nome embaixo; o escolhido ganha a borda azul.</summary>
        static FrameworkElement Tile(string text, string glyph, string cor, bool on, Action pick)
        {
            var normal = new SolidColorBrush(on ? Color.FromArgb(0x1F, 0x4C, 0xC2, 0xFF) : Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF));
            var hover = new SolidColorBrush(on ? Color.FromArgb(0x2B, 0x4C, 0xC2, 0xFF) : Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF));
            var b = new Border
            {
                Margin = new Thickness(3), MinHeight = 62, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                Background = normal.Clone(),
                BorderBrush = new SolidColorBrush(on ? Color.FromRgb(0x4C, 0xC2, 0xFF) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                Padding = new Thickness(8, 9, 8, 9),
            };
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var ic = Glyph(glyph, 17, cor); ic.Margin = new Thickness(0, 0, 0, 6);
            sp.Children.Add(ic);
            sp.Children.Add(new TextBlock { Text = text, FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)) });
            b.Child = sp;
            b.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(b, hover);
            b.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(b, normal);
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; pick(); };
            return b;
        }

        /// <summary>Ativa (fechando o painel antes, para ele não aparecer na foto) ou, se já estiver na tela, sai.</summary>
        void Alternar()
        {
            if (Mesa.Visivel) { Mesa.Esconder(); return; }
            Settings.Flush();
            if (_panel == null) { Mesa.Mostrar(DateTime.Now, false); return; }
            _panel.HideNow();
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            t.Tick += (_, __) => { t.Stop(); Mesa.Mostrar(DateTime.Now, false); };
            t.Start();
        }

        /// <summary>Play quando está fora da tela; Stop quando está na tela.</summary>
        void EstadoPlay()
        {
            if (_play == null) return;
            bool on = Mesa.Visivel;
            ((TextBlock)_play.Content).Text = on ? "\uE71A" : "\uE768";
            _play.ToolTip = on ? "Sair da Tela de Descanso" : "Ativar Tela de Descanso";
        }

        static void Save()
        {
            Settings.Touch();
            Gatilhos.Current?.Aplicar();
        }

        // ---------------- tempo parado ----------------

        /// <summary>Tempo para aparecer: caixinhas compactas de minutos e segundos (a roda do mouse gira cada uma).</summary>
        FrameworkElement Tempo()
        {
            var c = Settings.Current;
            var g = new Grid { MinHeight = 34 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = "Tempo para aparecer", FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var pk = new TempoPicker { Segundos = c.OciosoSegundos, VerticalAlignment = VerticalAlignment.Center };
            pk.Changed += () => { c.OciosoSegundos = pk.Segundos; Settings.Touch(); _confereBloqueio?.Invoke(); }; // gravação já é adiada (sem gravar a cada giro)
            Grid.SetColumn(pk, 1); g.Children.Add(pk);
            return g;
        }

        // ---------------- atalho ----------------

        FrameworkElement HotkeyRow()
        {
            var sp = new StackPanel();
            var g = new Grid { MinHeight = 34 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = "Teclas", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 });
            _rec = new Button { MinWidth = 140, Cursor = Cursors.Hand, Content = new TextBlock { Text = Gatilhos.Texto(Settings.Current.Atalho) } };
            _rec.SetResourceReference(StyleProperty, "Pill");
            _rec.Click += (_, __) =>
            {
                if (_recording) { Cancelar(); return; }
                _recording = true;
                // as teclas vêm do gancho de gravação: não dependem do foco do teclado e pegam até Win + letra
                Gravador.Iniciar(
                    t => { if (_recording) ((TextBlock)_rec.Content).Text = t; },
                    (mods, vk) => { if (_recording) Gravado(mods, vk); },
                    () => Cancelar());
            };
            Grid.SetColumn(_rec, 1); g.Children.Add(_rec);
            sp.Children.Add(g);
            _hkWarn = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0xA4)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 2), Visibility = Visibility.Collapsed };
            sp.Children.Add(_hkWarn);
            ShowWarn();
            return sp;
        }

        void OnDeactivated(object s, EventArgs e) => Cancelar();

        Window _janela;

        /// <summary>A janela vive mais que a tela (a do Utilo, principalmente): sem soltar, cada visita ficava presa a ela.</summary>
        void SoltarJanela()
        {
            if (_janela != null) _janela.Deactivated -= OnDeactivated;
            _janela = null;
        }

        static bool Dentro(DependencyObject d, DependencyObject alvo)
        {
            for (; d != null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d == alvo) return true;
            return false;
        }

        /// <summary>Sai da gravação do atalho sem mudar nada (Esc, clique fora, painel fechou).</summary>
        void Cancelar()
        {
            if (!_recording) return;
            _recording = false;
            Gravador.Parar();
            if (_rec != null) ((TextBlock)_rec.Content).Text = Gatilhos.Texto(Settings.Current.Atalho);
        }

        void ShowWarn()
        {
            if (_hkWarn == null) return;
            var p = Settings.Current.AtalhoLigado ? Gatilhos.Current?.Problema : null;
            _hkWarn.Text = p ?? "";
            _hkWarn.Visibility = p != null ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Enquanto grava, as teclas não fazem mais nada no painel (vêm todas pelo gancho).</summary>
        void OnKey(object s, KeyEventArgs e)
        {
            if (_recording) e.Handled = true;
        }

        void Gravado(int mods, int vk)
        {
            string combo = $"{mods}:{vk}";
            _recording = false;
            var bad = Gatilhos.Validar(combo);
            if (bad != null)
            {
                ((TextBlock)_rec.Content).Text = Gatilhos.Texto(Settings.Current.Atalho);
                _hkWarn.Text = bad; _hkWarn.Visibility = Visibility.Visible;
                return;
            }
            var old = Settings.Current.Atalho;
            Settings.Current.Atalho = combo;
            Settings.Current.AtalhoLigado = true;
            Settings.Touch();
            var problem = Gatilhos.Current?.Aplicar();
            if (problem != null)
            {
                // não deu para registrar: volta ao anterior e avisa
                Settings.Current.Atalho = old;
                Settings.Touch();
                Gatilhos.Current?.Aplicar();
                _hkWarn.Text = problem; _hkWarn.Visibility = Visibility.Visible;
            }
            else _hkWarn.Visibility = Visibility.Collapsed;
            ((TextBlock)_rec.Content).Text = Gatilhos.Texto(Settings.Current.Atalho);
        }

        // ---------------- widgets ----------------

        /// <summary>
        /// Um card por widget: à esquerda o ícone e o nome inteiro, com o liga/desliga e as setas de ordem embaixo;
        /// à direita a grade 3x3 com a posição na tela.
        /// </summary>
        FrameworkElement WidgetRow(IMesaWidget def, WidgetCfg wc, int index, int count)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var esq = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition());
            var ic = Glyph(def.Glyph, 15, "#4CC2FF"); ic.Width = 20; ic.Margin = new Thickness(0, 0, 10, 0);
            top.Children.Add(ic);
            var name = new TextBlock { Text = def.Nome, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(name, 1); top.Children.Add(name);
            esq.Children.Add(top);

            var ctl = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(26, 6, 0, 0) };
            var sw = new CheckBox { IsChecked = wc.Ligado, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            sw.SetResourceReference(StyleProperty, "Switch");
            sw.Checked += (_, __) => { wc.Ligado = true; Settings.Touch(); };
            sw.Unchecked += (_, __) => { wc.Ligado = false; Settings.Touch(); };
            ctl.Children.Add(sw);
            var up = IconBtn("\uE70E", "Subir", () => Swap(wc, -1)); up.IsEnabled = index > 0; up.Opacity = index > 0 ? 1 : 0.35;
            var down = IconBtn("\uE70D", "Descer", () => Swap(wc, 1)); down.IsEnabled = index < count - 1; down.Opacity = index < count - 1 ? 1 : 0.35;
            ctl.Children.Add(up); ctl.Children.Add(down);
            esq.Children.Add(ctl);
            g.Children.Add(esq);

            var grade = Grade(wc.Celula, cel => { wc.Celula = cel; Settings.Touch(); Fill(); });
            Grid.SetColumn(grade, 1); g.Children.Add(grade);
            return g;
        }

        static readonly (string id, string dica)[] Posicoes =
        {
            ("tl", "Canto superior esquerdo"), ("tc", "Topo central"), ("tr", "Canto superior direito"),
            ("ml", "Meio à esquerda"), ("mc", "Centro"), ("mr", "Meio à direita"),
            ("bl", "Canto inferior esquerdo"), ("bc", "Base central"), ("br", "Canto inferior direito"),
        };

        /// <summary>Seletor de posição: um quadrado com 9 quadradinhos (o escolhido em azul), como uma âncora de 9 pontos.</summary>
        static FrameworkElement Grade(string atual, Action<string> pick)
        {
            var ug = new System.Windows.Controls.Primitives.UniformGrid { Rows = 3, Columns = 3 };
            var normal = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            var hover = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            var azul = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
            var azulHover = new SolidColorBrush(Color.FromRgb(0x62, 0xCB, 0xFF));
            foreach (var (id, dica) in Posicoes)
            {
                bool on = id == atual;
                var cel = new Border
                {
                    Width = 14, Height = 14, Margin = new Thickness(2), CornerRadius = new CornerRadius(3), Cursor = Cursors.Hand,
                    Background = (on ? azul : normal).Clone(), ToolTip = dica,
                };
                var cor = on ? azul : normal; var corHover = on ? azulHover : hover;
                cel.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(cel, corHover);
                cel.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(cel, cor);
                cel.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (!on) pick(id); };
                ug.Children.Add(cel);
            }
            return new Border
            {
                Child = ug, Padding = new Thickness(3), CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            };
        }

        /// <summary>Espaço entre widgets da mesma célula: 0 a 32 px, de 2 em 2.</summary>
        FrameworkElement EspacamentoRow()
        {
            var c = Settings.Current;
            var g = new Grid { MinHeight = 34 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = "Espaçamento entre widgets", FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var val = new TextBlock { FontSize = 13, MinWidth = 52, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Button menos = null, mais = null;
            void Mostrar()
            {
                val.Text = c.Espacamento + " px";
                menos.IsEnabled = c.Espacamento > 0; menos.Opacity = menos.IsEnabled ? 1 : 0.35;
                mais.IsEnabled = c.Espacamento < 32; mais.Opacity = mais.IsEnabled ? 1 : 0.35;
            }
            menos = IconBtn("\uE738", "Menos", () => { c.Espacamento = Math.Max(0, c.Espacamento - 2); Settings.Touch(); Mostrar(); });
            mais = IconBtn("\uE710", "Mais", () => { c.Espacamento = Math.Min(32, c.Espacamento + 2); Settings.Touch(); Mostrar(); });
            sp.Children.Add(menos); sp.Children.Add(val); sp.Children.Add(mais);
            Mostrar();
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            return g;
        }

        /// <summary>
        /// Tempo para bloquear o Windows com a Tela de Descanso aberta (0:00 = não bloqueia), aviso se for antes da Tela
        /// de Descanso e atalho para as configurações de energia do Windows.
        /// </summary>
        FrameworkElement BloqueioRows()
        {
            var c = Settings.Current;
            var sp = new StackPanel();
            var g = new Grid { MinHeight = 34 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titulo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titulo.Children.Add(new TextBlock { Text = "Tempo para bloquear o Windows", FontSize = 13 });
            var nunca = new TextBlock { Text = "Não bloqueia", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)), Margin = new Thickness(0, 2, 0, 0) };
            titulo.Children.Add(nunca);
            g.Children.Add(titulo);
            var pk = new TempoPicker { PermiteZero = true, Segundos = c.BloqueioSegundos, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(pk, 1); g.Children.Add(pk);
            sp.Children.Add(g);
            var aviso = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x3D)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 2), Text = "O Windows vai bloquear assim que a Tela de Descanso aparecer." };
            void Conferir()
            {
                nunca.Visibility = c.BloqueioSegundos <= 0 ? Visibility.Visible : Visibility.Collapsed;
                aviso.Visibility = c.BloqueioSegundos > 0 && c.BloqueioSegundos <= c.OciosoSegundos ? Visibility.Visible : Visibility.Collapsed;
            }
            pk.Changed += () =>
            {
                bool antes = c.BloqueioSegundos > 0;
                c.BloqueioSegundos = pk.Segundos;
                Settings.Touch();
                Conferir();
                if (antes != c.BloqueioSegundos > 0) Gatilhos.Current?.Aplicar();   // liga/desliga a conferência de 1 s
            };
            _confereBloqueio = Conferir;
            Conferir();
            sp.Children.Add(aviso);
            sp.Children.Add(Acao("\uE7E8", "Energia e suspensão do Windows", Energia.AbrirConfiguracoes));
            return sp;
        }

        Action _confereBloqueio;

        /// <summary>Grupo de botões de largura igual (um escolhido em azul).</summary>
        FrameworkElement Segmentos(string atual, (string id, string text)[] itens, Action<string> pick, Thickness margin)
        {
            var ug = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = itens.Length, Margin = margin };
            for (int i = 0; i < itens.Length; i++)
            {
                var (id, text) = itens[i];
                var b = new Button { Content = new TextBlock { Text = text, FontSize = 12 }, Cursor = Cursors.Hand, Margin = new Thickness(i == 0 ? 0 : 2, 0, i == itens.Length - 1 ? 0 : 2, 0), Padding = new Thickness(4, 3, 4, 4), MinHeight = 26, HorizontalContentAlignment = HorizontalAlignment.Center };
                b.SetResourceReference(StyleProperty, atual == id ? "AccentPill" : "Pill");
                b.Click += (_, __) => pick(id);
                ug.Children.Add(b);
            }
            return ug;
        }

        void Swap(WidgetCfg wc, int dir)
        {
            var list = Settings.Current.Widgets.OrderBy(w => w.Ordem).ToList();
            int i = list.IndexOf(wc), j = i + dir;
            if (i < 0 || j < 0 || j >= list.Count) return;
            (list[i].Ordem, list[j].Ordem) = (list[j].Ordem, list[i].Ordem);
            Settings.Touch();
            Fill();
        }

        // ---------------- arquivo ----------------

        FrameworkElement FileRow(string current, string filter, Action<string> pick)
        {
            var g = new Grid { MinHeight = 34, Margin = new Thickness(0, 8, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bool ok = !string.IsNullOrEmpty(current) && File.Exists(current);
            var t = new TextBlock { Text = ok ? Path.GetFileName(current) : "Nenhum arquivo escolhido", FontSize = 12.5, Opacity = ok ? 0.9 : 0.6, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) };
            if (ok) t.ToolTip = current;
            g.Children.Add(t);
            var b = Pill("Escolher", "\uE8E5", () =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = filter, CheckFileExists = true };
                if (ok) dlg.InitialDirectory = Path.GetDirectoryName(current);
                if (dlg.ShowDialog() == true) pick(dlg.FileName);
            });
            Grid.SetColumn(b, 1); g.Children.Add(b);
            return g;
        }

        // ---------------- peças ----------------

        static FrameworkElement SwitchRow(string text, bool on, Action<bool> set)
        {
            var line = new Grid { MinHeight = 34 };
            line.ColumnDefinitions.Add(new ColumnDefinition()); line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            // o texto quebra linha e nunca encosta no interruptor (12 px de folga), em qualquer escala ou largura
            line.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 12, 6) });
            var sw = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            sw.SetResourceReference(StyleProperty, "Switch");
            sw.Checked += (_, __) => set(true);
            sw.Unchecked += (_, __) => set(false);
            Grid.SetColumn(sw, 1); line.Children.Add(sw);
            return line;
        }

        /// <summary>Linha de ação secundária: ícone, texto e o ícone de "abre fora" à direita, com o hover animado.</summary>
        static FrameworkElement Acao(string glyph, string texto, Action click)
        {
            var normal = new SolidColorBrush(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF));
            var hover = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
            var g = new Grid { MinHeight = 34 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Glyph(glyph, 14, null); ic.Margin = new Thickness(0, 0, 10, 0);
            g.Children.Add(ic);
            var t = new TextBlock { Text = texto, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(t, 1); g.Children.Add(t);
            var fora = Glyph("\uE8A7", 12, "#A8A8A8");
            Grid.SetColumn(fora, 2); g.Children.Add(fora);
            var b = new Border
            {
                Child = g, Background = normal, CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, 8, 0, 0), Cursor = Cursors.Hand,
            };
            b.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(b, hover);
            b.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(b, normal);
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
            return b;
        }

        /// <summary>Conteúdo de um cartão com um título pequeno em cima (subgrupo do "Quando aparece").</summary>
        static StackPanel Grupo(string titulo)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = titulo, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2),
                Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)),
            });
            return sp;
        }

        /// <summary>Linha que depende de outra opção: desligada, fica esmaecida e sem clique.</summary>
        static void Apagado(UIElement el, bool apagado)
        {
            el.IsEnabled = !apagado;
            el.Opacity = apagado ? 0.45 : 1;
        }

        /// <summary>Refaz a tela depois do clique (nunca arranca da tela o interruptor que está disparando o evento).</summary>
        void MontarConfigDepois() => Dispatcher.BeginInvoke(new Action(MontarConfig), System.Windows.Threading.DispatcherPriority.Background);

        static Border Divider() => new() { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(0, 8, 0, 8) };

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

        /// <summary>O ícone da extensão no Utilo (a mesa com o brilho), na cor dela.</summary>
        public static FrameworkElement AppIcon()
        {
            var canvas = new Canvas { Width = 20, Height = 20 };
            foreach (var (data, fill) in Icone.Camadas())
                canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(data), Fill = fill });
            return new Viewbox { Width = 18, Height = 18, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
        }
    }

    /// <summary>O desenho do ícone (o mesmo do catálogo).</summary>
    static class Icone
    {
        public const string Cor = "#7DD3FC";
        public static (string, Brush)[] Camadas()
        {
            var c = (Color)ColorConverter.ConvertFromString(Cor);
            Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
            var g = new LinearGradientBrush(Mix(c, Colors.White, 0.32), c, 90); g.Freeze();
            var d = new SolidColorBrush(Mix(c, Colors.Black, 0.22)); d.Freeze();
            var w = new SolidColorBrush(Color.FromArgb(0xD1, 255, 255, 255)); w.Freeze();
            return new (string, Brush)[]
            {
                ("M3.5,3 H16.5 A2,2 0 0 1 18.5,5 V13 A2,2 0 0 1 16.5,15 H3.5 A2,2 0 0 1 1.5,13 V5 A2,2 0 0 1 3.5,3 Z", g),
                ("M7.2,15.6 H12.8 L13.4,18 H6.6 Z", d),
                ("M5.4,6.4 H9.8 A0.7,0.7 0 0 1 9.8,7.8 H5.4 A0.7,0.7 0 0 1 5.4,6.4 Z", w),
                ("M14.2,8.6 Q14.5,10.2 16,10.5 Q14.5,10.8 14.2,12.4 Q13.9,10.8 12.4,10.5 Q13.9,10.2 14.2,8.6 Z", w),
            };
        }
    }
}
