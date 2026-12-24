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
    /// <summary>Volume fino de 0 a 125%, no traço da barra de andamento. Vale enquanto arrasta; perto de 100% ele gruda.</summary>
    sealed class VolumeSlider : Grid
    {
        public const double Maximo = 1.25;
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
        double X(double v) => Bola / 2 + v / Maximo * Math.Max(0, ActualWidth - Bola);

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
            double v = (e.GetPosition(this).X - Bola / 2) / Math.Max(1, ActualWidth - Bola) * Maximo;
            Escolher(Math.Abs(v - 1) < 0.03 ? 1 : v);
        }

        protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); Acender(); }
        protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); Acender(); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            e.Handled = true;
            if (e.ClickCount == 2) { Escolher(1); return; }
            _arrasta = CaptureMouse(); Apontar(e);
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_arrasta) Apontar(e); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); e.Handled = true; if (_arrasta) ReleaseMouseCapture(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); _arrasta = false; Acender(); }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) return;
            e.Handled = true; Escolher(_valor + Math.Sign(e.Delta) * 0.01);
        }
    }
}
