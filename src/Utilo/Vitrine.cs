using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Utilo.Addons;

namespace Utilo
{
    public sealed partial class HubWindow
    {
        readonly List<Vitrine> _vitrines = new();                    // as que estão na tela
        readonly Dictionary<string, string> _vitrineEm = new();      // seção -> extensão à frente: refazer a Loja não volta ao começo
        DispatcherTimer _vitrineEspera;

        /// <summary>Um vídeo por vez: toca a vitrine sob o mouse ou, sem ele, a mais perto do meio da tela. As outras ficam na capa.</summary>
        void EscolherVitrine()
        {
            _vitrineEspera?.Stop();
            Vitrine alvo = null; double menor = double.MaxValue;
            if (VideosAtivos && _expandVideo == null && FindScroll(_view) is { } sv)
                foreach (var v in _vitrines)
                {
                    if (!sv.IsAncestorOf(v)) continue;
                    var r = v.TransformToAncestor(sv).TransformBounds(new Rect(v.RenderSize));
                    double aVista = Math.Min(r.Bottom, sv.ViewportHeight) - Math.Max(r.Top, 0);
                    if (aVista < Math.Min(r.Height, sv.ViewportHeight) / 2) continue;
                    double d = v.IsMouseOver ? -1 : Math.Abs(r.Top + r.Bottom - sv.ViewportHeight);
                    if (d < menor) { menor = d; alvo = v; }
                }
            foreach (var v in _vitrines) v.Ativar(v == alvo);
        }

        /// <summary>Escolhe de novo quando a rolagem ou a troca de tela sossegar.</summary>
        void AgendarVitrines()
        {
            if (_vitrineEspera == null)
            {
                _vitrineEspera = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                _vitrineEspera.Tick += (_, __) => EscolherVitrine();
            }
            _vitrineEspera.Stop(); _vitrineEspera.Start();
        }

        /// <summary>
        /// Uma seção da Loja: o texto e os botões de um lado e, do outro, o vídeo da extensão com a anterior e a próxima aparecendo atrás, uma de
        /// cada lado. Passa sozinha a cada 10 s (para com o mouse em cima), pelos pontos ou clicando numa das de trás. Só essas três existem.
        /// </summary>
        sealed class Vitrine : Border
        {
            const double Folga = 16, Espia = 26, Meio = 20, Passador = 30;   // da borda, do que espia, entre o vídeo e o texto, e a faixa dos pontos
            static readonly Dictionary<string, Color> _cores = new();
            static readonly Dictionary<string, Color[][]> _momentos = LerMomentos();

            sealed class Quadro
            {
                public Addon A; public Grid Moldura; public Border Veu; public VideoDePrevia Video;
                public readonly ScaleTransform S = new(); public readonly TranslateTransform T = new();
            }
            /// <summary>Onde um quadro pode estar no palco: deslocamento, escala, opacidade e sombra por cima.</summary>
            readonly record struct Lugar(double X, double Escala, double Opacidade, double Veu);
            static readonly Lugar Frente = new(0, 1, 1, 0);
            // de um lado (-1 é a esquerda) ou do outro: atrás do da frente, mais atrás ainda (nasce e some ali) e por onde o da frente sai
            static Lugar Atras(int lado) => new(Espia * lado, 0.9, 1, 1);
            static Lugar Fundo(int lado) => new((Espia + 14) * lado, 0.82, 0, 1);
            static Lugar Saida(int lado) => new(70 * lado, 0.92, 0, 0);

            readonly HubWindow _hub; readonly string _secao; readonly List<Addon> _itens; readonly double _alto; readonly bool _esquerda;
            readonly Grid _raiz = new(), _luzes = new() { IsHitTestVisible = false }, _textos = new(), _palco = new(), _passador = new();
            readonly StackPanel _pontos = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            readonly DispatcherTimer _auto = new() { Interval = TimeSpan.FromSeconds(10) };
            Quadro _antes, _frente, _depois; int _i; bool _ativa; double _vw, _vh;

