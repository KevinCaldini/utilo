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
    /// se escolhe, arrasta e estica, também a própria tela gravada. Os lugares são frações da imagem, os mesmos números que o motor usa.
    /// </summary>
    sealed class Previa : Grid
    {
        const double Ima = 7, Alca = 11, Menor = 0.03;
        public const string Cam = "webcam", Tela = "tela";

        /// <summary>Algo que se pode pegar. R: onde aparece, em frações da imagem. Preso: ocupa a imagem inteira e não anda.</summary>
        readonly record struct Item(string Id, Lugar L, Rect R, bool Preso = false);

        readonly Border _fundo = new() { CornerRadius = Tokens.Raio, Background = Brushes.Black }, _imagem = new() { CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), IsHitTestVisible = false };
        readonly Superficie _viva = new();
        readonly Canvas _por = new() { Background = Brushes.Transparent, ClipToBounds = true };
        readonly Rectangle _sob = Contorno(1), _escolhido = Contorno(1.5);
        readonly Ellipse[] _alcas = new Ellipse[4];
        readonly Line _guiaX = Guia(), _guiaY = Guia();
        readonly Border _lugarDaCam;
        readonly TextBlock _textoDaCam, _recado;
        readonly StackPanel _vazio;
        readonly Border _pilula;
        double _proporcao = 16 / 9.0;
        bool _tem, _enquadra;

        string _id; Lugar _arrasta; int _canto = -1; Point _de; Rect _era; (double X, double Y) _olhava; bool _moveu;

        /// <summary>A escolha mudou (ou nada escolhido: nulo).</summary>
        public event Action<string> Escolheu;
        /// <summary>Dois cliques numa camada: abrir as opções dela.</summary>
        public event Action<string> Abrir;
        /// <summary>A imagem gravada passou a ter outra proporção.</summary>
        public event Action Formato;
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
            // enquadrar a webcam: uma faixa curta embaixo diz o que fazer e como terminar
            var ok = Kit.Botao("BotaoDoCabecalho", Kit.Meio("Pronto"), null, () => Enquadrar(false)); ok.Height = 28; ok.Margin = new Thickness(12, 0, 0, 0);
            var frase = Kit.Meio("Arraste a webcam para escolher o que aparece. A roda aproxima."); frase.FontSize = 12.5;
            _pilula = new Border { CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Padding = new Thickness(14, 7, 7, 7), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(12), Visibility = Visibility.Collapsed, Child = Kit.Fila(frase, ok) };
            Cores.Pintar(_pilula, Border.BackgroundProperty, Tokens.SuperficieSolida); Cores.Pintar(_pilula, Border.BorderBrushProperty, Bordas.Janela);
            Children.Add(_fundo); Children.Add(_viva); Children.Add(_imagem); Children.Add(_vazio); Children.Add(_por); Children.Add(_pilula);
            _por.MouseMove += Mexeu; _por.MouseLeftButtonDown += Apertou; _por.MouseLeftButtonUp += (_, e) => { Largar(true); e.Handled = true; };
            _por.MouseLeave += (_, __) => _sob.Visibility = Visibility.Collapsed;
            _por.LostMouseCapture += (_, __) => Largar(true);
            _por.MouseRightButtonUp += Menu; _por.MouseWheel += Roda;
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
            return ((int)Math.Round(Math.Clamp(v.X, 64, Mural.LarguraMaior)), (int)Math.Round(Math.Clamp(v.Y, 64, Mural.AlturaMaior)));
        }

        /// <summary>A placa de vídeo do Utilo não abriu as imagens do motor: até a próxima abertura elas vêm pela memória.</summary>
        public event Action SemPlaca;
        /// <summary>As imagens podem vir direto pela placa de vídeo.</summary>
        public static bool PorPlaca => Superficie.PorPlaca;
        public int Hz() => _viva.Hz();

        /// <summary>Como a prévia está agora, para as Configurações.</summary>
        public string Ritmo => _viva.Mostradas == 0 ? "" : $"{_viva.Mostradas} por segundo, {(_viva.NaPlaca ? "pela placa de vídeo" : "pela memória")}";

        /// <summary>Acompanha o que o motor diz da imagem: tamanho, formato e se há webcam. Quem mostra os quadros é a <see cref="Superficie"/>, na linha dela.</summary>
        public void Acompanhar()
        {
            if (Quadros.Nome is not { } nome) return;
            _viva.Abrir(nome, () => SemPlaca?.Invoke());
            var im = Quadros.Imagem; if (im.W < 2 || im.H < 2) return;
            double p = im.W / (double)im.H; _viva.Encaixar(_viva.RenderSize, im);
            // o tamanho vai em pontos inteiros, então a proporção oscila um pouco: só conta uma mudança que um ponto não explica
            if (Math.Abs(p - _proporcao) > Math.Max(0.004, 1.5 * p / im.H)) { _proporcao = p; Formato?.Invoke(); Acomodar(); Repegar(); }
            if (!_tem) { _tem = true; Atualizar(); }
            // a fonte mudou de formato (outra janela, ou a mesma esticada): o contorno acompanha
            if (Quadros.Tela != _fonte) { _fonte = Quadros.Tela; Repegar(); Marcar(); }
            Webcam();
        }

        /// <summary>Sem imagem (o motor fechou ou a janela se escondeu): nada fica guardado aqui.</summary>
        public void Apagar() { _tem = false; _viva.Fechar(); Largar(false); Enquadrar(false); Dizer("Abrindo a prévia…"); }

        void Dizer(string t) { _recado.Text = t; _vazio.Visibility = Peca.Se(t.Length > 0); }

        /// <summary>A maior área da proporção certa que cabe, centralizada.</summary>
        void Acomodar()
        {
            double w = ActualWidth, h = ActualHeight; if (w < 8 || h < 8) return;
            double iw = Math.Min(w, h * _proporcao), ih = iw / _proporcao;
            foreach (var x in new FrameworkElement[] { _fundo, _viva, _imagem, _por }) { x.Width = iw; x.Height = ih; x.HorizontalAlignment = HorizontalAlignment.Center; x.VerticalAlignment = VerticalAlignment.Center; }
            // o que passa da borda some na mesma curva
            _por.Clip = _viva.Clip = new RectangleGeometry(new Rect(0, 0, iw, ih), Tokens.Raio.TopLeft, Tokens.Raio.TopLeft);
            Marcar();
        }

        // ---------------- o que se pode pegar ----------------

        Size _fonte;

        /// <summary>De cima para baixo, na ordem em que o motor desenha: imagens e textos, webcam, desfoques e, por baixo de tudo, a tela gravada.</summary>
        IEnumerable<Item> Tudo()
        {
            var c = A.Atual; if (c == null) yield break;
            bool Mostra(Camada d) => d.Visivel && !c.Ocultas.Contains(d.Id);
            foreach (var d in Enumerable.Reverse(A.Camadas)) if (d.Tipo != "desfoque" && Mostra(d)) yield return new(d.Id, d, Onde(d));
            if (c.Cam && A.WebcamLigada) yield return new(Cam, c, Onde(c), c.CamCheia);
            if (!c.Tela) yield break;
            foreach (var d in Enumerable.Reverse(A.Camadas)) if (d.Tipo == "desfoque" && Mostra(d)) yield return new(d.Id, d, Onde(d));
            yield return new(Tela, c.LugarDaTela, Onde(c.LugarDaTela));
        }
        Item Achar(string id) => id == null ? default : Tudo().FirstOrDefault(x => x.Id == id);

        /// <summary>
        /// Onde o motor desenha aquilo, em frações da imagem. A tela gravada cabe inteira no lugar dela, sem deformar; a webcam tem a proporção da máscara; e o desfoque é
        /// medido dentro da tela gravada, porque anda junto com ela.
        /// </summary>
        Rect Onde(Lugar l)
        {
            if (l is Cena c) { var (x, y, w, h) = c.LugarDaCam(A.Mascara, _proporcao); return new(x, y, w, h); }
            if (l is Camada { Tipo: "desfoque" }) { var t = Onde(A.Atual.LugarDaTela); return new(t.X + l.X * t.Width, t.Y + l.Y * t.Height, l.W * t.Width, l.H * t.Height); }
            var f = Quadros.Tela; if (l is not Area || f.Width < 2 || f.Height < 2) return new(l.X, l.Y, l.W, l.H);
            double p = f.Width / f.Height, lw = Math.Min(l.W, l.H * p / _proporcao), lh = lw * _proporcao / p;
            return new(l.X + (l.W - lw) / 2, l.Y + (l.H - lh) / 2, lw, lh);
        }

        /// <summary>O contrário de <see cref="Onde"/>.</summary>
        void Guardar(Lugar l, Rect r)
        {
            if (l is Camada { Tipo: "desfoque" }) { var t = Onde(A.Atual.LugarDaTela); r = new((r.X - t.X) / t.Width, (r.Y - t.Y) / t.Height, r.Width / t.Width, r.Height / t.Height); }
            (l.X, l.Y, l.W, l.H) = (r.X, r.Y, r.Width, r.Height);
        }

        Rect Em(Rect r) => new(r.X * _por.Width, r.Y * _por.Height, r.Width * _por.Width, r.Height * _por.Height);
        static Point[] Cantos(Rect r) => new[] { r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight };

        public void Escolher(string id)
        {
            if (id != null && Achar(id).L == null) id = null;
            if (id == _id) { Marcar(); return; }
            _id = id; if (id != Cam) Enquadrar(false); Marcar(); Escolheu?.Invoke(id);
        }

        /// <summary>As escolhas mudaram noutro lugar.</summary>
        public void Atualizar()
        {
            if (_arrasta == null && _id != null && Achar(_id).L == null) Escolher(null); else Marcar();
            Webcam();
            // com imagem a fonte só é dita se sumiu: a webcam e as camadas continuam à vista
            Dizer(Motor.Fonte.Length > 0 && A.Atual is { Tela: true } ? Motor.Fonte : _tem ? "" : "Abrindo a prévia…");
        }

        void Webcam()
        {
            var c = A.Atual; bool falta = c is { Cam: true } && A.WebcamLigada && _tem && !Quadros.TemCam;
            _lugarDaCam.Visibility = Peca.Se(falta); if (!falta) return;
            _textoDaCam.Text = Motor.Webcam.Length > 0 ? Motor.Webcam : Motor.Webcams is { Count: 0 } ? "Nenhuma webcam encontrada" : "Abrindo a webcam…";
            Por(_lugarDaCam, Em(Onde(c)));
        }

        static void Por(FrameworkElement x, Rect r) { Canvas.SetLeft(x, r.X); Canvas.SetTop(x, r.Y); x.Width = r.Width; x.Height = r.Height; }

        void Marcar()
        {
            var i = Achar(_id); bool tem = i.L != null && !double.IsNaN(_por.Width);
            _escolhido.Visibility = Peca.Se(tem); foreach (var a in _alcas) a.Visibility = Peca.Se(tem && !i.Preso && !_enquadra);
            if (!tem) return;
            var r = Em(i.R); Por(_escolhido, r); var cs = Alcas(r);
            for (int k = 0; k < 4; k++) { Canvas.SetLeft(_alcas[k], cs[k].X - Alca / 2); Canvas.SetTop(_alcas[k], cs[k].Y - Alca / 2); }
        }

        /// <summary>As alças ficam nos cantos, mas nunca fora da imagem: a tela inteira também tem as dela à vista.</summary>
        Point[] Alcas(Rect r) => Array.ConvertAll(Cantos(r), c => new Point(Math.Clamp(c.X, Alca, Math.Max(Alca, _por.Width - Alca)), Math.Clamp(c.Y, Alca, Math.Max(Alca, _por.Height - Alca))));

        int CantoEm(Point p)
        {
            var i = Achar(_id); if (i.L == null || i.Preso || _enquadra) return -1;
            return Array.FindIndex(Alcas(Em(i.R)), c => (c - p).Length <= Alca);
        }

        Item Sob(Point p) => Tudo().FirstOrDefault(x => Em(x.R).Contains(p));

        /// <summary>A tela na imagem inteira só anda depois de escolhida: um clique perdido na prévia não a tira do lugar.</summary>
        bool Anda(Item i) => i.L != null && !i.Preso && (i.L is not Area { Cheio: true } || i.Id == _id);

        // ---------------- mouse ----------------

        void Apertou(object s, MouseButtonEventArgs e)
        {
            e.Handled = true; var p = e.GetPosition(_por); int canto = CantoEm(p); var alvo = canto >= 0 ? Achar(_id) : Sob(p);
            if (_enquadra)
            {
                // clicar fora da webcam termina o enquadramento
                if (Achar(Cam) is var w && (w.L == null || !Em(w.R).Contains(p))) { Enquadrar(false); return; }
                Pegar(w, -1, p); return;
            }
            bool podia = Anda(alvo); Escolher(alvo.Id);
            if (alvo.L == null) return;
            if (e.ClickCount == 2 && canto < 0) { if (alvo.Id == Cam) Enquadrar(true); else Abrir?.Invoke(alvo.Id); return; }
            if (podia) Pegar(alvo, canto, p);
        }

        void Pegar(Item i, int canto, Point p)
        {
            _arrasta = i.L; _canto = canto; _de = p; _era = i.R; _olhava = (A.CamX, A.CamY); _moveu = false; _sob.Visibility = Visibility.Collapsed; _por.CaptureMouse();
        }

        /// <summary>
        /// A imagem gravada mudou de formato no meio do arrasto (a primeira vez que a tela sai da imagem inteira, o vídeo passa a ter o tamanho do monitor): a conta
        /// recomeça de onde a coisa está agora.
        /// </summary>
        void Repegar() { if (_arrasta != null && !_enquadra) { _era = Onde(_arrasta); _de = Mouse.GetPosition(_por); } }

        void Mexeu(object s, MouseEventArgs e)
        {
            var p = e.GetPosition(_por);
            if (_arrasta == null)
            {
                int c = CantoEm(p); var x = _enquadra ? Achar(Cam) : Sob(p); bool anda = _enquadra ? Em(x.R).Contains(p) : Anda(x);
                _por.Cursor = c is 0 or 3 ? Cursors.SizeNWSE : c is 1 or 2 ? Cursors.SizeNESW : anda ? Cursors.SizeAll : null;
                _sob.Visibility = Peca.Se(anda && x.Id != _id); if (anda) { _sob.Opacity = 0.7; Por(_sob, Em(x.R)); }
                return;
            }
            double dx = (p.X - _de.X) / _por.Width, dy = (p.Y - _de.Y) / _por.Height;
            if (!_moveu && (p - _de).Length < 3) return;
            _moveu = true;
            if (_enquadra) { Olhar(dx, dy); return; }
            bool solto = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            if (_canto < 0) Mover(dx, dy, solto); else Esticar(dx, dy, solto);
            Marcar(); Webcam();
            Escolhas.Mudar(_ => { }, avisa: false);
        }

        // ---------------- enquadrar a webcam ----------------

        /// <summary>Liga e desliga o modo em que arrastar move a imagem da webcam dentro da máscara, e não a webcam.</summary>
        public void Enquadrar(bool sim)
        {
            if (sim && Achar(Cam).L == null) return;
            if (sim == _enquadra) return;
            if (!sim) Largar(true);
            _enquadra = sim; _pilula.Visibility = Peca.Se(sim); if (sim) Escolher(Cam); Marcar();
        }

        /// <summary>A parte da webcam que aparece, de 0 a 1, em cada lado.</summary>
        (double W, double H) Pedaco()
        {
            var c = Quadros.Cam; var r = Achar(Cam).R; if (c.Width < 2 || r.Width <= 0) return (1, 1);
            double pw = r.Width * _proporcao, ph = r.Height, k = Math.Max(pw / c.Width, ph / c.Height) * A.CamZoom;
            return (pw / (c.Width * k), ph / (c.Height * k));
        }

        /// <summary>O ponto que a pessoa pegou acompanha o mouse. Sem sobra de um lado, naquele lado ela não anda.</summary>
        void Olhar(double dx, double dy)
        {
            var (uw, uh) = Pedaco(); var r = _era; double Novo(double era, double anda, double u) => u > 0.995 ? era : Math.Clamp(era - 2 * anda * u / (1 - u), -1, 1);
            Cenas.Enquadrar(A.CamZoom, Novo(_olhava.X, dx / r.Width, uw), Novo(_olhava.Y, dy / r.Height, uh), false);
        }

        /// <summary>A roda em cima da webcam escolhida aproxima e afasta a imagem dela.</summary>
        void Roda(object s, MouseWheelEventArgs e)
        {
            var i = Achar(Cam); if (_id != Cam || _arrasta != null || i.L == null || !Em(i.R).Contains(e.GetPosition(_por))) return;
            e.Handled = true; Cenas.Enquadrar(A.CamZoom * Math.Pow(1.1, e.Delta / 120.0), A.CamX, A.CamY, true);
        }

        /// <summary>As linhas em que as bordas e o meio grudam: a moldura, o centro e os vizinhos.</summary>
        List<double> Linhas(bool deitado)
        {
            double margem = 0.03 * (deitado ? 1 / _proporcao : 1); var r = new List<double> { 0, 0.5, 1, margem, 1 - margem };
            foreach (var i in Tudo()) if (i.L != _arrasta && !(_arrasta is Area && i.L is Camada { Tipo: "desfoque" })) { double a = deitado ? i.R.X : i.R.Y, t = deitado ? i.R.Width : i.R.Height; r.Add(a); r.Add(a + t / 2); r.Add(a + t); }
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
            double w = _era.Width, h = _era.Height, x = _era.X + dx, y = _era.Y + dy; double? gx = null, gy = null;
            if (!solto)
            {
                var (ax, lx) = Grudar(Linhas(true), Ima / _por.Width, x, x + w / 2, x + w); var (ay, ly) = Grudar(Linhas(false), Ima / _por.Height, y, y + h / 2, y + h);
                x += ax; y += ay; gx = lx; gy = ly;
            }
            // sempre sobra um pedaço dentro da imagem para pegar de volta
            Guardar(_arrasta, new(Math.Clamp(x, -w + 0.03, 0.97), Math.Clamp(y, -h + 0.03, 0.97), w, h));
            Guias(gx, gy);
        }

        /// <summary>O canto oposto fica parado. Tela, webcam, imagem e texto guardam a proporção; o desfoque é livre, e com Shift também guarda.</summary>
        void Esticar(double dx, double dy, bool solto)
        {
            bool esq = _canto is 0 or 2, cima = _canto is 0 or 1;
            bool preso = _arrasta is not Camada { Tipo: "desfoque" } || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            double fx = esq ? _era.Right : _era.X, fy = cima ? _era.Bottom : _era.Y;     // o canto parado
            double w = _era.Width + (esq ? -dx : dx), h = _era.Height + (cima ? -dy : dy); double? gx = null, gy = null;
            if (!solto)
            {
                var (ax, lx) = Grudar(Linhas(true), Ima / _por.Width, esq ? fx - w : fx + w); var (ay, ly) = Grudar(Linhas(false), Ima / _por.Height, cima ? fy - h : fy + h);
                if (lx != null) { w += esq ? -ax : ax; gx = lx; }
                if (ly != null && (!preso || lx == null)) { h += cima ? -ay : ay; gy = ly; }
            }
            if (preso)
            {
                // quem grudou manda; sem nada grudado, o lado que mais andou
                double k = gx != null ? w / _era.Width : gy != null ? h / _era.Height : Math.Max(w / _era.Width, h / _era.Height);
                k = Math.Clamp(k, Menor / Math.Min(_era.Width, _era.Height), 1.5 / Math.Max(_era.Width, _era.Height)); w = _era.Width * k; h = _era.Height * k;
            }
            w = Math.Clamp(w, Menor, 1.5); h = Math.Clamp(h, Menor, 1.5); Guardar(_arrasta, new(esq ? fx - w : fx, cima ? fy - h : fy, w, h));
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
            var (id, l, _, _) = Sob(e.GetPosition(_por)); if (l == null) return;
            e.Handled = true; Escolher(id);
            var itens = new List<MenuDeContexto.Item>();
            if (l is Camada d)
            {
                itens.Add(new(Icone.Lapis, "Editar", () => Abrir?.Invoke(id)));
                itens.Add(new(Icone.Cima, "Trazer para a frente", () => Escolhas.Mudar(a => { a.Camadas.Remove(d); a.Camadas.Add(d); }), A.Camadas.Count > 1 && A.Camadas[^1] != d));
                itens.Add(new("\uED1A", "Ocultar nesta cena", () => Escolhas.Mudar(a => a.Atual.Ocultas.Add(d.Id))));
                itens.Add(new(Icone.Lixeira, "Excluir", () => Camadas.Excluir(d), true, true));
            }
            else if (l is Area t)
            {
                itens.Add(new("\uE9A6", "Ocupar a imagem toda", () => Escolhas.Mudar(_ => t.Encher()), !t.Cheio));
                itens.Add(new("\uE73F", "Diminuir para o canto", () => { Escolhas.Mudar(_ => (t.X, t.Y, t.W, t.H) = (0.03, 0.47, 0.5, 0.5)); Escolher(Tela); }));
                itens.Add(new(Icone.Lapis, "Trocar o que é gravado", () => Abrir?.Invoke(id)));
            }
            else
            {
                itens.Add(new("\uE7C2", "Enquadrar", () => Enquadrar(true)));
                itens.Add(new("\uE740", "Escolher máscara", () => Abrir?.Invoke(id)));
                itens.Add(new("\uE7AD", "Espelhar", () => Escolhas.Mudar(a => a.Espelhar = !a.Espelhar)));
                itens.Add(new(Icone.Fechar, "Desligar a webcam", () => Cenas.LigarWebcam(false)));
            }
            MenuDeContexto.Abrir(_por, itens);
        }

        /// <summary>Uma tecla com algo escolhido: setas andam, Delete exclui, Esc desfaz o arrasto, termina o enquadramento ou solta.</summary>
        public bool Tecla(Key k)
        {
            var i = Achar(_id); if (i.L == null) return false;
            if (_arrasta != null)
            {
                if (k != Key.Escape) return false;
                if (_enquadra) Cenas.Enquadrar(A.CamZoom, _olhava.X, _olhava.Y, false); else Guardar(_arrasta, _era);
                _moveu = false; Largar(false); Escolhas.Mudar(_ => { }); return true;
            }
            if (k == Key.Escape) { if (_enquadra) Enquadrar(false); else Escolher(null); return true; }
            if (k == Key.Delete) { if (i.L is not Camada d) return false; Camadas.Excluir(d); return true; }
            double dx = (k == Key.Right ? 1 : k == Key.Left ? -1 : 0) / _por.Width, dy = (k == Key.Down ? 1 : k == Key.Up ? -1 : 0) / _por.Height;
            if (dx == 0 && dy == 0 || i.Preso) return false;
            if (_enquadra) { _olhava = (A.CamX, A.CamY); _era = i.R; Olhar(dx * 4, dy * 4); Escolhas.Mudar(_ => { }); return true; }
            var r = i.R; r.Offset(dx, dy); Guardar(i.L, r); i.L.Conferir(); Escolhas.Mudar(_ => { });
            return true;
        }
    }
}
