using System;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>Barras de nível dos dois lados, com a marca do pico segurando por um instante.</summary>
    public sealed class BarrasDeNivel : FrameworkElement
    {
        readonly DrawingVisual _v = new();
        readonly double[] _n = new double[2], _pico = new double[2], _segura = new double[2];
        readonly bool _deitada;
        bool _vazio;
        /// <summary>O espaço entre as duas barras.</summary>
        public double Vao { get; init; } = 4;

        static readonly DependencyProperty TemaProperty = DependencyProperty.Register("Tema", typeof(object), typeof(BarrasDeNivel),
            new PropertyMetadata(null, (d, e) => { if (e.NewValue != null) ((BarrasDeNivel)d).Desenhar(); }));   // nulo: veja DialBase

        public BarrasDeNivel(bool deitada)
        {
            _deitada = deitada; AddVisualChild(_v);
            SizeChanged += (_, __) => Desenhar();
            SetResourceReference(TemaProperty, Cores.TemaDaVez);
        }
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
            double comp = _deitada ? ActualWidth : ActualHeight, larg = _deitada ? ActualHeight : ActualWidth, esp = Vao, b = (larg - esp) / 2;
            if (comp < 4 || b < 1) return;
            Rect R(int i, double de, double ate) => _deitada ? new Rect(de * comp, i * (b + esp), Math.Max(0, ate - de) * comp, b)
                                                            : new Rect(i * (b + esp), (1 - ate) * comp, b, Math.Max(0, ate - de) * comp);
            var trilho = Tokens.Pincel(Cores.Da(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)));
            double raio = Math.Min(b > 11 ? 3 : 2, b / 2);
            for (int i = 0; i < 2; i++)
            {
                dc.DrawRoundedRectangle(trilho, null, R(i, 0, 1), raio, raio);
                if (_n[i] > 0.01) dc.DrawRoundedRectangle(Tokens.Pincel(RotaryDial.CorDoNivel(_n[i])), null, R(i, 0, _n[i]), raio, raio);
                if (_pico[i] > 0.01) dc.DrawRectangle(Tokens.Pincel(RotaryDial.CorDoNivel(_pico[i])), null, R(i, Math.Max(0, _pico[i] - 2 / comp), _pico[i]));
            }
        }
    }
}