            public Vitrine(HubWindow hub, string secao, List<Addon> itens, double alto, bool videoEsquerda)
            {
                _hub = hub; _secao = secao; _itens = itens; _alto = alto; _esquerda = videoEsquerda;
                Height = alto; CornerRadius = new CornerRadius(8); Background = Ui.B("#0DFFFFFF"); this.Borda = Bordas.Cartao; BorderThickness = new Thickness(1);
                // a luz fica embaixo de tudo: nunca passa por cima do texto nem do próximo vídeo
                foreach (FrameworkElement e in new FrameworkElement[] { _luzes, _textos, _palco, _passador })
                {
                    if (e != _luzes) { e.HorizontalAlignment = HorizontalAlignment.Left; e.VerticalAlignment = VerticalAlignment.Top; }
                    _raiz.Children.Add(e);
                }
                Child = _raiz;
                if (itens.Count > 1)
                {
                    _passador.Children.Add(_pontos);
                    for (int k = 0; k < itens.Count; k++)
                    {
                        int alvo = k;
                        var p = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3) };
                        var area = new Border { Background = Brushes.Transparent, Padding = new Thickness(3, 8, 3, 8), Cursor = System.Windows.Input.Cursors.Hand, Child = p };
                        area.MouseLeftButtonUp += (_, __) => Ir(alvo, alvo < _i);
                        _pontos.Children.Add(area);
                    }
                }
                _i = Math.Max(0, itens.FindIndex(a => hub._vitrineEm.TryGetValue(secao, out var id) && a.Id == id));
                _auto.Tick += (_, __) => Ir(_i + 1);
                SizeChanged += (_, e) => { if (e.WidthChanged) Medir(); };
                MouseEnter += (_, __) => { Relogio(); if (!_ativa) _hub.AgendarVitrines(); };
                MouseLeave += (_, __) => Relogio();
                Loaded += (_, __) =>
                {
                    if (!_hub._vitrines.Contains(this)) _hub._vitrines.Add(this);
                    if (FindParent<ScrollViewer>(this) is { } sv) { sv.ScrollChanged -= Rolou; sv.ScrollChanged += Rolou; }
                    _hub.AgendarVitrines();
                };
                Unloaded += (_, __) => { _hub._vitrines.Remove(this); Ativar(false); };
            }

            void Rolou(object s, ScrollChangedEventArgs e) => _hub.AgendarVitrines();

            /// <summary>Toca o vídeo da frente e conta os 10 s, ou solta o vídeo e para.</summary>
            public void Ativar(bool sim)
            {
                if (_ativa == sim) return;
                _ativa = sim;
                if (sim) _frente?.Video.Tocar();
                else foreach (var v in _palco.Children.OfType<Grid>().Select(m => ((Quadro)m.Tag).Video)) v.Soltar(_hub.VideosAtivos && IsLoaded);
                Relogio(); Pulsar();
            }

            void Relogio() { _auto.Stop(); if (_ativa && !IsMouseOver && _itens.Count > 1) _auto.Start(); }

            // ---------------- medidas ----------------

            void Medir()
            {
                double w = ActualWidth - 2;
                if (w <= 0) return;
                // o vídeo inteiro em 16:9, da metade da vitrine até perto da borda (em Recomendados, mais da metade); na janela estreita ele encolhe
                // para o texto e os botões caberem, e a seção um pouco junto
                double lados = 2 * Espia + Folga, doTexto = Meio + Folga;
                _vw = Math.Floor(Math.Min(Math.Min((_alto - 2 - Folga - Passador) * 16 / 9, _esquerda ? w * 0.62 : w * 0.53 - lados + Espia), w - lados - doTexto - 250));
                _vh = Math.Round(_vw * 9 / 16);
                double h = Height = Math.Clamp(_vh + 2 + Folga + Passador, _alto * 0.8, _alto);
                double x = _esquerda ? Folga + Espia : w - Folga - Espia - _vw, y = Math.Round((h - 2 - _vh - Passador + Folga) / 2);
                _palco.Margin = new Thickness(x, y, 0, 0); _palco.Width = _vw; _palco.Height = _vh;
                _passador.Margin = new Thickness(x - Espia, h - 2 - Passador, 0, 0); _passador.Width = _vw + 2 * Espia; _passador.Height = Passador;
                double tx = _esquerda ? x + _vw + Espia + Meio : Folga, tw = (_esquerda ? w - Folga : x - Espia - Meio) - tx;
                _textos.Margin = new Thickness(tx, Folga, 0, 0);
                _textos.Width = _esquerda ? tw : Math.Min(tw, 640); _textos.Height = h - 2 - 2 * Folga;
                _raiz.Clip = new RectangleGeometry(new Rect(0, 0, w, h - 2), 7, 7);
                if (_frente == null) { Ir(_i, anima: false); return; }
                foreach (Grid m in _palco.Children) { m.Width = _vw; m.Height = _vh; }
                _luzes.Children.Clear(); _luzes.Children.Add(Luz(_frente.A)); Pulsar();
            }

