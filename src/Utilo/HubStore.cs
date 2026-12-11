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
        Action _expandClose;

        FrameworkElement StoreView()
        {
            var sp = new StackPanel();
            var all = Addon.All.OrderBy(a => a.Title, StringComparer.CurrentCulture).ToList();

            var featured = all.Where(a => a.Featured).ToList();
            if (featured.Count < 3) featured.AddRange(all.Where(a => !featured.Contains(a)).Take(3 - featured.Count));
            var recTitle = Ui.Section("Recomendados"); recTitle.Margin = new Thickness(2, 0, 0, 12);
            sp.Children.Add(recTitle);
            sp.Children.Add(new Carousel(this, featured));

            var releases = all.Select(a => a.Release).Where(r => r != null).Distinct()
                .OrderByDescending(r => Version.TryParse(r, out var v) ? v : new Version(0, 0)).Take(2).ToList();
            var news = all.Where(a => a.Release != null && releases.Contains(a.Release))
                .OrderByDescending(a => Version.TryParse(a.Release, out var v) ? v : new Version(0, 0)).ThenBy(a => a.Title, StringComparer.CurrentCulture).ToList();
            if (news.Count > 0)
            {
                sp.Children.Add(Ui.Section("Novidades"));
                sp.Children.Add(CardGrid(news));
            }
            sp.Children.Add(Ui.Section("Todos os apps"));
            sp.Children.Add(CardGrid(all));
            return Page("Loja", sp);
        }

        /// <summary>Grade de até 3 colunas; 2 ou 1 quando a janela fica estreita.</summary>
        FrameworkElement CardGrid(List<Addon> items)
        {
            var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -10, 0) };
            foreach (var a in items) grid.Children.Add(AppCard(a));
            grid.SizeChanged += (_, e) =>
            {
                int cols = e.NewSize.Width >= 760 ? 3 : e.NewSize.Width >= 480 ? 2 : 1;
                if (grid.Columns != cols) grid.Columns = cols;
            };
            return grid;
        }

        /// <summary>Card da grade: imagem à esquerda (1,3 parte), texto, peso e botão à direita (1,7 parte).</summary>
        FrameworkElement AppCard(Addon a)
        {
            var g = new Grid { Height = 156 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.7, GridUnitType.Star) });
            var poster = Poster(a, 40);
            var posterBox = new Border { CornerRadius = new CornerRadius(5, 0, 0, 5), ClipToBounds = true, Child = poster };
            posterBox.SizeChanged += (_, e) => poster.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 0, 0);
            posterBox.Clip = null;
            g.Children.Add(posterBox);

            var right = new Grid { Margin = new Thickness(14, 12, 12, 12) };
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition());
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.Children.Add(new TextBlock { Text = a.Title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxHeight = 40, TextTrimming = TextTrimming.CharacterEllipsis });
            var sum = new TextBlock { Text = a.Summary, FontSize = 12, Foreground = Ui.B("#B0B0B0"), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 6), LineHeight = 16 };
            Grid.SetRow(sum, 1); right.Children.Add(sum);
            var act = InstallArea(a, false);
            Grid.SetRow(act, 2); right.Children.Add(act);
            Grid.SetColumn(right, 1); g.Children.Add(right);

            var card = Ui.Card(g, true, new Thickness(0));
            card.Margin = new Thickness(0, 0, 10, 10);
            // cantos arredondados também na imagem
            card.SizeChanged += (_, e) => g.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, e.NewSize.Width - 2), Math.Max(0, e.NewSize.Height - 2)), 5, 5);
            card.MouseLeftButtonUp += (_, e) =>
            {
                if (FindParent<ButtonBase>(e.OriginalSource as DependencyObject) != null) return;
                ExpandVideo(a, card);
            };
            return card;
        }

        /// <summary>Capa da extensão: um quadro do vídeo; sem imagem, um fundo na cor dela com o ícone grande.</summary>
        static FrameworkElement Poster(Addon a, double glyph)
        {
            var c = ((SolidColorBrush)a.Color).Color;
            var bg = new LinearGradientBrush(Color.FromRgb((byte)(c.R * 0.35), (byte)(c.G * 0.35), (byte)(c.B * 0.35)), Color.FromRgb(0x1A, 0x1A, 0x1A), 45);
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
            catch { }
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
                    };
                }
                else if (a.UpdateAvailable)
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

        static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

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
            var tile = Ui.Tile(a.Glyph, a.Color, 34); tile.Margin = new Thickness(0, 0, 12, 0);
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
            try { if (from != null && from.IsVisible) src = from.TransformToVisual(_expandLayer).TransformBounds(new Rect(0, 0, from.ActualWidth, from.ActualHeight)); } catch { }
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
            try { v.Source = new Uri(a.VideoSource); v.Play(); } catch { }
            _expandVideo = v;

            _expandClose = () =>
            {
                var back = TimeSpan.FromMilliseconds(220);
                var ein = new CubicEase { EasingMode = EasingMode.EaseIn };
                Rect now = src;
                try { if (from != null && from.IsVisible) now = from.TransformToVisual(_expandLayer).TransformBounds(new Rect(0, 0, from.ActualWidth, from.ActualHeight)); } catch { }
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
            try { _expandVideo?.Stop(); _expandVideo?.Close(); } catch { }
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
            const double CardH = 250;
            readonly HubWindow _hub;
            readonly List<Addon> _items;
            readonly Grid _stage = new() { Height = CardH + 24, ClipToBounds = true };
            readonly List<(Border card, ScaleTransform s, TranslateTransform t, MediaElement v, Addon a)> _cards = new();
            readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 4) };
            readonly DispatcherTimer _auto = new() { Interval = TimeSpan.FromSeconds(6) };
            int _index;

            public Carousel(HubWindow hub, List<Addon> items)
            {
                _hub = hub; _items = items;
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
                Loaded += (_, __) => { _auto.Start(); Layout(false); };
                Unloaded += (_, __) => { _auto.Stop(); foreach (var c in _cards) { try { c.v.Stop(); c.v.Close(); } catch { } } };
                IsVisibleChanged += (_, __) => { if (IsVisible) { _auto.Start(); PlayCenter(); } else { _auto.Stop(); foreach (var c in _cards) c.v.Pause(); } };
            }

            (Border, ScaleTransform, TranslateTransform, MediaElement, Addon) Build(Addon a, int i)
            {
                var c = ((SolidColorBrush)a.Color).Color;
                var solid = Mix(Color.FromRgb(0x1C, 0x1C, 0x1C), c, 0.16);
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42, GridUnitType.Star) });
                // vídeo inteiro à esquerda; a pontinha da direita vira a cor sólida do card
                var media = new Grid();
                var poster = Poster(a, 56);
                media.Children.Add(poster);
                var v = Video(a, media, poster);
                media.Children.Add(new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Right, Width = 120,
                    Background = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(0, solid.R, solid.G, solid.B), 0), new GradientStop(solid, 1) }, new Point(0, 0), new Point(1, 0))
                });
                g.Children.Add(media);

                var right = new Grid { Margin = new Thickness(6, 22, 22, 18) };
                right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                right.RowDefinitions.Add(new RowDefinition());
                right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                right.Children.Add(new TextBlock { Text = a.Title, FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = Ui.Display, TextWrapping = TextWrapping.Wrap });
                var d = new TextBlock { Text = a.Details, FontSize = 12.5, LineHeight = 18, Foreground = Ui.B("#C8C8C8"), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 8, 0, 10) };
                Grid.SetRow(d, 1); right.Children.Add(d);
                var act = _hub.InstallArea(a, true);
                Grid.SetRow(act, 2); right.Children.Add(act);
                Grid.SetColumn(right, 1); g.Children.Add(right);

                var card = new Border
                {
                    Height = CardH, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(solid), BorderBrush = Ui.B("#20FFFFFF"), BorderThickness = new Thickness(1),
                    Child = g, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand
                };
                card.SizeChanged += (_, e) => g.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, e.NewSize.Width - 2), Math.Max(0, e.NewSize.Height - 2)), 9, 9);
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

            void GoTo(int i)
            {
                if (_items.Count == 0) return;
                _index = ((i % _items.Count) + _items.Count) % _items.Count;
                Layout(true);
                _auto.Stop(); _auto.Start();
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
                double cw = Math.Min(W * 0.72, 760), x0 = (W - cw) / 2, step = cw * 0.86;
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
                    double op = Math.Abs(r) > 1 ? 0 : center ? 1 : 0.75;
                    Panel.SetZIndex(card, center ? 3 : Math.Abs(r) == 1 ? 2 : 1);
                    card.IsHitTestVisible = Math.Abs(r) <= 1;
                    // os de trás ficam levemente desfocados, só para dar profundidade
                    card.Effect = center ? null : new BlurEffect { Radius = 2.5, RenderingBias = RenderingBias.Performance };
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
                    if (Rel(i) == 0)
                    {
                        try { if (c.v.Source == null) c.v.Source = new Uri(c.a.VideoSource); c.v.Play(); } catch { }
                    }
                    else c.v.Pause();
                }
            }
        }
    }
}
