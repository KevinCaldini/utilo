using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo
{
    public sealed partial class HubWindow
    {
        void AfterChange()
        {
            BuildNav();
            if (_page == "loja" || _page == "meusapps" || _page == "config") RebuildUnderPanel();
        }

        /// <summary>Atualiza a tela que está por baixo do painel lateral, sem fechar o painel.</summary>
        void RebuildUnderPanel()
        {
            var sv = FindScroll(_view);
            double off = sv?.VerticalOffset ?? 0;
            var view = _page switch { "meusapps" => MyAppsView(), "config" => SettingsView(), "sobre" => AboutView(), _ => StoreView() };
            Swap(view, false, true);
            var nsv = FindScroll(view);
            if (nsv != null) { nsv.UpdateLayout(); nsv.ScrollToVerticalOffset(off); }
        }

        async Task UpdateOne(Addon a, Button b, TextBlock status)
        {
            void Label(string t) { if (b?.Content is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock tb) tb.Text = t; }
            if (b != null) b.IsEnabled = false;
            Label("Baixando...");
            var err = await _app.UpdateAddon(a);
            if (err != null)
            {
                if (b != null) b.IsEnabled = true;
                Label("Atualizar");
                if (status != null) { status.Text = err; status.Visibility = Visibility.Visible; }
                else Toast(err);
                return;
            }
            AfterChange();
        }

        void AskRemove(Addon a)
        {
            Confirm("Excluir " + a.Title + "?", "A extensão sai do PC. Dá para instalar de novo pela Loja quando quiser.", "Excluir", () =>
            {
                _app.RemoveAddon(a);
                ClosePanel();
                AfterChange();
            });
        }

        // ======================= Meus Apps =======================

        FrameworkElement MyAppsView()
        {
            var list = new StackPanel();
            var mine = Addon.All.Where(a => a.Installed).OrderBy(a => a.Title, StringComparer.CurrentCulture).ToList();
            if (mine.Count == 0)
            {
                var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 60, 0, 0) };
                var ic = Ui.Icon("\uE71D", 40, "#6A6A6A");
                sp.Children.Add(ic);
                var t = Ui.T("Nenhuma extensão instalada", 15, "#D6D6D6");
                t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 16, 0, 18);
                sp.Children.Add(t);
                var b = Ui.Button("Abrir a Loja", "\uE80F", "accent", (_, __) => Go("loja"));
                b.HorizontalAlignment = HorizontalAlignment.Center;
                sp.Children.Add(b);
                list.Children.Add(sp);
                return Page("Meus Apps", list);
            }
            foreach (var a in mine) list.Children.Add(AppRow(a));
            return Page("Meus Apps", list);
        }

        FrameworkElement AppRow(Addon a)
        {
            var g = new Grid { MinHeight = 40 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(Ui.AppIcon(a, 32));
            var text = new StackPanel { Margin = new Thickness(14, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = a.Title, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
            string sub;
            bool paused = App.Config.Paused.Contains(a.Id);
            if (paused) sub = "Pausada";
            else if (a.Staged) sub = "Versão nova pronta. Ela entra quando o Utilo reabrir.";
            else sub = Hotkeys.Text(App.Config.Hotkeys.TryGetValue(a.Id, out var hk) ? hk : null) ?? a.Shortcut ?? a.Summary;
            var st = Ui.Muted(sub);
            st.TextWrapping = TextWrapping.NoWrap; st.TextTrimming = TextTrimming.CharacterEllipsis; st.Margin = new Thickness(0, 2, 0, 0);
            if (paused) st.Foreground = Ui.B("#FFB04C");
            text.Children.Add(st);
            Grid.SetColumn(text, 1); g.Children.Add(text);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (a.Staged)
            {
                var re = Ui.Button("Reabrir", "\uE72C");
                re.Height = 30; re.Margin = new Thickness(0, 0, 6, 0);
                re.Click += (_, e) => { e.Handled = true; _app.Restart("meusapps"); };
                btns.Children.Add(re);
            }
            if (_app.Host.CanLaunch(a))
            {
                bool fav = App.Config.Pinned.Contains(a.Id);
                var star = Ui.IconButton(fav ? "\uE735" : "\uE734", fav ? "Tirar dos favoritos" : "Favoritar", (_, e) => { e.Handled = true; SetFavorite(a, !App.Config.Pinned.Contains(a.Id)); Refresh(); });
                if (fav) ((TextBlock)star.Content).Foreground = Ui.B("#FCD34D");
                btns.Children.Add(star);
            }
            // atualizar: botão pequeno, à direita da estrela, só quando há versão nova
            if (a.ShowUpdate)
            {
                Button up = null;
                up = Ui.IconButton("\uE896", "Atualizar", async (_, e) => { e.Handled = true; up.IsEnabled = false; await UpdateOne(a, null, null); up.IsEnabled = true; });
                ((TextBlock)up.Content).Foreground = Ui.B("#4CC2FF");
                btns.Children.Add(up);
            }
            btns.Children.Add(Ui.IconButton("\uE74D", "Excluir", (_, e) => { e.Handled = true; AskRemove(a); }));
            var more = Ui.IconButton("\uE712", "Opções", (_, e) => { e.Handled = true; OpenOptions(a); });
            more.Margin = new Thickness(2, 0, -4, 0);
            btns.Children.Add(more);
            Grid.SetColumn(btns, 2); g.Children.Add(btns);

            var card = Ui.Card(g, true, new Thickness(12, 10, 12, 10));
            card.MouseLeftButtonUp += (_, e) =>
            {
                if (FindParent<ButtonBase>(e.OriginalSource as DependencyObject) != null) return;
                if (_app.Host.CanLaunch(a)) Launch(a); else OpenOptions(a);
            };
            return card;
        }

        /// <summary>Ícone "i": ao passar o mouse, abre um vídeo curto mostrando a diferença entre as opções.</summary>
        static FrameworkElement InfoVideo(string file)
        {
            var icon = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, Margin = new Thickness(0, 0, 8, 0), Child = Ui.Icon("\uE946", 14, "#B8B8B8") };
            var path = System.IO.Path.Combine(AppContext.BaseDirectory, "videos", file);
            if (!System.IO.File.Exists(path)) return icon;
            MediaElement media = null;
            var frame = new Border
            {
                Width = 360, Height = 202, CornerRadius = new CornerRadius(8), ClipToBounds = true, Background = Ui.B("#202020"),
                BorderBrush = Ui.B("#22FFFFFF"), BorderThickness = new Thickness(1), Margin = new Thickness(12),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = 0.35 }
            };
            var shift = new TranslateTransform();
            var holder = new Grid { Children = { frame }, RenderTransform = shift, Opacity = 0 };
            var pop = new System.Windows.Controls.Primitives.Popup
            {
                Child = holder, PlacementTarget = icon, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, AllowsTransparency = true,
                HorizontalOffset = -170, VerticalOffset = 4, StaysOpen = true
            };
            icon.MouseEnter += (_, __) =>
            {
                icon.Background = Ui.B("#14FFFFFF");
                media = new MediaElement { Source = new Uri(path), LoadedBehavior = MediaState.Manual, IsMuted = true, Stretch = Stretch.UniformToFill };
                media.MediaEnded += (_, ___) => { media.Position = TimeSpan.Zero; media.Play(); };
                // o vídeo é recortado no mesmo canto arredondado da moldura (Border não recorta o filho sozinho)
                var clip = new Grid { Children = { media }, Clip = new RectangleGeometry(new Rect(0, 0, 358, 200), 7, 7) };
                frame.Child = clip;
                pop.IsOpen = true; media.Play();
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                holder.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            };
            icon.MouseLeave += (_, __) =>
            {
                icon.Background = Brushes.Transparent;
                pop.IsOpen = false;
                try { media?.Stop(); media?.Close(); } catch { }
                frame.Child = null; media = null;
            };
            return icon;
        }

        void SetFavorite(Addon a, bool on)
        {
            App.Config.Pinned.Remove(a.Id);
            if (on) App.Config.Pinned.Add(a.Id);
            App.Config.Save();
            BuildNav();
        }

        static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null) { if (d is T t) return t; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
            return null;
        }

        // opções da extensão (três pontinhos): painel lateral
        void OpenOptions(Addon a)
        {
            var dock = new DockPanel();
            var head = PanelHead(a, "Versão " + a.InstalledVersionText + (string.IsNullOrEmpty(a.SizeText) ? "" : "  ·  " + a.SizeText));
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Add(head);

            var foot = new Border { BorderBrush = Ui.B("#14FFFFFF"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(24, 16, 24, 20) };
            var del = Ui.Button("Excluir extensão", "\uE74D", null, (_, __) => AskRemove(a));
            del.HorizontalAlignment = HorizontalAlignment.Left;
            foot.Child = del;
            DockPanel.SetDock(foot, Dock.Bottom);
            dock.Children.Add(foot);

            var sp = new StackPanel { Margin = new Thickness(24, 0, 24, 20) };
            sp.Children.Add(Ui.SettingRow("Ligada", null, Ui.Switch(!App.Config.Paused.Contains(a.Id), on =>
            {
                App.Config.Paused.Remove(a.Id);
                if (!on) App.Config.Paused.Add(a.Id);
                _app.ApplySettings();
                RebuildUnderPanel();
            }), "\uE7E8"));
            if (_app.Host.CanLaunch(a))
            {
                sp.Children.Add(Ui.SettingRow("Favorito", "Aparece no menu da esquerda para abrir com um clique.", Ui.Switch(App.Config.Pinned.Contains(a.Id), on =>
                {
                    SetFavorite(a, on);
                    RebuildUnderPanel();
                }), "\uE734"));
                sp.Children.Add(Ui.SettingRow("Atalho para abrir", null, HotkeyBox(a), "\uE765"));
            }
            if (_app.Host.HasOwnSettings(a))
            {
                var more = Ui.SettingRow("Mais opções", null, Ui.Icon("\uE76C", 12, "#A8A8A8"), "\uE713");
                more.Cursor = Cursors.Hand;
                more.MouseLeftButtonUp += (_, __) =>
                {
                    if (!_app.Host.OpenOptions(a)) Toast("Não consegui abrir as opções de " + a.Title + ".");
                };
                sp.Children.Add(more);
            }
            dock.Children.Add(new ScrollViewer { Style = Ui.Res<Style>("HubScroll"), Content = sp });
            OpenPanel(dock);
        }

        // ---------------- caixa de atalho de teclado ----------------

        Button _capture;
        Addon _captureFor;

        FrameworkElement HotkeyBox(Addon a)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var box = new Button { Style = Ui.Res<Style>("HubBtn"), MinWidth = 150, Content = new TextBlock() };
            void Show()
            {
                var t = Hotkeys.Text(App.Config.Hotkeys.TryGetValue(a.Id, out var v) ? v : null);
                ((TextBlock)box.Content).Text = t ?? "Nenhum";
                ((TextBlock)box.Content).Foreground = Ui.B(t == null ? "#A8A8A8" : "#F2F2F2");
            }
            Show();
            box.Click += (_, __) =>
            {
                _capture = box; _captureFor = a;
                ((TextBlock)box.Content).Text = "Aperte as teclas...";
                ((TextBlock)box.Content).Foreground = Ui.B("#4CC2FF");
                box.Tag = (Action)Show;
            };
            sp.Children.Add(box);
            var clear = Ui.IconButton("\uE711", "Tirar o atalho", (_, __) =>
            {
                if (App.Config.Hotkeys.Remove(a.Id)) { _app.ApplySettings(); RebuildUnderPanel(); }
                _capture = null; Show();
            }, 11);
            clear.Margin = new Thickness(4, 0, -6, 0);
            sp.Children.Add(clear);
            return sp;
        }

        /// <summary>Lê a combinação apertada enquanto a caixa de atalho está esperando.</summary>
        bool HandleCapture(KeyEventArgs e)
        {
            if (_capture == null) return false;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var show = _capture.Tag as Action;
            if (key == Key.Escape) { _capture = null; show?.Invoke(); return true; }
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return true;
            var m = Keyboard.Modifiers;
            bool win = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);
            int mods = ((m & ModifierKeys.Alt) != 0 ? 1 : 0) | ((m & ModifierKeys.Control) != 0 ? 2 : 0) | ((m & ModifierKeys.Shift) != 0 ? 4 : 0) | (win ? 8 : 0);
            if ((mods & ~4) == 0) return true; // precisa de Ctrl, Alt ou Windows junto
            int vk = KeyInterop.VirtualKeyFromKey(key);
            var a = _captureFor;
            _capture = null;
            var old = App.Config.Hotkeys.TryGetValue(a.Id, out var o) ? o : null;
            App.Config.Hotkeys[a.Id] = $"{mods}:{vk}";
            var failed = _app.ApplySettings();
            if (failed.Contains(a.Id))
            {
                if (old != null) App.Config.Hotkeys[a.Id] = old; else App.Config.Hotkeys.Remove(a.Id);
                _app.ApplySettings();
                Toast("Esse atalho já é usado por outro programa.");
            }
            show?.Invoke();
            RebuildUnderPanel();
            return true;
        }

        // ======================= Configurações =======================

        bool _checking;
        string _updateStatus;

        FrameworkElement SettingsView()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Section("Atualizações"));

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            // mesma coluna de ícone das outras linhas (ícone 16 + margens 2/16)
            var logo = Ui.Logo(20); logo.Margin = new Thickness(0, 0, 14, 0); logo.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(logo);
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = "Utilo " + Updater.CurrentText, FontSize = 13.5 });
            var status = Ui.Muted(_updateStatus ?? (Updater.Ready != null ? $"A versão {Updater.Ready.Version} está pronta." : "Procura versões novas do Utilo e das extensões instaladas."));
            status.Margin = new Thickness(0, 2, 0, 0);
            info.Children.Add(status);
            Grid.SetColumn(info, 1); g.Children.Add(info);
            Button btn;
            if (Updater.Ready != null)
                btn = Ui.Button("Atualizar agora", "\uE896", "accent", (_, __) => { if (!_app.InstallUpdate()) { _updateStatus = "A atualização foi cancelada."; Refresh(); } });
            else
            {
                btn = Ui.Button(_checking ? "Procurando..." : "Procurar atualizações", "\uE895");
                btn.IsEnabled = !_checking;
                btn.Click += async (_, __) => await CheckUpdates();
            }
            Grid.SetColumn(btn, 2); g.Children.Add(btn);
            sp.Children.Add(Ui.Card(g, false, new Thickness(16, 13, 16, 13)));

            var outdated = Addon.All.Where(a => a.ShowUpdate).ToList();
            if (outdated.Count > 0)
            {
                var eg = new Grid();
                eg.ColumnDefinitions.Add(new ColumnDefinition());
                eg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                names.Children.Add(new TextBlock { Text = outdated.Count == 1 ? "1 extensão com versão nova" : $"{outdated.Count} extensões com versão nova", FontSize = 13.5 });
                var n = Ui.Muted(string.Join(", ", outdated.Select(a => a.Title)));
                n.Margin = new Thickness(0, 2, 12, 0);
                names.Children.Add(n);
                eg.Children.Add(names);
                var all = Ui.Button("Atualizar tudo", "\uE896", "accent");
                all.Click += async (_, __) => await UpdateAll(all);
                Grid.SetColumn(all, 1); eg.Children.Add(all);
                sp.Children.Add(Ui.Card(eg));
            }

            sp.Children.Add(Ui.SettingRow("Atualizar sozinho", "Procura a cada hora. As extensões se atualizam sozinhas; quando for o próprio Utilo, ele avisa.", Ui.Switch(App.Config.AutoUpdate, on =>
            {
                App.Config.AutoUpdate = on; App.Config.Save();
            }), "\uE895"));

            sp.Children.Add(Ui.Section("Geral"));
            var themes = new[] { "auto", "claro", "escuro" };
            sp.Children.Add(Ui.SettingRow("Tema", null, Ui.Segmented(new[] { "Automático", "Claro", "Escuro" }, Math.Max(0, Array.IndexOf(themes, App.Config.Theme ?? "auto")), i =>
            {
                App.Config.Theme = themes[i]; App.Config.Save();
                Dispatcher.BeginInvoke(new Action(_app.ApplyTheme), System.Windows.Threading.DispatcherPriority.Background);
            }), "\uE790"));
            {
                var seg = Ui.Segmented(new[] { "Ajustar automaticamente", "Largura máxima" }, App.Config.TrayWide ? 1 : 0, i => { App.Config.TrayWide = i == 1; App.Config.Save(); });
                var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                right.Children.Add(InfoVideo("painel-bandeja.mp4"));
                right.Children.Add(seg);
                sp.Children.Add(Ui.SettingRow("Painel da bandeja", null, right, "\uE8A9"));
            }
            sp.Children.Add(Ui.SettingRow("Iniciar com o Windows", null, Ui.Switch(App.Config.StartWithWindows, on =>
            {
                App.Config.StartWithWindows = on; _app.ApplySettings();
            }), "\uE7E8"));
            sp.Children.Add(Ui.SettingRow("Quem está usando?", "Aparece junto do aviso \"Arquivo em Uso\" do Windows para fechar o programa que está segurando.", Ui.Switch(App.Config.AvisoArquivoEmUso, on =>
            {
                App.Config.AvisoArquivoEmUso = on; _app.ApplySettings();
            }), "\uE721"));

            var exit = Ui.Button("Sair do Utilo", "\uE7E8", null, (_, __) => _app.ExitApp());
            exit.HorizontalAlignment = HorizontalAlignment.Left;
            exit.Margin = new Thickness(0, 18, 0, 0);
            sp.Children.Add(exit);
            return Page("Configurações", sp);
        }

        async Task CheckUpdates()
        {
            if (_checking) return;
            _checking = true;
            _updateStatus = "Procurando...";
            Refresh();
            try
            {
                await Addon.RefreshCatalogAsync();
                var (r, info) = await Updater.CheckAsync();
                int ext = Addon.All.Count(a => a.ShowUpdate);
                string extText = ext == 0 ? "" : ext == 1 ? " 1 extensão tem versão nova." : $" {ext} extensões têm versão nova.";
                switch (r)
                {
                    case Updater.Result.Found:
                        _updateStatus = $"Versão {info.Version} encontrada. Baixando...";
                        Refresh();
                        _updateStatus = await Updater.DownloadAsync(info) ? null : "Não consegui baixar a versão nova. Tente de novo mais tarde.";
                        break;
                    case Updater.Result.UpToDate: _updateStatus = (ext == 0 ? "Tudo em dia." : "O Utilo está em dia.") + extText; break;
                    case Updater.Result.NoReleases: _updateStatus = "Ainda não tem nenhuma versão publicada." + extText; break;
                    default: _updateStatus = "Sem conexão com a internet. Tente de novo mais tarde."; break;
                }
            }
            finally { _checking = false; if (_page == "config") Refresh(); }
        }

        async Task UpdateAll(Button b)
        {
            void Label(string t) { if (b?.Content is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock tb) tb.Text = t; }
            if (b != null) b.IsEnabled = false;
            Label("Baixando...");
            bool restart = false;
            var errors = new List<string>();
            foreach (var a in Addon.All.Where(a => a.ShowUpdate).ToList())
            {
                bool loaded = _app.Host.IsLoaded(a.Id);
                var err = await a.InstallAsync(staged: loaded);
                if (err != null) errors.Add(a.Title);
                else if (loaded) restart = true;
            }
            if (restart) { _app.Restart("config"); return; }
            _app.ApplySettings();
            _updateStatus = errors.Count == 0 ? "Extensões atualizadas." : "Não consegui atualizar: " + string.Join(", ", errors) + ".";
            Refresh();
        }

        // ======================= Sobre =======================

        FrameworkElement AboutView()
        {
            var sp = new StackPanel();
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var logo = Ui.Logo(48); logo.Margin = new Thickness(0, 0, 16, 0);
            g.Children.Add(logo);
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = "Utilo", FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = Ui.Display });
            var v = Ui.Muted("Versão " + Updater.CurrentText); v.Margin = new Thickness(0, 2, 0, 0);
            info.Children.Add(v);
            Grid.SetColumn(info, 1); g.Children.Add(info);
            var gh = Ui.Button("Ver no GitHub", "\uE71B", null, (_, __) =>
            {
                try { Process.Start(new ProcessStartInfo(Updater.RepoUrl) { UseShellExecute = true }); } catch { }
            });
            Grid.SetColumn(gh, 2); g.Children.Add(gh);
            sp.Children.Add(Ui.Card(g, false, new Thickness(18, 16, 18, 16)));

            sp.Children.Add(Ui.Section("Notas de atualização"));
            var cur = Updater.CurrentText;
            foreach (var n in ReleaseNotes.All())
            {
                var c = new StackPanel();
                var head = new StackPanel { Orientation = Orientation.Horizontal };
                head.Children.Add(new TextBlock { Text = "Versão " + n.Version, FontSize = 14, FontWeight = FontWeights.SemiBold });
                if (n.Version == cur) { var bd = Ui.Badge("Atual", "#4CC2FF"); bd.Margin = new Thickness(10, 0, 0, 0); head.Children.Add(bd); }
                c.Children.Add(head);
                foreach (var it in n.Items)
                {
                    var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                    row.ColumnDefinitions.Add(new ColumnDefinition());
                    row.Children.Add(new TextBlock { Text = "•", Foreground = Ui.B("#A8A8A8") });
                    var tb = new TextBlock { Text = it, TextWrapping = TextWrapping.Wrap, Foreground = Ui.B("#D6D6D6"), FontSize = 13, LineHeight = 19 };
                    Grid.SetColumn(tb, 1); row.Children.Add(tb);
                    c.Children.Add(row);
                }
                sp.Children.Add(Ui.Card(c, false, new Thickness(18, 14, 18, 16)));
            }
            return Page("Sobre", sp);
        }
    }
}
