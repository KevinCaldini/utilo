using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>Quantos pixels há de cada tom, por canal, na foto escolhida já ajustada.</summary>
    sealed class Histograma : Border
    {
        readonly Desenho _d = new();
        public Histograma() { Height = 84; CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); Padding = new Thickness(8, 8, 8, 6); Margin = new Thickness(0, 0, 0, Tokens.Respiro); Child = _d; Cores.Pintar(this, BackgroundProperty, Color.FromArgb(0x40, 0, 0, 1)); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda); }
        LayerThumbs.Pronta _de;
        public void Mostrar(LayerThumbs.Pronta p)
        {
            if (p?.Bgra == null || p == _de) return; _de = p; var h = new double[3, 64];
            for (int i = 0; i + 3 < p.Bgra.Length; i += 4) if (p.Bgra[i + 3] > 200) { h[0, p.Bgra[i + 2] >> 2]++; h[1, p.Bgra[i + 1] >> 2]++; h[2, p.Bgra[i] >> 2]++; }
            // o teto não conta as pontas: um céu estourado deixaria o resto rente ao chão
            double teto = 1; for (int c = 0; c < 3; c++) for (int i = 2; i < 62; i++) teto = Math.Max(teto, h[c, i]); _d.H = h; _d.Teto = teto; _d.InvalidateVisual();
        }
        sealed class Desenho : FrameworkElement
        {
            public double[,] H; public double Teto; static readonly Color[] Tintas = { Color.FromArgb(0x8C, 0xFF, 0x4D, 0x4D), Color.FromArgb(0x8C, 0x3F, 0xC9, 0x5A), Color.FromArgb(0x8C, 0x3D, 0x8B, 0xFF) };
            protected override void OnRender(DrawingContext g)
            {
                if (H == null) return; double w = ActualWidth, h = ActualHeight;
                for (int c = 0; c < 3; c++)
                {
                    var s = new StreamGeometry(); using (var o = s.Open()) { o.BeginFigure(new(0, h), true, true); for (int i = 0; i < 64; i++) { double v = 0, p = 0; for (int k = -1; k <= 1; k++) if (i + k is >= 0 and < 64) { double q = k == 0 ? 2 : 1; v += H[c, i + k] * q; p += q; } o.LineTo(new(i / 63.0 * w, h - Math.Min(1, Math.Sqrt(v / p / Teto)) * h), true, true); } o.LineTo(new(w, h), true, false); }
                    s.Freeze(); g.DrawGeometry(Tokens.Pincel(Tintas[c]), null, s);
                }
            }
        }
    }

    /// <summary>As paradas do gradiente numa faixa: arrastar move, clicar no vazio cria, puxar para longe tira.</summary>
    sealed class GradientBar : FrameworkElement
    {
        const double Alto = 22, Bola = 7; Serie<Parada> _p = new Gradiente().Paradas; int _i; bool _leva;
        public Serie<Parada> Paradas => _p; public Parada Vez => _p[Math.Min(_i, _p.Count - 1)];
        public event Action<Serie<Parada>> Mudou; public event Action Escolheu, Largou;
        public GradientBar() { Height = Alto + 16; Cursor = Cursors.Hand; }
        public void Por(Serie<Parada> p) { _p = p; _i = Math.Clamp(_i, 0, p.Count - 1); InvalidateVisual(); }
        void Trocar(Parada v) { _p = _p.Em(_i, v); InvalidateVisual(); Mudou?.Invoke(_p); }
        public void Pintar(string cor) => Trocar(Vez with { Cor = cor }); public void Transparencia(double t) => Trocar(Vez with { Alfa = Math.Round(1 - t, 2) });
        public void Tirar() { if (_p.Count <= 2) return; _p = _p.Sem(_i); _i = Math.Max(0, _i - 1); InvalidateVisual(); Largou?.Invoke(); Mudou?.Invoke(_p); Escolheu?.Invoke(); }
        double X(double onde) => Bola + onde * (ActualWidth - 2 * Bola); double Onde(double x) => Math.Clamp((x - Bola) / Math.Max(1, ActualWidth - 2 * Bola), 0, 1);
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e); e.Handled = true; var p = e.GetPosition(this); Largou?.Invoke(); int i = -1; double perto = 10; for (int k = 0; k < _p.Count; k++) if (Math.Abs(X(_p[k].Onde) - p.X) is var d && d < perto) { perto = d; i = k; }
            if (i < 0) { double o = Onde(p.X); int depois = 0; while (depois < _p.Count && _p[depois].Onde < o) depois++; var a = _p[Math.Max(0, depois - 1)]; var b = _p[Math.Min(_p.Count - 1, depois)]; double t = b.Onde > a.Onde ? (o - a.Onde) / (b.Onde - a.Onde) : 0; var ca = CorDoBotao.Ler(a.Cor) ?? Colors.Black; var cb = CorDoBotao.Ler(b.Cor) ?? Colors.Black; byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * t); _p = _p.Por(depois, new(o, CorDoBotao.Texto(Color.FromRgb(M(ca.R, cb.R), M(ca.G, cb.G), M(ca.B, cb.B))), Math.Round(a.Alfa + (b.Alfa - a.Alfa) * t, 2))); i = depois; Mudou?.Invoke(_p); }
            _i = i; _leva = true; CaptureMouse(); InvalidateVisual(); Escolheu?.Invoke();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (!_leva) return; double o = Onde(e.GetPosition(this).X);
            // a parada não passa por cima da vizinha
            if (_i > 0) o = Math.Max(o, _p[_i - 1].Onde); if (_i < _p.Count - 1) o = Math.Min(o, _p[_i + 1].Onde); Trocar(Vez with { Onde = Math.Round(o, 3) });
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); if (!_leva) return; e.Handled = true; bool longe = Math.Abs(e.GetPosition(this).Y - ActualHeight / 2) > 44; ReleaseMouseCapture(); if (longe) Tirar(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); _leva = false; Largou?.Invoke(); }
        protected override void OnRender(DrawingContext g)
        {
            var r = new Rect(0, 0, ActualWidth, Alto); g.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); g.PushClip(new RectangleGeometry(r, 4, 4)); g.DrawRectangle(Xadrez.Pincel, null, r);
            var b = new LinearGradientBrush { StartPoint = new(Bola, 0), EndPoint = new(ActualWidth - Bola, 0), MappingMode = BrushMappingMode.Absolute }; foreach (var p in _p) { var c = CorDoBotao.Ler(p.Cor) ?? Colors.Black; b.GradientStops.Add(new(Color.FromArgb((byte)Math.Round(p.Alfa * 255), c.R, c.G, c.B), p.Onde)); } g.DrawRectangle(b, null, r); g.Pop();
            var fora = new Pen(Tokens.Pincel(Color.FromArgb(0x90, 0, 0, 0)), 1); for (int i = 0; i < _p.Count; i++) { var o = new Point(X(_p[i].Onde), Alto + 5); g.DrawEllipse(Brushes.White, fora, o, Bola, Bola); g.DrawEllipse(Tokens.Pincel(CorDoBotao.Ler(_p[i].Cor) ?? Colors.Black), null, o, Bola - 2.5, Bola - 2.5); if (i == _i) g.DrawEllipse(null, new Pen(Tokens.Pincel(Tokens.Acento), 2), o, Bola, Bola); }
        }
    }

    /// <summary>A curva de tons de um canal. Clicar cria um ponto, arrastar move, dois cliques tiram.</summary>
    sealed class CurveEditor : FrameworkElement
    {
        const double Bola = 5; List<Ponto> _p = Reta(); int _i = -1; Color _tinta;
        static List<Ponto> Reta() => new() { new(0, 0), new(1, 1) };
        public event Action<Serie<Ponto>> Mudou; public event Action Largou;
        public CurveEditor() { Height = 176; Cursor = Cursors.Cross; ClipToBounds = false; }
        public void Por(Serie<Ponto> p, Color tinta) { _tinta = tinta; if (!IsMouseCaptured) _p = p?.ToList() ?? Reta(); InvalidateVisual(); }
        Point Tela(Ponto p) => new(Bola + p.X * (ActualWidth - 2 * Bola), Bola + (1 - p.Y) * (ActualHeight - 2 * Bola));
        Ponto Valor(Point p) => new(Math.Clamp((p.X - Bola) / (ActualWidth - 2 * Bola), 0, 1), Math.Clamp(1 - (p.Y - Bola) / (ActualHeight - 2 * Bola), 0, 1));
        void Avisar() { InvalidateVisual(); Mudou?.Invoke(_p.Count == 2 && _p[0] == new Ponto(0, 0) && _p[1] == new Ponto(1, 1) ? null : new Serie<Ponto>(_p.ToArray())); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e); e.Handled = true; Largou?.Invoke(); var m = e.GetPosition(this); int i = _p.FindIndex(p => (Tela(p) - m).Length < 11); if (e.ClickCount == 2 && i > 0 && i < _p.Count - 1) { _p.RemoveAt(i); Avisar(); Largou?.Invoke(); return; }
            if (i < 0) { if (_p.Count >= 12) return; var v = Valor(m); i = _p.FindIndex(p => p.X > v.X); if (i <= 0 || v.X - _p[i - 1].X < 0.02 || _p[i].X - v.X < 0.02) return; _p.Insert(i, v); Avisar(); } _i = i; CaptureMouse();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (!IsMouseCaptured || _i < 0) return; var v = Valor(e.GetPosition(this)); double de = _i == 0 ? 0 : _p[_i - 1].X + 0.02, ate = _i == _p.Count - 1 ? 1 : _p[_i + 1].X - 0.02; _p[_i] = new(Math.Round(Math.Clamp(v.X, de, ate), 4), Math.Round(v.Y, 4)); Avisar();
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); if (!IsMouseCaptured) return; e.Handled = true; ReleaseMouseCapture(); _i = -1; Largou?.Invoke(); }
        protected override void OnRender(DrawingContext g)
        {
            g.DrawRoundedRectangle(Tokens.Pincel(Cores.Da(Color.FromArgb(0x33, 0, 0, 0))), new Pen(Tokens.Pincel(Cores.Da(Tokens.CartaoBorda)), 1), new Rect(RenderSize), 5, 5); var risco = new Pen(Tokens.Pincel(Cores.Da(Tokens.Divisor)), 1);
            for (int i = 1; i < 4; i++) { g.DrawLine(risco, Tela(new(i / 4.0, 0)), Tela(new(i / 4.0, 1))); g.DrawLine(risco, Tela(new(0, i / 4.0)), Tela(new(1, i / 4.0))); } g.DrawLine(risco, Tela(new(0, 0)), Tela(new(1, 1)));
            var f = Tabela.Spline(_p); var s = new StreamGeometry(); using (var o = s.Open()) for (int i = 0; i <= 96; i++) { var p = Tela(new(i / 96.0, Math.Clamp(f(i / 96.0), 0, 1))); if (i == 0) o.BeginFigure(p, false, false); else o.LineTo(p, true, true); }
            s.Freeze(); g.DrawGeometry(null, new Pen(Tokens.Pincel(_tinta), 2), s); foreach (var p in _p) g.DrawEllipse(Brushes.White, new Pen(Tokens.Pincel(_tinta), 2), Tela(p), Bola, Bola);
        }
    }
}