            // ---------------- troca ----------------

            void Ir(int alvo, bool volta = false, bool anima = true)
            {
                int n = _itens.Count;
                alvo = (alvo % n + n) % n;
                if (_frente != null && alvo == _i) return;
                _i = alvo; _hub._vitrineEm[_secao] = _itens[alvo].Id;
                int de = volta ? -1 : 1;   // de que lado vem a nova: a da frente sai para o outro
                Quadro sai = _frente, vem = volta ? _antes : _depois, outra = volta ? _depois : _antes;
                _frente = vem?.A == _itens[alvo] ? vem : Novo(_itens[alvo], Fundo(de));
                _antes = n > 1 ? Novo(_itens[(alvo + n - 1) % n], Fundo(-1)) : null;
                _depois = n > 1 ? Novo(_itens[(alvo + 1) % n], Fundo(1)) : null;
                Panel.SetZIndex(_frente.Moldura, 2);
                // a que sai continua por cima e se desfaz para o lado enquanto a nova chega à frente
                void Tirar(Quadro q, Lugar para, int z)
                {
                    if (q == null || q == _frente) return;
                    Panel.SetZIndex(q.Moldura, z);
                    Mover(q, para, anima, () => _palco.Children.Remove(q.Moldura));
                }
                Tirar(sai, Saida(-de), 3); Tirar(vem, Fundo(de), 0); Tirar(outra, Fundo(-de), 0);
                sai?.Video.Soltar(true);
                var novo = _frente;
                Mover(novo, Frente, anima, () => { if (_frente == novo && _ativa) novo.Video.Tocar(); });
                if (n > 1) { Mover(_antes, Atras(-1), anima); Mover(_depois, Atras(1), anima); }
                TrocarTexto(anima); TrocarLuz(anima);
                for (int k = 0; k < _pontos.Children.Count; k++)
                {
                    var p = (Border)((Border)_pontos.Children[k]).Child;
                    p.BeginAnimation(WidthProperty, new DoubleAnimation(k == _i ? 18 : 6, TimeSpan.FromMilliseconds(200)));
                    Hover.Fundo(p, Ui.B(k == _i ? "#4CC2FF" : "#40FFFFFF"));
                }
                Relogio();
            }

