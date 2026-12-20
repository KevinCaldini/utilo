using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// Controle deslizante (mín. a máx., com passo) no visual do Windows 11: trilho fino, parte preenchida em azul de acento e o
    /// botão redondo com o miolo azul que cresce sob o mouse. Arrastar, clicar no trilho ou girar a roda do mouse
    /// em cima (sem clicar antes; a lista de fora não rola). O valor aparece ao lado, na hora.
    /// </summary>
    sealed class Barra : Grid
    {
        const double Thumb = 20;
        static readonly Brush Acento = Congelar(new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF)));

        readonly Action<double> _mudou;
        readonly Func<double, string> _texto;
        readonly double _min, _max, _passo;
        readonly Grid _area = new() { Height = 24, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        readonly Border _fill;
        readonly Grid _thumb;
        readonly Ellipse _miolo;
        readonly TranslateTransform _pos = new();
        readonly TextBlock _valor;
        double _v;

        static Brush Congelar(Brush b) { b.Freeze(); return b; }

        public Barra(string rotulo, int valor, Action<int> mudou)
            : this(rotulo, 1, 100, 1, valor, v => (int)v + "%", v => mudou((int)Math.Round(v))) { }

        public Barra(string rotulo, double min, double max, double passo, double valor, Func<double, string> texto, Action<double> mudou)
        {
            _min = min; _max = max; _passo = passo; _texto = texto;
            _mudou = mudou;
            _v = Arredondar(valor);
            Margin = new Thickness(0, 2, 0, 6);
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Children.Add(new TextBlock { Text = rotulo, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 2) });
            _valor = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 2), Foreground = Acento, TextAlignment = TextAlignment.Right, MinWidth = 40 };
            SetColumn(_valor, 1); Children.Add(_valor);

            var trilho = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), Margin = new Thickness(Thumb / 2 - 2, 0, Thumb / 2 - 2, 0), VerticalAlignment = VerticalAlignment.Center };
            _fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Acento, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(Thumb / 2 - 2, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _thumb = new Grid { Width = Thumb, Height = Thumb, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, RenderTransform = _pos };
            _thumb.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromRgb(0x45, 0x45, 0x45)), Stroke = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), StrokeThickness = 1 });
            _miolo = new Ellipse { Width = 12, Height = 12, Fill = Acento, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1) };
            _thumb.Children.Add(_miolo);
            _area.Children.Add(trilho);
            _area.Children.Add(_fill);
            _area.Children.Add(_thumb);
            SetRow(_area, 1); SetColumnSpan(_area, 2); Children.Add(_area);

            SmoothWheel.SetOwnWheel(_area, true);
            _area.SizeChanged += (_, __) => Mostrar();
            _area.MouseEnter += (_, __) => Miolo(1.17);
            _area.MouseLeave += (_, __) => { if (!_area.IsMouseCaptured) Miolo(1); };
            _area.MouseLeftButtonDown += (_, e) => { _area.CaptureMouse(); Miolo(0.83); Pelo(e); e.Handled = true; };
            _area.MouseMove += (_, e) => { if (_area.IsMouseCaptured) Pelo(e); };
            _area.MouseLeftButtonUp += (_, e) => { if (!_area.IsMouseCaptured) return; _area.ReleaseMouseCapture(); Miolo(_area.IsMouseOver ? 1.17 : 1); e.Handled = true; };
            _area.LostMouseCapture += (_, __) => Miolo(_area.IsMouseOver ? 1.17 : 1);
            _area.MouseWheel += (_, e) => { Definir(_v + Math.Sign(e.Delta) * _passo); e.Handled = true; };
            Mostrar();
        }

        void Miolo(double k)
        {
            var st = (ScaleTransform)_miolo.RenderTransform;
            var a = new DoubleAnimation(k, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }

        void Pelo(MouseEventArgs e)
        {
            double w = _area.ActualWidth - Thumb;
            if (w <= 0) return;
            double f = Math.Clamp((e.GetPosition(_area).X - Thumb / 2) / w, 0, 1);
            Definir(_min + f * (_max - _min));
        }

        double Arredondar(double v) => Math.Clamp(Math.Round((v - _min) / _passo) * _passo + _min, _min, _max);

        void Definir(double v)
        {
            v = Arredondar(v);
            if (Math.Abs(v - _v) < 1e-9) return;
            _v = v;
            Mostrar();
            _mudou(v);
        }

        void Mostrar()
        {
            _valor.Text = _texto(_v);
            double w = Math.Max(0, _area.ActualWidth - Thumb);
            double x = (_v - _min) / (_max - _min) * w;
            _pos.X = x;
            _fill.Width = Math.Max(0, x + 2);
        }
    }
}
