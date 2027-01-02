using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Utilo.Addons;
using Path = System.Windows.Shapes.Path;

namespace Utilo
{
    /// <summary>
    /// Janela principal do Utilo (estilo Arca + PowerToys): menu lateral retrátil com Loja, Meus Apps, favoritos,
    /// Configurações e Sobre. As telas trocam deslizando e os detalhes abrem num painel que entra pela direita.
    /// </summary>
    public sealed partial class HubWindow : Window
    {
        const double NavCollapsed = 68;
        static readonly string[] Order = { "loja", "meusapps", "config", "sobre" };

        readonly App _app;
        readonly Grid _frame = new();
        readonly TextBlock _pageTitle = new();
        readonly Border _nav = new() { ClipToBounds = true };
        readonly StackPanel _navTop = new(), _navPins = new(), _navBottom = new();
        readonly Grid _host = new() { ClipToBounds = true };
        readonly Grid _overlay = new() { Visibility = Visibility.Collapsed };
        readonly Border _dim = new() { Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)), Opacity = 0 };
        readonly Border _panel = new();
        readonly ContentControl _panelHost = new() { Focusable = false };
        readonly Grid _dialogLayer = new() { Visibility = Visibility.Collapsed };
        readonly Button _maxBtn;
        string _page;
        FrameworkElement _view;

        public HubWindow(App app)
        {
            _app = app;
            Title = "Utilo";
            MinWidth = 760; MinHeight = 520;
            // tamanho ao abrir: ~81% da largura e ~83% da altura da área livre da tela (sem a barra), centralizada;
            // um tamanho escolhido à mão depois disso (formato 2) é lembrado, se ainda couber na tela
            var wa = SystemParameters.WorkArea;
            double w = Math.Round(wa.Width * 0.81), h = Math.Round(wa.Height * 0.83);
            var cfg = App.Config;
            if (cfg.HubSizeVer == 2 && cfg.HubW >= MinWidth && cfg.HubH >= MinHeight && cfg.HubW <= wa.Width && cfg.HubH <= wa.Height) { w = cfg.HubW; h = cfg.HubH; }
            Width = Math.Max(MinWidth, Math.Min(w, wa.Width)); Height = Math.Max(MinHeight, Math.Min(h, wa.Height));
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = wa.Left + (wa.Width - Width) / 2; Top = wa.Top + (wa.Height - Height) / 2;
            Background = Ui.B("#202020");
            FontFamily = Ui.Font; FontSize = 13; Foreground = Ui.B("#F2F2F2");
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/utilo.ico")); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(-1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });

            _frame.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            _frame.RowDefinitions.Add(new RowDefinition());

            // barra de título
            var bar = new DockPanel { LastChildFill = true };
            var caps = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(caps, Dock.Right);
            caps.Children.Add(Caption(Simbolo.Minimizar, (_, __) => WindowState = WindowState.Minimized));
            _maxBtn = Caption("\uE922", (_, __) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            caps.Children.Add(_maxBtn);
            var close = Caption(Simbolo.FecharJanela, (_, __) => HideHub());
            close.Tag = "close";
            caps.Children.Add(close);
            bar.Children.Add(caps);
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(Ui.Logo(16));
            brand.Children.Add(new TextBlock { Text = "Utilo", FontSize = 12, Foreground = Ui.B("#E8E8E8"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            bar.Children.Add(brand);
            _frame.Children.Add(bar);
            // o título da página: centralizado na largura toda da barra (não só no espaço que sobra ao lado dos botões),
            // sem receber o mouse: arrastar e o clique duplo continuam movendo e maximizando a janela
            _pageTitle.FontSize = 13; _pageTitle.FontWeight = FontWeights.SemiBold; _pageTitle.FontFamily = Ui.Font;
            _pageTitle.Foreground = Ui.B("#E8E8E8");
            _pageTitle.HorizontalAlignment = HorizontalAlignment.Center; _pageTitle.VerticalAlignment = VerticalAlignment.Center;
            _pageTitle.IsHitTestVisible = false;
            _frame.Children.Add(_pageTitle);

            // corpo: menu + conteúdo
            var body = new Grid();
            Grid.SetRow(body, 1);
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            body.ColumnDefinitions.Add(new ColumnDefinition());
            _nav.Width = NavCollapsed;
            var navDock = new DockPanel { Margin = new Thickness(6, 0, 6, 8) };
            DockPanel.SetDock(_navTop, Dock.Top);
            DockPanel.SetDock(_navBottom, Dock.Bottom);
            navDock.Children.Add(_navTop);
            navDock.Children.Add(_navBottom);
            var pinScroll = new ScrollViewer { Style = Ui.Res<Style>("HubScroll"), Content = _navPins };
            navDock.Children.Add(pinScroll);
            _nav.Child = navDock;
            body.Children.Add(_nav);

            var content = new Border { CornerRadius = new CornerRadius(8, 0, 0, 0), Background = Ui.B("#4C3A3A3A"), Borda = Bordas.Cartao, BorderThickness = new Thickness(1, 1, 0, 0), ClipToBounds = true };
            Grid.SetColumn(content, 1);
            var stack = new Grid();
            stack.Children.Add(_host);
            // painel lateral (detalhes da Loja e opções em Meus Apps)
            _dim.MouseLeftButtonDown += (_, __) => ClosePanel();
            _overlay.Children.Add(_dim);
            _panel.HorizontalAlignment = HorizontalAlignment.Right;
            _panel.Background = Ui.B("#F2272727");
            _panel.Borda = Bordas.Janela;
            _panel.BorderThickness = new Thickness(1, 0, 0, 0);
            _panel.RenderTransform = new TranslateTransform();
            _panel.Child = _panelHost;
            _overlay.Children.Add(_panel);
            stack.Children.Add(_overlay);
            stack.Children.Add(_expandLayer);
            stack.Children.Add(_dialogLayer);
            content.Child = stack;
            body.Children.Add(content);
            _frame.Children.Add(body);
            Content = _frame;

            SizeChanged += (_, __) => FitPanel();
            SourceInitialized += (_, __) => ApplyBackdrop(new WindowInteropHelper(this).Handle);
            StateChanged += (_, __) =>
            {
                _frame.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
                ((TextBlock)_maxBtn.Content).Text = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
                AtualizarVideos();
            };
            IsVisibleChanged += (_, __) => AtualizarVideos();
            Closing += (_, e) => { if (_disposed) return; e.Cancel = true; HideHub(); };
            PreviewKeyDown += OnKey;
            PreviewMouseDown += (_, e) => CaptureMouseDown(e);
            Deactivated += (_, __) => CancelCapture();
            Utilo.Addons.SmoothWheel.Attach(this);
            BuildNav();
        }

        // ---------------- janela ----------------

        Button Caption(string glyph, RoutedEventHandler click)
        {
            var b = new Button { Style = Ui.Res<Style>("HubCaptionBtn"), Content = Ui.Icon(glyph, 10) };
            b.Click += click;
            return b;
        }

        public void BringUp(string page)
        {
            _dormir?.Stop();
            if (page != null || _page == null) Go(page ?? "loja", animate: _page != null && IsVisible && _view != null);
            else if (!IsVisible) Refresh(); // estava escondida: mostra o estado de agora
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            // a troca de tema pode ter deixado ShowActivated = false; com a janela maximizada o WPF
            // recusa o Show() e a tela nunca mais abria pela bandeja
            ShowActivated = true;
            Show();
            Activate();
            Utilo.Addons.RenderKit.Frente(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        }

        /// <summary>Troca de tema com o Utilo aberto: a janela nova aparece no lugar da antiga sem roubar o foco
        /// (nem piscar na barra de tarefas). Só fica ativa se a antiga estava.</summary>
        public void ShowQuietly(string page, bool active, bool minimized)
        {
            Go(page ?? "loja", animate: false);
            // maximizada exige ShowActivated = true (senão o WPF lança exceção)
            ShowActivated = active || WindowState == WindowState.Maximized;
            if (minimized) WindowState = WindowState.Minimized;
            Show();
            if (active) Activate();
            ShowActivated = true;
        }

        bool _disposed;
        public string CurrentPage => _page;

        /// <summary>Fecha de verdade (troca de tema: uma janela nova toma o lugar desta).</summary>
        public void Dispose() { _disposed = true; Close(); }

        public void TakePlaceOf(HubWindow old)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            var r = old.RestoreBounds.IsEmpty ? new Rect(old.Left, old.Top, old.Width, old.Height) : old.RestoreBounds;
            Left = r.Left; Top = r.Top; Width = r.Width; Height = r.Height;
            if (old.WindowState == WindowState.Maximized) WindowState = WindowState.Maximized;
        }

        DispatcherTimer _dormir;

        /// <summary>Janela à vista (nem escondida nem minimizada): só assim os vídeos tocam.</summary>
        internal bool VideosAtivos => IsVisible && WindowState != WindowState.Minimized;

        /// <summary>Fecha os vídeos da tela atual (memória e decodificador voltam na hora) ou abre de novo os que ainda estão nela.</summary>
        void AtualizarVideos()
        {
            bool tocar = VideosAtivos;
            foreach (var v in new[] { _expandVideo, _cfgVideo })
                if (tocar) v?.Tocar(); else v?.Soltar();
            EscolherVitrine();
        }

        void HideHub()
        {
            ClosePanel(true);
            CloseExpand(true);
            CloseDialog();
            LembrarTamanho();
            Hide();
            // escondida por um tempo: solta as telas montadas (vídeos, imagens, cards) e devolve a memória;
            // ao abrir de novo, a página é montada outra vez
            _dormir ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            _dormir.Tick -= Dormir; _dormir.Tick += Dormir;
            _dormir.Stop(); _dormir.Start();
        }

        void Dormir(object s, EventArgs e)
        {
            _dormir.Stop();
            if (IsVisible || _disposed) return;
            StopConfigVideo();
            _host.Children.Clear();
            _view = null;
            Memoria.Aliviar();
        }

        /// <summary>Tamanho mudado à mão: lembra para a próxima vez (só se for diferente do padrão).</summary>
        void LembrarTamanho()
        {
            if (WindowState != WindowState.Normal) return;
            var wa = SystemParameters.WorkArea;
            double dw = Math.Round(wa.Width * 0.81), dh = Math.Round(wa.Height * 0.83);
            if (Math.Abs(ActualWidth - dw) < 4 && Math.Abs(ActualHeight - dh) < 4 && App.Config.HubSizeVer != 2) return;
            if (Math.Abs(App.Config.HubW - ActualWidth) < 1 && Math.Abs(App.Config.HubH - ActualHeight) < 1 && App.Config.HubSizeVer == 2) return;
            App.Config.HubW = Math.Round(ActualWidth); App.Config.HubH = Math.Round(ActualHeight); App.Config.HubSizeVer = 2;
            App.Config.Save();
        }

        void OnKey(object s, KeyEventArgs e)
        {
            if (HandleCapture(e)) return;
            if (e.Key == Key.Escape)
            {
                if (_dialogLayer.Visibility == Visibility.Visible) CloseDialog();
                else if (CloseExpand(false)) { }
                else if (_panelOpen) ClosePanel();
                else if (_cfgFor != null) CloseConfig();
                else HideHub();
                e.Handled = true;
            }
        }

        void ApplyBackdrop(IntPtr h)
        {
            // sem os botões do Windows desenhados por trás dos nossos
            SetWindowLong(h, -16, GetWindowLong(h, -16) & ~0x00080000 /* WS_SYSMENU */);
            try
            {
                Utilo.Addons.ThemeKit.ApplyFrame(h);
                int round = 2;
                DwmSetWindowAttribute(h, 33, ref round, sizeof(int));
                if (Environment.OSVersion.Version.Build >= 22621)
                {
                    var src = HwndSource.FromHwnd(h);
                    if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                    var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
                    DwmExtendFrameIntoClientArea(h, ref m);
                    int type = 2; // Mica
                    if (DwmSetWindowAttribute(h, 38, ref type, sizeof(int)) == 0) { Background = Brushes.Transparent; return; }
                }
            }
            catch (Exception ex) { Log.Write("fundo da janela: " + ex.Message); }
            Background = Ui.B("#202020");
        }

        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

        // ---------------- menu lateral ----------------

        void BuildNav()
        {
            // Barra fixa como a da Microsoft Store: só ícones, sem expandir; o nome aparece na dica ao passar o mouse.
            _navTop.Children.Clear();
            // o primeiro item começa na mesma linha da borda de cima do conteúdo
            _navTop.Margin = new Thickness(0, -2, 0, 0);
            _navTop.Children.Add(NavPage("\uE80F", "Loja", "loja"));
            _navTop.Children.Add(NavPage("\uE8F1", "Meus Apps", "meusapps"));

            _navPins.Children.Clear();
            var pins = App.Config.Pinned.Select(Addon.Find).Where(a => a != null && a.Installed && _app.Host.CanLaunch(a)).ToList();   // só quem tem tela própria (o Scroll Suave vive só em Meus Apps)
            if (pins.Count > 0)
            {
                _navPins.Children.Add(new Border { Height = 1, Risco = Bordas.Divisor, Margin = new Thickness(16, 10, 16, 8) });
                foreach (var a in pins)
                {
                    var b = NavButton(null, a, a.Title, a.Id, false);
                    var addon = a;
                    b.Click += (_, __) => Launch(addon);
                    _navPins.Children.Add(b);
                }
            }

            _navBottom.Children.Clear();
            _navBottom.Children.Add(NavPage(Simbolo.Engrenagem, "Configurações", "config"));
            _navBottom.Children.Add(NavPage("\uE946", "Sobre", "sobre"));
        }

        Button NavPage(string glyph, string text, string page)
        {
            var b = NavButton(glyph, null, text, page, _page == page);
            b.Click += (_, __) => Go(page);
            return b;
        }

        /// <summary>Item da barra: só o ícone, centralizado, com o nome na dica do projeto.</summary>
        Button NavButton(string glyph, Addon addon, string text, string key, bool selected)
        {
            FrameworkElement ic = addon != null ? Ui.AppIcon(addon, 24) : Ui.Icon(glyph, 19, "#E6E6E6");
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Button
            {
                Style = Ui.Res<Style>("HubNavBtn"), Content = new Grid { Children = { ic } }, Tag = selected ? "sel" : null,
                Height = 46, Margin = new Thickness(0, 2, 0, 2), ToolTip = text
            };
            b.SetValue(FrameworkElement.NameProperty, "nav_" + (key ?? "x"));
            // dica ao lado do ícone, como na Microsoft Store, sem cobrir o item de cima
            ToolTipService.SetPlacement(b, System.Windows.Controls.Primitives.PlacementMode.Right);
            ToolTipService.SetHorizontalOffset(b, 6);
            ToolTipService.SetVerticalOffset(b, (46 - 30) / 2.0);
            ToolTipService.SetInitialShowDelay(b, 300);
            return b;
        }

        void MarkNav()
        {
            foreach (var p in new[] { _navTop, _navBottom })
                foreach (var b in p.Children.OfType<Button>())
                    b.Tag = b.Name == "nav_" + _page ? "sel" : null;
        }

        // ---------------- navegação (desliza como na Arca) ----------------

        public void Go(string page, bool animate = true)
        {
            if (_cfgFor != null) { _cfgFor = null; StopConfigVideo(); if (page == _page) animate = true; }
            ClosePanel(true);
            CloseExpand(true);
            CloseDialog();
            int from = Array.IndexOf(Order, _page ?? ""), to = Array.IndexOf(Order, page);
            bool forward = from < 0 || to >= from;
            bool same = page == _page;
            _page = page;
            MarkNav();
            FrameworkElement view;
            try
            {
                view = page switch
                {
                    "meusapps" => MyAppsView(),
                    "config" => SettingsView(),
                    "sobre" => AboutView(),
                    _ => StoreView(),
                };
            }
            catch (Exception ex)
            {
                Log.Write("tela " + page + ": " + ex);
                var sp = new StackPanel { Margin = new Thickness(36, 28, 36, 28) };
                sp.Children.Add(Ui.Title("Não deu para abrir esta tela"));
                sp.Children.Add(Ui.Muted(ex.Message));
                view = sp;
            }
            Swap(view, animate && !same, forward);
        }

        /// <summary>Atualiza a tela atual no lugar (sem deslizar).</summary>
        public void Refresh()
        {
            if (_page == null) return;
            if (_cfgFor != null) { RebuildUnderPanel(); return; }
            double off = (_view as ScrollViewer)?.VerticalOffset ?? FindScroll(_view)?.VerticalOffset ?? 0;
            Go(_page, false);
            var sv = FindScroll(_view);
            if (sv != null) { sv.UpdateLayout(); sv.ScrollToVerticalOffset(off); }
        }

        static ScrollViewer FindScroll(DependencyObject d)
        {
            if (d == null) return null;
            if (d is ScrollViewer sv) return sv;
            if (d is Panel p) foreach (UIElement c in p.Children) { var r = FindScroll(c); if (r != null) return r; }
            if (d is Decorator dec) return FindScroll(dec.Child);
            return null;
        }

        void Swap(FrameworkElement view, bool animate, bool forward)
        {
            var old = _view;
            _view = view;
            _host.Children.Add(view);
            if (!VideosAtivos) _cfgVideo?.Soltar(); // tela montada com a janela minimizada
            if (!animate || old == null)
            {
                if (old != null) _host.Children.Remove(old);
                return;
            }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            double dx = 56 * (forward ? 1 : -1);
            // a tela atual sai para o lado e some; a nova entra pelo outro lado
            var ot = new TranslateTransform();
            old.RenderTransform = ot;
            old.IsHitTestVisible = false;
            var outA = new DoubleAnimation(0, -dx, TimeSpan.FromMilliseconds(170)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            outA.Completed += (_, __) => _host.Children.Remove(old);
            ot.BeginAnimation(TranslateTransform.XProperty, outA);
            old.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(140)));
            var nt = new TranslateTransform(dx, 0);
            view.RenderTransform = nt;
            view.Opacity = 0;
            var inA = new DoubleAnimation(dx, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(60) };
            nt.BeginAnimation(TranslateTransform.XProperty, inA);
            view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { BeginTime = TimeSpan.FromMilliseconds(60) });
        }

        /// <summary>
        /// Página padrão: o título vai para a barra da janela (centralizado, só o texto) e o conteúdo começa logo no
        /// alto, rolando por baixo.
        /// </summary>
        FrameworkElement Page(string title, UIElement body, UIElement headerRight = null)
        {
            SetPageTitle(title);
            var sp = new StackPanel { Margin = new Thickness(36, 12, 36, 32) };
            if (headerRight is FrameworkElement hr) { hr.HorizontalAlignment = HorizontalAlignment.Right; hr.Margin = new Thickness(0, 0, 0, 12); sp.Children.Add(hr); }
            sp.Children.Add(body);
            return new ScrollViewer { Style = Ui.Res<Style>("HubScroll"), Content = sp };
        }

        /// <summary>Troca o título da barra com um esmaecer rápido (o mesmo texto: nada muda).</summary>
        void SetPageTitle(string title)
        {
            if (_pageTitle.Text == title) return;
            if (!IsLoaded || string.IsNullOrEmpty(_pageTitle.Text)) { _pageTitle.Text = title; return; }
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(80));
            fade.Completed += (_, __) =>
            {
                _pageTitle.Text = title;
                _pageTitle.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            };
            _pageTitle.BeginAnimation(OpacityProperty, fade);
        }

        // ---------------- painel lateral (entra da direita para a esquerda) ----------------

        bool _panelOpen;
        int _panelGen;

        void OpenPanel(UIElement content)
        {
            _panelGen++;
            _panelHost.Content = content;
            FitPanel();
            var tt = (TranslateTransform)_panel.RenderTransform;
            if (_panelOpen) { Ui.Enter((FrameworkElement)content, 10, 180); return; }
            _panelOpen = true;
            if (_overlay.Visibility != Visibility.Visible)
            {
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.X = _panel.Width;
                _dim.BeginAnimation(OpacityProperty, null);
                _dim.Opacity = 0;
                _overlay.Visibility = Visibility.Visible;
            }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            // entra da direita para a esquerda (se estava saindo, volta de onde parou)
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            _dim.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)));
        }

        void FitPanel() => _panel.Width = Math.Min(460, Math.Max(340, (ActualWidth - _nav.ActualWidth) * 0.55));

        void ClosePanel(bool now = false)
        {
            if (_overlay.Visibility != Visibility.Visible) return;
            CancelCapture();
            _panelOpen = false;
            int gen = ++_panelGen;
            var tt = (TranslateTransform)_panel.RenderTransform;
            if (now)
            {
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                _overlay.Visibility = Visibility.Collapsed;
                _panelHost.Content = null;
                return;
            }
            var a = new DoubleAnimation(_panel.Width, TimeSpan.FromMilliseconds(190)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            a.Completed += (_, __) =>
            {
                if (gen != _panelGen) return; // abriu outro no meio
                _overlay.Visibility = Visibility.Collapsed;
                _panelHost.Content = null;
            };
            tt.BeginAnimation(TranslateTransform.XProperty, a);
            _dim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)));
        }

        /// <summary>Cabeçalho do painel lateral: ícone grande, nome e o X.</summary>
        FrameworkElement PanelHead(Addon a, string sub)
        {
            var g = new Grid { Margin = new Thickness(24, 20, 14, 18) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(Ui.AppIcon(a, 46));
            var sp = new StackPanel { Margin = new Thickness(16, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = a.Title, FontSize = 18, FontWeight = FontWeights.SemiBold, FontFamily = Ui.Display, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(sub)) { var m = Ui.Muted(sub); m.Margin = new Thickness(0, 3, 0, 0); sp.Children.Add(m); }
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            var x = Ui.IconButton(Simbolo.FecharJanela, "Fechar", (_, __) => ClosePanel(), 10);
            x.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(x, 2); g.Children.Add(x);
            return g;
        }

        // ---------------- diálogo dentro da janela ----------------

        void Confirm(string title, string text, string action, Action yes) =>
            Dialogo(title, Texto(text), 400, Ui.Button(action, null, "danger", (_, __) => { CloseDialog(); yes(); }), Ui.Button("Cancelar", null, null, (_, __) => CloseDialog()));

        /// <summary>O corpo de um diálogo: começa com o texto; quem chama pode pôr mais embaixo.</summary>
        static StackPanel Texto(string text) => new() { Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Ui.B("#C8C8C8") } } };

        /// <summary>O diálogo do Utilo: título, corpo e dois botões iguais no rodapé. Clicar fora ou Esc fecha.</summary>
        void Dialogo(string title, FrameworkElement corpo, double largura, Button esquerda, Button direita)
        {
            _dialogLayer.Children.Clear();
            var dim = new Border { Background = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)) };
            dim.MouseLeftButtonDown += (_, __) => CloseDialog();
            _dialogLayer.Children.Add(dim);
            var sp = new StackPanel { Margin = new Thickness(24, 22, 24, 0) };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, FontFamily = Ui.Display, TextWrapping = TextWrapping.Wrap });
            corpo.Margin = new Thickness(0, 10, 0, 22);
            sp.Children.Add(corpo);
            var foot = new Grid { Background = Ui.B("#202020"), Margin = new Thickness(0) };
            foot.ColumnDefinitions.Add(new ColumnDefinition());
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            foot.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(direita, 2);
            foot.Children.Add(esquerda); foot.Children.Add(direita);
            var footer = new Border { Background = Ui.B("#202020"), Padding = new Thickness(24, 18, 24, 20), CornerRadius = new CornerRadius(0, 0, 8, 8), Borda = Bordas.Divisor, BorderThickness = new Thickness(0, 1, 0, 0), Child = foot };
            var card = new Border
            {
                Width = largura, CornerRadius = new CornerRadius(8), Background = Ui.B("#2B2B2B"), Borda = Bordas.Janela, BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel { Children = { sp, footer } }
            };
            _dialogLayer.Children.Add(card);
            _dialogLayer.Visibility = Visibility.Visible;
            Ui.Pop(card);
            dim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        }

        void CloseDialog()
        {
            _dialogLayer.Visibility = Visibility.Collapsed;
            _dialogLayer.Children.Clear();
        }

        // ---------------- vindo do App ----------------

        public void CatalogChanged()
        {
            if (!IsVisible) return;
            if (_panelOpen || _expandLayer.Visibility == Visibility.Visible) return; // não mexe com o painel aberto
            if (_page == "loja" || _page == "meusapps" || _page == "config") Refresh();
        }

        public void RefreshUpdates()
        {
            if (IsVisible && _page == "config" && !_panelOpen) Refresh();
        }

        void Launch(Addon a)
        {
            if (!_app.LaunchAddon(a)) Toast(_app.Host.Blocked(a) ?? "Não consegui abrir " + a.Title + ".");
        }

        // aviso rápido no rodapé da janela
        void Toast(string text)
        {
            var b = new Border
            {
                Background = Ui.B("#2B2B2B"), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 9, 14, 10),
                Borda = Bordas.Janela, BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 20),
                Child = new TextBlock { Text = text, FontSize = 12.5 }, IsHitTestVisible = false
            };
            _host.Children.Add(b);
            Panel.SetZIndex(b, 10);
            Ui.Enter(b, 10, 200);
            var a = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300)) { BeginTime = TimeSpan.FromSeconds(2.6) };
            a.Completed += (_, __) => _host.Children.Remove(b);
            b.BeginAnimation(OpacityProperty, a);
        }
    }
}
