using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Dial redondo e vazado: o anel de fora é o controle (arrastar em volta, roda do mouse em qualquer lugar dele, dois
    /// cliques voltam ao zero) e o círculo de dentro enche como líquido com o nível do som. Zero fica no topo; no sentido
    /// horário o valor sobe, no anti-horário volta ao zero e fica negativo.
    ///
    /// Desenha em camadas próprias (nada de layout): o fundo só quando muda de tamanho ou tema, o ponteiro só quando o valor
    /// anda, o líquido só quando o nível mexe.
    /// </summary>
    public sealed class RotaryDial : FrameworkElement
    {
        public enum Liquido { Nivel, Azul }

        const double Curso = 150;      // graus para cada lado do topo
        const double CursoUnico = 300; // de 0 ao máximo, quando não há lado negativo

        readonly DrawingVisual _fundo = new(), _agua = new(), _frente = new();
        readonly VisualCollection _camadas;
        readonly Liquido _tipo;
        readonly bool _negativo;
        double _valor, _mostra, _sob, _nivel, _alvo, _fase;
        double _nivelDesenhado = -1;
        bool _arrasta, _sujo = true, _claro;
        double _angulo, _anguloMouse;

        /// <summary>A pessoa mudou o valor (arrastando, com a roda ou com dois cliques).</summary>
        public event Action<double> Mudou;
        /// <summary>Texto do meio (o valor) e a unidade embaixo dele (nula: só o valor).</summary>
        public Func<double, string> Texto { get; init; } = v => v.ToString("0.#", PtBr);
        public string Unidade { get; init; }
        /// <summary>Quanto muda a cada clique da roda; arrastando, encaixa de meio em meio.</summary>
        public double Passo { get; init; } = 0.5;
        public double Minimo { get; }
        public double Maximo { get; }

        internal static readonly CultureInfo PtBr = new("pt-BR");
        static readonly Typeface Fonte = new(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Typeface FonteUnidade = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        public RotaryDial(double tamanho, double minimo, double maximo, Liquido tipo)
        {
            Width = Height = tamanho;
            Minimo = minimo; Maximo = maximo; _tipo = tipo; _negativo = minimo < 0;
            _camadas = new VisualCollection(this) { _fundo, _agua, _frente };
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = false;
            SmoothWheel.SetOwnWheel(this, true);
            _claro = ThemeKit.Light;
            SizeChanged += (_, __) => { DesenharFundo(); _sujo = true; _nivelDesenhado = -1; };
            Loaded += (_, __) => { if (_sujo) Frente(); };
        }

        protected override int VisualChildrenCount => _camadas.Count;
        protected override Visual GetVisualChild(int i) => _camadas[i];
        // o círculo inteiro recebe o mouse, também onde não há nada desenhado
        protected override HitTestResult HitTestCore(PointHitTestParameters p)
        {
            double r = Tam / 2;
            return (p.HitPoint - Centro).Length <= r ? new PointHitTestResult(this, p.HitPoint) : null;
        }

        double Tam => Math.Min(ActualWidth, ActualHeight);
        Point Centro => new(ActualWidth / 2, ActualHeight / 2);
        double Traco => Tam > 100 ? 6 : Tam > 70 ? 4.5 : 3.5;
        double RaioAnel => Tam / 2 - Traco * 1.1 - 0.5;
        double RaioDentro => RaioAnel - Traco * 0.5 - (Tam > 100 ? 7 : 4.5);

        public double Valor
        {
            get => _valor;
            set { value = Limitar(value); if (value == _valor) return; _valor = value; _sujo = true; if (!IsLoaded) _mostra = value; }
        }

        double Limitar(double v) => Math.Round(Math.Clamp(v, Minimo, Maximo) * 10) / 10;

        double Angulo(double v) => !_negativo ? v / Maximo * CursoUnico : v >= 0 ? v / Maximo * Curso : -v / Minimo * Curso;
        double DoAngulo(double a) => !_negativo ? a / CursoUnico * Maximo : a >= 0 ? a / Curso * Maximo : -a / Curso * Minimo;

        // ---------------- mouse ----------------

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            // sempre tratada aqui: a página de fora não anda junto, nem no fim do curso
            e.Handled = true;
            Mudar(_valor + e.Delta / 120.0 * Passo);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (e.ClickCount == 2) { Mudar(0); return; }
            _arrasta = CaptureMouse();
            _angulo = Angulo(_valor);
            _anguloMouse = Mouse(e.GetPosition(this));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_arrasta) return;
            var p = e.GetPosition(this);
            // bem no meio o ângulo pula de lado: espera o mouse se afastar
            if ((p - Centro).Length < Tam * 0.08) return;
            double a = Mouse(p), d = a - _anguloMouse;
            if (d > 180) d -= 360; else if (d < -180) d += 360;
            _anguloMouse = a;
            _angulo = Math.Clamp(_angulo + d, _negativo ? -Curso : 0, _negativo ? Curso : CursoUnico);
            // o zero segura um pouquinho, para dar para voltar nele sem mirar
            double v = Math.Abs(_angulo) < 2.5 ? 0 : Math.Round(DoAngulo(_angulo) * 2) / 2;
            Mudar(v);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (_arrasta) { e.Handled = true; ReleaseMouseCapture(); } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { _arrasta = false; }

        double Mouse(Point p) { var v = p - Centro; return Math.Atan2(v.X, -v.Y) * 180 / Math.PI; }

        void Mudar(double v)
        {
            v = Limitar(v);
            if (v == _valor) return;
            _valor = v; _sujo = true;
            Mudou?.Invoke(v);
        }

        // ---------------- quadros ----------------

        /// <summary>Nível para onde o líquido vai (0 a 1).</summary>
        public void Alimentar(double nivel) => _alvo = double.IsFinite(nivel) ? Math.Clamp(nivel, 0, 1) : 0;

        /// <summary>Um passo de animação (~30 por segundo, só com o cartão na tela).</summary>
        public void Quadro(double dt)
        {
            bool claro = ThemeKit.Light;
            if (claro != _claro) { _claro = claro; DesenharFundo(); _sujo = true; _nivelDesenhado = -1; }

            // o ponteiro corre atrás do valor: a roda do mouse não dá pulos
            double falta = _valor - _mostra;
            if (Math.Abs(falta) > 0.02) { _mostra += falta * (1 - Math.Exp(-dt / 0.045)); _sujo = true; }
            else if (_mostra != _valor) { _mostra = _valor; _sujo = true; }
            double sob = IsMouseOver || _arrasta ? 1 : 0;
            if (sob != _sob) { _sob = Math.Abs(sob - _sob) < 0.03 ? sob : _sob + (sob - _sob) * (1 - Math.Exp(-dt / 0.05)); _sujo = true; }
            if (_sujo) Frente();

            // sobe quase na hora, desce devagar, como um líquido
            double antes = _nivel;
            if (_alvo > _nivel) _nivel += (_alvo - _nivel) * (1 - Math.Exp(-dt / 0.03));
            else _nivel = Math.Max(_alvo, _nivel - dt * (_tipo == Liquido.Azul ? 2.5 : 0.75));
            if (_nivel < 0.004) _nivel = 0;
            double mexe = Math.Min(1, Math.Abs(_nivel - antes) * 30 + _nivel * 0.4);
            _fase += dt * 5;
            if (_nivel == 0 && _nivelDesenhado == 0) return;
            Agua(mexe);
        }

        void DesenharFundo()
        {
            using var dc = _fundo.RenderOpen();
            if (Tam < 10) return;
            var c = Centro;
            var trilho = new Pen(Cor(0x1C, 0xFF, 0xFF, 0xFF), Traco) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawGeometry(null, trilho, Arco(RaioAnel, _negativo ? -Curso : 0, _negativo ? Curso : CursoUnico));
            dc.DrawEllipse(Cor(0x0A, 0xFF, 0xFF, 0xFF), new Pen(Cor(0x24, 0xFF, 0xFF, 0xFF), 1), c, RaioDentro, RaioDentro);
        }

        void Frente()
        {
            if (Tam < 10) return;
            _sujo = false;
            using var dc = _frente.RenderOpen();
            var c = Centro;
            double a = Angulo(_mostra), pixels = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            // o azul de acento só aparece com o mouse em cima; em repouso, cinza claro
            var cor = Mistura(Color.FromRgb(0xC4, 0xC4, 0xC4), Tokens.Acento, _sob);
            var pincel = Pronto(cor);
            if (Math.Abs(a) > 0.3)
                dc.DrawGeometry(null, new Pen(pincel, Traco) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Arco(RaioAnel, Math.Min(0, a), Math.Max(0, a)));
            else
                dc.DrawEllipse(Cor(0x50, 0xFF, 0xFF, 0xFF), null, new Point(c.X, c.Y - RaioAnel), Traco * 0.3, Traco * 0.3);
            var ponta = Ponto(RaioAnel, a);
            double k = Traco * (1.0 + 0.1 * _sob);
            dc.DrawEllipse(Cor(0xFF, 0x2B, 0x2B, 0x2B), new Pen(pincel, Traco * 0.45), ponta, k, k);

            var texto = Texto(_valor);
            double corpo = Tam > 100 ? Tam * 0.19 : Tam > 70 ? 15 : 13;
            var ft = new FormattedText(texto, PtBr, FlowDirection.LeftToRight, Fonte, corpo, Cor(0xFF, 0xF2, 0xF2, 0xF2), pixels);
            double cabe = RaioDentro * 2 - 8;
            if (ft.Width > cabe) ft.SetFontSize(corpo * cabe / ft.Width);
            if (Unidade == null) { dc.DrawText(ft, new Point(c.X - ft.Width / 2, c.Y - ft.Height / 2)); return; }
            var un = new FormattedText(Unidade, PtBr, FlowDirection.LeftToRight, FonteUnidade, Tam * 0.09, Cor(0xFF, 0xC8, 0xC8, 0xC8), pixels);
            double alto = ft.Height + un.Height * 0.8;
            dc.DrawText(ft, new Point(c.X - ft.Width / 2, c.Y - alto / 2));
            dc.DrawText(un, new Point(c.X - un.Width / 2, c.Y - alto / 2 + ft.Height * 0.92));
        }

        void Agua(double mexe)
        {
            double r = RaioDentro - 1;
            if (r < 4) return;
            _nivelDesenhado = _nivel;
            using var dc = _agua.RenderOpen();
            if (_nivel == 0) return;
            var c = Centro;
            double topo = c.Y + r - _nivel * 2 * r, onda = Math.Min(r * 0.05, 3.2) * mexe * Math.Min(1, Math.Min(_nivel, 1 - _nivel) * 12);
            var g = new StreamGeometry();
            using (var x = g.Open())
            {
                const int n = 14;
                double Y(double u) => topo + Math.Sin(u * 7 + _fase) * onda + Math.Sin(u * 11 - _fase * 1.6) * onda * 0.45;
                x.BeginFigure(new Point(c.X - r, Y(0)), true, true);
                for (int i = 1; i <= n; i++) x.LineTo(new Point(c.X - r + 2 * r * i / n, Y((double)i / n)), true, true);
                x.LineTo(new Point(c.X + r, c.Y + r), false, false);
                x.LineTo(new Point(c.X - r, c.Y + r), false, false);
            }
            g.Freeze();
            var bola = new EllipseGeometry(c, r, r); bola.Freeze();
            dc.PushClip(bola);
            var cor = _tipo == Liquido.Azul ? Color.FromRgb(0x4C, 0xC2, 0xFF) : CorDoNivel(_nivel);
            byte forte = (byte)(_tipo == Liquido.Azul ? 0x4C : 0x8C), fraco = (byte)(_tipo == Liquido.Azul ? 0x26 : 0x5A);
            var cheio = new LinearGradientBrush(Color.FromArgb(forte, cor.R, cor.G, cor.B), Color.FromArgb(fraco, cor.R, cor.G, cor.B), 90);
            cheio.Freeze();
            dc.DrawGeometry(cheio, null, g);
            dc.Pop();
        }

        /// <summary>Verde, amarelo, laranja e vermelho, passando de um ao outro aos poucos (0 a 1 = -60 a 0 dB).</summary>
        internal static Color CorDoNivel(double n)
        {
            var verde = Color.FromRgb(0x3C, 0xCB, 0x7F); var amarelo = Color.FromRgb(0xF2, 0xD0, 0x45);
            var laranja = Color.FromRgb(0xF5, 0x93, 0x3A); var vermelho = Color.FromRgb(0xE8, 0x48, 0x3F);
            return n < 0.62 ? verde : n < 0.78 ? Mistura(verde, amarelo, (n - 0.62) / 0.16)
                : n < 0.9 ? Mistura(amarelo, laranja, (n - 0.78) / 0.12) : Mistura(laranja, vermelho, Math.Min(1, (n - 0.9) / 0.08));
        }

        internal static Color Mistura(Color a, Color b, double t)
        {
            byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
            return Color.FromRgb(M(a.R, b.R), M(a.G, b.G), M(a.B, b.B));
        }

        Point Ponto(double r, double graus)
        {
            double t = graus * Math.PI / 180;
            return new Point(Centro.X + r * Math.Sin(t), Centro.Y - r * Math.Cos(t));
        }

        Geometry Arco(double r, double de, double ate)
        {
            var g = new StreamGeometry();
            using (var x = g.Open())
            {
                x.BeginFigure(Ponto(r, de), false, false);
                x.ArcTo(Ponto(r, ate), new Size(r, r), 0, ate - de > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        // o Utilo converte sozinho as cores dos elementos para o tema claro, mas não o que é desenhado à mão
        static Brush Cor(byte a, byte r, byte g, byte b) => Pronto(Color.FromArgb(a, r, g, b));
        static Brush Pronto(Color c) => Tokens.Pincel(ThemeKit.Map(c));
    }

    /// <summary>Barras de nível dos dois lados, com a marca do pico segurando por um instante.</summary>
    public sealed class BarrasDeNivel : FrameworkElement
    {
        readonly DrawingVisual _v = new();
        readonly double[] _n = new double[2], _pico = new double[2], _segura = new double[2];
        readonly bool _deitada;
        bool _vazio;

        public BarrasDeNivel(bool deitada) { _deitada = deitada; AddVisualChild(_v); SizeChanged += (_, __) => Desenhar(); }
        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int i) => _v;

        public void Quadro(double dt, double e, double d)
        {
            bool parado = true;
            for (int i = 0; i < 2; i++)
            {
                double alvo = i == 0 ? e : d;
                _n[i] = alvo > _n[i] ? _n[i] + (alvo - _n[i]) * (1 - Math.Exp(-dt / 0.02)) : Math.Max(alvo, _n[i] - dt * 0.6);
                if (_n[i] >= _pico[i]) { _pico[i] = _n[i]; _segura[i] = 1.2; }
                else if ((_segura[i] -= dt) <= 0) _pico[i] = Math.Max(_n[i], _pico[i] - dt * 0.5);
                if (_n[i] > 0.002 || _pico[i] > 0.002) parado = false;
            }
            if (parado && _vazio) return;
            _vazio = parado;
            Desenhar();
        }

        void Desenhar()
        {
            using var dc = _v.RenderOpen();
            double comp = _deitada ? ActualWidth : ActualHeight, larg = _deitada ? ActualHeight : ActualWidth, esp = 4, b = (larg - esp) / 2;
            if (comp < 4 || b < 1) return;
            Rect R(int i, double de, double ate) => _deitada ? new Rect(de * comp, i * (b + esp), Math.Max(0, ate - de) * comp, b)
                                                            : new Rect(i * (b + esp), (1 - ate) * comp, b, Math.Max(0, ate - de) * comp);
            var trilho = Tokens.Pincel(ThemeKit.Map(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)));
            double raio = Math.Min(2, b / 2);
            for (int i = 0; i < 2; i++)
            {
                dc.DrawRoundedRectangle(trilho, null, R(i, 0, 1), raio, raio);
                if (_n[i] > 0.01) dc.DrawRoundedRectangle(Tokens.Pincel(RotaryDial.CorDoNivel(_n[i])), null, R(i, 0, _n[i]), raio, raio);
                if (_pico[i] > 0.01) dc.DrawRectangle(Tokens.Pincel(RotaryDial.CorDoNivel(_pico[i])), null, R(i, Math.Max(0, _pico[i] - 2 / comp), _pico[i]));
            }
        }
    }
}
