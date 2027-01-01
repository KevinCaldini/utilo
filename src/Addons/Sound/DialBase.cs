using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// O que os dials têm em comum: o valor (roda do mouse em qualquer ponto do círculo, arrastar, clicar para digitar,
    /// dois cliques voltam ao valor de fábrica) e a animação.
    ///
    /// O desenho corre atrás do valor no ritmo do monitor (<see cref="CompositionTarget.Rendering"/>), só enquanto há o que
    /// mover: cada clique da roda soma ao destino e o ponteiro desliza até lá. Ele anda como uma mola que guarda a
    /// velocidade (<see cref="Mola"/>): uma aproximação simples disparava a cada clique da roda e quase parava antes do
    /// próximo, e era isso que parecia travar. O motor é avisado no máximo uma vez por quadro, mesmo com a roda solta.
    /// </summary>
    public abstract class DialBase : FrameworkElement
    {
        const double TempoDoMouse = 0.045;   // segundos (constante de tempo da aproximação)
        // quanto a mola demora: junto do mouse ao arrastar; na roda, um pouco mais que o intervalo entre os cliques
        const double TempoArrastando = 0.05, TempoCurto = 0.09, TempoLongo = 0.2, FolgaDaRoda = 1.6;

        double _valor, _mostra, _veloz, _sob, _roda, _tempo = TempoCurto;
        long _antes, _ultimaRoda;
        bool _anda, _avisar;
        Point _aperto;
        bool _apertado, _moveu;

        // digitando: nulo quando ninguém digita; vazio até a primeira tecla (o valor atual aparece selecionado)
        string _digita;
        Window _janela;

        protected bool Sujo = true;

        // o que é desenhado à mão não acompanha os recursos sozinho: esta propriedade segue o tema e manda redesenhar.
        // O padrão é nulo de propósito. Fora da janela (página guardada) o recurso não existe e vale o padrão; quando ele era
        // "falso", igual ao do escuro, a página que saía no claro e voltava no escuro não via mudança nenhuma e ficava com o
        // texto preto
        static readonly DependencyProperty TemaProperty = DependencyProperty.Register("Tema", typeof(object), typeof(DialBase),
            new PropertyMetadata(null, (d, e) => { if (e.NewValue != null) ((DialBase)d).Repintar(); }));
        bool _claro;

        /// <summary>A pessoa mudou o valor.</summary>
        public event Action<double> Mudou;
        public Func<double, string> Texto { get; init; } = v => v.ToString("0.#", PtBr);
        /// <summary>Quanto muda a cada clique da roda.</summary>
        public double Passo { get; init; } = 0.5;
        /// <summary>Para onde dois cliques levam.</summary>
        public double Padrao { get; set; }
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
            SetResourceReference(TemaProperty, Cores.TemaDaVez);
            SizeChanged += (_, __) => Repintar();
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
        /// <summary>A pessoa está com a mão nele: arrastando ou digitando.</summary>
        public bool NaMao => _apertado || _digita != null;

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
                if (IsVisible) Acordar(); else { _mostra = value; _veloz = 0; if (IsLoaded) Desenhar(); }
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
            SemDica();
            if (_digita != null) { _digita = null; Terminou(); }
            long agora = System.Diagnostics.Stopwatch.GetTimestamp();
            double passou = (agora - _ultimaRoda) / (double)System.Diagnostics.Stopwatch.Frequency;
            // rodas livres e touchpads mandam frações de clique: elas somam até virar um passo de 0,1
            if (passou > 0.4 || Math.Abs(_roda - _valor) > Passo) _roda = _valor;
            // vários eventos no mesmo quadro contam como um só no ritmo
            if (passou > 0.4) _tempo = TempoCurto;
            else if (passou > 0.008) _tempo += (Math.Clamp(passou * FolgaDaRoda, TempoCurto, TempoLongo) - _tempo) * 0.6;
            _ultimaRoda = agora;
            _roda = Math.Clamp(_roda + e.Delta / 120.0 * Passo, Minimo, Maximo);
            Mudar(_roda);
        }

        // ---------------- clicar e arrastar ----------------

        /// <summary>Começou a arrastar em <paramref name="p"/>.</summary>
        protected abstract void Pegar(Point p);
        /// <summary>O valor com o mouse em <paramref name="p"/> (nulo: não muda agora).</summary>
        protected abstract double? Arrastar(Point p);
        // ---- arrastar em volta do centro, em graus contados do topo no sentido do relógio ----
        double _angulo, _anguloMouse;

        /// <summary>Começou a girar, com o valor no ângulo "graus".</summary>
        protected void PegarEmVolta(Point p, double graus) { _angulo = graus; _anguloMouse = AnguloDoMouse(p); }

        /// <summary>
        /// O ângulo novo com o mouse em "p", seguindo a mão volta adentro. Nos limites ele para, em vez de recomeçar do outro lado. Nulo: bem no meio do
        /// círculo o ângulo pula de lado, e é preciso esperar o mouse se afastar.
        /// </summary>
        protected double? GirarEmVolta(Point p, double menor, double maior)
        {
            if ((p - Centro).Length < Tam * 0.08) return null;
            double a = AnguloDoMouse(p), d = a - _anguloMouse;
            if (d > 180) d -= 360; else if (d < -180) d += 360;
            _anguloMouse = a;
            return _angulo = Math.Clamp(_angulo + d, menor, maior);
        }

        double AnguloDoMouse(Point p) { var v = p - Centro; return Math.Atan2(v.X, -v.Y) * 180 / Math.PI; }

        /// <summary>Um clique parado neste ponto começa a digitar?</summary>
        protected virtual bool AbreDigitacao(Point p) => true;

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (e.ClickCount == 2) { _digita = null; Terminou(); _tempo = TempoCurto; Mudar(Padrao); return; }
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
            if (Arrastar(p) is double v) { _tempo = TempoArrastando; Mudar(v); }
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

        /// <summary>Mexendo no valor, a dica sai da frente.</summary>
        void SemDica() { if (ToolTip is System.Windows.Controls.ToolTip { IsOpen: true } t) t.IsOpen = false; }

        void CliqueFora(object s, MouseButtonEventArgs e) { if (!IsMouseOver) Aceitar(); }

        void Aceitar()
        {
            var t = _digita;
            _digita = null;
            Terminou();
            if (!string.IsNullOrEmpty(t) && Ler(t) is double v) { _tempo = TempoCurto; Mudar(v); }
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
            _sob = 0; _mostra = _valor; _veloz = 0; Sujo = true;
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
                bool para = _mostra == _valor && _veloz == 0;
                if (!para)
                {
                    Mola(ref _mostra, ref _veloz, _valor, dt, _tempo);
                    double curso = Maximo - Minimo;
                    if (Math.Abs(_valor - _mostra) <= curso * 0.0004 && Math.Abs(_veloz) < curso * 0.01) { _mostra = _valor; _veloz = 0; para = true; }
                    Sujo = true;
                }
                para &= Ir(ref _sob, IsMouseOver || _apertado || _digita != null ? 1 : 0, dt, TempoDoMouse, 0.01);
                if (Sujo) Desenhar();
                Avisar();
                if (para) { _anda = false; CompositionTarget.Rendering -= Andar; }
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        /// <summary>
        /// Mola no ponto exato em que não balança: chega sem passar do alvo e nunca muda de velocidade de repente, mesmo
        /// quando o alvo pula. "tempo" é o atraso, em segundos, atrás de um alvo que anda sem parar.
        /// </summary>
        internal static void Mola(ref double x, ref double v, double alvo, double dt, double tempo)
        {
            double w = 2 / tempo, e = Math.Exp(-w * dt), d = x - alvo, j = (v + w * d) * dt;
            v = (v - w * j) * e;
            x = alvo + (d + j) * e;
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
        public virtual void Quadro(double dt) { if (_claro != Cores.Claro) Repintar(); }

        /// <summary>Tudo de novo, no tamanho e no tema de agora.</summary>
        void Repintar() { _claro = Cores.Claro; Refazer(); Sujo = true; Desenhar(); }

        /// <summary>O que só muda com o tamanho ou o tema.</summary>
        protected abstract void Refazer();
        protected abstract void Frente();
        /// <summary>O texto mudou sem o valor mudar.</summary>
        public void Reescrever() { Sujo = true; if (IsLoaded) Desenhar(); }
        void Desenhar() { if (Tam < 10) return; Sujo = false; Frente(); }

        // ---------------- desenho ----------------

        /// <summary>O ponto a "graus" do topo, no sentido do relógio.</summary>
        protected Point Ponto(double r, double graus)
        {
            double t = graus * Math.PI / 180;
            return new Point(Centro.X + r * Math.Sin(t), Centro.Y - r * Math.Cos(t));
        }

        /// <summary>
        /// O valor em volta do círculo, a partir do topo: positivo no sentido do relógio, negativo no contrário, e em 360 a
        /// volta fecha.
        /// </summary>
        protected void Volta(DrawingContext dc, Brush b, double traco, double r, double graus)
        {
            double a = Math.Min(Math.Abs(graus), 360);
            if (a < 0.3) { dc.DrawEllipse(b, null, Ponto(r, 0), traco / 2, traco / 2); return; }
            if (a > 359.7) { var cheio = new Pen(b, traco); cheio.Freeze(); dc.DrawEllipse(null, cheio, Centro, r, r); return; }
            var g = new StreamGeometry();
            using (var x = g.Open())
            {
                x.BeginFigure(Ponto(r, 0), false, false);
                x.ArcTo(Ponto(r, graus < 0 ? -a : a), new Size(r, r), 0, a > 180, graus < 0 ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            var p = new Pen(b, traco) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            p.Freeze();
            dc.DrawGeometry(null, p, g);
        }

        protected FormattedText Letra(string t, Typeface f, double corpo, Color cor) =>
            new(t, PtBr, FlowDirection.LeftToRight, f, corpo, Pronto(cor), VisualTreeHelper.GetDpi(this).PixelsPerDip);

        protected static Geometry Bola(Point c, double r) { var g = new EllipseGeometry(c, r, r); g.Freeze(); return g; }

        internal static Color Mistura(Color a, Color b, double t)
        {
            byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
            return Color.FromArgb(M(a.A, b.A), M(a.R, b.R), M(a.G, b.G), M(a.B, b.B));
        }

        /// <summary>O caminho de uma cor a outra já no tema da vez: misturar as escuras e converter depois dava cores que não são de nenhuma das duas.</summary>
        protected static Brush Misto(Color a, Color b, double t) => Tokens.Pincel(Mistura(Cores.Da(a), Cores.Da(b), t));
        protected static Brush Branco(byte a) => Pronto(Color.FromArgb(a, 0xFF, 0xFF, 0xFF));
        protected static Brush Pronto(Color c) => Tokens.Pincel(Cores.Da(c));
    }
}
