using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Barra de andamento que leva a qualquer ponto, com um clique ou arrastando. O risco é fino, mas a faixa que recebe o
    /// mouse é bem mais alta. Azul e com a bolinha só sob o mouse.
    /// </summary>
    sealed class BarraDeTempo : Grid
    {
        const double Risco = 3, Bola = 11;
        static readonly Color Parado = Color.FromRgb(0xE2, 0xE2, 0xE2);
        readonly HoverBorder _cheio;
        readonly Ellipse _bola;
        double _pos, _dur, _parte = -1;
        // arrastando: mostra o ponto do mouse; ao soltar, espera o som chegar lá em vez de voltar por um instante
        bool _arrasta;
        double _alvo;
        long _soltou = -10000;

        // a HoverBorder guarda a cor que está mostrando e não percebe a troca do tema sozinha
        static readonly DependencyProperty TemaProperty = DependencyProperty.Register("Tema", typeof(object), typeof(BarraDeTempo), new PropertyMetadata(null, (d, _) => ((BarraDeTempo)d).Acender()));

        /// <summary>A pessoa escolheu um ponto, em segundos.</summary>
        public event Action<double> Ir;
        /// <summary>Arrastando: por onde o mouse está passando, antes de soltar.</summary>
        public event Action<double> Passou;
        /// <summary>O ponto à mostra agora: o do som ou, arrastando, o do mouse.</summary>
        public double Ponto => _arrasta || Environment.TickCount64 - _soltou < 700 && Math.Abs(_pos - _alvo) > 1.5 ? _alvo : _pos;

        public BarraDeTempo()
        {
            Height = 15; Background = Brushes.Transparent; Cursor = Cursors.Hand;
            _cheio = Cores.Pintar(new HoverBorder { CornerRadius = new CornerRadius(Risco / 2), Height = Risco, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }, Border.BackgroundProperty, Parado);
            _bola = Cores.Pintar(new Ellipse { Width = Bola, Height = Bola, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Opacity = 0, RenderTransform = new TranslateTransform() }, Shape.FillProperty, Tokens.Acento);
            Children.Add(Cores.Pintar(new Border { CornerRadius = new CornerRadius(Risco / 2), Height = Risco }, Border.BackgroundProperty, Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF)));
            Children.Add(_cheio); Children.Add(_bola);
            SizeChanged += (_, __) => { _parte = -1; Desenhar(); };
            SetResourceReference(TemaProperty, Cores.TemaDaVez);
        }

        /// <summary>Onde o som está. Duração zero: ainda não se sabe o tamanho, e a barra não recebe cliques.</summary>
        public void Andar(double pos, double dur)
        {
            _pos = pos;
            if (_dur > 0 != dur > 0) { _dur = dur; Acender(); }
            _dur = dur;
            Desenhar();
        }

        void Desenhar()
        {
            double parte = _dur > 0 ? Math.Clamp(Ponto / _dur, 0, 1) : 0, w = ActualWidth;
            if (_parte >= 0 && Math.Abs(parte - _parte) * w < 0.5) return;      // meio pixel não se vê
            _parte = parte;
            _cheio.Width = w * parte;
            ((TranslateTransform)_bola.RenderTransform).X = Math.Clamp(w * parte - Bola / 2, 0, Math.Max(0, w - Bola));
        }

        void Acender()
        {
            bool sim = _arrasta || IsMouseOver && _dur > 0;
            Cores.Pintar(_cheio, Border.BackgroundProperty, sim ? Tokens.Acento : Parado);
            _bola.BeginAnimation(OpacityProperty, new DoubleAnimation(sim ? 1 : 0, Hover.Duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        void Apontar(MouseEventArgs e)
        {
            if (ActualWidth <= 0) return;
            _alvo = Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1) * _dur;
            Desenhar(); Passou?.Invoke(_alvo);
        }

        protected override void OnMouseEnter(MouseEventArgs e) => Acender();
        protected override void OnMouseLeave(MouseEventArgs e) => Acender();

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_dur <= 0) return;
            _arrasta = CaptureMouse();
            Apontar(e);
        }

        protected override void OnMouseMove(MouseEventArgs e) { if (_arrasta) Apontar(e); }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!_arrasta) return;
            e.Handled = true;
            Apontar(e);
            _soltou = Environment.TickCount64;
            Ir?.Invoke(_alvo);
            ReleaseMouseCapture();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { _arrasta = false; Acender(); Desenhar(); }
    }
}