            Quadro Novo(Addon a, Lugar em)
            {
                var q = new Quadro { A = a, Video = new VideoDePrevia(a), Veu = new Border { Background = Ui.Fixed("#66000000"), IsHitTestVisible = false } };
                var dentro = new Grid { Children = { Poster(a, 56), q.Video, q.Veu } };
                dentro.SizeChanged += (_, e) => dentro.Clip = new RectangleGeometry(new Rect(e.NewSize), RaioDoVideo, RaioDoVideo);
                // com o mouse em cima, um contorno preto fino que se desfaz para fora: nem clareia nem usa Effect, que pesaria na rolagem
                var contorno = new Grid { Opacity = 0, IsHitTestVisible = false };
                byte[] tons = { 0x60, 0x38, 0x1E, 0x0E };
                for (int k = 0; k < tons.Length; k++)
                    contorno.Children.Add(new Border { Margin = new Thickness(-k - 1), CornerRadius = new CornerRadius(RaioDoVideo + k + 1), BorderThickness = new Thickness(1), BorderBrush = ThemeKit.Fixa(new SolidColorBrush(Color.FromArgb(tons[k], 0, 0, 0))) });
                var m = q.Moldura = new Grid { Children = { contorno, dentro }, Cursor = System.Windows.Input.Cursors.Hand };
                void Contornar(double v) => contorno.BeginAnimation(OpacityProperty, new DoubleAnimation(v, Hover.Duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                m.MouseEnter += (_, __) => Contornar(1); m.MouseLeave += (_, __) => Contornar(0);
                m.Tag = q; m.Width = _vw; m.Height = _vh; m.HorizontalAlignment = HorizontalAlignment.Left; m.VerticalAlignment = VerticalAlignment.Top;
                m.RenderTransformOrigin = new Point(em.X > 0 ? 1 : 0, 0.5);   // encolhe para a beirada que aparece atrás
                m.RenderTransform = new TransformGroup { Children = { q.S, q.T } };
                q.T.X = em.X; q.S.ScaleX = q.S.ScaleY = em.Escala; m.Opacity = em.Opacidade; q.Veu.Opacity = em.Veu;
                m.MouseLeftButtonUp += (_, __) => { if (q == _frente) _hub.ExpandVideo(a, m); else if (q == _antes) Ir(_i - 1, true); else if (q == _depois) Ir(_i + 1); };
                _palco.Children.Add(m);
                return q;
            }

            static void Mover(Quadro q, Lugar para, bool anima, Action fim = null)
            {
                q.Moldura.IsHitTestVisible = para.Opacidade > 0;
                var d = TimeSpan.FromMilliseconds(anima ? 480 : 0);
                DoubleAnimation A(double v) => new(v, d) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
                var x = A(para.X);
                if (fim != null) x.Completed += (_, __) => fim();
                q.T.BeginAnimation(TranslateTransform.XProperty, x);
                q.S.BeginAnimation(ScaleTransform.ScaleXProperty, A(para.Escala)); q.S.BeginAnimation(ScaleTransform.ScaleYProperty, A(para.Escala));
                q.Moldura.BeginAnimation(OpacityProperty, A(para.Opacidade)); q.Veu.BeginAnimation(OpacityProperty, A(para.Veu));
            }

            // ---------------- texto ----------------

            void TrocarTexto(bool anima)
            {
                var a = _itens[_i];
                foreach (FrameworkElement velho in _textos.Children.OfType<Grid>().ToList()) Sumir(_textos, velho, anima ? 90 : 0);
                var g = new Grid();
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                g.RowDefinitions.Add(new RowDefinition());
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var topo = new DockPanel();
                var ic = Ui.AppIcon(a, _esquerda ? 34 : 30); ic.Margin = new Thickness(0, 0, 12, 0); topo.Children.Add(ic);
                topo.Children.Add(new TextBlock { Text = a.Title, FontSize = _esquerda ? 26 : 22, FontWeight = FontWeights.SemiBold, FontFamily = Ui.Display, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
                var texto = Ui.Descricao(a.Details, _esquerda ? 15 : 14); texto.Margin = new Thickness(0, 12, 0, 12); texto.VerticalAlignment = VerticalAlignment.Top;
                var botoes = _hub.InstallArea(a);
                Grid.SetRow(texto, 1); Grid.SetRow(botoes, 2);
                g.Children.Add(topo); g.Children.Add(texto); g.Children.Add(botoes);
                _textos.Children.Add(g);
                if (!anima) return;
                // entra da esquerda para a direita: a revelação corre e cada linha passa um pouco do lugar e assenta
                var abre = new RectangleGeometry();
                var rev = new RectAnimation(new Rect(-40, -10, 40, _textos.Height + 20), new Rect(-40, -10, _textos.Width + 60, _textos.Height + 20), TimeSpan.FromMilliseconds(380)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                rev.Completed += (_, __) => g.Clip = null;
                g.Clip = abre; abre.BeginAnimation(RectangleGeometry.RectProperty, rev);
                int k = 0;
                foreach (FrameworkElement e in g.Children)
                {
                    var t = new TranslateTransform(-24, 0); e.RenderTransform = t;
                    t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(460)) { BeginTime = TimeSpan.FromMilliseconds(45 * k++), EasingFunction = new BackEase { Amplitude = 0.45, EasingMode = EasingMode.EaseOut } });
                }
            }

            static void Sumir(Panel de, FrameworkElement e, double ms)
            {
                e.IsHitTestVisible = false;
                var f = new DoubleAnimation(0, TimeSpan.FromMilliseconds(ms));
                f.Completed += (_, __) => de.Children.Remove(e);
                e.BeginAnimation(OpacityProperty, f);
            }

            // ---------------- luz de fundo ----------------

            void TrocarLuz(bool anima)
            {
                foreach (FrameworkElement velha in _luzes.Children.OfType<Grid>().ToList()) Sumir(_luzes, velha, anima ? 700 : 0);
                var nova = Luz(_frente.A);
                _luzes.Children.Add(nova);
                if (anima) nova.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700)));
                Pulsar();
            }

