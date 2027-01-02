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
using Utilo.Addons;

namespace Utilo
{
    public sealed partial class HubWindow
    {
        void AfterChange()
        {
            BuildNav();
            if (_cfgFor != null || _page == "loja" || _page == "meusapps" || _page == "config") RebuildUnderPanel();
        }

        /// <summary>Atualiza a tela que está por baixo do painel lateral, sem fechar o painel.</summary>
        void RebuildUnderPanel()
        {
            var sv = FindScroll(_view);
            double off = sv?.VerticalOffset ?? 0;
            if (_cfgFor != null && !_cfgFor.Installed) _cfgFor = null;
            var view = _cfgFor != null ? ConfigView(_cfgFor) : _page switch { "meusapps" => MyAppsView(), "config" => SettingsView(), "sobre" => AboutView(), _ => StoreView() };
            Swap(view, false, true);
            var nsv = FindScroll(view);
            if (nsv != null) { nsv.UpdateLayout(); nsv.ScrollToVerticalOffset(off); }
        }

        async Task UpdateOne(Addon a, Button b, TextBlock status)
        {
            void Label(string t) { if (b?.Content is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock tb) tb.Text = t; }
            if (_todosEstado != null) { Toast("As extensões já estão sendo atualizadas."); return; }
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
                if (_cfgFor == a) { CloseConfig(); BuildNav(); return; }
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
            foreach (var (cat, itens) in Categoria.Agrupar(mine)) list.Children.Add(Folder(cat, itens));
            return Page("Meus Apps", list, UpdateAllButton("Atualizar todos"));
        }

