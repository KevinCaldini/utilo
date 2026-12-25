using System;
using System.Diagnostics;
using System.Windows.Media;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// O zoom e o ponto à vista, iguais nos dois lados (Original e Resultado). O zoom é relativo: 1 é a página inteira cabendo no lado dela.
    /// O ponto do meio é em frações da imagem. A mudança é suave, e os quadros só correm enquanto ela dura.
    /// </summary>
    sealed class ViewportState
    {
        public const double Menor = 1, Maior = 24;
        double _zoom = 1, _cx = 0.5, _cy = 0.5, _paraZoom = 1, _paraCx = 0.5, _paraCy = 0.5, _antes;
        bool _anda;
        readonly Stopwatch _relogio = new();

        public double Zoom => _zoom;
        public double Cx => _cx;
        public double Cy => _cy;
        public double Alvo => _paraZoom;
        public event Action Mudou;

        public void Ajustar() => Ir(1, 0.5, 0.5);

        public void Ir(double zoom, double cx, double cy, bool suave = true)
        {
            _paraZoom = Math.Clamp(zoom, Menor, Maior);
            _paraCx = Math.Clamp(cx, 0, 1); _paraCy = Math.Clamp(cy, 0, 1);
            if (!suave) { _zoom = _paraZoom; _cx = _paraCx; _cy = _paraCy; Parar(); Mudou?.Invoke(); return; }
            if (_anda) return;
            _anda = true; _relogio.Restart(); _antes = 0;
            CompositionTarget.Rendering += Quadro;
        }

        /// <summary>Arrastando a página: sem espera nenhuma.</summary>
        public void Mover(double dx, double dy) => Ir(_paraZoom, _cx + dx, _cy + dy, false);

        void Quadro(object s, EventArgs e)
        {
            // uma exceção daqui pararia o desenho do Utilo inteiro
            try
            {
                double agora = _relogio.Elapsed.TotalMilliseconds, dt = Math.Clamp(agora - _antes, 1, 50); _antes = agora;
                double k = 1 - Math.Exp(-dt / 55);
                // em escala de razão, para aproximar e afastar terem o mesmo ritmo; o ponto acompanha o quanto o zoom já andou
                double z = _zoom * Math.Pow(_paraZoom / _zoom, k);
                double parte = Math.Abs(1 / _paraZoom - 1 / _zoom) < 1e-9 ? k : (1 / z - 1 / _zoom) / (1 / _paraZoom - 1 / _zoom);
                _zoom = z; _cx += (_paraCx - _cx) * parte; _cy += (_paraCy - _cy) * parte;
                if (Math.Abs(_zoom / _paraZoom - 1) < 0.001 && Math.Abs(_cx - _paraCx) < 0.0002 && Math.Abs(_cy - _paraCy) < 0.0002) { _zoom = _paraZoom; _cx = _paraCx; _cy = _paraCy; Parar(); }
                Mudou?.Invoke();
            }
            catch (Exception ex) { Falha.Registrar(ex); Parar(); }
        }

        /// <summary>A janela sumiu ou a mudança acabou: nenhum quadro corre.</summary>
        public void Parar() { if (!_anda) return; _anda = false; CompositionTarget.Rendering -= Quadro; }
    }
}
