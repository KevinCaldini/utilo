using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// O teclado da tela, com as 88 teclas de um piano. Acende com o teclado MIDI, com o mouse e com a gravação que está tocando. As teclas são
    /// desenhadas uma vez; a cada nota só as acesas são refeitas, e parado não há relógio nenhum.
    /// </summary>
    sealed class PianoKeys : FrameworkElement
    {
        const int Primeira = 21, Ultima = 108, Brancas = 52;
        const double RaioDaTecla = 3;
        public const double Baixo = 124, Grande = 172;
        static readonly bool[] Preta = { false, true, false, true, false, false, true, false, true, false, true, false };

        readonly SynthEngine _motor;
        readonly DrawingVisual _brancas = new(), _brancasAcesas = new(), _pretas = new(), _pretasAcesas = new();
        readonly Rect[] _onde = new Rect[128];
        readonly bool[] _acesas = new bool[128];
        int _mouse = -1;
        double _alto = Baixo;

        /// <summary>No Modo Simples sobra lugar, e o piano, que é o assunto, cresce.</summary>
        public double Alto { get => _alto; set { if (_alto == value) return; Height = _alto = value; } }

        public PianoKeys(SynthEngine motor)
        {
            _motor = motor; Height = _alto; ClipToBounds = true; Cursor = Cursors.Hand;
            foreach (var v in new[] { _brancas, _brancasAcesas, _pretas, _pretasAcesas }) { AddVisualChild(v); AddLogicalChild(v); }
            SizeChanged += (_, _) => { Medir(); Repintar(); };
        }

        protected override int VisualChildrenCount => 4;
        protected override Visual GetVisualChild(int i) => i switch { 0 => _brancas, 1 => _brancasAcesas, 2 => _pretas, _ => _pretasAcesas };
        protected override Size MeasureOverride(Size s) => new(double.IsInfinity(s.Width) ? 800 : s.Width, Alto);
        // o espaço entre as teclas também é do teclado: o mouse não escapa para o cartão de trás
        protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

        static bool EhPreta(int n) => Preta[n % 12];

        void Medir()
        {
            // 1 px de fundo em volta e entre as teclas: é ele que as separa do cartão no tema claro
            double w = (ActualWidth - 1) / Brancas, p = Math.Round(w * 0.6); int b = 0;
            for (int n = Primeira; n <= Ultima; n++)
            {
                if (!EhPreta(n)) { double x = Math.Round(b * w) + 1; _onde[n] = new Rect(x, 1, Math.Max(1, Math.Round((b + 1) * w) - x), Alto - 2); b++; }
                else
                {
                    // num piano as pretas não ficam bem no meio: abrem para os lados em cada grupo
                    double desvio = (n % 12) switch { 1 or 6 => -0.12, 3 or 10 => 0.12, _ => 0 };
                    _onde[n] = new Rect(Math.Round(b * w - p / 2 + desvio * p + 0.5), 1, p, Math.Round(Alto * 0.62));
                }
            }
        }

        /// <summary>Uma tecla: reta em cima e com os cantos de baixo arredondados.</summary>
        static Geometry Forma(Rect r)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                double q = Math.Min(RaioDaTecla, r.Width / 2);
                c.BeginFigure(r.TopLeft, true, true); c.LineTo(r.TopRight, false, false); c.LineTo(new Point(r.Right, r.Bottom - q), false, false);
                c.ArcTo(new Point(r.Right - q, r.Bottom), new Size(q, q), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(r.Left + q, r.Bottom), false, false);
                c.ArcTo(new Point(r.Left, r.Bottom - q), new Size(q, q), 0, false, SweepDirection.Clockwise, false, false);
            }
            g.Freeze();
            return g;
        }

        // o piano é um objeto, preto e branco nos dois temas; só o tom do marfim acompanha o fundo
        public void Repintar()
        {
            if (_onde[Primeira].Width <= 0) return;
            var branca = Tokens.Pincel(Cores.Claro ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0xE9, 0xE9, 0xE9)); var preta = Tokens.Pincel(Color.FromRgb(0x1E, 0x1E, 0x1E));
            var letra = Tokens.Pincel(Color.FromRgb(0x8A, 0x8A, 0x8A)); var fundo = Tokens.Pincel(Cores.Claro ? Color.FromRgb(0xB9, 0xB9, 0xB9) : Color.FromRgb(0x1E, 0x1E, 0x1E));
            var fonte = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            using (var d = _brancas.RenderOpen())
            {
                d.DrawRoundedRectangle(fundo, null, new Rect(0, 0, ActualWidth, Alto), RaioDaTecla, RaioDaTecla);
                for (int n = Primeira; n <= Ultima; n++)
                {
                    if (EhPreta(n)) continue;
                    var r = _onde[n];
                    d.DrawGeometry(branca, null, Forma(r));
                    // o nome só nos dós, para se achar; o do meio do piano é o C4
                    if (n % 12 != 0 || r.Width < 13) continue;
                    var t = new FormattedText("C" + (n / 12 - 1), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, fonte, 9, letra, dpi);
                    d.DrawText(t, new Point(Math.Round(r.Left + (r.Width - t.Width) / 2), Alto - 18));
                }
            }
            using (var d = _pretas.RenderOpen())
                for (int n = Primeira; n <= Ultima; n++) if (EhPreta(n)) d.DrawGeometry(preta, null, Forma(_onde[n]));
            Acender();
        }

        /// <summary>Alguma tecla mudou? Só então desenha.</summary>
        public void Conferir()
        {
            bool mudou = false; var ouve = _motor.Reprodutor; var musica = _motor.Musica;
            for (int n = Primeira; n <= Ultima; n++)
            {
                bool a = _motor.Apertada(n) > 0 || ouve?.Acesa(n) > 0 || musica?.Acesa(n) > 0;
                if (a != _acesas[n]) { _acesas[n] = a; mudou = true; }
            }
            if (mudou) Acender();
        }

        void Acender()
        {
            var azul = Tokens.Pincel(Cores.Da(Tokens.Acento));
            foreach (bool preta in new[] { false, true })
                using (var d = (preta ? _pretasAcesas : _brancasAcesas).RenderOpen())
                    for (int n = Primeira; n <= Ultima; n++) if (_acesas[n] && EhPreta(n) == preta) d.DrawGeometry(azul, null, Forma(_onde[n]));
        }

        // ---------------- mouse ----------------

        int Embaixo(Point p)
        {
            if (p.Y < 0 || p.Y > Alto || p.X < 0 || p.X > ActualWidth) return -1;
            int branca = -1;
            for (int n = Primeira; n <= Ultima; n++)
            {
                var r = _onde[n]; bool dentro = p.X >= r.Left && p.X < r.Right + 1 && p.Y <= r.Bottom;
                if (!dentro) continue;
                if (EhPreta(n)) return n;
                if (branca < 0) branca = n;
            }
            return branca;
        }

        /// <summary>Quanto mais perto da ponta da tecla, mais forte, como num piano.</summary>
        void Tocar(Point p)
        {
            int n = Embaixo(p);
            if (n == _mouse) return;
            if (_mouse >= 0) _motor.Receber(Mensagem.Nota(_mouse, 0));
            _mouse = n;
            if (n >= 0) _motor.Receber(Mensagem.Nota(n, (int)Math.Clamp(45 + 70 * p.Y / _onde[n].Height, 45, 115)));
            Conferir();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; if (CaptureMouse()) Tocar(e.GetPosition(this)); }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Tocar(e.GetPosition(this)); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { e.Handled = true; Soltar(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) => Soltar();

        /// <summary>Solta a tecla que o mouse segurava.</summary>
        public void Soltar()
        {
            int n = _mouse; _mouse = -1;
            if (n >= 0) _motor.Receber(Mensagem.Nota(n, 0));
            if (IsMouseCaptured) ReleaseMouseCapture();
            Conferir();
        }
    }
}
