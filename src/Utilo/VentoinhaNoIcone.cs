using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Utilo
{
    /// <summary>
    /// O ícone do Utilo RGB com o mouse em cima: a ventoinha pega velocidade aos poucos, as pás passam pelas três luzes e trocam de cor sem salto, e um
    /// brilho acende no meio. Ao sair, ela freia até o desenho parado, sem voltar de repente. Cada lugar em volta do centro tem a sua cor, então a cada
    /// terço de volta o desenho é o mesmo do começo: é ali que ela para. Um quadro por atualização da tela, e nada roda parado.
    /// </summary>
    sealed class VentoinhaNoIcone
    {
        const double Cheia = 250, Pega = 0.28, Terco = 120, FreiaDesde = 150;     // graus por segundo; segundos até embalar; graus
        const int PrimeiraPa = 2, Pas = 3;

        readonly RotateTransform _giro = new(0, 10, 10);
        readonly SolidColorBrush[] _tintas = new SolidColorBrush[Pas];
        readonly Color[] _luzes = new Color[Pas];
        readonly Ellipse _brilho;
        readonly FrameworkElement _icone;
        double _angulo, _ritmo, _freioDe, _freioAte, _freioTempo, _freioTotal;
        bool _dentro, _anda;
        TimeSpan _antes;

        VentoinhaNoIcone(FrameworkElement icone, Canvas desenho)
        {
            _icone = icone;
            for (int i = 0; i < Pas; i++)
            {
                var pa = (Path)desenho.Children[PrimeiraPa + i];
                _luzes[i] = ((SolidColorBrush)pa.Fill).Color;
                pa.Fill = _tintas[i] = new SolidColorBrush(_luzes[i]); pa.RenderTransform = _giro;
            }
            var luz = new RadialGradientBrush { GradientStops = { new(Color.FromArgb(0xB0, 255, 255, 255), 0), new(Color.FromArgb(0x38, 255, 255, 255), 0.55), new(Color.FromArgb(0, 255, 255, 255), 1) } }; luz.Freeze();
            _brilho = new Ellipse { Width = 14.6, Height = 14.6, Fill = luz, Opacity = 0, IsHitTestVisible = false };
            Canvas.SetLeft(_brilho, 2.7); Canvas.SetTop(_brilho, 2.7);
            desenho.Children.Insert(PrimeiraPa + Pas, _brilho);
            // tirado da tela no meio do giro (outra aba, janela escondida): volta parado
            icone.Unloaded += (_, __) => Parar();
            icone.IsVisibleChanged += (_, __) => { if (!icone.IsVisible) Parar(); };
        }

        /// <summary>Devolve quem avisa que o mouse entrou ou saiu; nulo se o desenho do catálogo não for o da ventoinha.</summary>
        public static Action<bool> Ligar(FrameworkElement icone, Canvas desenho)
        {
            if (desenho.Children.Count < PrimeiraPa + Pas) return null;
            for (int i = 0; i < Pas; i++) if (desenho.Children[PrimeiraPa + i] is not Path { Fill: SolidColorBrush }) return null;
            return new VentoinhaNoIcone(icone, desenho).Mouse;
        }

        void Mouse(bool dentro)
        {
            if (_dentro == dentro) return;
            _dentro = dentro;
            if (dentro) { if (!_icone.IsVisible) { _dentro = false; return; } if (!_anda) { _anda = true; _antes = TimeSpan.Zero; CompositionTarget.Rendering += Quadro; } return; }
            if (!_anda) return;
            // freia por igual, partindo da velocidade de agora, até o terço de volta seguinte (ou o outro, se esse estiver perto demais)
            double v = Math.Max(_ritmo, FreiaDesde); _freioDe = _angulo; _freioAte = Math.Ceiling(_angulo / Terco) * Terco;
            if (_freioAte - _freioDe < Terco / 2) _freioAte += Terco;
            _freioTempo = 0; _freioTotal = 2 * (_freioAte - _freioDe) / v;
        }

        void Quadro(object s, EventArgs e)
        {
            try
            {
                var agora = ((RenderingEventArgs)e).RenderingTime;
                if (agora == _antes) return;
                double dt = _antes == TimeSpan.Zero ? 0 : Math.Min(0.05, (agora - _antes).TotalSeconds); _antes = agora;
                if (_dentro) { _ritmo += (Cheia - _ritmo) * (1 - Math.Exp(-dt / Pega)); _angulo += _ritmo * dt; }
                else
                {
                    _freioTempo += dt; double p = Math.Min(1, _freioTempo / _freioTotal);
                    if (p >= 1) { Parar(); return; }
                    _angulo = _freioDe + (_freioAte - _freioDe) * p * (2 - p); _ritmo = 2 * (_freioAte - _freioDe) / _freioTotal * (1 - p);
                }
                Pintar();
            }
            catch (Exception ex) { Parar(); global::Utilo.Addons.Falha.Registrar(ex); }
        }

        void Pintar()
        {
            _giro.Angle = _angulo % 360; _brilho.Opacity = Math.Min(1, _ritmo / Cheia) * 0.9;
            for (int i = 0; i < Pas; i++)
            {
                double onde = _angulo / Terco + i; int de = (int)Math.Floor(onde); double t = onde - de; t = t * t * (3 - 2 * t);
                Color a = _luzes[de % Pas], b = _luzes[(de + 1) % Pas];
                _tintas[i].Color = Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
            }
        }

        void Parar()
        {
            if (!_anda) return;
            _anda = _dentro = false; CompositionTarget.Rendering -= Quadro;
            _angulo = _ritmo = 0; Pintar();
        }
    }
}
