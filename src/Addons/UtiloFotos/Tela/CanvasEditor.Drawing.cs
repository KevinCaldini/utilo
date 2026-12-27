using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    // Os contornos, as alças, a linha do antes e depois e os pincéis. Azul com um risco escuro embaixo: aparece em cima de qualquer foto.
    sealed partial class CanvasEditor
    {
        static readonly Brush Pilula = Tokens.Pincel(Color.FromArgb(0xE0, 0x20, 0x20, 0x20)); static readonly Brush Branco = Tokens.Pincel(Colors.White), Azul = Tokens.Pincel(Tokens.Acento), Veu = Tokens.Pincel(Color.FromArgb(0x99, 0, 0, 0)), Cobertura = Tokens.Pincel(Color.FromArgb(0x4D, Tokens.Acento.R, Tokens.Acento.G, Tokens.Acento.B)), Vermelho = Tokens.Pincel(Color.FromArgb(0x80, 0xED, 0x29, 0x33));
        static readonly Pen PAzul = P(Azul, 1.5), PEscuro = P(Tokens.Pincel(Color.FromArgb(0x70, 0, 0, 0)), 3.5), PBranco = P(Branco, 1.5), PTerco = P(Tokens.Pincel(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)), 1), PGuia = P(Tokens.Pincel(Color.FromRgb(0xFF, 0x5A, 0xA0)), 1), PTracejado = Tracejado();
        static Pen P(Brush b, double g) { var p = new Pen(b, g) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }
        static Pen Tracejado() { var p = new Pen(Branco, 1.2) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) }; p.Freeze(); return p; }

        protected override void OnRender(DrawingContext g)
        {
            g.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); if (!_m.Aberto) return;
            if (_m.Mao == Mao.Recortar) { DoRecorte(g); return; }
            if (_m.Camada is { } c)
            {
                if (c.Visivel) Contorno(g, c); if (_m.Mao is Mao.Tarja or Mao.Desfocar or Mao.Pixelar && c.EhFoto) foreach (var s in c.Censuras.Where(s => s.Traco == null)) Quadro(g, new[] { DaFoto(c, s.X, s.Y), DaFoto(c, s.X + s.W, s.Y), DaFoto(c, s.X + s.W, s.Y + s.H), DaFoto(c, s.X, s.Y + s.H) }, PTracejado);
                if (_m.Mascara is { } k && k.Tipo != TipoDeMascara.Pincel) DaMascara(g, c, k);
                foreach (var t in _m.Apagar) Risco(g, c, t, Vermelho);
                bool censura = _m.Mao is Mao.Tarja or Mao.Desfocar or Mao.Pixelar;
                if (MostrarCensura && c.EhFoto) foreach (var s in c.Censuras) if (s.Traco != null) Risco(g, c, s.Traco, Cobertura); else g.DrawGeometry(Cobertura, null, Forma(DaFoto(c, s.X, s.Y), DaFoto(c, s.X + s.W, s.Y), DaFoto(c, s.X + s.W, s.Y + s.H), DaFoto(c, s.X, s.Y + s.H)));
                // enquanto o traço é feito, o que ele cobre fica tingido; ao soltar, sobra só o efeito
                if (censura && _g == Gesto.Pincel && _traco is { Count: > 0 } && !MostrarCensura) Risco(g, c, new Traco { Pontos = new(_traco.ToArray()), Raio = Pincel / 2 }, Cobertura);
                if (_m.Mao is Mao.PincelDaMascara or Mao.Apagador || CensuraComPincel && _m.Mao is Mao.Tarja or Mao.Desfocar or Mao.Pixelar) if (_mouse.X >= 0) { double r = Math.Max(2, RaioNaTela(c, Pincel / 2)); g.DrawEllipse(null, PEscuro, _mouse, r, r); g.DrawEllipse(null, censura ? PTracejado : PBranco, _mouse, r, r); if (PincelApaga && _m.Mao == Mao.PincelDaMascara) g.DrawLine(PBranco, new(_mouse.X - 4, _mouse.Y), new(_mouse.X + 4, _mouse.Y)); }
            }
            if (_guiaX is { } gx) { var p = _tela.NaTela(new Ponto(gx, 0)); g.DrawLine(PGuia, new(p.X, 0), new(p.X, ActualHeight)); }
            if (_guiaY is { } gy) { var p = _tela.NaTela(new Ponto(0, gy)); g.DrawLine(PGuia, new(0, p.Y), new(ActualWidth, p.Y)); }
            if (_caixa is { } z) { g.DrawRectangle(Cobertura, PEscuro, z); g.DrawRectangle(null, PTracejado, z); }
            if (_tela.Linha is { } x) DaDivisao(g, x);
        }

        void DaDivisao(DrawingContext g, double x)
        {
            var r = Rect.Intersect(_tela.NaTela(_m.Atual.Tela), new Rect(RenderSize)); if (r.IsEmpty) return; g.DrawLine(PEscuro, new(x, r.Top), new(x, r.Bottom)); g.DrawLine(PBranco, new(x, r.Top), new(x, r.Bottom));
            var m = new Point(x, r.Top + r.Height / 2); g.DrawEllipse(Branco, PEscuro, m, 13, 13); g.DrawEllipse(Branco, null, m, 13, 13); var seta = P(Tokens.Pincel(Color.FromRgb(0x20, 0x20, 0x20)), 1.6);
            foreach (int s in new[] { -1, 1 }) { g.DrawLine(seta, new(m.X + s * 3.5, m.Y - 4), new(m.X + s * 7.5, m.Y)); g.DrawLine(seta, new(m.X + s * 7.5, m.Y), new(m.X + s * 3.5, m.Y + 4)); }
        }

        static Geometry Forma(params Point[] p) { var s = new StreamGeometry(); using (var c = s.Open()) { c.BeginFigure(p[0], true, true); c.PolyLineTo(p.Skip(1).ToArray(), true, true); } s.Freeze(); return s; }
        static void Quadro(DrawingContext g, Point[] p, Pen caneta) { var s = Forma(p); g.DrawGeometry(null, PEscuro, s); g.DrawGeometry(null, caneta, s); }
        static void Bola(DrawingContext g, Point p, double r = Alca) { g.DrawEllipse(null, PEscuro, p, r, r); g.DrawEllipse(Branco, PAzul, p, r, r); }

        void Contorno(DrawingContext g, Camada c)
        {
            Quadro(g, new[] { Alca_(c, 0), Alca_(c, 1), Alca_(c, 2), Alca_(c, 3) }, PAzul); if (c.Presa || _m.Mao != Mao.Mover || _m.MascaraId != null) return;
            for (int i = 0; i < 4; i++) Bola(g, Alca_(c, i)); if (Math.Min(c.W, c.H) * _tela.Escala > 46) for (int i = 4; i < 8; i++) Bola(g, Alca_(c, i), 3.5);
            // girar: um arco pequeno do lado de fora de cada canto
            var centro = _tela.NaTela(c.Centro);
            for (int i = 0; i < 4; i++)
            {
                var p = Giro_(c, i); var d = p - centro; if (d.Length < 1) continue; d.Normalize(); var l = new Vector(-d.Y, d.X); var s = new StreamGeometry(); using (var k = s.Open()) { k.BeginFigure(p - l * 6 - d * 3, false, false); k.QuadraticBezierTo(p + d * 4, p + l * 6 - d * 3, true, true); } s.Freeze(); g.DrawGeometry(null, PEscuro, s); g.DrawGeometry(null, PBranco, s);
            }
        }

        void DoRecorte(DrawingContext g)
        {
            if (_m.SemRecorte() is not { } s || _m.Rascunho is not { } r) return; Point D(double x, double y) => DoRecorte(s, r.X + x * r.W, r.Y + y * r.H);
            var fora = new PathGeometry(); foreach (var q in new[] { new[] { DoRecorte(s, 0, 0), DoRecorte(s, 1, 0), DoRecorte(s, 1, 1), DoRecorte(s, 0, 1) }, new[] { D(0, 0), D(1, 0), D(1, 1), D(0, 1) } }) fora.Figures.Add(new PathFigure(q[0], new[] { new PolyLineSegment(q.Skip(1), true) }, true));
            fora.FillRule = FillRule.EvenOdd; g.DrawGeometry(Veu, null, fora); foreach (double t in new[] { 1 / 3.0, 2 / 3.0 }) { g.DrawLine(PTerco, D(t, 0), D(t, 1)); g.DrawLine(PTerco, D(0, t), D(1, t)); }
            Quadro(g, new[] { D(0, 0), D(1, 0), D(1, 1), D(0, 1) }, PBranco); for (int i = 0; i < 8; i++) Bola(g, D(Pontos[i].X, Pontos[i].Y), i < 4 ? Alca + 1 : 4);
            Medida(g, _m.TextoDoRecorte(), new[] { D(0, 0), D(1, 0), D(1, 1), D(0, 1) });
        }

        /// <summary>A medida do recorte numa pílula, logo acima dele; sem lugar, por dentro. Nunca fora da vista.</summary>
        void Medida(DrawingContext g, string texto, Point[] q)
        {
            var t = new FormattedText(texto, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 12, Branco, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double w = Math.Ceiling(t.Width) + 20, h = 26, x = (q.Min(p => p.X) + q.Max(p => p.X)) / 2 - w / 2, cima = q.Min(p => p.Y), y = cima - h - 10 >= 4 ? cima - h - 10 : cima + 12; x = Math.Clamp(x, 4, Math.Max(4, ActualWidth - w - 4)); y = Math.Clamp(y, 4, Math.Max(4, ActualHeight - h - 70));
            g.DrawRoundedRectangle(Pilula, null, new Rect(Math.Round(x), Math.Round(y), w, h), 8, 8); g.DrawText(t, new Point(Math.Round(x) + 10, Math.Round(y) + (h - t.Height) / 2));
        }

        void DaMascara(DrawingContext g, Camada c, Mascara k)
        {
            var (a, b, z) = AlcasDaMascara(c, k);
            if (z is not { } v)
            {
                // duas linhas cruzadas na seta: onde o efeito é inteiro e onde ele acaba
                var d = b - a; if (d.Length > 1) { d.Normalize(); var l = new Vector(-d.Y, d.X) * 3000; g.DrawLine(PEscuro, a - l, a + l); g.DrawLine(PBranco, a - l, a + l); g.DrawLine(PEscuro, b - l, b + l); g.DrawLine(PTracejado, b - l, b + l); } g.DrawLine(PAzul, a, b);
            }
            else
            {
                var s = new StreamGeometry(); using (var o = s.Open()) { for (int i = 0; i <= 72; i++) { var (sen, cos) = Math.SinCos(i * Math.PI / 36); var p = DaFoto(c, k.A.X + k.B.X * cos, k.A.Y + k.B.Y * sen); if (i == 0) o.BeginFigure(p, false, true); else o.LineTo(p, true, true); } } s.Freeze(); g.DrawGeometry(null, PEscuro, s); g.DrawGeometry(null, PBranco, s); Bola(g, v);
            }
            Bola(g, a, Alca + 1); Bola(g, b);
        }

        /// <summary>Por onde um pincel passou, numa cor só: um traço que cruza a si mesmo não fica mais forte.</summary>
        void Risco(DrawingContext g, Camada c, Traco t, Brush cor)
        {
            if (t.Pontos.Count == 0) return; double r = Math.Max(1, RaioNaTela(c, t.Raio)); var s = new StreamGeometry(); using (var o = s.Open()) { o.BeginFigure(DaFoto(c, t.Pontos[0].X, t.Pontos[0].Y), false, false); o.PolyLineTo((t.Pontos.Count == 1 ? t.Pontos : t.Pontos.Skip(1)).Select(p => DaFoto(c, p.X, p.Y)).ToArray(), true, true); }
            s.Freeze(); g.DrawGeometry(null, P(cor, 2 * r), s);
        }
    }
}