        /// <summary>Pasta de uma categoria: o retângulo abre e fecha para baixo mostrando as extensões dela.</summary>
        FrameworkElement Folder(Categoria cat, List<Addon> itens)
        {
            bool open = App.Config.OpenCategories.Contains(cat.Id);
            var outer = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

            var g = new Grid { MinHeight = 34 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Ui.Icon(cat.Glyph, 18, cat.Cor); ic.Width = 24; ic.Margin = new Thickness(0, 0, 12, 0);
            g.Children.Add(ic);
            var title = new TextBlock { Text = cat.Nome, FontSize = 14.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(title, 1); g.Children.Add(title);
            var count = Ui.Badge(itens.Count.ToString(), "#A8A8A8"); count.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(count, 2); g.Children.Add(count);
            var chevRot = new RotateTransform(open ? 90 : 0);
            var chev = Ui.Icon("\uE76C", 12, "#A8A8A8"); chev.RenderTransformOrigin = new Point(0.5, 0.5); chev.RenderTransform = chevRot;
            Grid.SetColumn(chev, 3); g.Children.Add(chev);
            var head = Ui.Card(g, true, new Thickness(16, 12, 16, 12));
            head.Margin = new Thickness(0);
            outer.Children.Add(head);

            var items = new StackPanel { Margin = new Thickness(18, 6, 0, 2) };
            foreach (var a in itens) items.Children.Add(AppRow(a));
            var clip = new Border { ClipToBounds = true, Child = items, Visibility = open ? Visibility.Visible : Visibility.Collapsed };
            outer.Children.Add(clip);

            // um clique = uma troca: só conta o soltar de um clique que começou na própria pasta, nunca durante a
            // animação nem logo depois de outra troca (clique duplo não abre e fecha)
            bool busy = false, pressed = false;
            DateTime last = DateTime.MinValue;
            // abrir a pasta nunca rola a página sozinho (o título "Meus Apps" e a pasta ficam onde estão)
            outer.RequestBringIntoView += (_, e) => e.Handled = true;
            head.MouseLeftButtonDown += (_, e) => { pressed = true; e.Handled = true; };
            head.MouseLeave += (_, __) => pressed = false;
            head.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (!pressed) return;
                pressed = false;
                if (busy || (DateTime.UtcNow - last).TotalMilliseconds < 350) return;
                busy = true;
                last = DateTime.UtcNow;
                bool opening = !App.Config.OpenCategories.Contains(cat.Id);
                App.Config.OpenCategories.Remove(cat.Id);
                if (opening) App.Config.OpenCategories.Add(cat.Id);
                Dispatcher.BeginInvoke(new Action(App.Config.Save), System.Windows.Threading.DispatcherPriority.Background); // grava depois, sem travar a animação
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var d = TimeSpan.FromMilliseconds(opening ? 210 : 170);
                chevRot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(opening ? 90 : 0, d) { EasingFunction = ease });
                double from = clip.Visibility == Visibility.Visible ? clip.ActualHeight : 0;
                clip.BeginAnimation(HeightProperty, null); // cancela qualquer animação anterior
                if (opening)
                {
                    clip.Height = from;
                    clip.Visibility = Visibility.Visible;
                    items.Measure(new Size(Math.Max(1, outer.ActualWidth - items.Margin.Left - items.Margin.Right), double.PositiveInfinity));
                    double h = items.DesiredSize.Height + items.Margin.Top + items.Margin.Bottom;
                    var an = new DoubleAnimation(from, h, d) { EasingFunction = ease };
                    an.Completed += (_, ___) => { clip.BeginAnimation(HeightProperty, null); clip.Height = double.NaN; busy = false; };
                    clip.BeginAnimation(HeightProperty, an);
                    // os cards aparecem suaves, um logo depois do outro (só opacidade e um deslize curto)
                    int i = 0;
                    foreach (FrameworkElement c in items.Children)
                    {
                        if (c.RenderTransform is not TranslateTransform tt) c.RenderTransform = tt = new TranslateTransform();
                        var delay = TimeSpan.FromMilliseconds(Math.Min(120, i * 25));
                        tt.Y = 0;
                        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, 0, TimeSpan.FromMilliseconds(180 + delay.TotalMilliseconds)) { EasingFunction = ease });
                        var fade = new DoubleAnimationUsingKeyFrames();
                        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(delay)));
                        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(delay + TimeSpan.FromMilliseconds(160))));
                        c.BeginAnimation(OpacityProperty, fade);
                        i++;
                    }
                }
                else
                {
                    var an = new DoubleAnimation(from, 0, d) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
                    an.Completed += (_, ___) => { clip.Visibility = Visibility.Collapsed; clip.BeginAnimation(HeightProperty, null); clip.Height = double.NaN; busy = false; };
                    clip.BeginAnimation(HeightProperty, an);
                }
            };
            return outer;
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
            if (a.ShowUpdate)
            {
                Button up = null;
                up = Ui.IconButton("\uE896", "Atualizar", async (_, e) => { e.Handled = true; up.IsEnabled = false; await UpdateOne(a, null, null); up.IsEnabled = true; });
                ((TextBlock)up.Content).Foreground = Ui.B("#4CC2FF");
                btns.Children.Add(up);
            }
            // um botão só: abre a ferramenta (quadrado com a seta para fora); sem tela própria, liga ou pausa
            Button go;
            if (_app.Host.CanLaunch(a))
                go = Ui.IconButton("\uE8A7", "Abrir extensão", (_, e) => { e.Handled = true; Launch(a); });
            else
            {
                go = Ui.IconButton(paused ? "\uE768" : "\uE769", paused ? "Ativar" : "Pausar", (_, e) =>
                {
                    e.Handled = true;
                    bool on = App.Config.Paused.Contains(a.Id);
                    App.Config.Paused.Remove(a.Id);
                    if (!on) App.Config.Paused.Add(a.Id);
                    _app.ApplySettings();
                    RebuildUnderPanel();
                });
            }
            go.Margin = new Thickness(2, 0, -4, 0);
            btns.Children.Add(go);
            Grid.SetColumn(btns, 2); g.Children.Add(btns);

            var card = Ui.Card(g, true, new Thickness(12, 10, 12, 10));
            card.MouseLeftButtonUp += (_, e) =>
            {
                if (FindParent<ButtonBase>(e.OriginalSource as DependencyObject) != null) return;
                e.Handled = true;
                OpenConfig(a);
            };
            return card;
        }

        // ======================= tela da extensão (entra pela direita) =======================

        Addon _cfgFor;
        double _cfgVolta;   // onde a tela de antes (Loja ou Meus Apps) estava rolada
        VideoDePrevia _cfgVideo;

        /// <summary>Abre a tela da extensão (pedido de fora, como a engrenagem do painel dela).</summary>
        public void ShowConfig(Addon a)
        {
            if (a == null || !a.Installed) return;
            OpenConfig(a);
        }

        void OpenConfig(Addon a)
        {
            if (_cfgFor == a) return;
            ClosePanel(true);
            _cfgVolta = FindScroll(_view)?.VerticalOffset ?? 0;
            _cfgFor = a;
            Swap(ConfigView(a), true, true);
        }

        void CloseConfig()
        {
            if (_cfgFor == null) return;
            _cfgFor = null;
            StopConfigVideo();
            var tela = _page == "loja" ? StoreView() : MyAppsView();
            Swap(tela, true, false);
            if (FindScroll(tela) is { } sv) { sv.UpdateLayout(); sv.ScrollToVerticalOffset(_cfgVolta); }
        }

        void StopConfigVideo()
        {
            _cfgVideo?.Soltar();
            _cfgVideo = null;
        }

        FrameworkElement ConfigView(Addon a)
        {
            StopConfigVideo();
            var sp = new StackPanel { Margin = new Thickness(36, 20, 36, 32) };

            // voltar + nome
            var head = new Grid { Margin = new Thickness(-8, 0, 0, 18) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var back = Ui.IconButton("\uE72B", "Voltar", (_, __) => CloseConfig());
            back.Margin = new Thickness(0, 0, 8, 0);
            head.Children.Add(back);
            var title = Ui.Title(a.Title, 24); title.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(title, 1); head.Children.Add(title);
            bool paused = App.Config.Paused.Contains(a.Id);
            var stBadge = Ui.Badge(paused ? "Pausada" : "Ligada", paused ? "#FFB04C" : "#6CCB5F");
            Grid.SetColumn(stBadge, 2); head.Children.Add(stBadge);
            sp.Children.Add(head);

            // prévia: o vídeo da extensão em loop (sem vídeo, a capa com o ícone dela)
            // a faixa é larga e corta o vídeo: nestas, o que importa (a neve em cima da barra, o relógio, a página, os controles) não fica no alto
            (double altura, double? sobra) = a.Id switch { "clima" => (240, 0), "mesalimpa" => (288, .128), "docs" => (240, .42), "pdf" => (240, .55), "fotos" => (240, .3), "brilho" => (240, .5), "rgb" => (240, .35), "record" => (240, .24), "desligar" => (240, .4), "synth" => (240, .3), _ => (240, (double?)null) };
            var inner = new Grid();
            inner.Children.Add(Poster(a, 54, sobra));
            var frame = new Border { Height = altura, CornerRadius = new CornerRadius(8), Borda = Bordas.Cartao, BorderThickness = new Thickness(1), Child = inner, Background = Ui.B("#1A1A1A") };
            frame.SizeChanged += (_, e) => inner.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, e.NewSize.Width - 2), Math.Max(0, e.NewSize.Height - 2)), 7, 7);
            inner.Children.Add(_cfgVideo = new VideoDePrevia(a));
            Enquadrar(_cfgVideo, sobra);
            _cfgVideo.Tocar();
            sp.Children.Add(frame);

            // o que ela faz e como usar
            var about = new StackPanel();
            about.Children.Add(Ui.Descricao(a.Details));
            if (!string.IsNullOrEmpty(a.Shortcut))
            {
                var how = Ui.Muted("Como usar: " + a.Shortcut); how.Margin = new Thickness(0, 8, 0, 0);
                about.Children.Add(how);
            }
            var ver = Ui.Muted("Versão " + a.InstalledVersionText + (string.IsNullOrEmpty(a.SizeText) ? "" : "  ·  " + a.SizeText)); ver.Margin = new Thickness(0, 8, 0, 0);
            about.Children.Add(ver);
            var aboutCard = Ui.Card(about, false, new Thickness(18, 14, 18, 14)); aboutCard.Margin = new Thickness(0, 12, 0, 0);
            sp.Children.Add(aboutCard);

            sp.Children.Add(Ui.Section("Geral"));
            sp.Children.Add(Ui.SettingRow("Ligada", null, Ui.Switch(!paused, on =>
            {
                App.Config.Paused.Remove(a.Id);
                if (!on) App.Config.Paused.Add(a.Id);
                _app.ApplySettings();
                RebuildUnderPanel();
                if (on && a.Id == "sound") PrepararSom(true);
            }), "\uE7E8"));
            if (a.TemJanela) sp.Children.Add(LinhaDoTema(System.IO.Path.GetFileNameWithoutExtension(a.Assembly)));
            if (_app.Host.CanLaunch(a))
            {
                sp.Children.Add(Ui.SettingRow("Favorito", "Aparece no menu da esquerda para abrir com um clique.", Ui.Switch(App.Config.Pinned.Contains(a.Id), on =>
                {
                    SetFavorite(a, on);
                }), "\uE734"));
                if (!_app.Host.AtalhoProprio(a)) sp.Children.Add(Ui.SettingRow("Atalho para abrir", null, HotkeyBox(a.Id), "\uE765"));
            }

            // as opções da própria extensão: aqui dentro quando ela sabe se mostrar; senão, abre a tela dela
            var own = paused ? null : _app.Host.Embed(a);
            if (own != null)
            {
                sp.Children.Add(Ui.Section("Configurações da extensão"));
                own.Margin = new Thickness(0);
                AddonTheme.Parte(own);
                sp.Children.Add(own);
            }
            else if (_app.Host.HasOwnSettings(a))
            {
                sp.Children.Add(Ui.Section("Configurações da extensão"));
                var more = Ui.SettingRow("Abrir as configurações", null, Ui.Icon("\uE8A7", 13, "#A8A8A8"), "\uE713");
                more.Cursor = Cursors.Hand;
                more.MouseLeftButtonUp += (_, __) => { if (!_app.Host.OpenOptions(a)) Toast(_app.Host.Blocked(a) ?? "Não consegui abrir as opções de " + a.Title + "."); };
                sp.Children.Add(more);
            }

            var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 22, 0, 0) };
            if (a.Staged)
            {
                var re = Ui.Button("Reabrir o Utilo", "\uE72C", "accent", (_, __) => _app.Restart("meusapps"));
                re.Margin = new Thickness(0, 0, 8, 0);
                foot.Children.Add(re);
            }
            else if (a.ShowUpdate)
            {
                Button up = null;
                up = Ui.Button("Atualizar", "\uE896", "accent", async (_, __) => await UpdateOne(a, up, null));
                up.Margin = new Thickness(0, 0, 8, 0);
                foot.Children.Add(up);
            }
            foot.Children.Add(Ui.Button("Excluir extensão", "\uE74D", null, (_, __) => AskRemove(a)));
            sp.Children.Add(foot);

            var sv = new ScrollViewer { Style = Ui.Res<Style>("HubScroll"), Content = sp };
            // só o vídeo desta tela: a que entrou no lugar já tem o dela tocando
            var video = _cfgVideo;
            sv.Unloaded += (_, __) => { if (_host.Children.Contains(sv)) return; video.Soltar(); if (_cfgVideo == video) _cfgVideo = null; };
            return sv;
        }

        /// <summary>Ícone "i": ao passar o mouse, abre um vídeo curto mostrando a diferença entre as opções.</summary>
        static FrameworkElement InfoVideo(string file)
        {
            var icon = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Margin = new Thickness(0, 0, 8, 0), Child = Ui.Icon("\uE946", 14, "#B8B8B8") };
            var path = System.IO.Path.Combine(AppContext.BaseDirectory, "videos", file);
            if (!System.IO.File.Exists(path)) return icon;
            MediaElement media = null;
            var frame = new Border
            {
                Width = 360, Height = 202, CornerRadius = new CornerRadius(8), ClipToBounds = true, Background = Ui.B("#202020"),
                Borda = Bordas.Janela, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 10)      // o espaço em que ele sobe ao aparecer
            };
            var shift = new TranslateTransform();
            var holder = new Grid { Children = { frame }, RenderTransform = shift, Opacity = 0 };
            var pop = new System.Windows.Controls.Primitives.Popup
            {
                Child = holder, PlacementTarget = icon, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, AllowsTransparency = true,
                HorizontalOffset = -158, VerticalOffset = 2, StaysOpen = true
            };
            Utilo.Addons.SemSombra.Vestir(pop);
            icon.MouseEnter += (_, __) =>
            {
                Utilo.Addons.Hover.Fundo(icon, Ui.B("#14FFFFFF"));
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
            void Sair()
            {
                Utilo.Addons.Hover.Fundo(icon, Brushes.Transparent);
                pop.IsOpen = false;
                try { media?.Stop(); media?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                frame.Child = null; media = null;
            }
            icon.MouseLeave += (_, __) => Sair();
            // a tela trocou ou a janela sumiu com o mouse ainda em cima: o MouseLeave não vem
            icon.IsVisibleChanged += (_, __) => { if (!icon.IsVisible && media != null) Sair(); };
            return icon;
        }

        void SetFavorite(Addon a, bool on)
        {
            App.Config.Pinned.Remove(a.Id);
            if (on) App.Config.Pinned.Add(a.Id);
            App.Config.Save();
            BuildNav();
            FavoritosMudaram?.Invoke();
        }

        static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null) { if (d is T t) return t; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
            return null;
        }

        // ---------------- caixa de atalho de teclado ----------------

        Button _capture;
        string _captureFor;

        internal FrameworkElement HotkeyBox(string id)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var box = new Button { Style = Ui.Res<Style>("HubBtn"), MinWidth = 150, Content = new TextBlock() };
            void Show()
            {
                var t = Hotkeys.Text(App.Config.Hotkeys.TryGetValue(id, out var v) ? v : null);
                ((TextBlock)box.Content).Text = t ?? "Nenhum";
                ((TextBlock)box.Content).Foreground = Ui.B(t == null ? "#A8A8A8" : "#F2F2F2");
            }
            Show();
            box.Click += (_, __) =>
            {
                if (_capture == box) { CancelCapture(); return; }
                CancelCapture();
                _capture = box; _captureFor = id;
                ((TextBlock)box.Content).Foreground = Ui.B("#4CC2FF");
                box.Tag = (Action)Show;
                // as teclas vêm do gancho de gravação (pega até Win + letra, que nunca chegaria na janela)
                Utilo.Addons.Gravador.Iniciar(
                    t => { if (_capture == box) ((TextBlock)box.Content).Text = t; },
                    (mods, vk) => { if (_capture == box) Capturado(mods, vk); },
                    () => { if (_capture == box) { _capture = null; Show(); } });
            };
            sp.Children.Add(box);
            var clear = Ui.IconButton("\uE711", "Tirar o atalho", (_, __) =>
            {
                if (App.Config.Hotkeys.Remove(id)) { _app.ApplySettings(); RebuildUnderPanel(); }
                _capture = null; Show();
            }, 11);
            clear.Margin = new Thickness(4, 0, -6, 0);
            sp.Children.Add(clear);
            return sp;
        }

        /// <summary>Sai da gravação do atalho sem mudar nada (Esc, clique fora, janela perdeu o foco).</summary>
        void CancelCapture()
        {
            if (_capture == null) return;
            var show = _capture.Tag as Action;
            _capture = null;
            Utilo.Addons.Gravador.Parar();
            show?.Invoke();
        }

        /// <summary>Clique fora da caixa que está gravando cancela a gravação.</summary>
        void CaptureMouseDown(MouseButtonEventArgs e)
        {
            if (_capture == null) return;
            for (var d = e.OriginalSource as DependencyObject; d != null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d == _capture) return;
            CancelCapture();
        }

        /// <summary>Enquanto grava, as teclas não fazem mais nada na janela (vêm todas pelo gancho).</summary>
        bool HandleCapture(KeyEventArgs e)
        {
            if (_capture == null) return false;
            e.Handled = true;
            return true;
        }

        /// <summary>A combinação gravada: confere, registra e, se o Windows recusar, volta à anterior e avisa.</summary>
        void Capturado(int mods, int vk)
        {
            var show = _capture?.Tag as Action;
            var a = _captureFor;
            _capture = null;
            string erro = Utilo.Addons.Teclado.Proibido(mods, vk)
                ?? ((mods & ~4) == 0 ? "Use Ctrl, Alt ou Win junto com outra tecla." : null);
            if (erro != null) { Toast(erro); show?.Invoke(); return; }
            var old = App.Config.Hotkeys.TryGetValue(a, out var o) ? o : null;
            App.Config.Hotkeys[a] = $"{mods}:{vk}";
            var failed = _app.ApplySettings();
            if (failed.Contains(a))
            {
                if (old != null) App.Config.Hotkeys[a] = old; else App.Config.Hotkeys.Remove(a);
                _app.ApplySettings();
                Toast("Esse atalho já é usado por outro programa.");
            }
            show?.Invoke();
            RebuildUnderPanel();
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
            var status = Ui.Muted(_updateStatus ?? (Updater.Ready != null ? $"A versão {Updater.Ready.Version} já está baixada e pronta para instalar." : Updater.Disponivel != null ? $"A versão {Updater.Disponivel.Version} está disponível." : "Procura versões novas do Utilo e das extensões instaladas."));
            status.Margin = new Thickness(0, 2, 0, 0);
            info.Children.Add(status);
            Grid.SetColumn(info, 1); g.Children.Add(info);
            Button btn;
            if ((Updater.Ready ?? Updater.Disponivel) is { } nova)
            {
                btn = Ui.Button(_atualizando ? "Baixando..." : "Atualizar agora", "\uE896", "accent");
                btn.IsEnabled = !_atualizando;
                btn.Click += async (_, __) => await Atualizar(nova);
            }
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
                var all = UpdateAllButton("Atualizar todos");
                Grid.SetColumn(all, 1); eg.Children.Add(all);
                sp.Children.Add(Ui.Card(eg));
            }

            sp.Children.Add(Ui.SettingRow("Atualizar sozinho", "Procura ao ligar o PC e a cada hora. As extensões se atualizam sozinhas; quando for o próprio Utilo, ele pergunta.", Ui.Switch(App.Config.AutoUpdate, on =>
            {
                App.Config.AutoUpdate = on; App.Config.Save();
            }), "\uE895"));

            sp.Children.Add(Ui.Section("Geral"));
            sp.Children.Add(LinhaDoTema(ThemeKit.Dona));
            {
                var seg = Ui.Segmented(new[] { "Ajustar automaticamente", "Largura máxima" }, App.Config.TrayWide ? 1 : 0, i => { App.Config.TrayWide = i == 1; App.Config.Save(); });
                var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                right.Children.Add(InfoVideo("painel-bandeja.mp4"));
                right.Children.Add(seg);
                sp.Children.Add(Ui.SettingRow("Painel da bandeja", null, right, "\uE8A9"));
                AtalhosDaBandeja(sp);
            }
            sp.Children.Add(Ui.SettingRow("Abrir menu rápido por atalho", null, Ui.Switch(App.Config.MenuHotkey, on =>
            {
                App.Config.MenuHotkey = on;
                var failed = _app.ApplySettings();
                if (on && failed.Contains(App.MenuHotkeyId)) Toast("Esse atalho já é usado por outro programa.");
                Refresh();
            }), "\uE765"));
            if (App.Config.MenuHotkey)
                sp.Children.Add(Ui.SettingRow("Atalho do menu rápido", null, HotkeyBox(App.MenuHotkeyId), "\uE92E"));
            sp.Children.Add(Ui.SettingRow("Iniciar com o Windows", null, Ui.Switch(App.Config.StartWithWindows, on =>
            {
                App.Config.StartWithWindows = on; _app.ApplySettings();
                Inicio.Acertar(App.Config, pelaPessoa: true);
                Refresh();
            }), "\uE7E8"));
            if (App.Config.StartWithWindows)
                sp.Children.Add(Ui.SettingRow("Inicialização rápida com o Windows", "Abre assim que você entra no Windows, sem esperar a fila dos outros programas.", Ui.Switch(App.Config.InicioRapido, on =>
                {
                    App.Config.InicioRapido = on; _app.ApplySettings();
                    Inicio.Acertar(App.Config, pelaPessoa: true);
                }), "\uE945"));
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

        /// <summary>Automático, Escuro ou Claro: o do Utilo ou o das janelas de uma extensão (o mesmo da engrenagem delas).</summary>
        FrameworkElement LinhaDoTema(string dona)
        {
            int agora = Math.Max(0, Array.FindIndex(ThemeKit.Temas, t => t.Id == ThemeKit.De(dona)));
            return Ui.SettingRow("Tema", null, Ui.Segmented(ThemeKit.Temas.Select(t => t.Nome).ToArray(), agora, i =>
                Dispatcher.BeginInvoke(new Action(() => _app.EscolherTema(dona, ThemeKit.Temas[i].Id)), System.Windows.Threading.DispatcherPriority.Background)), "\uE790");
        }

        /// <summary>
        /// Quais extensões aparecem no menu rápido da barra e em que ordem. Padrão do Utilo: todas as ligadas.
        /// Personalizado: só as marcadas (as outras continuam ligadas e rodando, só somem do menu), na ordem escolhida.
        /// </summary>
        void AtalhosDaBandeja(StackPanel sp)
        {
            var cfg = App.Config;
            var lista = new StackPanel();
            var seg = Ui.Segmented(new[] { "Padrão do Utilo (recomendado)", "Personalizado" }, cfg.TrayModo == "favoritos" ? 1 : 0, i =>
            {
                cfg.TrayModo = i == 1 ? "favoritos" : "padrao";
                // primeira vez no personalizado: começa com tudo marcado (nada some sem a pessoa tirar)
                if (i == 1 && cfg.TrayFavoritos == null) cfg.TrayFavoritos = TrayLauncher.Candidatas(cfg).Select(a => a.Id).ToList();
                cfg.Save();
                Montar();
            });
            sp.Children.Add(Ui.SettingRow("Atalhos do menu rápido", null, seg, "\uE734"));
            sp.Children.Add(lista);

            void Montar()
            {
                lista.Children.Clear();
                if (cfg.TrayModo != "favoritos") return;
                var apps = TrayLauncher.Candidatas(cfg);
                var linhas = new StackPanel();
                for (int i = 0; i < apps.Count; i++)
                {
                    var a = apps[i];
                    int idx = i;
                    var g = new Grid { Margin = new Thickness(0, i == 0 ? 0 : 2, 0, 0), MinHeight = 36 };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition());
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var ic = Ui.AppIcon(a, 24);
                    ic.VerticalAlignment = VerticalAlignment.Center;
                    ic.Margin = new Thickness(0, 0, 12, 0);
                    g.Children.Add(ic);
                    var nome = new TextBlock { Text = a.Title, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                    Grid.SetColumn(nome, 1); g.Children.Add(nome);
                    var setas = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 12, 0) };
                    var sobe = Ui.IconButton("\uE70E", "Mover para cima", (_, __) => Mover(apps, idx, -1), 12);
                    var desce = Ui.IconButton("\uE70D", "Mover para baixo", (_, __) => Mover(apps, idx, 1), 12);
                    sobe.IsEnabled = idx > 0; desce.IsEnabled = idx < apps.Count - 1;
                    sobe.Opacity = sobe.IsEnabled ? 1 : 0.35; desce.Opacity = desce.IsEnabled ? 1 : 0.35;
                    setas.Children.Add(sobe); setas.Children.Add(desce);
                    Grid.SetColumn(setas, 2); g.Children.Add(setas);
                    var sw = Ui.Switch(cfg.TrayFavoritos?.Contains(a.Id) != false, on =>
                    {
                        cfg.TrayFavoritos ??= apps.Select(x => x.Id).ToList();
                        cfg.TrayFavoritos.Remove(a.Id);
                        if (on) cfg.TrayFavoritos.Add(a.Id);
                        cfg.Save();
                    });
                    sw.ToolTip = "Mostrar no menu rápido";
                    sw.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(sw, 3); g.Children.Add(sw);
                    linhas.Children.Add(g);
                }
                lista.Children.Add(Ui.Card(linhas, false, new Thickness(16, 10, 16, 10)));
            }

            void Mover(List<Addon> apps, int i, int d)
            {
                int j = i + d;
                if (j < 0 || j >= apps.Count) return;
                var ids = apps.Select(a => a.Id).ToList();
                (ids[i], ids[j]) = (ids[j], ids[i]);
                cfg.TrayOrdem = ids;
                cfg.Save();
                Montar();
            }

            Montar();
        }

        bool _atualizando;

        async Task Atualizar(UpdateInfo info)
        {
            if (_atualizando) return;
            _atualizando = Updater.Ready == null;       // já baixada: vai direto para o instalador
            if (_atualizando) { _updateStatus = $"Baixando a versão {info.Version}..."; Refresh(); }
            var erro = await _app.AtualizarAsync(info, null);
            if (erro == null) return;
            _atualizando = false;
            _updateStatus = erro;
            if (_page == "config") Refresh();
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
                        _updateStatus = await Updater.DownloadAsync(info) ? null : Updater.Erro;
                        break;
                    case Updater.Result.UpToDate: _updateStatus = (ext == 0 ? "Tudo em dia." : "O Utilo está em dia.") + extText; break;
                    case Updater.Result.NoReleases: _updateStatus = "Ainda não tem nenhuma versão publicada." + extText; break;
                    default: _updateStatus = "Sem conexão com a internet. Tente de novo mais tarde."; break;
                }
            }
            finally { _checking = false; if (_page == "config") Refresh(); }
        }

        /// <summary>O que o "Atualizar todos" está fazendo agora (null: parado). Vale para a janela nova quando o tema troca no meio.</summary>
        static string _todosEstado;
        Button _todosBtn;

        /// <summary>
        /// Um botão só para todas as extensões: em destaque quando há versão nova (ou já baixada, esperando reabrir).
        /// Sem nada pendente, o clique procura versões novas.
        /// </summary>
        Button UpdateAllButton(string text)
        {
            bool pending = Addon.All.Any(a => a.ShowUpdate || (a.Installed && a.Staged));
            var b = Ui.Button(_todosEstado ?? text, "\uE896", pending ? "accent" : null, async (_, __) => await UpdateAll());
            b.IsEnabled = _todosEstado == null && !Addon.Settling;
            return _todosBtn = b;
        }

        void UpdateAllState(string text)
        {
            _todosEstado = text;
            if (text == null || _todosBtn == null) return; // ao terminar, a tela é refeita
            _todosBtn.IsEnabled = false;
            if (_todosBtn.Content is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock tb) tb.Text = text;
        }

        /// <summary>Baixa todas as versões novas e só então reabre o Utilo, uma vez, para as que estavam em uso.</summary>
        async Task UpdateAll()
        {
            if (_todosEstado != null || Addon.Settling) return;
            bool online = false;
            int done = 0;
            var errors = new List<string>();
            UpdateAllState("Procurando...");
            try
            {
                online = await Addon.RefreshCatalogAsync();
                var list = Addon.All.Where(a => a.UpdateAvailable).OrderBy(a => a.Title, StringComparer.CurrentCulture).ToList();
                for (int i = 0; i < list.Count; i++)
                {
                    var a = list[i];
                    UpdateAllState($"Atualizando {i + 1} de {list.Count}...");
                    var err = await a.UpdateAsync(staged: _app.Host.IsLoaded(a.Id));
                    Log.Write("atualizar todos, " + a.Id + ": " + (err ?? "ok"));
                    if (err == null) done++; else errors.Add(a.Title);
                }
                if (done > 0) _app.ApplySettings();
            }
            finally { UpdateAllState(null); }

            bool staged = Addon.All.Any(a => a.Installed && a.Staged);
            string result = errors.Count > 2 ? $"Não consegui atualizar {errors.Count} extensões. Tente de novo."
                : errors.Count > 0 ? "Não consegui atualizar: " + string.Join(", ", errors) + "."
                : done > 0 || staged ? "Extensões atualizadas."
                : online ? "Todas as extensões estão em dia." : "Sem conexão com a internet. Tente de novo mais tarde.";
            _updateStatus = result;
            _app.RefreshHub();
            // com falha não reabre: o recado sumiria, e as que baixaram já mostram "Reabrir"
            if (staged && errors.Count == 0 && _app.HubVisible) { _app.Restart(_page == "config" ? "config" : "meusapps"); return; }
            Toast(result);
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
                try { Process.Start(new ProcessStartInfo(Updater.RepoUrl) { UseShellExecute = true }); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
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
