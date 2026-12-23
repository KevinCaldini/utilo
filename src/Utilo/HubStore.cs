using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo
{
    /// <summary>
    /// Loja: "Recomendados" em carrossel (o card do meio em destaque, os dos lados cortados e levemente desfocados,
    /// passando sozinho), "Novidades" (o que chegou nos dois últimos lançamentos) e a grade com todas as extensões.
    /// Clicar num card (fora do botão) abre o vídeo da extensão crescendo a partir dele.
    /// </summary>
    public sealed partial class HubWindow
    {
        readonly Grid _expandLayer = new() { Visibility = Visibility.Collapsed };
        MediaElement _expandVideo;
        Carousel _carrossel;   // o que está na tela, para pausar com a janela minimizada
        Action _expandClose;

        FrameworkElement StoreView()
        {
            var sp = new StackPanel();
            var all = Addon.All.OrderBy(a => a.Title, StringComparer.CurrentCulture).ToList();

            // Recomendados: exatamente esta seleção, nesta ordem (as que não estiverem no catálogo ficam de fora)
            var featured = Recomendados.Select(id => all.FirstOrDefault(a => a.Id == id)).Where(a => a != null).ToList();
            if (featured.Count < 3) featured.AddRange(all.Where(a => a.Featured && !featured.Contains(a)));
            if (featured.Count < 3) featured.AddRange(all.Where(a => !featured.Contains(a)).Take(3 - featured.Count));
            var recTitle = IconTitle("\uE8E1", "#4CC2FF", "Recomendados"); recTitle.Margin = new Thickness(2, 0, 0, 6);
            sp.Children.Add(recTitle);
            sp.Children.Add(new Carousel(this, featured));

            var releases = all.Select(a => a.Release).Where(r => r != null).Distinct()
                .OrderByDescending(r => Version.TryParse(r, out var v) ? v : new Version(0, 0)).Take(2).ToList();
            var news = all.Where(a => a.Release != null && releases.Contains(a.Release))
                .OrderByDescending(a => Version.TryParse(a.Release, out var v) ? v : new Version(0, 0)).ThenBy(a => a.Title, StringComparer.CurrentCulture).ToList();
            // atualizados: o mesmo card, já com o botão Atualizar (para quem não vai até as Configurações)
            var updates = all.Where(a => a.ShowUpdate).ToList();
            if (updates.Count > 0)
            {
                sp.Children.Add(StoreTitle("Atualizações disponíveis"));
                sp.Children.Add(CardGrid(updates));
            }
            if (news.Count > 0)
            {
                sp.Children.Add(StoreTitle("Novidades"));
                sp.Children.Add(CardGrid(news));
            }
            // todas as extensões, separadas pelas mesmas categorias de Meus Apps (sempre abertas aqui)
            foreach (var (cat, itens) in Categoria.Agrupar(all))
            {
                sp.Children.Add(CategoryTitle(cat));
                sp.Children.Add(CardGrid(itens));
            }
            return Page("Loja", sp);
        }

        static readonly string[] Recomendados =
        {
            "temporeverso", "moldura", "caixas", "animacoes", "clima", "mesalimpa", "espiar", "pip", "dispositivos", "colar",
        };

        /// <summary>Título de seção da Loja com o ícone da categoria à esquerda.</summary>
        static FrameworkElement CategoryTitle(Categoria c) => IconTitle(c.Glyph, c.Cor, c.Nome);

        /// <summary>Título de seção com ícone colorido à esquerda, centrado na altura do texto.</summary>
        static FrameworkElement IconTitle(string glyph, string cor, string text)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 26, 0, 12) };
            var ic = Ui.Icon(glyph, 18, cor);
            ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(0, 2, 12, 0);
            sp.Children.Add(ic);
            var t = StoreTitle(text); t.Margin = new Thickness(0); t.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(t);
            return sp;
        }

        static TextBlock StoreTitle(string text) => new()
        {
            Text = text, FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = Ui.Display, Foreground = Ui.B("#F2F2F2"), Margin = new Thickness(2, 26, 0, 12)
        };

        /// <summary>Grade de até 4 colunas (janela larga); 3, 2 ou 1 quando a janela fica mais estreita.</summary>
        FrameworkElement CardGrid(List<Addon> items)
        {
            var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -10, 0) };
            foreach (var a in items) grid.Children.Add(AppCard(a));
            grid.SizeChanged += (_, e) =>
            {
                int cols = e.NewSize.Width >= 1300 ? 4 : e.NewSize.Width >= 760 ? 3 : e.NewSize.Width >= 480 ? 2 : 1;
                if (grid.Columns != cols) grid.Columns = cols;
            };
            return grid;
        }

        /// <summary>Card da grade: imagem à esquerda (1,3 parte), texto, peso e botão à direita (1,7 parte).</summary>
        FrameworkElement AppCard(Addon a)
        {
            var g = new Grid { Height = 168 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.7, GridUnitType.Star) });
            var frame = MediaFrame(a, 34, out _, out _);
            frame.Margin = new Thickness(8, 8, 0, 8);
            g.Children.Add(frame);

            var right = new Grid { Margin = new Thickness(14, 12, 12, 12) };
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition());
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.Children.Add(new TextBlock { Text = a.Title, FontSize = 16.5, FontWeight = FontWeights.SemiBold, FontFamily = Ui.Display, TextWrapping = TextWrapping.Wrap, MaxHeight = 46, TextTrimming = TextTrimming.CharacterEllipsis });
            var sum = Ui.Resumo(a.Summary, 12, Ui.B("#B0B0B0"), 16, 4, new Thickness(0, 4, 0, 6));
            Grid.SetRow(sum, 1); right.Children.Add(sum);
            var act = InstallArea(a, false);
            Grid.SetRow(act, 2); right.Children.Add(act);
            Grid.SetColumn(right, 1); g.Children.Add(right);

            var card = Ui.Card(g, true, new Thickness(0));
            card.Margin = new Thickness(0, 0, 10, 10);
            card.MouseLeftButtonUp += (_, e) =>
            {
                if (FindParent<ButtonBase>(e.OriginalSource as DependencyObject) != null) return;
                ExpandVideo(a, card);
            };
            return card;
        }

        /// <summary>
        /// Moldura da imagem e do vídeo: cantos arredondados e borda fina. Com o mouse em cima escurece de leve
        /// e mostra o botão de play: clicar abre o vídeo.
        /// </summary>
        static Border MediaFrame(Addon a, double glyph, out Grid inner, out FrameworkElement poster, bool play = true)
        {
            inner = new Grid();
            poster = Poster(a, glyph);
            inner.Children.Add(poster);
            var frame = new Border { CornerRadius = new CornerRadius(6), BorderBrush = Ui.B("#24FFFFFF"), BorderThickness = new Thickness(1), Child = inner, Background = Ui.B("#1A1A1A") };
            var i = inner;
            frame.SizeChanged += (_, e) => i.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, e.NewSize.Width - 2), Math.Max(0, e.NewSize.Height - 2)), 5, 5);
            if (play) AddPlay(frame, inner);
            return frame;
        }

        static void AddPlay(FrameworkElement hover, Grid inner)
        {
            var veil = new Border { Background = Ui.Fixed("#40000000") };
            var circle = new Border
            {
                Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = Ui.Fixed("#B0202020"), BorderBrush = Ui.Fixed("#40FFFFFF"), BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "\uF5B0", FontFamily = Ui.IconFont, FontSize = 16, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0) },
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(0.85, 0.85)
            };
            var layer = new Grid { Opacity = 0, IsHitTestVisible = false, Children = { veil, circle } };
            Panel.SetZIndex(layer, 10);
            inner.Children.Add(layer);
            hover.Cursor = Cursors.Hand;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            void To(bool on)
            {
                var d = TimeSpan.FromMilliseconds(on ? 160 : 200);
                layer.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, d) { EasingFunction = ease });
                var st = (ScaleTransform)circle.RenderTransform;
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(on ? 1 : 0.85, d) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(on ? 1 : 0.85, d) { EasingFunction = ease });
            }
            hover.MouseEnter += (_, __) => { if (hover.IsEnabled && hover.Tag is not "noplay") To(true); };
            hover.MouseLeave += (_, __) => To(false);
        }

        /// <summary>Capa da extensão: um quadro do vídeo; sem imagem, um fundo na cor dela com o ícone grande.</summary>
        static FrameworkElement Poster(Addon a, double glyph)
        {
            var c = ((SolidColorBrush)a.Color).Color;
            var bg = new LinearGradientBrush(Ui.C("#1A1A1A"), Color.FromArgb(0x50, c.R, c.G, c.B), 45);
            var g = new Grid { Background = bg };
            var ic = Ui.Glyph(a.Glyph, Ui.Alpha(a.Color, 0xD0), glyph, 1.3);
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            g.Children.Add(ic);
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.UriSource = new Uri(a.PosterSource);
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.EndInit();
                var img = new Image { Source = bi, Stretch = Stretch.UniformToFill, Opacity = 0 };
                void Show() { ic.Visibility = Visibility.Collapsed; img.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200))); }
                if (bi.IsDownloading) { bi.DownloadCompleted += (_, __) => Show(); bi.DownloadFailed += (_, __) => g.Children.Remove(img); }
                else if (bi.PixelWidth > 0) { img.Opacity = 1; ic.Visibility = Visibility.Collapsed; }
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                g.Children.Add(img);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return g;
        }

        /// <summary>Peso e o botão certo: Instalar, Atualizar, Abrir ou o selo Instalado.</summary>
        FrameworkElement InstallArea(Addon a, bool big)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
            void Fill()
            {
                sp.Children.Clear();
                if (!string.IsNullOrEmpty(a.SizeText))
                    sp.Children.Add(new TextBlock { Text = a.SizeText, FontSize = 12, Foreground = Ui.B("#9A9A9A"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
                Button b;
                if (!a.Installed)
                {
                    b = Ui.Button("Instalar", "", "accent");
                    b.Click += async (_, e) =>
                    {
                        e.Handled = true;
                        b.IsEnabled = false;
                        ((TextBlock)((StackPanel)b.Content).Children[1]).Text = "Baixando...";
                        var err = await _app.InstallAddon(a);
                        if (err != null) { Toast(err); Fill(); return; }
                        AfterChange();
                        if (a.Id == "sound") PrepararSom(true);
                    };
                }
                else if (a.ShowUpdate)
                {
                    b = Ui.Button("Atualizar", "", "accent");
                    b.Click += async (_, e) => { e.Handled = true; await UpdateOne(a, b, null); };
                }
                else if (_app.Host.CanLaunch(a))
                    b = Ui.Button("Abrir", "", null, (_, e) => { e.Handled = true; Launch(a); });
                else
                {
                    sp.Children.Add(Ui.Badge("Instalado", "#6CCB5F"));
                    return;
                }
                if (!big) { b.Height = 30; b.Padding = new Thickness(12, 0, 12, 0); }
                else b.Padding = new Thickness(18, 0, 18, 0);
                sp.Children.Add(b);
            }
            Fill();
            return sp;
        }

        static MediaElement Video(Addon a, Grid host, UIElement poster)
        {
            var v = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, IsMuted = true, Stretch = Stretch.UniformToFill, Opacity = 0 };
            v.MediaEnded += (_, __) => { v.Position = TimeSpan.Zero; v.Play(); };
            v.MediaOpened += (_, __) => v.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(250)));
            v.MediaFailed += (_, e) => Log.Write("vídeo " + a.Id + ": " + e.ErrorException?.Message);
            host.Children.Add(v);
            return v;
        }

        // ---------------- vídeo que cresce a partir do card ----------------

        void ExpandVideo(Addon a, FrameworkElement from)
        {
            CloseExpand(true);
            _expandLayer.Children.Clear();
            var dim = new Border { Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), Opacity = 0 };
            dim.MouseLeftButtonDown += (_, __) => CloseExpand(false);
            _expandLayer.Children.Add(dim);

            double hostW = _expandLayer.ActualWidth > 0 ? _expandLayer.ActualWidth : _host.ActualWidth, hostH = _expandLayer.ActualHeight > 0 ? _expandLayer.ActualHeight : _host.ActualHeight;
            double w = Math.Max(360, Math.Min(Math.Min(860, hostW - 80), (hostH - 60 - 190) * 16 / 9));
            var videoGrid = new Grid { Height = w * 9 / 16 };
            var poster = Poster(a, 64);
            videoGrid.Children.Add(poster);
            var v = Video(a, videoGrid, poster);
            var close = Ui.IconButton("", "Fechar", (_, __) => CloseExpand(false), 12);
            close.HorizontalAlignment = HorizontalAlignment.Right; close.VerticalAlignment = VerticalAlignment.Top; close.Margin = new Thickness(0, 10, 10, 0);
            close.Background = Ui.B("#99202020");
            videoGrid.Children.Add(close);

            var info = new Grid { Margin = new Thickness(24, 18, 24, 20) };
            info.ColumnDefinitions.Add(new ColumnDefinition());
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            var tile = Ui.AppIcon(a, 30); tile.Margin = new Thickness(0, 0, 12, 0);
            titleRow.Children.Add(tile);
            titleRow.Children.Add(new TextBlock { Text = a.Title, FontSize = 19, FontWeight = FontWeights.SemiBold, FontFamily = Ui.Display, VerticalAlignment = VerticalAlignment.Center });
            text.Children.Add(titleRow);
            var details = new TextBlock { Text = a.Details, FontSize = 13, LineHeight = 20, Foreground = Ui.B("#D0D0D0"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
            text.Children.Add(new ScrollViewer { Style = Ui.Res<Style>("HubScroll"), Content = details, MaxHeight = Math.Max(60, hostH - 60 - videoGrid.Height - 90) });
            info.Children.Add(text);
            var act = InstallArea(a, true);
            Grid.SetColumn(act, 1); info.Children.Add(act);

            var box = new Border
            {
                Width = w, CornerRadius = new CornerRadius(10), Background = Ui.B("#2B2B2B"), BorderBrush = Ui.B("#24FFFFFF"), BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel { Children = { videoGrid, info } },
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 4, Opacity = 0.28 }
            };
            box.SizeChanged += (_, e) => ((StackPanel)box.Child).Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width - 2, e.NewSize.Height - 2), 9, 9);
            _expandLayer.Children.Add(box);
            _expandLayer.Visibility = Visibility.Visible;
            _expandLayer.UpdateLayout();

            // cresce do lugar do card até o centro
            var target = box.TransformToAncestor(_expandLayer).TransformBounds(new Rect(0, 0, box.ActualWidth, box.ActualHeight));
            Rect src = target;
            try { if (from != null && from.IsVisible) src = from.TransformToVisual(_expandLayer).TransformBounds(new Rect(0, 0, from.ActualWidth, from.ActualHeight)); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            var st = new ScaleTransform(); var tt = new TranslateTransform();
            box.RenderTransform = new TransformGroup { Children = { st, tt } };
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(320);
            double sx = src.Width / target.Width, sy = src.Height / target.Height;
            st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(sx, 1, dur) { EasingFunction = ease });
            st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(sy, 1, dur) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(src.X - target.X, 0, dur) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(src.Y - target.Y, 0, dur) { EasingFunction = ease });
            box.BeginAnimation(OpacityProperty, new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(160)));
            dim.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
            try { v.Source = new Uri(a.VideoSource); v.Play(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _expandVideo = v;

            _expandClose = () =>
            {
                var back = TimeSpan.FromMilliseconds(220);
                var ein = new CubicEase { EasingMode = EasingMode.EaseIn };
                Rect now = src;
                try { if (from != null && from.IsVisible) now = from.TransformToVisual(_expandLayer).TransformBounds(new Rect(0, 0, from.ActualWidth, from.ActualHeight)); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(now.Width / target.Width, back) { EasingFunction = ein });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(now.Height / target.Height, back) { EasingFunction = ein });
                tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(now.X - target.X, back) { EasingFunction = ein });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(now.Y - target.Y, back) { EasingFunction = ein });
                var fade = new DoubleAnimation(0, back);
                fade.Completed += (_, __) => { if (_expandClose == null) { _expandLayer.Visibility = Visibility.Collapsed; _expandLayer.Children.Clear(); } };
                box.BeginAnimation(OpacityProperty, fade);
                dim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, back));
            };
        }

        bool CloseExpand(bool now)
        {
            if (_expandLayer.Visibility != Visibility.Visible) return false;
            try { _expandVideo?.Stop(); _expandVideo?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _expandVideo = null;
            var close = _expandClose;
            _expandClose = null;
            if (now || close == null) { _expandLayer.Visibility = Visibility.Collapsed; _expandLayer.Children.Clear(); }
            else close();
            return true;
        }

        // ---------------- carrossel de Recomendados ----------------

        sealed class Carousel : StackPanel
        {
            const double CardH = 290;
            readonly HubWindow _hub;
            readonly List<Addon> _items;
            readonly Grid _stage = new() { Height = CardH + 8, ClipToBounds = true };
            readonly List<(Border card, ScaleTransform s, TranslateTransform t, MediaElement v, Addon a)> _cards = new();
            readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 4) };
            readonly DispatcherTimer _auto = new() { Interval = TimeSpan.FromSeconds(6) };
            readonly List<Border> _frames = new();
            int _index;

            public Carousel(HubWindow hub, List<Addon> items)
            {
                _hub = hub; _items = items;
                // os cards dos lados somem suave na borda, em vez de aparecerem cortados
                Children.Add(_stage);
                Children.Add(_dots);
                for (int i = 0; i < items.Count; i++)
                {
                    _cards.Add(Build(items[i], i));
                    int k = i;
                    var dot = new Border { Height = 6, Width = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(3, 0, 3, 0), Cursor = Cursors.Hand, Background = Ui.B("#40FFFFFF") };
                    dot.MouseLeftButtonUp += (_, __) => GoTo(k);
                    _dots.Children.Add(dot);
                }
                _stage.SizeChanged += (_, __) => Layout(false);
                _auto.Tick += (_, __) => { if (!_stage.IsMouseOver) GoTo(_index + 1); };
                Loaded += (_, __) => { _hub._carrossel = this; if (_hub.VideosAtivos) _auto.Start(); Layout(false); };
                Unloaded += (_, __) => { if (_hub._carrossel == this) _hub._carrossel = null; _auto.Stop(); foreach (var c in _cards) { try { c.v.Stop(); c.v.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } } };
                IsVisibleChanged += (_, __) => Ativar(IsVisible && _hub.VideosAtivos);
            }

            (Border, ScaleTransform, TranslateTransform, MediaElement, Addon) Build(Addon a, int i)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42, GridUnitType.Star) });
                // vídeo numa moldura arredondada com borda fina, dentro do card cinza
                var frame = MediaFrame(a, 56, out var media, out var poster, play: false);
                frame.Margin = new Thickness(12);
                var v = Video(a, media, poster);
                AddPlay(frame, media);
                _frames.Add(frame);
                g.Children.Add(frame);

                var right = new Grid { Margin = new Thickness(10, 22, 22, 18) };
                right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                right.RowDefinitions.Add(new RowDefinition());
                right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                right.Children.Add(new TextBlock { Text = a.Title, FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = Ui.Display, TextWrapping = TextWrapping.Wrap });
                // no máximo 4 linhas, com um "..." limpo (o texto inteiro fica nos detalhes)
                var d = Ui.Resumo(a.Details, 12.5, Ui.B("#C8C8C8"), 18, 4, new Thickness(0, 8, 0, 10));
                d.VerticalAlignment = VerticalAlignment.Top;
                Grid.SetRow(d, 1); right.Children.Add(d);
                var act = _hub.InstallArea(a, true);
                Grid.SetRow(act, 2); right.Children.Add(act);
                Grid.SetColumn(right, 1); g.Children.Add(right);

                // a mesma superfície de vidro e a mesma borda fina dos cards das categorias (Ui.Card), com o mesmo hover suave
                var bg = new SolidColorBrush(Color.FromArgb(0x0D, 255, 255, 255));
                var bd = new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255));
                var card = new Border
                {
                    Height = CardH, CornerRadius = new CornerRadius(6), Background = bg, BorderBrush = bd, BorderThickness = new Thickness(1),
                    Child = g, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand
                };
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                card.MouseEnter += (_, __) =>
                {
                    bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x17, 255, 255, 255), TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
                    bd.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x3A, 0x4C, 0xC2, 0xFF), TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
                };
                card.MouseLeave += (_, __) =>
                {
                    bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x0D, 255, 255, 255), TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                    bd.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0x16, 255, 255, 255), TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                };
                var s = new ScaleTransform(1, 1); var t = new TranslateTransform();
                card.RenderTransformOrigin = new Point(0.5, 0.5);
                card.RenderTransform = new TransformGroup { Children = { s, t } };
                card.MouseLeftButtonUp += (_, e) =>
                {
                    if (FindParent<ButtonBase>(e.OriginalSource as DependencyObject) != null) return;
                    if (i == _index) _hub.ExpandVideo(a, card); else GoTo(i);
                };
                _stage.Children.Add(card);
                return (card, s, t, v, a);
            }

            public void Ativar(bool ativo)
            {
                if (ativo) { _auto.Start(); PlayCenter(); }
                else { _auto.Stop(); foreach (var c in _cards) c.v.Pause(); }
            }

            void GoTo(int i)
            {
                if (_items.Count == 0) return;
                _index = ((i % _items.Count) + _items.Count) % _items.Count;
                Layout(true);
                _auto.Stop(); if (_hub.VideosAtivos) _auto.Start();
            }

            // Os cards dos lados derretem na cor do fundo: a faixa de fora fica só fundo, e dali até a beira do card
            // do meio a imagem vai entrando forte. Calculado pela largura de agora, então vale em qualquer tamanho.
            (int w, int h) _maskSize;

            // Os cards dos lados se desfazem no fundo: perto da borda só fundo, depois uma faixa estreita em degradê
            // suave com granulado fino (pixel a pixel, na resolução real da tela) e o resto nítido. A faixa acompanha
            // o espaço dos lados, então aparece também com a janela pequena.
            void Blend(double W, double x0)
            {
                double H = _stage.ActualHeight;
                if (W < 1 || H < 1) return;
                var dpi = VisualTreeHelper.GetDpi(_stage);
                int pw = (int)Math.Ceiling(W * dpi.DpiScaleX), ph = (int)Math.Ceiling(H * dpi.DpiScaleY);
                if (_maskSize == (pw, ph)) return;
                _maskSize = (pw, ph);
                // só a ponta de fora some no fundo: o resto do card do lado fica inteiro e legível
                double side = Math.Max(24, x0 - 8);
                double solid = Math.Min(6, side * 0.04), band = Math.Max(18, Math.Min(48, side * 0.3));
                var rng = new Random(7);
                var px = new byte[pw * ph * 4];
                for (int x = 0; x < pw; x++)
                {
                    double cx = (x + 0.5) / dpi.DpiScaleX, d = Math.Min(cx, W - cx);
                    double p = Math.Clamp((d - solid) / band, 0, 1);
                    p = p * p * (3 - 2 * p);
                    double grain = 0.15 * Math.Sin(Math.PI * p); // granulado só no meio da faixa
                    for (int y = 0; y < ph; y++)
                    {
                        double a = grain <= 0 ? p : Math.Clamp(p + (rng.NextDouble() - 0.5) * grain, 0, 1);
                        px[(y * pw + x) * 4 + 3] = (byte)Math.Round(a * 255);
                    }
                }
                var bmp = BitmapSource.Create(pw, ph, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Bgra32, null, px, pw * 4);
                bmp.Freeze();
                // posição fixa no palco: sem isso a máscara se estica até os cards de fora (que passam da borda)
                // e, com a janela menor, a transição ia parar longe dos cards
                var brush = new ImageBrush(bmp) { Stretch = Stretch.Fill, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, W, H), TileMode = TileMode.None };
                RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.NearestNeighbor);
                brush.Freeze();
                _stage.OpacityMask = brush;
            }

            int Rel(int i)
            {
                int n = _items.Count, d = ((i - _index) % n + n) % n;
                if (d > n / 2) d -= n;
                return d;
            }

            void Layout(bool animate)
            {
                double W = _stage.ActualWidth;
                if (W <= 0) return;
                // card do meio um pouco mais estreito, para os dos lados aparecerem com espaço; os dos lados ficam
                // encostados nele com uma folga pequena, sem passar por baixo
                double cw = Math.Min(W * 0.62, 720), x0 = (W - cw) / 2, step = cw * 0.96;
                Blend(W, x0);
                var dur = TimeSpan.FromMilliseconds(animate ? 480 : 0);
                var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
                for (int i = 0; i < _cards.Count; i++)
                {
                    var (card, s, t, v, a) = _cards[i];
                    card.Width = cw;
                    int r = Rel(i);
                    bool center = r == 0;
                    double x = x0 + Math.Max(-2, Math.Min(2, r)) * step;
                    double sc = center ? 1.0 : 0.88;
                    double op = Math.Abs(r) > 1 ? 0 : 1;
                    Panel.SetZIndex(card, center ? 3 : Math.Abs(r) == 1 ? 2 : 1);
                    card.IsHitTestVisible = Math.Abs(r) <= 1;
                    _frames[i].Tag = center ? null : "noplay";
                    card.Effect = null; // sem desfoque: os dos lados só se fundem no fundo pela máscara do palco
                    t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, dur) { EasingFunction = ease });
                    s.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(sc, dur) { EasingFunction = ease });
                    s.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(sc, dur) { EasingFunction = ease });
                    card.BeginAnimation(OpacityProperty, new DoubleAnimation(op, dur) { EasingFunction = ease });
                }
                for (int i = 0; i < _dots.Children.Count; i++)
                {
                    var dot = (Border)_dots.Children[i];
                    dot.BeginAnimation(WidthProperty, new DoubleAnimation(i == _index ? 18 : 6, TimeSpan.FromMilliseconds(200)));
                    dot.Background = Ui.B(i == _index ? "#4CC2FF" : "#40FFFFFF");
                }
                PlayCenter();
            }

            void PlayCenter()
            {
                for (int i = 0; i < _cards.Count; i++)
                {
                    var c = _cards[i];
                    if (Rel(i) == 0 && _hub.VideosAtivos)
                    {
                        try { if (c.v.Source == null) c.v.Source = new Uri(c.a.VideoSource); c.v.Play(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    }
                    else c.v.Pause();
                }
            }
        }
    }
}
