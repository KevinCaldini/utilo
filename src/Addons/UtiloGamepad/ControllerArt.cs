using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.Gamepad
{
    /// <summary>
    /// O controle parado: corpo, botões e poços dos analógicos, com luz vindo de cima. É vetor, então fica nítido em qualquer tamanho. As cores são as do
    /// aparelho e não mudam com o tema.
    /// </summary>
    sealed class ControllerArt : FrameworkElement
    {
        Desenho _d; bool _palhetas;

        public ControllerArt() { Width = Desenhos.Largura; Height = Desenhos.Altura; IsHitTestVisible = false; }
        public void Mostrar(Desenho d, bool palhetas) { if (d == _d && palhetas == _palhetas) return; _d = d; _palhetas = palhetas; InvalidateVisual(); }

        protected override void OnRender(DrawingContext c)
        {
            if (_d is not { } d) return;
            foreach (var b in new[] { Botao.LT, Botao.RT }) Peca(c, d.Zonas[b], Tom(d, -0.25), Tom(d, -0.55));
            // a lateral do ombro, que some atrás do corpo: sem ela ele parece solto no ar
            foreach (var b in new[] { Botao.LB, Botao.RB }) { c.PushTransform(new TranslateTransform(0, 14)); c.DrawGeometry(Tokens.Pincel(Tom(d, -0.6)), null, d.Zonas[b]); c.Pop(); }
            foreach (var b in new[] { Botao.LB, Botao.RB }) { Peca(c, d.Zonas[b], Tom(d, -0.05), Tom(d, -0.45)); Letra(c, Nomes.Curto(b, d.Familia), new Point(Centro(d.Zonas[b]).X + (b == Botao.LB ? 6 : -6), d.Zonas[b].Bounds.Top + 9), 9.5, d.Claro.G > 0xC0 ? Color.FromRgb(0x50, 0x52, 0x58) : d.Letra); }
            foreach (var b in new[] { Botao.LT, Botao.RT }) Letra(c, Nomes.Curto(b, d.Familia), Centro(d.Zonas[b]) + new Vector(0, -4), 11, d.Claro.G > 0xC0 ? Color.FromRgb(0x50, 0x52, 0x58) : d.Letra);
            if (_palhetas) foreach (var b in new[] { Botao.PalhetaE, Botao.PalhetaD }) { Peca(c, d.Zonas[b], Color.FromRgb(0x4A, 0x4C, 0x51), Color.FromRgb(0x26, 0x28, 0x2B)); Letra(c, b == Botao.PalhetaE ? "Esq." : "Dir.", Centro(d.Zonas[b]), 10.5, Color.FromRgb(0xE0, 0xE0, 0xE0)); }

            Corpo(c, d.Corpo, d.Claro, d.Escuro);
            if (d.Miolo != null) { c.PushClip(d.Corpo); c.DrawGeometry(De(d.MioloClaro, d.MioloEscuro), Risco(Color.FromArgb(0x50, 0, 0, 0), 1), d.Miolo); c.Pop(); }
            if (d.Painel != null) { c.DrawGeometry(De(Mais(d.Claro, d.Claro.G > 0xC0 ? -0.02 : 0.05), Mais(d.Claro, d.Claro.G > 0xC0 ? -0.1 : -0.3)), Risco(Color.FromArgb(0x60, 0, 0, 0), 1.2), d.Painel); }

            Poco(c, d, d.Le); Poco(c, d, d.Ld);
            Cruz(c, d); Face(c, d); Centro(c, d);
        }

        // ---------------- as partes ----------------

        /// <summary>O volume do corpo: um tom de cima para baixo, a sombra que entra pelas beiradas e um risco de luz no alto.</summary>
        static void Corpo(DrawingContext c, Geometry g, Color claro, Color escuro)
        {
            c.DrawGeometry(De(claro, escuro), null, g);
            c.PushClip(g);
            bool branco = claro.G > 0xC0;
            // riscos largos e fracos uns por cima dos outros, cortados pela forma: a borda escurece aos poucos, sem nenhum efeito de desfoque
            for (int i = 1; i <= 32; i++) c.DrawGeometry(null, Risco(Color.FromArgb((byte)(branco ? 2 : 3), 0, 0, 0), i * 2), g);
            var brilho = new RadialGradientBrush(Color.FromArgb((byte)(branco ? 0x90 : 0x22), 255, 255, 255), Color.FromArgb(0, 255, 255, 255)) { Center = new(0.5, 0.12), GradientOrigin = new(0.5, 0.05), RadiusX = 0.5, RadiusY = 0.42 };
            brilho.Freeze(); c.DrawGeometry(brilho, null, g);
            c.Pop();
            var luz = new LinearGradientBrush(Color.FromArgb((byte)(branco ? 0xC0 : 0x66), 255, 255, 255), Color.FromArgb((byte)(branco ? 0x40 : 0x1C), branco ? (byte)0 : (byte)255, branco ? (byte)0 : (byte)255, branco ? (byte)0 : (byte)255), 90);
            luz.Freeze(); var p = new Pen(luz, 1.4); p.Freeze(); c.DrawGeometry(null, p, g);
        }

        static void Peca(DrawingContext c, Geometry g, Color de, Color ate)
        {
            c.DrawGeometry(De(de, ate), Risco(Color.FromArgb(0x80, 0, 0, 0), 1), g);
            c.PushClip(g); c.PushTransform(new TranslateTransform(0, 1.2)); c.DrawGeometry(null, Risco(Color.FromArgb(0x38, 255, 255, 255), 1.2), g); c.Pop(); c.Pop();
        }

        static void Poco(DrawingContext c, Desenho d, Point p)
        {
            double r = d.Alavanca;
            c.DrawEllipse(De(Color.FromArgb(0x70, 0, 0, 0), Color.FromArgb(0x30, 255, 255, 255)), null, p, r + 4, r + 4);
            c.DrawEllipse(De(d.PecaFunda, Mais(d.PecaFunda, 0.12)), null, p, r + 1.5, r + 1.5);
        }

        static void Cruz(DrawingContext c, Desenho d)
        {
            var bracos = new[] { Botao.Cima, Botao.Direita, Botao.Baixo, Botao.Esquerda };
            if (!d.CruzPartida)
            {
                c.DrawEllipse(De(Color.FromArgb(0x40, 0, 0, 0), Color.FromArgb(0x18, 255, 255, 255)), null, d.Cruz, 51, 51);
                Geometry g = Geometry.Empty;
                foreach (var b in bracos) g = Geometry.Combine(g, d.Zonas[b], GeometryCombineMode.Union, null);
                Peca(c, g, Mais(d.Peca, 0.16), Mais(d.Peca, -0.25));
                c.DrawEllipse(De(Color.FromArgb(0x38, 0, 0, 0), Color.FromArgb(0x14, 255, 255, 255)), null, d.Cruz, 9, 9);
            }
            else foreach (var b in bracos) Peca(c, d.Zonas[b], Mais(d.Peca, 0.12), Mais(d.Peca, -0.14));
            // uma seta fina em cada lado
            foreach (var (x, y, b) in new[] { (0, -1, 0), (1, 0, 1), (0, 1, 2), (-1, 0, 3) })
            {
                var m = d.Cruz + new Vector(x, y) * 32; var lado = new Vector(-y, x) * 4; var ponta = new Vector(x, y) * 3;
                var pena = Risco(Color.FromArgb(0xA0, d.Letra.R, d.Letra.G, d.Letra.B), 1.6);
                c.DrawLine(pena, m - lado - ponta / 2, m + ponta / 2 + ponta / 3); c.DrawLine(pena, m + lado - ponta / 2, m + ponta / 2 + ponta / 3);
            }
        }

        static void Face(DrawingContext c, Desenho d)
        {
            int i = 0;
            foreach (var b in new[] { Botao.A, Botao.B, Botao.X, Botao.Y })
            {
                var p = Centro(d.Zonas[b]);
                Redondo(c, d, p, d.Raio);
                var cor = d.Cores?[i] ?? d.Letra; i++;
                if (d.Familia is Familia.DualSense or Familia.DualShock4) Simbolo(c, b, p, cor); else Letra(c, Nomes.Curto(b, d.Familia), p, 16, cor, true);
            }
        }

        static void Redondo(DrawingContext c, Desenho d, Point p, double r)
        {
            c.DrawEllipse(De(Color.FromArgb(0x70, 0, 0, 0), Color.FromArgb(0x26, 255, 255, 255)), null, p, r + 2.4, r + 2.4);
            var b = new RadialGradientBrush(Mais(d.Peca, 0.22), Mais(d.Peca, -0.22)) { GradientOrigin = new(0.42, 0.2), Center = new(0.5, 0.45), RadiusX = 0.68, RadiusY = 0.68 }; b.Freeze();
            c.DrawEllipse(b, Risco(Color.FromArgb(0x60, 0, 0, 0), 1), p, r, r);
            // o reflexo, só na metade de cima
            c.DrawGeometry(null, Risco(Color.FromArgb(0x4A, 255, 255, 255), 1.1), new PathGeometry([new PathFigure(new(p.X - r * 0.78, p.Y - r * 0.42), [new ArcSegment(new(p.X + r * 0.78, p.Y - r * 0.42), new(r * 0.89, r * 0.89), 0, false, SweepDirection.Clockwise, true)], false)]));
        }

        static void Simbolo(DrawingContext c, Botao b, Point p, Color cor)
        {
            var pena = Risco(cor, 2);
            switch (b)
            {
                case Botao.A: c.DrawLine(pena, p + new Vector(-5.5, -5.5), p + new Vector(5.5, 5.5)); c.DrawLine(pena, p + new Vector(5.5, -5.5), p + new Vector(-5.5, 5.5)); break;
                case Botao.B: c.DrawEllipse(null, pena, p, 6.6, 6.6); break;
                case Botao.X: c.DrawRectangle(null, pena, new Rect(p.X - 5.6, p.Y - 5.6, 11.2, 11.2)); break;
                default: c.DrawGeometry(null, pena, Geometry.Parse(FormattableString.Invariant($"M{p.X},{p.Y - 7.4} L{p.X + 7},{p.Y + 4.6} L{p.X - 7},{p.Y + 4.6} Z"))); break;
            }
        }

        static void Centro(DrawingContext c, Desenho d)
        {
            foreach (var b in new[] { Botao.Ver, Botao.Menu, Botao.Captura })
            {
                if (!d.Zonas.TryGetValue(b, out var g)) continue;
                Peca(c, g, Mais(d.Peca, 0.14), Mais(d.Peca, -0.2));
                var p = Centro(g); var pena = Risco(Color.FromArgb(0xD0, d.Letra.R, d.Letra.G, d.Letra.B), 1.3);
                if (b == Botao.Captura) { c.DrawEllipse(null, pena, p, 4.5, 4.5); continue; }
                switch (d.Familia)
                {
                    case Familia.Xbox when b == Botao.Ver: c.DrawRectangle(null, pena, new Rect(p.X - 4.5, p.Y - 3.5, 6, 5)); c.DrawRectangle(null, pena, new Rect(p.X - 1.5, p.Y - 1, 6, 5)); break;
                    case Familia.Xbox: for (int i = -1; i <= 1; i++) c.DrawLine(pena, p + new Vector(-4, i * 3), p + new Vector(4, i * 3)); break;
                    case Familia.Switch or Familia.Bitdo: c.DrawLine(pena, p + new Vector(-4.5, 0), p + new Vector(4.5, 0)); if (b == Botao.Menu) c.DrawLine(pena, p + new Vector(0, -4.5), p + new Vector(0, 4.5)); break;
                    case Familia.Generico: Letra(c, b == Botao.Ver ? "SELECT" : "START", p + new Vector(0, 15), 7.5, d.Letra); break;
                    default: Letra(c, b == Botao.Menu ? "OPTIONS" : d.Familia == Familia.DualSense ? "CREATE" : "SHARE", new Point(p.X + (b == Botao.Menu ? 1 : -1) * (d.Familia == Familia.DualSense ? b == Botao.Menu ? 25 : 22 : 5), p.Y - (d.Familia == Familia.DualSense ? 6 : 17)), 6, d.Letra); break;
                }
            }
            var q = Centro(d.Zonas[Botao.Guia]); double r = d.Zonas[Botao.Guia].Bounds.Width / 2;
            switch (d.Familia)
            {
                case Familia.Xbox:
                    c.DrawEllipse(De(Color.FromArgb(0x90, 0, 0, 0), Color.FromArgb(0x30, 255, 255, 255)), null, q, r + 2, r + 2);
                    var luz = new RadialGradientBrush(Colors.White, Color.FromRgb(0xC9, 0xCE, 0xD4)) { GradientOrigin = new(0.45, 0.25) }; luz.Freeze();
                    c.DrawEllipse(luz, null, q, r, r);
                    // um "X" de duas curvas, só para dizer o que o botão é
                    var x = Risco(Color.FromRgb(0x3A, 0x3D, 0x41), 3.2);
                    c.DrawGeometry(null, x, Geometry.Parse(FormattableString.Invariant($"M{q.X - 8},{q.Y - 9} Q{q.X + 2},{q.Y - 3} {q.X + 9},{q.Y + 9} M{q.X + 8},{q.Y - 9} Q{q.X - 2},{q.Y - 3} {q.X - 9},{q.Y + 9}")));
                    break;
                default:
                    Redondo(c, d, q, r);
                    if (d.Familia is Familia.DualSense or Familia.DualShock4) { Letra(c, "PS", q, 10.5, d.Letra, true); break; }
                    var casa = Risco(d.Letra, 1.4);
                    c.DrawGeometry(null, casa, Geometry.Parse(FormattableString.Invariant($"M{q.X - 5.5},{q.Y + 0.5} L{q.X},{q.Y - 5} L{q.X + 5.5},{q.Y + 0.5} M{q.X - 3.8},{q.Y - 0.5} V{q.Y + 5} H{q.X + 3.8} V{q.Y - 0.5}")));
                    break;
            }
        }

        // ---------------- tintas ----------------

        public static Point Centro(Geometry g) => new(g.Bounds.X + g.Bounds.Width / 2, g.Bounds.Y + g.Bounds.Height / 2);
        static Color Tom(Desenho d, double k) => Mais(d.Claro, k);

        /// <summary>Mais claro (positivo) ou mais escuro (negativo), de -1 a 1.</summary>
        public static Color Mais(Color c, double k)
        {
            byte T(byte v) => (byte)Math.Clamp(k >= 0 ? v + (255 - v) * k : v * (1 + k), 0, 255);
            return Color.FromArgb(c.A, T(c.R), T(c.G), T(c.B));
        }

        public static LinearGradientBrush De(Color cima, Color baixo) { var b = new LinearGradientBrush(cima, baixo, 90); b.Freeze(); return b; }

        static readonly Dictionary<(Color, double), Pen> _riscos = [];
        public static Pen Risco(Color c, double e)
        {
            if (_riscos.TryGetValue((c, e), out var p)) return p;
            p = new Pen(Tokens.Pincel(c), e) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze();
            return _riscos[(c, e)] = p;
        }

        static readonly Typeface _comum = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), _forte = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        static void Letra(DrawingContext c, string t, Point meio, double tam, Color cor, bool forte = false)
        {
            var f = new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, forte ? _forte : _comum, tam, Tokens.Pincel(cor), 2);
            c.DrawText(f, new Point(meio.X - f.Width / 2, meio.Y - f.Height / 2));
        }
    }
}
