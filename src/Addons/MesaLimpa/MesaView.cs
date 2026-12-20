using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// Configurações da Mesa Limpa. A mesma tela vai dentro do Utilo (tela da extensão) e no painel que sobe da
    /// barra de tarefas (com título e voltar).
    /// </summary>
    sealed class MesaView : UserControl
    {
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        readonly StackPanel _page = new();
        readonly PanelWindow _panel;
        Action _back;
        Button _backBtn;
        FrameworkElement _headIcon;
        ScrollViewer _scroll;
        bool _recording;
        Button _rec;
        TextBlock _hkWarn;

        /// <param name="panel">null: dentro do Utilo (sem cabeçalho e sem rolagem própria).</param>
        public MesaView(PanelWindow panel)
        {
            _panel = panel;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.MesaLimpa;component/Theme.xaml") });
            if (panel == null)
            {
                Content = _page;
            }
            else
            {
                _page.Margin = new Thickness(12, 0, 12, 24);
                var root = new Grid();
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                root.RowDefinitions.Add(new RowDefinition());
                var head = new Grid { Margin = new Thickness(18, 14, 14, 10), MinHeight = 28 };
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                head.ColumnDefinitions.Add(new ColumnDefinition());
                _headIcon = AppIcon();
                head.Children.Add(_headIcon);
                _backBtn = new Button { Width = 28, Height = 28, Margin = new Thickness(-6, -4, -4, -4), ToolTip = "Voltar", Visibility = Visibility.Collapsed, Content = Glyph("\uE72B", 12, null) };
                _backBtn.SetResourceReference(StyleProperty, "IconButton");
                _backBtn.Click += (_, __) => GoBack();
                head.Children.Add(_backBtn);
                var title = new TextBlock { Text = "Mesa Limpa", Margin = new Thickness(12, 0, 8, 1) };
                title.SetResourceReference(StyleProperty, "PageTitle");
                Grid.SetColumn(title, 1); head.Children.Add(title);
                root.Children.Add(head);
                _scroll = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
                _scroll.SetResourceReference(StyleProperty, "OverlayScroll");
                Grid.SetRow(_scroll, 1); root.Children.Add(_scroll);
                Content = root;
            }
            PreviewKeyDown += OnKey;
            // gravando o atalho: clicar em qualquer outro lugar (no painel ou fora dele) cancela e mantém o atual
            PreviewMouseDown += (_, e) => { if (_recording && !(e.OriginalSource is DependencyObject d && Dentro(d, _rec))) Cancelar(); };
            IsVisibleChanged += (_, __) => { if (!IsVisible) Cancelar(); };
            Loaded += (_, __) => { var w = Window.GetWindow(this); if (w != null) { w.Deactivated -= OnDeactivated; w.Deactivated += OnDeactivated; } };
            Fill();
        }

        public void Prepare(Action back)
        {
            _back = back;
            if (_backBtn != null) _backBtn.Visibility = back != null ? Visibility.Visible : Visibility.Collapsed;
            if (_headIcon != null) _headIcon.Visibility = back != null ? Visibility.Collapsed : Visibility.Visible;
            Fill();
            _scroll?.ScrollToTop();
        }

        void GoBack()
        {
            if (_back == null) { _panel?.HidePanel(); return; }
            _back();
            _panel?.HideNow();
        }

        void Fill()
        {
            try { Montar(); }
            catch (Exception ex)
            {
                // nunca deixa o painel em branco: mostra o aviso no lugar e grava no registro
                Shell.Log("montar painel: " + ex);
                _page.Children.Clear();
                _page.Children.Add(new TextBlock { Text = "Não foi possível montar as opções. Feche e abra o painel de novo.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 8, 6, 0) });
            }
        }

        void Montar()
        {
            var c = Settings.Current;
            _page.Children.Clear();

            // ---- ativar agora
            var go = Pill("Ativar Mesa Limpa", "\uE768", Ativar);
            go.SetResourceReference(StyleProperty, "AccentPill");
            go.HorizontalAlignment = HorizontalAlignment.Stretch;
            go.Margin = new Thickness(0, 4, 0, 2);
            _page.Children.Add(go);

            // ---- quando aparece
            _page.Children.Add(Section("Quando aparece"));
            var act = new StackPanel();
            act.Children.Add(Tempo());
            act.Children.Add(SwitchRow("Quando o PC ficar parado", c.Ocioso, on => { c.Ocioso = on; Save(); }));
            act.Children.Add(SwitchRow("Não aparecer sobre jogos e tela cheia", c.RespeitarTelaCheia, on => { c.RespeitarTelaCheia = on; Save(); }));
            act.Children.Add(Divider());
            act.Children.Add(SwitchRow("Atalho de teclado", c.AtalhoLigado, on => { c.AtalhoLigado = on; Save(); ShowWarn(); }));
            act.Children.Add(HotkeyRow());
            _page.Children.Add(Card(act));

            // ---- animação
            _page.Children.Add(Section("Animação"));
            _page.Children.Add(Card(Options("anim", c.Animacao, id => { c.Animacao = id; Save(); },
                Animacoes.Presets.Select(kv => (kv.Key, kv.Value.Nome, (FrameworkElement)Glyph(kv.Key == "fade" ? "\uE81E" : "\uE71E", 15, "#A78BFA"))).ToArray())));

            // ---- fundo
            _page.Children.Add(Section("Fundo"));
            var bg = new StackPanel();
            bg.Children.Add(Options("fundo", c.Fundo, id => { c.Fundo = id; Save(); Fill(); },
                ("papel", "Papel de parede atual", Glyph("\uE91B", 15, "#5EEAD4")),
                ("tela", "Tela atual", Glyph("\uE7F4", 15, "#4CC2FF")),
                ("imagem", "Imagem", Glyph("\uEB9F", 15, "#FCD34D")),
                ("gif", "GIF animado", Glyph("\uE8B2", 15, "#F472B6"))));
            if (c.Fundo == "imagem") bg.Children.Add(FileRow(c.Imagem, "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.webp", p => { c.Imagem = p; Save(); Fill(); }));
            if (c.Fundo == "gif") bg.Children.Add(FileRow(c.Gif, "GIF animado|*.gif", p => { c.Gif = p; Save(); Fill(); }));
            bg.Children.Add(Divider());
            bg.Children.Add(SwitchRow("Vidro fosco", c.Vidro, on => { c.Vidro = on; Save(); }));
            _page.Children.Add(Card(bg));

            // ---- como sair
            _page.Children.Add(Section("Como sair"));
            _page.Children.Add(Card(Options("saida", c.Saida, id => { c.Saida = id; Save(); },
                ("mouse", "Mover o mouse", Glyph("\uE962", 15, "#4CC2FF")),
                ("clique", "Clicar na tela", Glyph("\uE8B0", 15, "#FCD34D")))));

            // ---- widgets
            _page.Children.Add(Section("Widgets"));
            var wl = new StackPanel();
            // posição de todos os widgets juntos, na altura da tela
            var vg = new Grid { MinHeight = 34, Margin = new Thickness(0, 0, 0, 6) };
            vg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            vg.ColumnDefinitions.Add(new ColumnDefinition());
            vg.Children.Add(new TextBlock { Text = "Posição na tela", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) });
            var vs = Segmentos(c.WidgetsVertical, new[] { ("topo", "Topo"), ("meio", "Meio"), ("embaixo", "Embaixo") }, id => { c.WidgetsVertical = id; Settings.Touch(); Fill(); }, new Thickness(0));
            vs.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(vs, 1); vg.Children.Add(vs);
            wl.Children.Add(vg);
            wl.Children.Add(Divider());
            var ordered = c.Widgets.OrderBy(w => w.Ordem).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                var wc = ordered[i];
                var def = WidgetRegistry.Find(wc.Id);
                if (def == null) continue;
                if (i > 0) wl.Children.Add(Divider());
                wl.Children.Add(WidgetRow(def, wc, i, ordered.Count));
            }
            _page.Children.Add(Card(wl));

        }

        /// <summary>Fecha o painel (sem ele aparecer na foto) e mostra a Mesa Limpa.</summary>
        void Ativar()
        {
            Settings.Flush();
            if (_panel == null) { Mesa.Mostrar(DateTime.Now, false); return; }
            _panel.HideNow();
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            t.Tick += (_, __) => { t.Stop(); Mesa.Mostrar(DateTime.Now, false); };
            t.Start();
        }

        static void Save()
        {
            Settings.Touch();
            Gatilhos.Current?.Aplicar();
        }

        // ---------------- tempo parado ----------------

        static readonly int[] Steps = { 30, 60, 120, 180, 300, 600, 900, 1200, 1800, 2700, 3600, 7200 };

        /// <summary>Tempo para aparecer: caixinhas compactas de minutos e segundos (a roda do mouse gira cada uma).</summary>
        FrameworkElement Tempo()
        {
            var c = Settings.Current;
            var g = new Grid { MinHeight = 34 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = "Tempo para aparecer", FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var pk = new TempoPicker { Segundos = c.OciosoSegundos, VerticalAlignment = VerticalAlignment.Center };
            pk.Changed += () => { c.OciosoSegundos = pk.Segundos; Settings.Touch(); }; // gravação já é adiada (sem gravar a cada giro)
            Grid.SetColumn(pk, 1); g.Children.Add(pk);
            return g;
        }

        FrameworkElement Stepper()
        {
            var c = Settings.Current;
            var g = new Grid { MinHeight = 34, Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = "Depois de", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 });
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var val = new TextBlock { FontSize = 13, MinWidth = 76, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            void Show() => val.Text = c.OciosoSegundos < 60 ? $"{c.OciosoSegundos} s" : c.OciosoSegundos < 3600 ? $"{c.OciosoSegundos / 60} min" : $"{c.OciosoSegundos / 3600} h";
            void Move(int dir)
            {
                int i = Array.FindIndex(Steps, s => s >= c.OciosoSegundos);
                if (i < 0) i = Steps.Length - 1;
                if (Steps[i] != c.OciosoSegundos && dir < 0) i++;
                i = Math.Clamp(i + dir, 0, Steps.Length - 1);
                c.OciosoSegundos = Steps[i];
                Show(); Save();
            }
            var minus = IconBtn("\uE738", "Menos", () => Move(-1));
            var plus = IconBtn("\uE710", "Mais", () => Move(1));
            sp.Children.Add(minus); sp.Children.Add(val); sp.Children.Add(plus);
            Show();
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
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
                ((TextBlock)_rec.Content).Text = "Pressione um atalho... (Esc cancela)";
                // as teclas só chegam com a janela ativa e o botão com o foco do teclado
                Window.GetWindow(this)?.Activate();
                _rec.Focusable = true;
                Keyboard.Focus(_rec);
            };
            _rec.LostKeyboardFocus += (_, __) => Cancelar();
            Grid.SetColumn(_rec, 1); g.Children.Add(_rec);
            sp.Children.Add(g);
            _hkWarn = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0xA4)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 2), Visibility = Visibility.Collapsed };
            sp.Children.Add(_hkWarn);
            ShowWarn();
            return sp;
        }

        void OnDeactivated(object s, EventArgs e) => Cancelar();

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
            if (_rec != null)
            {
                ((TextBlock)_rec.Content).Text = Gatilhos.Texto(Settings.Current.Atalho);
                _rec.Focusable = false;
            }
        }

        void ShowWarn()
        {
            if (_hkWarn == null) return;
            var p = Settings.Current.AtalhoLigado ? Gatilhos.Current?.Problema : null;
            _hkWarn.Text = p ?? "";
            _hkWarn.Visibility = p != null ? Visibility.Visible : Visibility.Collapsed;
        }

        void OnKey(object s, KeyEventArgs e)
        {
            if (!_recording) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { Cancelar(); return; }
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            var m = Keyboard.Modifiers;
            bool win = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);
            int mods = ((m & ModifierKeys.Alt) != 0 ? 1 : 0) | ((m & ModifierKeys.Control) != 0 ? 2 : 0) | ((m & ModifierKeys.Shift) != 0 ? 4 : 0) | (win ? 8 : 0);
            string combo = $"{mods}:{KeyInterop.VirtualKeyFromKey(key)}";
            _recording = false;
            _rec.Focusable = false;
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
        /// Uma linha por widget: em cima o ícone, o nome inteiro, as setas de ordem e o liga/desliga; embaixo os três
        /// lados (Esquerda | Centro | Direita) em botões de largura igual.
        /// </summary>
        FrameworkElement WidgetRow(IMesaWidget def, WidgetCfg wc, int index, int count)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 2, 0, 4) };
            var g = new Grid { MinHeight = 36 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Glyph(def.Glyph, 15, "#4CC2FF"); ic.Width = 20; ic.Margin = new Thickness(0, 0, 12, 0);
            g.Children.Add(ic);
            var name = new TextBlock { Text = def.Nome, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(name, 1); g.Children.Add(name);

            var order = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var up = IconBtn("\uE70E", "Subir", () => Swap(wc, -1)); up.IsEnabled = index > 0; up.Opacity = index > 0 ? 1 : 0.35;
            var down = IconBtn("\uE70D", "Descer", () => Swap(wc, 1)); down.IsEnabled = index < count - 1; down.Opacity = index < count - 1 ? 1 : 0.35;
            order.Children.Add(up); order.Children.Add(down);
            Grid.SetColumn(order, 2); g.Children.Add(order);

            var sw = new CheckBox { IsChecked = wc.Ligado, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            sw.SetResourceReference(StyleProperty, "Switch");
            sw.Checked += (_, __) => { wc.Ligado = true; Settings.Touch(); };
            sw.Unchecked += (_, __) => { wc.Ligado = false; Settings.Touch(); };
            Grid.SetColumn(sw, 3); g.Children.Add(sw);
            sp.Children.Add(g);

            sp.Children.Add(Segmentos(wc.Lado, new[] { ("esquerda", "Esquerda"), ("centro", "Centro"), ("direita", "Direita") }, id => { wc.Lado = id; Settings.Touch(); Fill(); }, new Thickness(32, 4, 0, 0)));
            return sp;
        }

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
            line.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var sw = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            sw.SetResourceReference(StyleProperty, "Switch");
            sw.Checked += (_, __) => set(true);
            sw.Unchecked += (_, __) => set(false);
            Grid.SetColumn(sw, 1); line.Children.Add(sw);
            return line;
        }

        static FrameworkElement Options(string group, string current, Action<string> pick, params (string id, string text, FrameworkElement icon)[] list)
        {
            var sp = new StackPanel { Margin = new Thickness(-8, 0, -8, 0) };
            for (int i = 0; i < list.Length; i++)
            {
                var (id, text, icon) = list[i];
                var rb = new RadioButton { GroupName = group + Guid.NewGuid().ToString("N"), IsChecked = current == id, Margin = new Thickness(0, 0, 0, i == list.Length - 1 ? 0 : 2) };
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
            // um grupo por lista (o nome único evita misturar com outra tela aberta ao mesmo tempo)
            string gname = group + Guid.NewGuid().ToString("N");
            foreach (RadioButton rb in sp.Children) rb.GroupName = gname;
            return sp;
        }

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
