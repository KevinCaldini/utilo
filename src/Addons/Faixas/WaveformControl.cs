using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// A onda de uma faixa. Um clique escolhe a faixa e nada mais; arrastar o meio atrasa ou adianta; arrastar uma das pontas (com a
    /// faixa escolhida) corta. O que foi cortado continua à vista, apagado, e volta puxando a ponta. O som não é tocado aqui.
    /// </summary>
    sealed class WaveformControl : Grid
    {
        const double LarguraDaPega = 6, Alcance = 9, Folga = 4, Ima = 7;
        enum Gesto { Nada, Talvez, Mover, CorteIni, CorteFim }

        readonly Vista _v;
        readonly HoverBorder _pegaIni, _pegaFim;
        readonly TextBlock _conta;
        readonly Border _balao;
        Gesto _g;
        double _x0;
        long _inicio0, _ini0, _fim0;
        bool _escolhida, _ouve = true;

        public Trilha T { get; }
        /// <summary>Quanto aumentar o desenho: o mesmo para todas as faixas, para uma não parecer mais alta do que é.</summary>
        public double Aumento = 1;

        public event Action Escolheu;
        /// <summary>Andando (falso) ou terminou de mudar (verdadeiro).</summary>
        public event Action<bool> Editou;

        public WaveformControl(Trilha t, Vista v)
        {
            T = t; _v = v; Background = Brushes.Transparent; ClipToBounds = true;
            _pegaIni = Pega(); _pegaFim = Pega();
            _conta = Kit.Fixos(new TextBlock { FontSize = 11.5 });
            _balao = new Border { Child = _conta, CornerRadius = new CornerRadius(4), Padding = new Thickness(7, 2, 7, 3), Margin = new Thickness(8), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            Cores.Pintar(_balao, Border.BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C)); Cores.Pintar(_balao, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            Children.Add(_pegaIni); Children.Add(_pegaFim); Children.Add(_balao);
            _v.Mudou += Refazer;
            SizeChanged += (_, __) => Refazer();
        }

        static HoverBorder Pega() => new() { Width = LarguraDaPega, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, Folga + 1, 0, Folga + 1), IsHitTestVisible = false, Opacity = 0, RenderTransform = new TranslateTransform() };

        public void Soltar() => _v.Mudou -= Refazer;

        public bool Escolhida { get => _escolhida; set { if (_escolhida == value) return; _escolhida = value; Refazer(); foreach (var p in new[] { _pegaIni, _pegaFim }) p.BeginAnimation(OpacityProperty, new DoubleAnimation(value ? 1 : 0, Hover.Duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); } }
        /// <summary>A faixa está soando (sem mudo e sem o solo de outra)?</summary>
        public bool Ouve { get => _ouve; set { if (_ouve == value) return; _ouve = value; InvalidateVisual(); } }

        public void Refazer()
        {
            ((TranslateTransform)_pegaIni.RenderTransform).X = _v.X(T.De);
            ((TranslateTransform)_pegaFim.RenderTransform).X = _v.X(T.Ate) - LarguraDaPega;
            Acender(Ponta(Mouse.GetPosition(this)));
            InvalidateVisual();
        }

        // ---------------- mouse ----------------

        /// <summary>Em cima de qual ponta o mouse está (só na faixa escolhida).</summary>
        Gesto Ponta(Point p)
        {
            if (_g is Gesto.CorteIni or Gesto.CorteFim) return _g;
            if (!_escolhida || !IsMouseOver || p.Y < 0 || p.Y > ActualHeight) return Gesto.Nada;
            double a = Math.Abs(p.X - _v.X(T.De) - LarguraDaPega / 2), b = Math.Abs(p.X - _v.X(T.Ate) + LarguraDaPega / 2);
            return a <= Alcance && a <= b ? Gesto.CorteIni : b <= Alcance ? Gesto.CorteFim : Gesto.Nada;
        }

        void Acender(Gesto g)
        {
            var c = Paleta.De(T.Qual);
            _pegaIni.Background = Tokens.Pincel(g == Gesto.CorteIni ? Paleta.Ponteiro : c);
            _pegaFim.Background = Tokens.Pincel(g == Gesto.CorteFim ? Paleta.Ponteiro : c);
            Cursor = g is Gesto.CorteIni or Gesto.CorteFim ? Cursors.SizeWE : _g == Gesto.Mover ? Cursors.SizeAll : Cursors.Arrow;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            e.Handled = true;
            var p = e.GetPosition(this);
            var g = Ponta(p);
            Escolheu?.Invoke();
            _x0 = p.X; _inicio0 = T.Inicio; _ini0 = T.CorteIni; _fim0 = T.CorteFim;
            // fora do trecho não há o que arrastar: o clique só escolhe a faixa
            double q = _v.Quadro(p.X);
            if (g == Gesto.Nada && q >= T.De && q <= T.Ate) g = Gesto.Talvez;
            if (g != Gesto.Nada && CaptureMouse()) _g = g;
            Acender(g);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = e.GetPosition(this);
            if (_g == Gesto.Talvez && Math.Abs(p.X - _x0) >= 4) { _g = Gesto.Mover; _x0 += Math.Sign(p.X - _x0) * 4; }
            if (_g is Gesto.Nada or Gesto.Talvez) { Acender(Ponta(p)); return; }
            long d = (long)Math.Round((p.X - _x0) / _v.Px / Som.QuadrosPorMs) * Som.QuadrosPorMs;
            switch (_g)
            {
                case Gesto.Mover:
                    long novo = _inicio0 + d;
                    // perto do lugar original ela gruda nele, para dar para voltar exatamente
                    if (Math.Abs(novo) * _v.Px < Ima) novo = 0;
                    T.Mover(novo);
                    long ms = T.Inicio / Som.QuadrosPorMs;
                    _conta.Text = ms == 0 ? "No lugar original" : (ms > 0 ? "Atraso de " : "Adianto de ") + Tempo.Texto(Math.Abs(T.Inicio));
                    break;
                case Gesto.CorteIni: T.CortarInicio(T.Inicio + _ini0 + d); _conta.Text = "Início em " + Tempo.Texto(T.De); break;
                case Gesto.CorteFim: T.CortarFim(T.Inicio + T.Quadros - _fim0 + d); _conta.Text = "Fim em " + Tempo.Texto(T.Ate); break;
            }
            _balao.Visibility = Visibility.Visible;
            Editou?.Invoke(false);
            Refazer();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); e.Handled = true; if (_g != Gesto.Nada) ReleaseMouseCapture(); }
        protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); Acender(_g); }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (_g == Gesto.Nada) return;
            bool mudou = _g != Gesto.Talvez && (T.Inicio != _inicio0 || T.CorteIni != _ini0 || T.CorteFim != _fim0);
            _g = Gesto.Nada; _balao.Visibility = Visibility.Collapsed;
            Refazer();
            if (mudou) Editou?.Invoke(true);
        }

        /// <summary>Esc no meio de um arrasto: tudo volta ao que era.</summary>
        public bool Desistir()
        {
            if (_g is Gesto.Nada) return false;
            T.Inicio = _inicio0; T.CorteIni = _ini0; T.CorteFim = _fim0;
            Editou?.Invoke(false);
            ReleaseMouseCapture();
            return true;
        }

        // ---------------- desenho ----------------

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth, h = ActualHeight;
            if (w < 2 || h < 8 || T.Onda == null) return;
            var cor = Paleta.De(T.Qual);
            double de = _v.X(T.De), ate = _v.X(T.Ate), ini = Math.Max(0, _v.X(T.Inicio)), fim = Math.Min(w, _v.X(T.Inicio + T.Quadros));
            double forca = _ouve ? 1 : 0.35;
            // o trecho que toca é uma faixa colorida; as pontas cortadas ficam sem fundo
            double a = Math.Max(-8, de), b = Math.Min(w + 8, ate);
            if (b > a)
            {
                var borda = new Pen(Tokens.Pincel(Paleta.Fraca(cor, (byte)((_escolhida ? 0xC8 : 0x40) * forca))), 1); borda.Freeze();
                dc.DrawRoundedRectangle(Tokens.Pincel(Paleta.Fraca(cor, (byte)((_escolhida ? 0x2C : 0x18) * forca))), borda, new Rect(a + 0.5, Folga + 0.5, Math.Max(1, b - a - 1), h - 2 * Folga - 1), 4, 4);
            }
            if (fim <= ini) return;
            var onda = Onda(ini, fim, h);
            void Pintar(double x, double y, byte alfa)
            {
                x = Math.Max(0, x); y = Math.Min(w, y);
                if (y <= x) return;
                dc.PushClip(new RectangleGeometry(new Rect(x, 0, y - x, h)));
                dc.DrawGeometry(Tokens.Pincel(Paleta.Fraca(cor, alfa)), null, onda);
                dc.Pop();
            }
            Pintar(ini, de, 0x34);
            Pintar(de, ate, (byte)(0xE6 * forca));
            Pintar(ate, fim, 0x34);
        }

        /// <summary>O contorno, um ponto por pixel da tela: em cima na ida e embaixo na volta. O custo não depende do tamanho da música.</summary>
        StreamGeometry Onda(double ini, double fim, double h)
        {
            double passo = 1 / VisualTreeHelper.GetDpi(this).DpiScaleX, meio = h / 2, alto = meio - Folga - 3;
            int n = Math.Max(2, (int)Math.Ceiling((fim - ini) / passo));
            var baixo = new double[n];
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(ini, meio), true, true);
                for (int i = 0; i < n; i++)
                {
                    double x = ini + i * passo, q = _v.Quadro(x) - T.Inicio;
                    var (lo, hi) = T.Onda.Entre(q, q + passo / _v.Px);
                    // o silêncio é uma linha fina, não um vazio
                    double y1 = meio - Math.Min(1, hi * Aumento) * alto - 0.4, y2 = meio - Math.Max(-1, lo * Aumento) * alto + 0.4;
                    baixo[i] = y2;
                    c.LineTo(new Point(x, y1), false, false);
                }
                for (int i = n - 1; i >= 0; i--) c.LineTo(new Point(ini + i * passo, baixo[i]), false, false);
            }
            g.Freeze();
            return g;
        }
    }
}
