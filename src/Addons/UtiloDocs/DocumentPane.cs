using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// Um lado da área de documento: desenha a página com o zoom da vez e cuida da roda, de arrastar com o botão do meio ou com a barra de
    /// espaço. Quem herda põe o que vai por cima (cantos, caixas do OCR, assinaturas). Zoom e arrastar só mudam a posição da imagem na
    /// placa de vídeo; ela não é refeita.
    /// </summary>
    abstract class DocumentPane : FrameworkElement
    {
        protected const double Folga = 12;
        /// <summary>A faixa de baixo é da pílula de zoom: a página ajustada para antes dela.</summary>
        const double Pe = 34;
        double Alto => ActualHeight - Pe;
        protected readonly ViewportState Vista;
        Quadro _q;
        int _giro;
        Point? _puxa;
        double _dpi = 1;

        protected DocumentPane(ViewportState v)
        {
            Vista = v; ClipToBounds = true; Focusable = false;
            v.Mudou += InvalidateVisual;
            SmoothWheel.SetOwnWheel(this, true);
            // o nível de zoom já escolhe uma imagem perto do tamanho: o resto é com a placa de vídeo
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.LowQuality);
            // o tema trocou: o que é desenhado à mão se refaz
            SetResourceReference(TemaProperty, Cores.TemaDaVez);
        }

        // guardado como object: fora da janela o recurso some e volta ao padrão, que precisa ser diferente dos dois temas
        static readonly DependencyProperty TemaProperty = DependencyProperty.Register("Tema", typeof(object), typeof(DocumentPane), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public Quadro Quadro { get => _q; set { _q = value; InvalidateVisual(); } }
        /// <summary>Quartos de volta com que a imagem é mostrada (só o Original: o resultado já vem girado).</summary>
        public int Giro { get => _giro; set { _giro = value; InvalidateVisual(); } }
        /// <summary>A barra de espaço está apertada: arrastar move a página, sem pegar cantos nem assinaturas.</summary>
        public static bool Espaco { get; set; }
        /// <summary>Pixels de verdade do monitor em cada unidade daqui (escala do Windows e a da própria tela).</summary>
        public double Densidade { get => _dpi; set { if (_dpi == value) return; _dpi = value; InvalidateVisual(); } }

        protected bool Deitada => _giro % 2 == 1;
        double Aspecto => _q == null ? 1 : Deitada ? 1 / _q.Aspecto : _q.Aspecto;

        /// <summary>O tamanho da página com zoom 1.</summary>
        Size Cabe()
        {
            double w = Math.Max(20, ActualWidth - 2 * Folga), h = Math.Max(20, Alto - 2 * Folga);
            return w / h > Aspecto ? new Size(h * Aspecto, h) : new Size(w, w / Aspecto);
        }

        /// <summary>Onde a página está agora.</summary>
        protected Rect Lugar
        {
            get
            {
                var c = Cabe(); double w = c.Width * Vista.Zoom, h = c.Height * Vista.Zoom;
                return new Rect(Encostar(Vista.Cx, w, ActualWidth, 0), Encostar(Vista.Cy, h, ActualHeight, Pe), w, h);
            }
        }

        /// <summary>Página menor que o lado fica no meio; maior, nunca solta da beirada.</summary>
        static double Encostar(double c, double t, double lado, double pe) => t + 2 * Folga <= lado - pe + 0.5 ? (lado - pe - t) / 2 : Math.Clamp(lado / 2 - c * t, lado - pe - t - Folga, Folga);

        /// <summary>Quantas unidades daqui valem um pixel da foto com zoom 1.</summary>
        public double EscalaDeCaber(double larguraEmPixels) => Cabe().Width / Math.Max(1, larguraEmPixels);

        protected Point NaTela(Ponto p) { var r = Lugar; return new Point(r.X + p.X * r.Width, r.Y + p.Y * r.Height); }
        protected Rect NaTela(Ret p) { var r = Lugar; return new Rect(r.X + p.X * r.Width, r.Y + p.Y * r.Height, p.W * r.Width, p.H * r.Height); }
        protected Ponto NaPagina(Point p) { var r = Lugar; return new Ponto((p.X - r.X) / r.Width, (p.Y - r.Y) / r.Height); }

        // ---------------- desenhar ----------------

        protected override void OnRender(DrawingContext d)
        {
            // recebe o mouse na área inteira
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (_q == null) return;
            var r = Lugar;
            Imagem(d, r);
            Por(d, r);
        }

        void Imagem(DrawingContext d, Rect r)
        {
            var img = _q.Para((Deitada ? r.Height : r.Width) * _dpi);
            if (_giro == 0) d.DrawImage(img, r);
            else
            {
                d.PushTransform(new MatrixTransform(Girar(r)));
                d.DrawImage(img, new Rect(0, 0, 1, 1));
                d.Pop();
            }
            // o contorno fino separa o papel branco do fundo claro
            d.DrawRectangle(null, Pena(Cores.Claro ? Color.FromArgb(0x30, 0, 0, 0) : Color.FromArgb(0x26, 255, 255, 255), 1), r);
        }

        /// <summary>Leva o quadrado de lado 1 da imagem sem giro para o lugar dela na tela.</summary>
        Matrix Girar(Rect r) => _giro switch
        {
            1 => new Matrix(0, r.Height, -r.Width, 0, r.Right, r.Top),
            2 => new Matrix(-r.Width, 0, 0, -r.Height, r.Right, r.Bottom),
            3 => new Matrix(0, -r.Height, r.Width, 0, r.Left, r.Bottom),
            _ => new Matrix(r.Width, 0, 0, r.Height, r.Left, r.Top),
        };

        protected abstract void Por(DrawingContext d, Rect pagina);

        protected static readonly Color Azul = Tokens.Acento;
        static readonly Dictionary<(Color, double), Pen> _penas = new();
        static readonly Dictionary<Color, SolidColorBrush> _tintas = new();
        protected static Pen Pena(Color c, double w) { if (!_penas.TryGetValue((c, w), out var p)) { p = new Pen(Tinta(c), w) { LineJoin = PenLineJoin.Round }; p.Freeze(); _penas[(c, w)] = p; } return p; }
        protected static Brush Tinta(Color c) { if (!_tintas.TryGetValue(c, out var b)) _tintas[c] = b = Tokens.Pincel(c); return b; }

        /// <summary>A imagem em volta de um ponto, ampliada, dentro de um círculo.</summary>
        protected void Lupa(DrawingContext d, Point meio, double raio, Ponto onde, double aumento)
        {
            var r = Lugar; double w = r.Width * aumento, h = r.Height * aumento;
            var a = new Rect(meio.X - onde.X * w, meio.Y - onde.Y * h, w, h);
            d.DrawEllipse(Tinta(Cores.Claro ? Color.FromRgb(0xE4, 0xE4, 0xE4) : Color.FromRgb(0x1E, 0x1E, 0x1E)), null, meio, raio, raio);
            d.PushClip(new EllipseGeometry(meio, raio, raio));
            d.PushTransform(new MatrixTransform(Girar(a)));
            d.DrawImage(_q.Para((Deitada ? h : w) * _dpi), new Rect(0, 0, 1, 1));
            d.Pop();
            NaLupa(d, a);
            d.Pop();
            d.DrawEllipse(null, Pena(Colors.White, 3), meio, raio, raio);
            d.DrawEllipse(null, Pena(Azul, 1.5), meio, raio + 1, raio + 1);
        }
        protected virtual void NaLupa(DrawingContext d, Rect pagina) { }

        // ---------------- mouse ----------------

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (_q == null || Arraste.Ocupado) return;
            e.Handled = true;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { Aproximar(Math.Pow(1.2, e.Delta / 120.0), e.GetPosition(this)); return; }
            // sem o Ctrl a roda anda pela página ampliada
            double passo = -e.Delta * 0.55; var r = Lugar;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) { if (r.Width > ActualWidth) Vista.Ir(Vista.Alvo, Vista.Cx + passo / r.Width, Vista.Cy); }
            else if (r.Height > Alto) Vista.Ir(Vista.Alvo, Vista.Cx, Vista.Cy + passo / r.Height);
        }

        /// <summary>Muda o zoom sem tirar do lugar o ponto debaixo do mouse.</summary>
        public void Aproximar(double vezes, Point? em = null)
        {
            if (_q == null) return;
            var p = em ?? new Point(ActualWidth / 2, ActualHeight / 2);
            double z = Math.Clamp(Vista.Alvo * vezes, ViewportState.Menor, ViewportState.Maior);
            var c = Cabe(); var o = NaPagina(p);
            double w = c.Width * z, h = c.Height * z;
            Vista.Ir(z, w + 2 * Folga <= ActualWidth ? 0.5 : (ActualWidth / 2 - p.X) / w + Math.Clamp(o.X, 0, 1), h + 2 * Folga <= Alto ? 0.5 : (ActualHeight / 2 - p.Y) / h + Math.Clamp(o.Y, 0, 1));
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Handled || _q == null) return;
            if (e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && Espaco))
            {
                _puxa = e.GetPosition(this); CaptureMouse(); Cursor = Cursors.SizeAll; e.Handled = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_puxa is not { } a) return;
            var p = e.GetPosition(this); var r = Lugar; _puxa = p;
            Vista.Mover(r.Width > ActualWidth - 2 * Folga ? -(p.X - a.X) / r.Width : 0, r.Height > Alto - 2 * Folga ? -(p.Y - a.Y) / r.Height : 0);
        }

        protected override void OnMouseUp(MouseButtonEventArgs e) { base.OnMouseUp(e); if (Puxando) { Largar(); ReleaseMouseCapture(); e.Handled = true; } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); Largar(); }
        protected bool Puxando => _puxa != null;
        void Largar() { if (_puxa == null) return; _puxa = null; Cursor = Espaco ? Cursors.SizeAll : null; }

        /// <summary>Arrastando algo: a roda não muda o zoom debaixo da mão.</summary>
        protected static class Arraste { public static bool Ocupado; }
    }

    /// <summary>A foto como veio, com os quatro cantos do papel para ajustar.</summary>
    sealed class OriginalPane : DocumentPane
    {
        const double Raio = 7, Pega = 18, Lente = 62;
        Pagina _p;
        int _sobre = -1, _pega = -1;
        Vector _folga;
        Ponto[] _antes;

        public OriginalPane(ViewportState v) : base(v) { }

        /// <summary>Os cantos aparecem para arrastar. Sem isto fica só o contorno, de leve.</summary>
        bool _editar;
        public bool Editar { get => _editar; set { if (_editar == value) return; _editar = value; _sobre = -1; Cursor = null; InvalidateVisual(); } }
        public Pagina Pagina { get => _p; set { Soltar(false); _p = value; Giro = value?.Giro ?? 0; } }

        /// <summary>Um canto andou (falso) ou foi solto (verdadeiro).</summary>
        public event Action<bool> Mexeu;

        Point Canto(int i) => NaTela(Pagina.NaTela(_p.Cantos[i], _p.Giro));

        protected override void Por(DrawingContext d, Rect r)
        {
            if (_p == null || (!_editar && !_p.Alinhada)) return;
            var c = new Point[4]; for (int i = 0; i < 4; i++) c[i] = Canto(i);
            var forma = Forma(c);
            // o que vai ficar de fora escurece
            d.DrawGeometry(Tinta(Color.FromArgb(_editar ? (byte)0x73 : (byte)0x40, 0, 0, 0)), null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(r), forma));
            d.DrawGeometry(null, Pena(_editar ? Azul : Color.FromArgb(0xB0, Azul.R, Azul.G, Azul.B), _editar ? 2 : 1.2), forma);
            if (!_editar) return;
            for (int i = 0; i < 4; i++)
            {
                bool vivo = i == _sobre || i == _pega;
                d.DrawEllipse(Tinta(Color.FromArgb(vivo ? (byte)0x55 : (byte)0x30, Azul.R, Azul.G, Azul.B)), null, c[i], Raio + (vivo ? 7 : 4), Raio + (vivo ? 7 : 4));
                d.DrawEllipse(Tinta(Azul), Pena(Colors.White, 2), c[i], Raio, Raio);
            }
            if (_pega < 0) return;
            // a lupa fica do lado de dentro, longe da mão, e nunca sai da área
            var p = c[_pega]; var meio = new Point(p.X + (p.X < ActualWidth / 2 ? 1 : -1) * (Lente + 34), p.Y + (p.Y < ActualHeight / 2 ? 1 : -1) * (Lente + 34));
            meio = new Point(Math.Clamp(meio.X, Math.Min(Lente + 4, ActualWidth / 2), Math.Max(ActualWidth - Lente - 4, ActualWidth / 2)), Math.Clamp(meio.Y, Math.Min(Lente + 4, ActualHeight / 2), Math.Max(ActualHeight - Lente - 4, ActualHeight / 2)));
            Lupa(d, meio, Lente, Pagina.NaTela(_p.Cantos[_pega], _p.Giro), 3);
            d.DrawLine(Pena(Azul, 1.2), meio + new Vector(-7, 0), meio + new Vector(7, 0)); d.DrawLine(Pena(Azul, 1.2), meio + new Vector(0, -7), meio + new Vector(0, 7));
        }

        protected override void NaLupa(DrawingContext d, Rect r)
        {
            var c = new Point[4];
            for (int i = 0; i < 4; i++) { var t = Pagina.NaTela(_p.Cantos[i], _p.Giro); c[i] = new Point(r.X + t.X * r.Width, r.Y + t.Y * r.Height); }
            d.DrawGeometry(null, Pena(Color.FromArgb(0xC0, Azul.R, Azul.G, Azul.B), 1.4), Forma(c));
        }

        static StreamGeometry Forma(Point[] c)
        {
            var g = new StreamGeometry();
            using (var s = g.Open()) { s.BeginFigure(c[0], true, true); s.PolyLineTo(new[] { c[1], c[2], c[3] }, true, true); }
            g.Freeze();
            return g;
        }

        int Perto(Point p)
        {
            int m = -1; double d = Pega;
            for (int i = 0; i < 4; i++) { double x = (Canto(i) - p).Length; if (x < d) { d = x; m = i; } }
            return m;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (e.Handled || !_editar || _p == null || Quadro == null || Espaco) return;
            int i = Perto(e.GetPosition(this));
            if (i < 0) return;
            _pega = i; _folga = Canto(i) - e.GetPosition(this); _antes = (Ponto[])_p.Cantos.Clone(); Arraste.Ocupado = true;
            CaptureMouse(); e.Handled = true; InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Puxando || !_editar || _p == null || Quadro == null) return;
            if (_pega < 0)
            {
                int i = Espaco ? -1 : Perto(e.GetPosition(this));
                if (i != _sobre) { _sobre = i; Cursor = Espaco ? Cursors.SizeAll : i < 0 ? null : Cursors.Hand; InvalidateVisual(); }
                return;
            }
            var t = NaPagina(e.GetPosition(this) + _folga);
            var n = Pagina.NaFoto(new Ponto(Math.Clamp(t.X, 0, 1), Math.Clamp(t.Y, 0, 1)), _p.Giro);
            var novos = (Ponto[])_p.Cantos.Clone(); novos[_pega] = n;
            // um canto não passa por cima do outro: a página viraria do avesso
            if (!PerspectiveService.Valido(novos)) return;
            _p.Cantos = novos; _p.Procurada = true; _p.MudouForma();
            InvalidateVisual(); Mexeu?.Invoke(false);
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (_pega >= 0 && e.ChangedButton == MouseButton.Left) { e.Handled = true; Soltar(true); return; }
            base.OnMouseUp(e);
        }

        protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); if (_pega < 0 && _sobre >= 0) { _sobre = -1; Cursor = null; InvalidateVisual(); } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (_pega >= 0) Soltar(true); }

        void Soltar(bool avisar)
        {
            if (_pega < 0) return;
            _pega = -1; Arraste.Ocupado = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            InvalidateVisual();
            if (avisar) Mexeu?.Invoke(true);
        }

        /// <summary>Esc no meio do arraste: o canto volta para onde estava.</summary>
        public bool Desistir()
        {
            if (_pega < 0) return false;
            _p.Cantos = _antes; Soltar(true);
            return true;
        }
    }
}
