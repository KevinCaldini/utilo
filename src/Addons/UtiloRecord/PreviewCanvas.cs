using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// A prévia ao vivo, no tamanho certo da gravação, e as alças por cima dela. A imagem vem pronta do motor, com a webcam, os textos e o desfoque; aqui só
    /// se escolhe, arrasta e estica. Os lugares são frações da imagem, os mesmos números que o motor usa.
    /// </summary>
    sealed class Previa : Grid
    {
        const double Ima = 7, Alca = 11, Menor = 0.03;
        public const string Cam = "webcam";

        readonly Border _imagem = new() { CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Background = Brushes.Black };
        readonly ImageBrush _pincel = new() { Stretch = Stretch.Fill };
        readonly Canvas _por = new() { Background = Brushes.Transparent, ClipToBounds = true };
        readonly Rectangle _sob = Contorno(1), _escolhido = Contorno(1.5);
        readonly Ellipse[] _alcas = new Ellipse[4];
        readonly Line _guiaX = Guia(), _guiaY = Guia();
        readonly Border _lugarDaCam;
        readonly TextBlock _textoDaCam, _recado;
        readonly StackPanel _vazio;
        double _proporcao = 16 / 9.0;
        bool _tem;

        string _id; Lugar _arrasta; int _canto = -1; Point _de; (double X, double Y, double W, double H) _era; bool _moveu;

        /// <summary>A escolha mudou (ou nada escolhido: nulo).</summary>
        public event Action<string> Escolheu;
        /// <summary>Dois cliques numa camada: abrir as opções dela.</summary>
        public event Action<string> Abrir;
        /// <summary>A área mudou de tamanho: o motor pode mandar a prévia na medida.</summary>
        public event Action Mediu;

        static Rectangle Contorno(double grosso)
        {
            var r = new Rectangle { StrokeThickness = grosso, IsHitTestVisible = false, Visibility = Visibility.Collapsed, RadiusX = 2, RadiusY = 2 };
            return Cores.Pintar(r, Shape.StrokeProperty, Tokens.Acento);
        }
        static Line Guia() => Cores.Pintar(new Line { StrokeThickness = 1, IsHitTestVisible = false, Visibility = Visibility.Collapsed, StrokeDashArray = { 4, 3 } }, Shape.StrokeProperty, Tokens.Acento);

        public Previa()
        {
            Background = Brushes.Transparent;
            Cores.Pintar(_imagem, Border.BorderBrushProperty, Bordas.Cartao);
            _recado = new TextBlock { FontSize = 13, Foreground = Brushes.White, Opacity = 0.75, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 };
            var olho = Kit.Glifo("\uE7F4", 30); olho.Foreground = Brushes.White; olho.Opacity = 0.35; olho.Margin = new Thickness(0, 0, 0, 12);
            _vazio = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false, Children = { olho, _recado } };
            _textoDaCam = new TextBlock { FontSize = 11, Foreground = Brushes.White, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6), VerticalAlignment = VerticalAlignment.Center };
            _lugarDaCam = new Border { Background = Tokens.Pincel(Color.FromArgb(0x99, 0x20, 0x20, 0x20)), CornerRadius = new CornerRadius(8), IsHitTestVisible = false, Visibility = Visibility.Collapsed, Child = _textoDaCam };
            foreach (var x in new UIElement[] { _lugarDaCam, _sob, _guiaX, _guiaY, _escolhido }) _por.Children.Add(x);
            for (int i = 0; i < 4; i++)
            {
                _alcas[i] = new Ellipse { Width = Alca, Height = Alca, Fill = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
                Cores.Pintar(_alcas[i], Shape.StrokeProperty, Tokens.Acento); _por.Children.Add(_alcas[i]);
            }
            Children.Add(_imagem); Children.Add(_vazio); Children.Add(_por);
            _por.MouseMove += Mexeu; _por.MouseLeftButtonDown += Apertou; _por.MouseLeftButtonUp += (_, e) => { Largar(true); e.Handled = true; };
            _por.MouseLeave += (_, __) => _sob.Visibility = Visibility.Collapsed;
            _por.LostMouseCapture += (_, __) => Largar(true);
            _por.MouseRightButtonUp += Menu;
            SizeChanged += (_, __) => { Acomodar(); Mediu?.Invoke(); };
            Dizer("Abrindo a prévia…");
        }

        static Ajustes A => Escolhas.A;
        public string Escolhido => _id;
        /// <summary>Largura dividida pela altura do que está sendo gravado.</summary>
        public double Proporcao => _proporcao;

        // ---------------- a imagem ----------------

        /// <summary>O tamanho da área em pontos da tela, para pedir ao motor uma prévia sem sobra.</summary>
        public (int W, int H) Pixels()
        {
            if (!IsVisible || ActualWidth < 8 || PresentationSource.FromVisual(this) == null) return (0, 0);
            var v = PointToScreen(new Point(ActualWidth, ActualHeight)) - PointToScreen(new Point());
            return ((int)Math.Clamp(v.X, 64, 1280), (int)Math.Clamp(v.Y, 64, 720));
        }

        /// <summary>Chegou um quadro novo.</summary>
        public void Quadro()
        {
            var im = Quadros.Imagem; if (im == null) return;
            if (_pincel.ImageSource != im) { _pincel.ImageSource = im; _imagem.Background = _pincel; }
            double p = im.PixelWidth / (double)im.PixelHeight;
            if (Math.Abs(p - _proporcao) > 0.004) { _proporcao = p; Acomodar(); }
            if (!_tem) { _tem = true; Atualizar(); }
            Webcam();
        }

        /// <summary>Sem imagem (o motor fechou ou a janela se escondeu): nada fica guardado aqui.</summary>
        public void Apagar() { _tem = false; _pincel.ImageSource = null; _imagem.Background = Brushes.Black; Largar(false); Dizer("Abrindo a prévia…"); }

        void Dizer(string t) { _recado.Text = t; _vazio.Visibility = Peca.Se(t.Length > 0); }

        /// <summary>A maior área da proporção certa que cabe, centralizada.</summary>
        void Acomodar()
        {
            double w = ActualWidth, h = ActualHeight; if (w < 8 || h < 8) return;
            double iw = Math.Min(w, h * _proporcao), ih = iw / _proporcao;
            foreach (var x in new FrameworkElement[] { _imagem, _por }) { x.Width = iw; x.Height = ih; x.HorizontalAlignment = HorizontalAlignment.Center; x.VerticalAlignment = VerticalAlignment.Center; }
            // o que passa da borda some na mesma curva
            _por.Clip = new RectangleGeometry(new Rect(0, 0, iw, ih), Tokens.Raio.TopLeft, Tokens.Raio.TopLeft);
            Marcar();
        }

        // ---------------- o que se pode pegar ----------------

        /// <summary>De cima para baixo, na ordem em que o motor desenha: imagens e textos, webcam, desfoques.</summary>
        static IEnumerable<(string Id, Lugar L)> Tudo()
        {
            var c = A.Atual; if (c == null) yield break;
            bool A_(Camada d) => d.Visivel && !c.Ocultas.Contains(d.Id);
            foreach (var d in Enumerable.Reverse(A.Camadas)) if (d.Tipo != "desfoque" && A_(d)) yield return (d.Id, d);
            if (c.Cam && !c.CamCheia && A.WebcamLigada) yield return (Cam, c);
            if (c.Tela) foreach (var d in Enumerable.Reverse(A.Camadas)) if (d.Tipo == "desfoque" && A_(d)) yield return (d.Id, d);
        }
        static Lugar Achar(string id) => Tudo().FirstOrDefault(x => x.Id == id).L;

        Rect Em(Lugar l) => new(l.X * _por.Width, l.Y * _por.Height, l.W * _por.Width, l.H * _por.Height);
        static Point[] Cantos(Rect r) => new[] { r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight };

        public void Escolher(string id)
        {
            if (id != null && Achar(id) == null) id = null;
            if (id == _id) { Marcar(); return; }
            _id = id; Marcar(); Escolheu?.Invoke(id);
        }

        /// <summary>As escolhas mudaram noutro lugar.</summary>
        public void Atualizar()
        {
            if (_arrasta == null && _id != null && Achar(_id) == null) Escolher(null); else Marcar();
            Webcam();
            // com imagem a fonte só é dita se sumiu: a webcam e as camadas continuam à vista
            Dizer(Motor.Fonte.Length > 0 && A.Atual is { Tela: true } ? Motor.Fonte : _tem ? "" : "Abrindo a prévia…");
        }

        void Webcam()
        {
            var c = A.Atual; bool falta = c is { Cam: true } && A.WebcamLigada && _tem && !Quadros.TemCam;
            _lugarDaCam.Visibility = Peca.Se(falta); if (!falta) return;
            _textoDaCam.Text = Motor.Webcam.Length > 0 ? Motor.Webcam : Motor.Webcams is { Count: 0 } ? "Nenhuma webcam encontrada" : "Abrindo a webcam…";
            Por(_lugarDaCam, c.CamCheia ? new Rect(0, 0, _por.Width, _por.Height) : Em(c));
        }

        static void Por(FrameworkElement x, Rect r) { Canvas.SetLeft(x, r.X); Canvas.SetTop(x, r.Y); x.Width = r.Width; x.Height = r.Height; }

        void Marcar()
        {
            var l = _id == null ? null : Achar(_id);
            _escolhido.Visibility = Peca.Se(l != null); foreach (var a in _alcas) a.Visibility = _escolhido.Visibility;
            if (l == null || double.IsNaN(_por.Width)) return;
            var r = Em(l); Por(_escolhido, r); var cs = Cantos(r);
            for (int i = 0; i < 4; i++) { Canvas.SetLeft(_alcas[i], cs[i].X - Alca / 2); Canvas.SetTop(_alcas[i], cs[i].Y - Alca / 2); }
        }

        int CantoEm(Point p)
        {
            if (_id == null || Achar(_id) is not { } l) return -1;
            var cs = Cantos(Em(l)); return Array.FindIndex(cs, c => (c - p).Length <= Alca);
        }

        (string Id, Lugar L) Sob(Point p) => Tudo().FirstOrDefault(x => Em(x.L).Contains(p));

        // ---------------- mouse ----------------

        void Apertou(object s, MouseButtonEventArgs e)
        {
            e.Handled = true; var p = e.GetPosition(_por); int canto = CantoEm(p);
            var alvo = canto >= 0 ? (Id: _id, L: Achar(_id)) : Sob(p);
            Escolher(alvo.Id);
            if (alvo.L == null) return;
            if (e.ClickCount == 2 && canto < 0) { Abrir?.Invoke(alvo.Id); return; }
            _arrasta = alvo.L; _canto = canto; _de = p; _era = (alvo.L.X, alvo.L.Y, alvo.L.W, alvo.L.H); _moveu = false;
            _sob.Visibility = Visibility.Collapsed; _por.CaptureMouse();
        }

        void Mexeu(object s, MouseEventArgs e)
        {
            var p = e.GetPosition(_por);
            if (_arrasta == null)
            {
                int c = CantoEm(p); var x = Sob(p);
                _por.Cursor = c is 0 or 3 ? Cursors.SizeNWSE : c is 1 or 2 ? Cursors.SizeNESW : x.L != null ? Cursors.SizeAll : null;
                _sob.Visibility = Peca.Se(x.L != null && x.Id != _id); if (x.L != null) { _sob.Opacity = 0.7; Por(_sob, Em(x.L)); }
                return;
            }
            double dx = (p.X - _de.X) / _por.Width, dy = (p.Y - _de.Y) / _por.Height;
            if (!_moveu && (p - _de).Length < 3) return;
            _moveu = true;
            bool solto = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            if (_canto < 0) Mover(dx, dy, solto); else Esticar(dx, dy, solto);
            Marcar(); Webcam();
            Escolhas.Mudar(_ => { }, avisa: false);
        }

        /// <summary>As linhas em que as bordas e o meio grudam: a moldura, o centro e os vizinhos.</summary>
        List<double> Linhas(bool deitado)
        {
            double margem = 0.03 * (deitado ? 1 / _proporcao : 1); var r = new List<double> { 0, 0.5, 1, margem, 1 - margem };
            foreach (var (_, l) in Tudo()) if (l != _arrasta) { double a = deitado ? l.X : l.Y, t = deitado ? l.W : l.H; r.Add(a); r.Add(a + t / 2); r.Add(a + t); }
            return r;
        }

        /// <summary>O ajuste que leva um dos pontos à linha mais perto, e a linha (nulo: nenhuma perto).</summary>
        static (double Anda, double? Linha) Grudar(List<double> linhas, double alcance, params double[] pontos)
        {
            double melhor = alcance; double? qual = null; double anda = 0;
            foreach (var l in linhas) foreach (var q in pontos) if (Math.Abs(l - q) < melhor) { melhor = Math.Abs(l - q); qual = l; anda = l - q; }
            return (anda, qual);
        }

        void Guias(double? x, double? y)
        {
            _guiaX.Visibility = Peca.Se(x != null); _guiaY.Visibility = Peca.Se(y != null);
            if (x is { } a) { _guiaX.X1 = _guiaX.X2 = Math.Clamp(a * _por.Width, 0.5, _por.Width - 0.5); _guiaX.Y1 = 0; _guiaX.Y2 = _por.Height; }
            if (y is { } b) { _guiaY.Y1 = _guiaY.Y2 = Math.Clamp(b * _por.Height, 0.5, _por.Height - 0.5); _guiaY.X1 = 0; _guiaY.X2 = _por.Width; }
        }

        void Mover(double dx, double dy, bool solto)
        {
            var l = _arrasta; double x = _era.X + dx, y = _era.Y + dy; double? gx = null, gy = null;
            if (!solto)
            {
                var (ax, lx) = Grudar(Linhas(true), Ima / _por.Width, x, x + l.W / 2, x + l.W); var (ay, ly) = Grudar(Linhas(false), Ima / _por.Height, y, y + l.H / 2, y + l.H);
                x += ax; y += ay; gx = lx; gy = ly;
            }
            // sempre sobra um pedaço dentro da imagem para pegar de volta
            l.X = Math.Clamp(x, -l.W + 0.03, 0.97); l.Y = Math.Clamp(y, -l.H + 0.03, 0.97);
            Guias(gx, gy);
        }

        /// <summary>O canto oposto fica parado. Webcam, imagem e texto guardam a proporção; o desfoque é livre, e com Shift também guarda.</summary>
        void Esticar(double dx, double dy, bool solto)
        {
            var l = _arrasta; bool esq = _canto is 0 or 2, cima = _canto is 0 or 1;
            bool preso = l is not Camada { Tipo: "desfoque" } || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            double fx = esq ? _era.X + _era.W : _era.X, fy = cima ? _era.Y + _era.H : _era.Y;     // o canto parado
            double w = _era.W + (esq ? -dx : dx), h = _era.H + (cima ? -dy : dy); double? gx = null, gy = null;
            if (!solto)
            {
                var (ax, lx) = Grudar(Linhas(true), Ima / _por.Width, esq ? fx - w : fx + w); var (ay, ly) = Grudar(Linhas(false), Ima / _por.Height, cima ? fy - h : fy + h);
                if (lx != null) { w += esq ? -ax : ax; gx = lx; }
                if (ly != null && (!preso || lx == null)) { h += cima ? -ay : ay; gy = ly; }
            }
            if (preso)
            {
                // quem grudou manda; sem nada grudado, o lado que mais andou
                double k = gx != null ? w / _era.W : gy != null ? h / _era.H : Math.Max(w / _era.W, h / _era.H);
                k = Math.Clamp(k, Menor / Math.Min(_era.W, _era.H), 1.5 / Math.Max(_era.W, _era.H)); w = _era.W * k; h = _era.H * k;
            }
            l.W = Math.Clamp(w, Menor, 1.5); l.H = Math.Clamp(h, Menor, 1.5); l.X = esq ? fx - l.W : fx; l.Y = cima ? fy - l.H : fy;
            Guias(gx, gy);
        }

        void Largar(bool guarda)
        {
            if (_arrasta == null) return;
            _arrasta = null; _canto = -1; Guias(null, null); if (_por.IsMouseCaptured) _por.ReleaseMouseCapture();
            if (guarda && _moveu) Escolhas.Mudar(_ => { });
        }

        void Menu(object s, MouseButtonEventArgs e)
        {
            var (id, l) = Sob(e.GetPosition(_por)); if (l == null) return;
            e.Handled = true; Escolher(id);
            var itens = new List<MenuDeContexto.Item>();
            if (l is Camada d)
            {
                itens.Add(new(Icone.Lapis, "Editar", () => Abrir?.Invoke(id)));
                itens.Add(new(Icone.Cima, "Trazer para a frente", () => Escolhas.Mudar(a => { a.Camadas.Remove(d); a.Camadas.Add(d); }), A.Camadas.Count > 1 && A.Camadas[^1] != d));
                itens.Add(new("\uED1A", "Ocultar nesta cena", () => Escolhas.Mudar(a => a.Atual.Ocultas.Add(d.Id))));
                itens.Add(new(Icone.Lixeira, "Excluir", () => Camadas.Excluir(d), true, true));
            }
            else
            {
                itens.Add(new(Icone.Lapis, "Escolher máscara", () => Abrir?.Invoke(id)));
                itens.Add(new(Icone.Fechar, "Desligar a webcam", () => Cenas.LigarWebcam(false)));
            }
            MenuDeContexto.Abrir(_por, itens);
        }

        /// <summary>Uma tecla com algo escolhido: setas andam, Delete exclui, Esc solta.</summary>
        public bool Tecla(Key k)
        {
            if (_id == null || Achar(_id) is not { } l) return false;
            if (_arrasta != null) { if (k != Key.Escape) return false; (l.X, l.Y, l.W, l.H) = _era; _moveu = false; Largar(false); Escolhas.Mudar(_ => { }); return true; }
            double p = 1 / _por.Width, q = 1 / _por.Height;
            switch (k)
            {
                case Key.Escape: Escolher(null); return true;
                case Key.Delete: if (l is not Camada d) return false; Camadas.Excluir(d); return true;
                case Key.Left: l.X -= p; break;
                case Key.Right: l.X += p; break;
                case Key.Up: l.Y -= q; break;
                case Key.Down: l.Y += q; break;
                default: return false;
            }
            l.Conferir(); Escolhas.Mudar(_ => { });
            return true;
        }
    }
}
