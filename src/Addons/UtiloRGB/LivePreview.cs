using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// O relógio das cenas do Início: acompanha o quadro da tela e só existe enquanto uma delas está à vista. As lentas (nuvem, céu, maré) andam em
    /// metade dos quadros, alternadas entre si; a que está sob o mouse e as rápidas, em todos. Se o PC não der conta, todas passam para a metade.
    /// </summary>
    static class RelogioDasCenas
    {
        const double Quadro = 1000 / 60.0, Pesado = 7;      // ms
        static readonly List<LivePreview> _quem = [];
        static readonly Stopwatch _gasto = new();
        static TimeSpan _ultimo; static double _media; static long _n; static bool _parado;

        /// <summary>A janela foi minimizada, ou há algo por cima dela: ninguém anda.</summary>
        public static bool Parado { get => _parado; set { if (_parado == value) return; _parado = value; Acertar(); } }
        public static int Andando => _ligado ? _quem.Count : 0;
        /// <summary>Quanto custa desenhar um quadro de todas, em ms.</summary>
        public static double Custo => _media;
        static bool _ligado;

        public static void Entrar(LivePreview p) { if (!_quem.Contains(p)) { _quem.Add(p); Acertar(); } }
        public static void Sair(LivePreview p) { if (_quem.Remove(p)) Acertar(); }

        static void Acertar()
        {
            bool quer = _quem.Count > 0 && !_parado; if (quer == _ligado) return;
            _ligado = quer; _ultimo = default;
            if (quer) CompositionTarget.Rendering += Bater; else CompositionTarget.Rendering -= Bater;
        }

        static void Bater(object s, EventArgs e)
        {
            try
            {
                // o WPF chama mais de uma vez pelo mesmo quadro, e um monitor de 144 Hz pede mais do que é preciso
                var agora = ((RenderingEventArgs)e).RenderingTime; if ((agora - _ultimo).TotalMilliseconds < Quadro - 2) return;
                _ultimo = agora; _n++; _gasto.Restart(); bool alivia = _media > Pesado; double ms = RgbEffectEngine.Agora;
                for (int i = 0; i < _quem.Count; i++) { var p = _quem[i]; if (!alivia && (p.Rapida || p.Destaque) || (_n + i) % 2 == 0) p.Desenhar(ms); }
                _media = _media * 0.95 + _gasto.Elapsed.TotalMilliseconds * 0.05;
            }
            catch (Exception ex) { Falha.Registrar(ex); _quem.Clear(); Acertar(); }      // uma exceção aqui pararia o desenho do programa todo
        }
    }

    /// <summary>A cena de um efeito, desenhada em vetores no tamanho em que aparece. Fora da vista não gasta nada.</summary>
    sealed class LivePreview : FrameworkElement
    {
        readonly DrawingVisual _d = new(); readonly VisualCollection _dentro;
        readonly Efeito _e; readonly Color[] _cores; readonly CornerRadius _cantos;
        bool _anda;

        public LivePreview(Efeito e, CornerRadius cantos)
        {
            _e = e; _cantos = cantos; _dentro = new(this) { _d }; IsHitTestVisible = false;
            _cores = e.Cores.Select(c => (Color)ColorConverter.ConvertFromString(c)).ToArray();
            Rapida = e.Id is "chuva" or "gota" or "neon" or "cometa" or "tempestade" or "coracao";
            IsVisibleChanged += (_, __) => Acertar();
            SizeChanged += (_, __) => { Clip = Recorte(); Desenhar(_anda ? RgbEffectEngine.Agora : Parada); };
        }

        double Parada => PresetScenes.Parada(_e.Id) * _e.Ciclo;
        public bool Rapida { get; }
        /// <summary>A que a pessoa está olhando: anda em todos os quadros.</summary>
        public bool Destaque { get; set; }
        public bool Anda { get => _anda; set { if (_anda == value) return; _anda = value; Acertar(); if (!value) Desenhar(Parada); } }

        void Acertar() { if (_anda && IsVisible) RelogioDasCenas.Entrar(this); else RelogioDasCenas.Sair(this); }

        public void Desenhar(double ms)
        {
            if (ActualWidth < 4 || ActualHeight < 4) return;
            using var d = _d.RenderOpen();
            PresetScenes.Desenhar(_e.Id, d, ActualWidth, ActualHeight, ms / _e.Ciclo, _cores);
        }

        Geometry Recorte()
        {
            double w = ActualWidth, h = ActualHeight; if (w < 1 || h < 1) return null;
            Geometry g;
            if (_cantos.BottomLeft == _cantos.TopLeft) g = new RectangleGeometry(new Rect(0, 0, w, h), _cantos.TopLeft, _cantos.TopLeft);
            else
            {
                // só em cima: embaixo a prévia encosta no nome
                double r = _cantos.TopLeft; var s = new StreamGeometry();
                using (var o = s.Open()) { o.BeginFigure(new(0, h), true, true); o.LineTo(new(0, r), false, false); o.ArcTo(new(r, 0), new(r, r), 0, false, SweepDirection.Clockwise, false, false); o.LineTo(new(w - r, 0), false, false); o.ArcTo(new(w, r), new(r, r), 0, false, SweepDirection.Clockwise, false, false); o.LineTo(new(w, h), false, false); }
                g = s;
            }
            g.Freeze(); return g;
        }

        protected override int VisualChildrenCount => _dentro.Count;
        protected override Visual GetVisualChild(int i) => _dentro[i];
    }
}
