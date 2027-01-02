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
        /// Uma seção da Loja: o texto e os botões de um lado e, do outro, o vídeo da extensão com a próxima aparecendo atrás, à direita. Passa
        /// sozinha a cada 10 s (para com o mouse em cima), pelas setas, pelos pontos ou clicando na de trás. Só a da frente e a de trás existem.
        /// </summary>
        sealed class Vitrine : Border
        {
            const double Folga = 24, Espia = 26, Meio = 28, Passador = 34;
            static readonly Dictionary<string, Color> _cores = new();

            sealed class Quadro
            {
                public Addon A; public HoverBorder Moldura; public Border Veu; public VideoDePrevia Video;
                public readonly ScaleTransform S = new(); public readonly TranslateTransform T = new();
            }
            /// <summary>Onde um quadro pode estar no palco: deslocamento, escala, opacidade e sombra por cima.</summary>
            readonly record struct Lugar(double X, double Escala, double Opacidade, double Veu);
            static readonly Lugar Frente = new(0, 1, 1, 0), Atras = new(Espia, 0.9, 1, 1), Fundo = new(Espia + 14, 0.82, 0, 1), Saida = new(-70, 0.92, 0, 0);

            readonly HubWindow _hub; readonly string _secao; readonly List<Addon> _itens; readonly double _alto; readonly bool _esquerda;
            readonly Grid _raiz = new(), _luzes = new() { IsHitTestVisible = false }, _textos = new(), _palco = new(), _passador = new();
            readonly StackPanel _pontos = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
            readonly DispatcherTimer _auto = new() { Interval = TimeSpan.FromSeconds(10) };
            Quadro _frente, _atras; int _i; bool _ativa; double _vw, _vh;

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
                    _passador.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { Seta("\uE76B", "Anterior", -1), _pontos, Seta("\uE76C", "Próximo", 1) } });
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

            Button Seta(string glyph, string dica, int passo) { var b = Ui.IconButton(glyph, dica, (_, __) => Ir(_i + passo, passo < 0), 10); b.Width = b.Height = 28; return b; }

            /// <summary>Toca o vídeo da frente e conta os 10 s, ou solta o vídeo e para.</summary>
            public void Ativar(bool sim)
            {
                if (_ativa == sim) return;
                _ativa = sim;
                if (sim) _frente?.Video.Tocar();
                else foreach (var v in _palco.Children.OfType<HoverBorder>().Select(m => ((Quadro)m.Tag).Video)) v.Soltar(_hub.VideosAtivos && IsLoaded);
                Relogio();
            }

            void Relogio() { _auto.Stop(); if (_ativa && !IsMouseOver && _itens.Count > 1) _auto.Start(); }

            // ---------------- medidas ----------------

            void Medir()
            {
                double w = ActualWidth - 2;
                if (w <= 0) return;
                // o vídeo inteiro em 16:9; na janela estreita ele encolhe com a largura, e a seção um pouco junto
                _vw = Math.Floor(Math.Min((_alto - 2 * Folga - Passador) * 16 / 9, (w - 2 * Folga - Meio) * 0.56 - Espia));
                _vh = Math.Round(_vw * 9 / 16);
                double h = Height = w >= 900 ? _alto : Math.Clamp(_vh + 2 * Folga + Passador, _alto * 0.8, _alto);
                double x = _esquerda ? Folga : w - Folga - Espia - _vw, y = Math.Round((h - 2 - _vh - Passador) / 2);
                _palco.Margin = new Thickness(x, y, 0, 0); _palco.Width = _vw + Espia; _palco.Height = _vh;
                _passador.Margin = new Thickness(x, y + _vh + Passador - 28, 0, 0); _passador.Width = _vw;
                double tx = _esquerda ? x + _vw + Espia + Meio : Folga, tw = (_esquerda ? w - Folga : x - Meio) - tx;
                bool junto = _vh >= 300;   // alinhado com o vídeo; com ele pequeno, usa a altura toda
                _textos.Margin = new Thickness(tx, junto ? y : Folga, 0, 0);
                _textos.Width = Math.Min(tw, 640); _textos.Height = junto ? _vh : h - 2 - 2 * Folga;
                _raiz.Clip = new RectangleGeometry(new Rect(0, 0, w, h - 2), 7, 7);
                if (_frente == null) { Ir(_i, anima: false); return; }
                foreach (HoverBorder m in _palco.Children) { m.Width = _vw; m.Height = _vh; }
                _luzes.Children.Clear(); _luzes.Children.Add(Luz(_frente.A));
            }

            // ---------------- troca ----------------

            void Ir(int alvo, bool volta = false, bool anima = true)
            {
                int n = _itens.Count;
                alvo = (alvo % n + n) % n;
                if (_frente != null && alvo == _i) return;
                _i = alvo; _hub._vitrineEm[_secao] = _itens[alvo].Id;
                Quadro sai = _frente, atras = _atras;
                var proximo = n > 1 ? _itens[(alvo + 1) % n] : null;
                _frente = !volta && atras?.A == _itens[alvo] ? atras : Novo(_itens[alvo], volta ? Saida : Fundo);
                _atras = proximo == null ? null : volta && sai?.A == proximo ? sai : Novo(proximo, Fundo);
                // indo, a que sai continua por cima e se desfaz para a esquerda enquanto a de trás vem; voltando, é o contrário
                Panel.SetZIndex(_frente.Moldura, volta ? 4 : 2); if (_atras != null) Panel.SetZIndex(_atras.Moldura, 1);
                foreach (var q in new[] { sai, atras })
                {
                    if (q == null || q == _frente || q == _atras) continue;
                    Panel.SetZIndex(q.Moldura, q == sai ? 3 : 0);
                    Mover(q, q == sai && !volta ? Saida : Fundo, anima, () => _palco.Children.Remove(q.Moldura));
                }
                sai?.Video.Soltar(true);
                var novo = _frente;
                Mover(novo, Frente, anima, () => { if (_frente == novo && _ativa) novo.Video.Tocar(); });
                if (_atras != null) Mover(_atras, Atras, anima);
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
                var q = new Quadro { A = a, Moldura = MediaFrame(a, 56, out var dentro), Video = new VideoDePrevia(a), Veu = new Border { Background = Ui.Fixed("#66000000"), IsHitTestVisible = false } };
                dentro.Children.Add(q.Video); dentro.Children.Add(q.Veu);
                var m = q.Moldura;
                m.Tag = q; m.Width = _vw; m.Height = _vh; m.HorizontalAlignment = HorizontalAlignment.Left; m.VerticalAlignment = VerticalAlignment.Top;
                m.RenderTransformOrigin = new Point(1, 0.5);   // encolhe para a borda direita, que é a que aparece atrás
                m.RenderTransform = new TransformGroup { Children = { q.S, q.T } };
                q.T.X = em.X; q.S.ScaleX = q.S.ScaleY = em.Escala; m.Opacity = em.Opacidade; q.Veu.Opacity = em.Veu;
                m.MouseLeftButtonUp += (_, __) => { if (q == _frente) _hub.ExpandVideo(a, m); else if (q == _atras) Ir(_i + 1); };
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
            }

            /// <summary>
            /// A cor do vídeo em degradê, atrás dele: forte só do lado do texto, e um fio em cima, embaixo e à direita. Em Recomendados o texto fica do
            /// outro lado do próximo vídeo, então ali ela é mais fraca.
            /// </summary>
            Grid Luz(Addon a)
            {
                double x = _palco.Margin.Left, cy = _palco.Margin.Top + _vh / 2, alcance = _textos.Width * 0.7 + Meio;
                var c = Cor(a);
                Rectangle R(double cx, double rx, double ry, params (double onde, double quanto)[] p)
                {
                    var b = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new Point(cx, cy), GradientOrigin = new Point(cx, cy), RadiusX = rx, RadiusY = ry };
                    foreach (var (onde, quanto) in p) b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(quanto * 255), c.R, c.G, c.B), onde));
                    b.Freeze();
                    return new Rectangle { Fill = b };
                }
                double k = _esquerda ? 0.24 : 0.38, borda = _vw * 0.12;
                return new Grid
                {
                    Children =
                    {
                        R(x + _vw / 2, _vw / 2 + 22, _vh / 2 + 34, (0.8, 0.14), (0.92, 0.05), (1, 0)),
                        R(_esquerda ? x + _vw - borda : x + borda, borda + alcance + (_esquerda ? Espia : 0), _vh * 0.72, (0, k), (0.25, k * 0.82), (0.5, k * 0.42), (0.75, k * 0.12), (1, 0)),
                        new Rectangle { Fill = _grao },
                    }
                };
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
