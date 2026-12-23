using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// O que os dois dials têm em comum: o valor (roda do mouse em qualquer ponto do círculo, arrastar, clicar para digitar,
    /// dois cliques voltam ao zero) e a animação.
    ///
    /// O desenho corre atrás do valor no ritmo do monitor (<see cref="CompositionTarget.Rendering"/>), só enquanto há o que
    /// mover: cada clique da roda soma ao destino e o ponteiro desliza até lá, sem degraus. O motor é avisado no máximo uma
    /// vez por quadro, mesmo com a roda solta.
    /// </summary>
    public abstract class DialBase : FrameworkElement
    {
        const double TempoDoValor = 0.055, TempoDoMouse = 0.045;   // segundos (constante de tempo da aproximação)

        double _valor, _mostra, _sob, _roda;
        long _antes, _ultimaRoda;
        bool _anda, _avisar, _claro;
        Point _aperto;
        bool _apertado, _moveu;

        // digitando: nulo quando ninguém digita; vazio até a primeira tecla (o valor atual aparece selecionado)
        string _digita;
        Window _janela;

        protected bool Sujo = true;

        /// <summary>A pessoa mudou o valor.</summary>
        public event Action<double> Mudou;
        public Func<double, string> Texto { get; init; } = v => v.ToString("0.#", PtBr);
        /// <summary>Quanto muda a cada clique da roda.</summary>
        public double Passo { get; init; } = 0.5;
        public double Minimo { get; }
        public double Maximo { get; }

        internal static readonly CultureInfo PtBr = new("pt-BR");
        protected static readonly Typeface Fonte = new(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        protected static readonly Typeface FonteTexto = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        protected DialBase(double minimo, double maximo)
        {
            Minimo = minimo; Maximo = maximo;
            Cursor = Cursors.Hand;
            Focusable = true;
            FocusVisualStyle = null;
            KeyboardNavigation.SetIsTabStop(this, false);
            InputMethod.SetIsInputMethodEnabled(this, false);
            SmoothWheel.SetOwnWheel(this, true);
            _claro = ThemeKit.Light;
            SizeChanged += (_, __) => { Refazer(); Sujo = true; Desenhar(); };
            Loaded += (_, __) => { if (Sujo) Desenhar(); };
            IsVisibleChanged += (_, __) => { if (!IsVisible) Adormecer(); };
        }

        protected double Tam => Math.Min(ActualWidth, ActualHeight);
        protected Point Centro => new(ActualWidth / 2, ActualHeight / 2);
        /// <summary>O valor como está na tela agora (a caminho de <see cref="Valor"/>).</summary>
        protected double Mostra => _mostra;
        /// <summary>0 (longe) a 1 (mouse em cima, arrastando ou digitando).</summary>
        protected double Sob => _sob;
        protected bool Digitando => _digita != null;

        // o círculo inteiro recebe o mouse, também onde não há nada desenhado
        protected override HitTestResult HitTestCore(PointHitTestParameters p) =>
            (p.HitPoint - Centro).Length <= Tam / 2 ? new PointHitTestResult(this, p.HitPoint) : null;

        public double Valor
        {
            get => _valor;
            set
            {
                // uma mudança da pessoa ainda a caminho do motor vale mais que o estado antigo
                if (_avisar) return;
                value = Limitar(value);
                if (value == _valor) return;
                _valor = value; Sujo = true;
                if (IsVisible) Acordar(); else { _mostra = value; if (IsLoaded) Desenhar(); }
            }
        }

        double Limitar(double v) => double.IsFinite(v) ? Math.Round(Math.Clamp(v, Minimo, Maximo) * 10) / 10 : 0;

        protected void Mudar(double v)
        {
            v = Limitar(v);
            if (v == _valor) return;
            _valor = v; _avisar = true;
            Acordar();
        }

        // ---------------- roda ----------------

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            // sempre tratada aqui: a página de fora não anda junto, nem no fim do curso
            e.Handled = true;
            if (_digita != null) { _digita = null; Terminou(); }
            long agora = Environment.TickCount64;
            // rodas livres e touchpads mandam frações de clique: elas somam até virar um passo de 0,1
            if (agora - _ultimaRoda > 400 || Math.Abs(_roda - _valor) > Passo) _roda = _valor;
            _ultimaRoda = agora;
            _roda = Math.Clamp(_roda + e.Delta / 120.0 * Passo, Minimo, Maximo);
            Mudar(_roda);
        }

        // ---------------- clicar e arrastar ----------------

        /// <summary>Começou a arrastar em <paramref name="p"/>.</summary>
        protected abstract void Pegar(Point p);
        /// <summary>O valor com o mouse em <paramref name="p"/> (nulo: não muda agora).</summary>
        protected abstract double? Arrastar(Point p);
        /// <summary>Um clique parado neste ponto começa a digitar?</summary>
        protected virtual bool AbreDigitacao(Point p) => true;

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (e.ClickCount == 2) { _digita = null; Terminou(); Mudar(0); return; }
            _aperto = e.GetPosition(this);
            _moveu = false;
            _apertado = CaptureMouse();
            Pegar(_aperto);
            Acordar();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_apertado) return;
            var p = e.GetPosition(this);
            if (!_moveu)
            {
                if ((p - _aperto).Length < 3) return;
                _moveu = true;
                if (_digita != null) { _digita = null; Terminou(); }
            }
            if (Arrastar(p) is double v) Mudar(v);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!_apertado) return;
            e.Handled = true;
            bool clique = !_moveu;
            ReleaseMouseCapture();
            if (clique && _digita == null && AbreDigitacao(_aperto)) Digitar();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { _apertado = false; Acordar(); }
        protected override void OnMouseEnter(MouseEventArgs e) => Acordar();
        protected override void OnMouseLeave(MouseEventArgs e) => Acordar();

        // ---------------- digitar o valor ----------------

        void Digitar()
        {
            _digita = "";
            Focus();
            Keyboard.Focus(this);
            _janela = Window.GetWindow(this);
            if (_janela != null) _janela.PreviewMouseDown += CliqueFora;
            Sujo = true; Acordar();
        }

        void CliqueFora(object s, MouseButtonEventArgs e) { if (!IsMouseOver) Aceitar(); }

        void Aceitar()
        {
            var t = _digita;
            _digita = null;
            Terminou();
            if (!string.IsNullOrEmpty(t) && Ler(t) is double v) Mudar(v);
        }

        void Terminou()
        {
            if (_janela != null) { _janela.PreviewMouseDown -= CliqueFora; _janela = null; }
            if (IsKeyboardFocused) Keyboard.ClearFocus();
            Sujo = true; Acordar();
        }

        /// <summary>Lê "+3,5", "-12" ou "−4.5" (nulo: não é um número).</summary>
        internal static double? Ler(string t) =>
            double.TryParse(t.Replace('−', '-').Replace(',', '.').Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double v) ? v : null;

        protected override void OnTextInput(TextCompositionEventArgs e)
        {
            if (_digita == null) return;
            e.Handled = true;
            foreach (char c in e.Text)
            {
                bool sinal = c is '-' or '−' or '+', ponto = c is ',' or '.';
                if (sinal ? _digita.Length > 0 : ponto ? _digita.Contains(',') : !char.IsAsciiDigit(c)) continue;
                if (_digita.Length < 5) _digita += c switch { '-' => '−', '.' => ',', _ => c };
            }
            Sujo = true; Acordar();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_digita == null) return;
            switch (e.Key)
            {
                case Key.Enter: Aceitar(); break;
                case Key.Escape: _digita = null; Terminou(); break;
                case Key.Back: if (_digita.Length > 0) _digita = _digita[..^1]; Sujo = true; Acordar(); break;
                case Key.Up: _digita = ""; Mudar(_valor + Passo); break;
                case Key.Down: _digita = ""; Mudar(_valor - Passo); break;
                default: return;   // letras e números chegam por OnTextInput
            }
            e.Handled = true;
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { if (_digita != null) Aceitar(); }

        /// <summary>O que está escrito agora no lugar do valor.</summary>
        protected string Escrito => !string.IsNullOrEmpty(_digita) ? _digita
            : Texto(Math.Abs(_valor - _mostra) < 0.05 ? _valor : Limitar(Math.Round(_mostra / Passo) * Passo));

        /// <summary>Marca de quem está digitando: o valor selecionado ou o cursor no fim do que já foi escrito.</summary>
        protected void Cursorzinho(DrawingContext dc, Rect texto)
        {
            if (_digita == null) return;
            if (_digita.Length == 0) { texto.Inflate(4, 0); dc.DrawRoundedRectangle(Pronto(Color.FromArgb(0x66, 0x4C, 0xC2, 0xFF)), null, texto, 3, 3); }
            else dc.DrawRectangle(Pronto(Tokens.Acento), null, new Rect(texto.Right + 1.5, texto.Top + texto.Height * 0.16, 1.5, texto.Height * 0.68));
        }

        // ---------------- quadros ----------------

        void Acordar()
        {
            if (_anda || !IsVisible) { if (!IsVisible) Avisar(); return; }
            _anda = true;
            _antes = System.Diagnostics.Stopwatch.GetTimestamp();
            CompositionTarget.Rendering += Andar;
        }

        void Adormecer()
        {
            if (_anda) { _anda = false; CompositionTarget.Rendering -= Andar; }
            if (_digita != null) { _digita = null; Terminou(); }
            _sob = 0; _mostra = _valor; Sujo = true;
            Avisar();
        }

        void Avisar() { if (_avisar) { _avisar = false; Mudou?.Invoke(_valor); } }

        void Andar(object s, EventArgs e)
        {
            // nenhuma exceção pode sair daqui: pararia o desenho do Utilo inteiro
            try
            {
                long agora = System.Diagnostics.Stopwatch.GetTimestamp();
                double dt = Math.Clamp((agora - _antes) / (double)System.Diagnostics.Stopwatch.Frequency, 0.001, 0.05);
                _antes = agora;
                bool para = Ir(ref _mostra, _valor, dt, TempoDoValor, (Maximo - Minimo) * 0.0006);
                para &= Ir(ref _sob, IsMouseOver || _apertado || _digita != null ? 1 : 0, dt, TempoDoMouse, 0.01);
                if (Sujo) Desenhar();
                Avisar();
                if (para) { _anda = false; CompositionTarget.Rendering -= Andar; }
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        bool Ir(ref double x, double alvo, double dt, double tempo, double perto)
        {
            if (x == alvo) return true;
            x += (alvo - x) * (1 - Math.Exp(-dt / tempo));
            if (Math.Abs(alvo - x) <= perto) x = alvo;
            Sujo = true;
            return x == alvo;
        }

        /// <summary>Um passo do líquido (~30 por segundo, só com o cartão na tela).</summary>
        public virtual void Quadro(double dt)
        {
            if (ThemeKit.Light == _claro) return;
            _claro = !_claro;
            Refazer(); Sujo = true; Desenhar();
        }

        /// <summary>O que só muda com o tamanho ou o tema.</summary>
        protected abstract void Refazer();
        protected abstract void Frente();
        void Desenhar() { if (Tam < 10) return; Sujo = false; Frente(); }

        // ---------------- desenho ----------------

        /// <summary>Contorno do líquido até "nivel" (0 a 1) num círculo de raio r, com ondas de altura "onda".</summary>
        protected Geometry Superficie(double r, double nivel, double onda, double fase)
        {
            var c = Centro;
            double topo = c.Y + r - nivel * 2 * r;
            onda *= Math.Min(1, Math.Min(nivel, 1 - nivel) * 12);
            var g = new StreamGeometry();
            using (var x = g.Open())
            {
                const int n = 14;
                double Y(double u) => topo + Math.Sin(u * 7 + fase) * onda + Math.Sin(u * 11 - fase * 1.6) * onda * 0.45;
                x.BeginFigure(new Point(c.X - r, Y(0)), true, true);
                for (int i = 1; i <= n; i++) x.LineTo(new Point(c.X - r + 2 * r * i / n, Y((double)i / n)), true, true);
                x.LineTo(new Point(c.X + r, c.Y + r), false, false);
                x.LineTo(new Point(c.X - r, c.Y + r), false, false);
            }
            g.Freeze();
            return g;
        }

        protected FormattedText Letra(string t, Typeface f, double corpo, Color cor) =>
            new(t, PtBr, FlowDirection.LeftToRight, f, corpo, Pronto(cor), VisualTreeHelper.GetDpi(this).PixelsPerDip);

        protected static Geometry Bola(Point c, double r) { var g = new EllipseGeometry(c, r, r); g.Freeze(); return g; }

        internal static Color Mistura(Color a, Color b, double t)
        {
            byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
            return Color.FromArgb(M(a.A, b.A), M(a.R, b.R), M(a.G, b.G), M(a.B, b.B));
        }

        // o Utilo converte sozinho as cores dos elementos para o tema claro, mas não o que é desenhado à mão
        protected static Brush Branco(byte a) => Pronto(Color.FromArgb(a, 0xFF, 0xFF, 0xFF));
        protected static Brush Pronto(Color c) => Tokens.Pincel(ThemeKit.Map(c));
    }

    /// <summary>
    /// O dial de ganho: um anel grosso que enche a partir do topo (0 dB), pela direita até o máximo e pela esquerda até o
    /// mínimo, e o círculo de dentro que enche como líquido com o nível do som.
    /// </summary>
    public sealed class RotaryDial : DialBase
    {
        const double Curso = 165;      // graus para cada lado do topo: quase a volta inteira

        readonly DrawingVisual _fundo = new(), _agua = new(), _frente = new();
        readonly VisualCollection _camadas;
        double _nivel, _alvo, _fase, _nivelDesenhado = -1;
        double _angulo, _anguloMouse;

        /// <summary>A unidade embaixo do valor.</summary>
        public string Unidade { get; init; }

        public RotaryDial(double minimo, double maximo) : base(minimo, maximo) => _camadas = new VisualCollection(this) { _fundo, _agua, _frente };

        protected override int VisualChildrenCount => _camadas?.Count ?? 0;
        protected override Visual GetVisualChild(int i) => _camadas[i];

        double Traco => Tam * 0.088;
        double RaioAnel => Tam / 2 - Traco / 2 - 0.5;
        double RaioDentro => RaioAnel - Traco / 2 - Tam * 0.035;

        double Angulo(double v) => v >= 0 ? v / Maximo * Curso : -v / Minimo * Curso;
        double DoAngulo(double a) => a >= 0 ? a / Curso * Maximo : -a / Curso * Minimo;

        // ---------------- arrastar em volta ----------------

        protected override bool AbreDigitacao(Point p) => (p - Centro).Length < RaioDentro;
        protected override void Pegar(Point p) { _angulo = Angulo(Valor); _anguloMouse = Mouse(p); }

        protected override double? Arrastar(Point p)
        {
            // bem no meio o ângulo pula de lado: espera o mouse se afastar
            if ((p - Centro).Length < Tam * 0.08) return null;
            double a = Mouse(p), d = a - _anguloMouse;
            if (d > 180) d -= 360; else if (d < -180) d += 360;
            _anguloMouse = a;
            _angulo = Math.Clamp(_angulo + d, -Curso, Curso);
            // o zero segura um pouquinho, para dar para voltar nele sem mirar
            return Math.Abs(_angulo) < 2.5 ? 0 : Math.Round(DoAngulo(_angulo) * 2) / 2;
        }

        double Mouse(Point p) { var v = p - Centro; return Math.Atan2(v.X, -v.Y) * 180 / Math.PI; }

        // ---------------- desenho ----------------

        /// <summary>Nível para onde o líquido vai (0 a 1).</summary>
        public void Alimentar(double nivel) => _alvo = double.IsFinite(nivel) ? Math.Clamp(nivel, 0, 1) : 0;

        public override void Quadro(double dt)
        {
            base.Quadro(dt);
            // sobe quase na hora, desce devagar, como um líquido
            double antes = _nivel;
            if (_alvo > _nivel) _nivel += (_alvo - _nivel) * (1 - Math.Exp(-dt / 0.03));
            else _nivel = Math.Max(_alvo, _nivel - dt * 0.75);
            if (_nivel < 0.004) _nivel = 0;
            _fase += dt * 5;
            if (_nivel == 0 && _nivelDesenhado == 0) return;
            Agua(Math.Min(1, Math.Abs(_nivel - antes) * 30 + _nivel * 0.4));
        }

        protected override void Refazer()
        {
            _nivelDesenhado = -1;
            using var dc = _fundo.RenderOpen();
            if (Tam < 10) return;
            dc.DrawGeometry(null, Caneta(Branco(0x1A), Traco), Arco(RaioAnel, -Curso, Curso));
            dc.DrawEllipse(Branco(0x0C), null, Centro, RaioDentro, RaioDentro);
        }

        static Pen Caneta(Brush b, double t) { var p = new Pen(b, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }

        protected override void Frente()
        {
            using var dc = _frente.RenderOpen();
            var c = Centro;
            double a = Angulo(Mostra);
            // o azul de acento só aparece com o mouse em cima; em repouso, cinza claro
            var pincel = Pronto(Mistura(Color.FromRgb(0xD2, 0xD2, 0xD2), Tokens.Acento, Sob));
            if (Math.Abs(a) > 0.3) dc.DrawGeometry(null, Caneta(pincel, Traco), Arco(RaioAnel, Math.Min(0, a), Math.Max(0, a)));
            else dc.DrawEllipse(pincel, null, Ponto(RaioAnel, a), Traco / 2, Traco / 2);
            // o furinho mostra onde o valor está dentro do anel cheio
            double k = Traco * (0.21 + 0.05 * Sob);
            dc.DrawEllipse(Pronto(Color.FromRgb(0x1E, 0x1E, 0x1E)), null, Ponto(RaioAnel, a), k, k);

            double corpo = Tam * 0.2, cabe = RaioDentro * 1.7;
            var ft = Letra(Escrito, Fonte, corpo, Tokens.Texto);
            if (ft.Width > cabe) ft.SetFontSize(corpo * cabe / ft.Width);
            var un = Letra(Unidade ?? "", FonteTexto, Tam * 0.088, Color.FromRgb(0xC8, 0xC8, 0xC8));
            double alto = ft.Height + (Unidade == null ? 0 : un.Height * 0.8);
            var onde = new Rect(c.X - ft.Width / 2, c.Y - alto / 2, ft.Width, ft.Height);
            Cursorzinho(dc, onde);
            dc.DrawText(ft, onde.TopLeft);
            if (Unidade != null) dc.DrawText(un, new Point(c.X - un.Width / 2, c.Y - alto / 2 + ft.Height * 0.92));
        }

        void Agua(double mexe)
        {
            double r = RaioDentro;
            if (r < 4) return;
            _nivelDesenhado = _nivel;
            using var dc = _agua.RenderOpen();
            if (_nivel == 0) return;
            dc.PushClip(Bola(Centro, r));
            var cor = CorDoNivel(_nivel);
            var cheio = new LinearGradientBrush(Color.FromArgb(0x8C, cor.R, cor.G, cor.B), Color.FromArgb(0x5A, cor.R, cor.G, cor.B), 90);
            cheio.Freeze();
            dc.DrawGeometry(cheio, null, Superficie(r, _nivel, Math.Min(r * 0.05, 3.6) * mexe, _fase));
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
    }

    /// <summary>
    /// Dial pequeno (Noise Gate, Comp, Graves, Médios, Agudos): um círculo cheio, sem anel nem contorno, com o nome e o valor
    /// dentro. A parte mais clara mostra o valor; nos que têm lado negativo ela sai do meio, para cima ou para baixo.
    /// </summary>
    public sealed class CirculoDial : DialBase
    {
        readonly DrawingVisual _fundo = new(), _agua = new(), _frente = new();
        readonly VisualCollection _camadas;
        readonly string _nome;
        double _nivel, _alvo, _fase;
        bool _vazio = true;
        double _y, _de;

        public CirculoDial(string nome, double minimo, double maximo) : base(minimo, maximo)
        {
            _nome = nome;
            _camadas = new VisualCollection(this) { _fundo, _agua, _frente };
        }

        protected override int VisualChildrenCount => _camadas?.Count ?? 0;
        protected override Visual GetVisualChild(int i) => _camadas[i];

        double Raio => Tam / 2;

        // arrastar para cima aumenta; o curso inteiro são ~150 px
        protected override void Pegar(Point p) { _y = p.Y; _de = Valor; }
        protected override double? Arrastar(Point p)
        {
            double v = _de + (_y - p.Y) / 150 * (Maximo - Minimo);
            return Math.Round(v / Passo) * Passo;
        }

        /// <summary>Quanto o efeito está agindo agora (0 a 1): o Noise Gate fechando, o Comp segurando.</summary>
        public void Alimentar(double nivel) => _alvo = double.IsFinite(nivel) ? Math.Clamp(nivel, 0, 1) : 0;

        public override void Quadro(double dt)
        {
            base.Quadro(dt);
            if (_alvo > _nivel) _nivel += (_alvo - _nivel) * (1 - Math.Exp(-dt / 0.03));
            else _nivel = Math.Max(_alvo, _nivel - dt * 2.5);
            if (_nivel < 0.004) _nivel = 0;
            _fase += dt * 5;
            if (_nivel == 0 && _vazio) return;
            _vazio = _nivel == 0;
            using var dc = _agua.RenderOpen();
            if (_vazio || Raio < 4) return;
            dc.PushClip(Bola(Centro, Raio));
            dc.DrawGeometry(Pronto(Color.FromArgb(0x4C, 0x4C, 0xC2, 0xFF)), null, Superficie(Raio, _nivel, Raio * 0.04, _fase));
            dc.Pop();
        }

        protected override void Refazer() => _vazio = false;

        protected override void Frente()
        {
            var c = Centro;
            using (var dc = _fundo.RenderOpen())
            {
                var bola = Bola(c, Raio);
                dc.DrawGeometry(Pronto(Mistura(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF), Sob)), null, bola);
                // o valor: do fundo até ele, ou do meio para cima e para baixo
                double ate = 1 - (Mostra - Minimo) / (Maximo - Minimo), zero = Minimo < 0 ? 0.5 : 1;
                double y0 = c.Y - Raio + 2 * Raio * Math.Min(ate, zero), y1 = c.Y - Raio + 2 * Raio * Math.Max(ate, zero);
                if (y1 - y0 > 0.3)
                {
                    dc.PushClip(bola);
                    dc.DrawRectangle(Pronto(Mistura(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x59, 0x4C, 0xC2, 0xFF), Sob)), null, new Rect(c.X - Raio, y0, 2 * Raio, y1 - y0));
                    dc.Pop();
                }
            }
            using (var dc = _frente.RenderOpen())
            {
                var rot = Letra(_nome, FonteTexto, Math.Clamp(Tam * 0.135, 10, 14), Color.FromRgb(0xC8, 0xC8, 0xC8));
                var val = Letra(Escrito, Fonte, Math.Clamp(Tam * 0.23, 14, 26), Tokens.Texto);
                double alto = rot.Height + val.Height - 1, y = c.Y - alto / 2 - Tam * 0.02;
                dc.DrawText(rot, new Point(c.X - rot.Width / 2, y));
                var onde = new Rect(c.X - val.Width / 2, y + rot.Height - 1, val.Width, val.Height);
                Cursorzinho(dc, onde);
                dc.DrawText(val, onde.TopLeft);
            }
        }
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