            /// <summary>
            /// A cor do vídeo em degradê, atrás dele: forte só do lado do texto, e um fio em cima, embaixo e à direita. Recomendados tem a dele (LuzViva).
            /// </summary>
            Grid Luz(Addon a)
            {
                _vivas.Clear();
                if (_esquerda) return LuzViva(a);
                double x = _palco.Margin.Left, cy = _palco.Margin.Top + _vh / 2, borda = _vw * 0.12;
                var c = Cor(a);
                return new Grid
                {
                    Children =
                    {
                        Halo(c, x + _vw / 2, cy, _vw / 2 + 22, _vh / 2 + 34, (0.8, 0.14), (0.92, 0.05), (1, 0)),
                        Halo(c, x + borda, cy, borda + _textos.Width * 0.7 + Meio, _vh * 0.72, (0, 0.38), (0.25, 0.31), (0.5, 0.16), (0.75, 0.046), (1, 0)),
                        new Rectangle { Fill = _grao },
                    }
                };
            }

            static Rectangle Halo(Color c, double cx, double cy, double rx, double ry, params (double onde, double quanto)[] p)
            {
                var b = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new Point(cx, cy), GradientOrigin = new Point(cx, cy), RadiusX = rx, RadiusY = ry };
                foreach (var (onde, quanto) in p) b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(quanto * 255), c.R, c.G, c.B), onde));
                return new Rectangle { Fill = ThemeKit.Fixa(b) };
            }

            // ---------------- a luz de Recomendados ----------------

            readonly List<(Rectangle Luz, int Parte)> _vivas = new();

            /// <summary>
            /// Como uma luz atrás de um vidro fosco: três manchas, cada uma na cor da parte do vídeo que está na frente dela (esquerda, meio e direita), que
            /// passam da borda dele, tingem a vitrine inteira e chegam ao texto já fracas. Com o vídeo tocando, as cores acompanham o que ele mostra (Pulsar).
            /// </summary>
            Grid LuzViva(Addon a)
            {
                double x = _palco.Margin.Left, y = _palco.Margin.Top, w = ActualWidth;
                var cores = Momentos(a)[0];
                (double, double)[] forte = { (0, 0.62), (0.3, 0.52), (0.6, 0.25), (0.82, 0.08), (1, 0) };
                var g = new Grid();
                void Mancha(int parte, double cx, double cy, double rx, double ry, (double, double)[] p) { var r = Halo(cores[parte], cx, cy, rx, ry, p); _vivas.Add((r, parte)); g.Children.Add(r); }
                Mancha(1, x + _vw / 2, y + _vh / 2, w * 0.95, _vh * 1.5, new[] { (0, 0.3), (0.5, 0.2), (1, 0.06) });
                Mancha(0, x + _vw * 0.08, y + _vh * 0.3, _vw * 0.5, _vh * 0.95, forte);
                Mancha(1, x + _vw * 0.55, y + _vh, _vw * 0.6, _vh * 0.6, forte);
                Mancha(2, x + _vw * 0.9, y + _vh * 0.45, _vw * 0.1 + Espia + Meio + _textos.Width * 0.8, _vh * 0.95, forte);
                g.Children.Add(new Rectangle { Fill = _grao });
                return g;
            }

            /// <summary>Tocando, cada mancha passa pelas cores do vídeo, uma por segundo e sem saltos; parada, fica na primeira.</summary>
            void Pulsar()
            {
                if (_frente == null || !_esquerda) return;
                var tempos = Momentos(_frente.A);
                foreach (var (luz, parte) in _vivas)
                    foreach (var s in ((RadialGradientBrush)luz.Fill).GradientStops)
                    {
                        if (!_ativa || tempos.Length < 2) { s.BeginAnimation(GradientStop.ColorProperty, null); continue; }
                        var a = new ColorAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(tempos.Length), RepeatBehavior = RepeatBehavior.Forever };
                        byte quanto = s.Color.A;
                        for (int t = 0; t <= tempos.Length; t++)
                        {
                            var c = tempos[t % tempos.Length][parte];
                            a.KeyFrames.Add(new LinearColorKeyFrame(Color.FromArgb(quanto, c.R, c.G, c.B), KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t))));
                        }
                        Timeline.SetDesiredFrameRate(a, 20);
                        s.BeginAnimation(GradientStop.ColorProperty, a);
                    }
            }

            /// <summary>As cores de cada segundo do vídeo, tiradas dele por tools/loja (VideoColors.txt); vídeo novo sem elas fica na cor da capa.</summary>
            static Color[][] Momentos(Addon a) => _momentos.TryGetValue(a.Id, out var m) ? m : new[] { Enumerable.Repeat(Cor(a), 3).ToArray() };

            static Dictionary<string, Color[][]> LerMomentos()
            {
                var d = new Dictionary<string, Color[][]>();
                using var s = typeof(Vitrine).Assembly.GetManifestResourceStream("VideoColors.txt");
                if (s == null) return d;
                using var r = new StreamReader(s);
                while (r.ReadLine() is { } linha)
                {
                    var p = linha.Split(' ');
                    d[p[0]] = p.Skip(1).Select(t => t.Split('/').Select(c => Ui.C("#" + c)).ToArray()).ToArray();
                }
                return d;
            }

            /// <summary>Um grão de 1 ou 2 níveis em 255, invisível sozinho: sem ele o degradê escuro aparece em anéis.</summary>
            static readonly Brush _grao = Grao();
            static Brush Grao()
            {
                const int n = 128; var r = new Random(7); var px = new byte[n * n * 4];
                for (int i = 0; i < px.Length; i += 4) { int v = r.Next(-4, 5); px[i + 3] = (byte)Math.Abs(v); if (v > 0) px[i] = px[i + 1] = px[i + 2] = 255; }
                var b = new ImageBrush(BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4)) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, n, n) };
                b.Freeze();
                return b;
            }

            /// <summary>A cor dominante da capa, que é um quadro do vídeo; sem capa neste PC, a cor da extensão.</summary>
            static Color Cor(Addon a)
            {
                if (_cores.TryGetValue(a.Id, out var c)) return c;
                var p = ((SolidColorBrush)a.Color).Color;
                var s = CorDoVideo.Suave(p.R / 255.0, p.G / 255.0, p.B / 255.0);
                try
                {
                    if (File.Exists(a.PosterSource))
                    {
                        var bi = new BitmapImage();
                        bi.BeginInit(); bi.UriSource = new Uri(a.PosterSource); bi.DecodePixelWidth = 48; bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit();
                        var px = new byte[bi.PixelWidth * bi.PixelHeight * 4];
                        new FormatConvertedBitmap(bi, PixelFormats.Bgra32, null, 0).CopyPixels(px, bi.PixelWidth * 4, 0);
                        s = CorDoVideo.Dominante(px) ?? s;
                    }
                }
                catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
                return _cores[a.Id] = Color.FromRgb(s.r, s.g, s.b);
            }
        }
    }
}
