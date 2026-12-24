using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Volume fino de 0 a 300%, no traço da barra de andamento. O 100% fica no meio: a metade da esquerda vai de 0 a 100 e a da direita, de
    /// 100 a 300. Vale enquanto arrasta; perto do meio ele gruda.
    /// </summary>
    sealed class VolumeSlider : Grid
    {
        public const double Maximo = 3;
        const double Risco = 3, Bola = 11;
        static readonly Color Parado = Color.FromRgb(0xE2, 0xE2, 0xE2);
        readonly HoverBorder _cheio;
        readonly Ellipse _bola;
        readonly Border _cem;
        bool _arrasta;
        double _valor = 1;

        // a HoverBorder guarda a cor que está mostrando e não percebe a troca do tema sozinha
        static readonly DependencyProperty TemaProperty = DependencyProperty.Register("Tema", typeof(object), typeof(VolumeSlider), new PropertyMetadata(null, (d, _) => ((VolumeSlider)d).Acender()));

        public event Action<double> Mudou;
        public double Valor { get => _valor; set { _valor = Math.Clamp(value, 0, Maximo); Desenhar(); } }

        public VolumeSlider()
        {
            Height = 20; Background = Brushes.Transparent; Cursor = Cursors.Hand;
            SmoothWheel.SetOwnWheel(this, true);
            _cheio = Cores.Pintar(new HoverBorder { CornerRadius = new CornerRadius(Risco / 2), Height = Risco, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }, Border.BackgroundProperty, Parado);
            _cem = Cores.Pintar(new Border { Width = 1, Height = 7, HorizontalAlignment = HorizontalAlignment.Left }, Border.BackgroundProperty, Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
            _bola = Cores.Pintar(new Ellipse { Width = Bola, Height = Bola, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, RenderTransform = new TranslateTransform() }, Shape.FillProperty, Parado);
            Children.Add(Cores.Pintar(new Border { CornerRadius = new CornerRadius(Risco / 2), Height = Risco }, Border.BackgroundProperty, Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF)));
            Children.Add(_cem); Children.Add(_cheio); Children.Add(_bola);
            SizeChanged += (_, __) => Desenhar();
            SetResourceReference(TemaProperty, Cores.TemaDaVez);
        }

        // o centro da bolinha anda de meia bola a meia bola: nas pontas ela não sai da barra
        double X(double v) => Bola / 2 + (v <= 1 ? v / 2 : 0.5 + (v - 1) / (Maximo - 1) / 2) * Math.Max(0, ActualWidth - Bola);

        /// <summary>Volta para 100%.</summary>
        public void Original() => Escolher(1);

        void Desenhar()
        {
            double x = X(_valor);
            _cheio.Width = x; _cem.Margin = new Thickness(X(1), 0, 0, 0);
            ((TranslateTransform)_bola.RenderTransform).X = x - Bola / 2;
        }

        void Acender()
        {
            bool sim = _arrasta || IsMouseOver;
            Cores.Pintar(_cheio, Border.BackgroundProperty, sim ? Tokens.Acento : Parado);
            Cores.Pintar(_bola, Shape.FillProperty, sim ? Tokens.Acento : Parado);
        }

        void Escolher(double v)
        {
            v = Math.Clamp(Math.Round(v, 2), 0, Maximo);
            if (v == _valor) return;
            Valor = v;
            Mudou?.Invoke(v);
        }

        void Apontar(MouseEventArgs e)
        {
            double x = e.GetPosition(this).X, p = (x - Bola / 2) / Math.Max(1, ActualWidth - Bola);
            Escolher(Math.Abs(x - X(1)) <= 3 ? 1 : p < 0.5 ? p * 2 : 1 + (p - 0.5) * 2 * (Maximo - 1));
        }

        protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); Acender(); }
        protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); Acender(); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            e.Handled = true;
            if (e.ClickCount == 2) { Original(); return; }
            _arrasta = CaptureMouse(); Apontar(e);
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_arrasta) Apontar(e); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); e.Handled = true; if (_arrasta) ReleaseMouseCapture(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); _arrasta = false; Acender(); }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) return;
            e.Handled = true;
            // de 1 em 1 até 100%; dali para cima, de 5 em 5
            int lado = Math.Sign(e.Delta);
            Escolher(_valor > 1 || _valor == 1 && lado > 0 ? Math.Max(1, Math.Round(_valor * 20 + lado) / 20) : _valor + lado * 0.01);
        }
    }
}
