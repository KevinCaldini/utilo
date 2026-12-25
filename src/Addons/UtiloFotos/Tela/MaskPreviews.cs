using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// O cartão que mostra o que cada máscara faz: 2 segundos com o mouse parado no botão e uma cena curta passa em volta, sem som. O cartão, a cena
    /// e o relógio dela nascem quando ele abre e são soltos quando fecha: sem mouse em cima não existe nada além de um temporizador parado.
    /// </summary>
    static class MaskPreviews
    {
        static readonly TimeSpan Espera = TimeSpan.FromSeconds(2);
        static Popup _aberto;

        public static T Ligar<T>(T b, TipoDeMascara tipo) where T : FrameworkElement
        {
            var t = new DispatcherTimer { Interval = Espera }; Popup meu = null;
            void Fechar() { t.Stop(); if (meu == null) return; var p = meu; meu = null; if (_aberto == p) _aberto = null; if (p.Child is Border { Child: StackPanel { Children: { Count: > 0 } c } } && c[0] is Border { Child: CenaDaMascara cena }) cena.Parar(); p.IsOpen = false; p.Child = null; p.PlacementTarget = null; }
            t.Tick += (_, __) => { t.Stop(); if (!b.IsMouseOver || !b.IsVisible || meu != null) return; if (_aberto != null) _aberto.IsOpen = false; _aberto = meu = Cartao(b, tipo); meu.Closed += (_, __) => Fechar(); meu.IsOpen = true; };
            b.MouseEnter += (_, __) => { t.Stop(); t.Start(); }; b.MouseLeave += (_, __) => Fechar(); b.PreviewMouseDown += (_, __) => Fechar(); b.PreviewMouseWheel += (_, __) => Fechar(); b.Unloaded += (_, __) => Fechar(); b.IsVisibleChanged += (_, __) => { if (!b.IsVisible) Fechar(); }; b.IsEnabledChanged += (_, __) => Fechar();
            return b;
        }

        static Popup Cartao(FrameworkElement b, TipoDeMascara tipo)
        {
            var (nome, texto) = tipo switch
            {
                TipoDeMascara.Linear => ("Linear", "O ajuste começa forte de um lado e some até a outra linha. Bom para céu e chão."),
                TipoDeMascara.Radial => ("Radial", "O ajuste vale só dentro da elipse. Com Inverter ligado, vale só fora dela."),
                _ => ("Pincel", "Pinte à mão a parte que quer mudar. O resto da foto fica como está."),
            };
            var cena = new CenaDaMascara(tipo) { Width = CenaDaMascara.Largura, Height = CenaDaMascara.Altura }; var foto = new Border { Child = cena };
            var caixa = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(Tokens.Respiro), UseLayoutRounding = true, IsHitTestVisible = false, Child = new StackPanel { Width = CenaDaMascara.Largura, Children = { foto, new TextBlock { Text = nome, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, Tokens.Respiro, 0, 2) }, new TextBlock { Text = texto, FontSize = 12, TextWrapping = TextWrapping.Wrap } } } };
            Cores.Vestir(caixa); Cores.Pintar(caixa, Border.BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C)); Cores.Pintar(caixa, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)); System.Windows.Documents.TextElement.SetFontFamily(caixa, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            // em cima do botão e centrado nele; sem lugar, embaixo
            var p = SemSombra.Vestir(new Popup { PlacementTarget = b, Placement = PlacementMode.Custom, AllowsTransparency = true, StaysOpen = true, Focusable = false, PopupAnimation = PopupAnimation.Fade, Child = caixa, CustomPopupPlacementCallback = (popup, alvo, _) => new[] { new CustomPopupPlacement(new Point((alvo.Width - popup.Width) / 2, -popup.Height - 6), PopupPrimaryAxis.Horizontal), new CustomPopupPlacement(new Point((alvo.Width - popup.Width) / 2, alvo.Height + 6), PopupPrimaryAxis.Horizontal) } });
            p.Opened += (_, __) => cena.Tocar(); return p;
        }
    }

    /// <summary>Uma foto pequena desenhada em vetores: sem a máscara, com ela sendo feita, e com o ajuste só onde ela passou.</summary>
    sealed class CenaDaMascara : FrameworkElement
    {
        public const double Largura = 248, Altura = 140; const double Volta = 3.8;
        static readonly DependencyProperty HoraProperty = DependencyProperty.Register("Hora", typeof(double), typeof(CenaDaMascara), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        readonly TipoDeMascara _tipo; readonly Drawing _antes, _depois; static readonly Rect Tudo = new(0, 0, Largura, Altura); static readonly Geometry Curva = new RectangleGeometry(Tudo, 8, 8);

        public CenaDaMascara(TipoDeMascara t) { _tipo = t; _antes = Paisagem(0); _depois = Paisagem(t switch { TipoDeMascara.Linear => 2, TipoDeMascara.Radial => 3, _ => 1 }); }
        public void Tocar() { var a = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(Volta)) { RepeatBehavior = RepeatBehavior.Forever }; Timeline.SetDesiredFrameRate(a, 60); BeginAnimation(HoraProperty, a); }
        public void Parar() => BeginAnimation(HoraProperty, null);

        static double Entre(double t, double de, double ate) { t = Math.Clamp((t - de) / (ate - de), 0, 1); return t * t * (3 - 2 * t); }
        static readonly Point[] Traco = Caminho();
        static Point[] Caminho() { var p = new Point[60]; for (int i = 0; i < 60; i++) { double u = i / 59.0; p[i] = new(40 + 96 * u, 103 + 13 * Math.Sin(u * Math.PI * 5)); } return p; }

        protected override void OnRender(DrawingContext g)
        {
            // 0 a 0,14 como estava; até 0,5 a máscara é feita; até 0,64 o vermelho dá lugar ao ajuste; no fim, tudo volta
            double t = (double)GetValue(HoraProperty), faz = Entre(t, 0.14, 0.5), muda = Entre(t, 0.5, 0.64) * (1 - Entre(t, 0.93, 1)), tinta = Entre(t, 0.12, 0.18) * (1 - Entre(t, 0.5, 0.64));
            g.PushClip(Curva); g.DrawDrawing(_antes); var m = Mascara(faz);
            if (muda > 0) { g.PushOpacity(muda); g.PushOpacityMask(m); g.DrawDrawing(_depois); g.Pop(); g.Pop(); }
            if (tinta > 0 && faz > 0) { g.PushOpacity(0.5 * tinta); g.PushOpacityMask(m); g.DrawRectangle(Vermelho, null, Tudo); g.Pop(); g.Pop(); }
            double guia = Entre(t, 0.12, 0.18) * (1 - Entre(t, 0.6, 0.7)); if (guia > 0) { g.PushOpacity(guia); Guia(g, faz); g.Pop(); }
            g.Pop();
        }

        Brush Mascara(double k)
        {
            switch (_tipo)
            {
                case TipoDeMascara.Linear: { double y = 24 + 66 * k; return new LinearGradientBrush(new GradientStopCollection { new(Colors.White, 0), new(Colors.White, 0.12), new(Colors.Transparent, 1) }, new Point(0, 8), new Point(0, y)) { MappingMode = BrushMappingMode.Absolute }; }
                case TipoDeMascara.Radial: { double r = Math.Max(0.01, k); return new RadialGradientBrush(new GradientStopCollection { new(Colors.White, 0), new(Colors.White, 0.62), new(Colors.Transparent, 1) }) { MappingMode = BrushMappingMode.Absolute, Center = Centro, GradientOrigin = Centro, RadiusX = 48 * r, RadiusY = 46 * r }; }
                default:
                    var s = new StreamGeometry(); int n = Math.Max(1, (int)(k * (Traco.Length - 1))); using (var c = s.Open()) { c.BeginFigure(Traco[0], false, false); for (int i = 1; i <= n; i++) c.LineTo(Traco[i], true, true); }
                    var d = new DrawingGroup { Children = { new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(Tudo)) } }; foreach (var (w, a) in new[] { (36.0, 0.35), (30.0, 0.5), (24.0, 1.0) }) d.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(255 * a), 255, 255, 255)), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, s));
                    return new DrawingBrush(d) { Viewbox = Tudo, ViewboxUnits = BrushMappingMode.Absolute, Viewport = Tudo, ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
            }
        }
        static readonly Point Centro = new(174, 86); static readonly Brush Vermelho = Tokens.Pincel(Color.FromRgb(0xED, 0x29, 0x33));
        static readonly Pen Claro = Caneta(Colors.White, 1.4, false), Escuro = Caneta(Color.FromArgb(0x80, 0, 0, 0), 3, false), Pontilhado = Caneta(Colors.White, 1.4, true);
        static Pen Caneta(Color c, double w, bool pontos) { var p = new Pen(Tokens.Pincel(c), w); if (pontos) p.DashStyle = new DashStyle(new double[] { 3, 3 }, 0); p.Freeze(); return p; }

        /// <summary>O que a mão faz: a bolinha do pincel, as duas linhas ou a elipse crescendo.</summary>
        void Guia(DrawingContext g, double k)
        {
            switch (_tipo)
            {
                case TipoDeMascara.Linear: { double y = 24 + 66 * k; foreach (var p in new[] { Escuro, Claro }) g.DrawLine(p, new(0, 14), new(Largura, 14)); g.DrawLine(Escuro, new(0, y), new(Largura, y)); g.DrawLine(Pontilhado, new(0, y), new(Largura, y)); Mao(g, new(Largura / 2, y)); break; }
                case TipoDeMascara.Radial: { double x = Math.Max(2, 48 * k), y = Math.Max(2, 46 * k); g.DrawEllipse(null, Escuro, Centro, x, y); g.DrawEllipse(null, Claro, Centro, x, y); Mao(g, new(Centro.X + x * 0.707, Centro.Y + y * 0.707)); break; }
                default: { var p = Traco[(int)(k * (Traco.Length - 1))]; g.DrawEllipse(null, Escuro, p, 15, 15); g.DrawEllipse(null, Claro, p, 15, 15); break; }
            }
        }
        static readonly Geometry Seta = Geometry.Parse("M0,0 L0,14 L3.4,11 L5.6,16 L7.8,15 L5.7,10.1 L10.2,10.1 Z"); static readonly Pen Risco = Caneta(Colors.Black, 0.9, false);
        static void Mao(DrawingContext g, Point p) { g.PushTransform(new TranslateTransform(p.X, p.Y)); g.DrawGeometry(Brushes.White, Risco, Seta); g.Pop(); }

        /// <summary>A paisagem apagada (0) ou com o ajuste de cada máscara: o campo de flores vivo (1), o céu mais escuro e azul (2), a casa iluminada (3).</summary>
        static Drawing Paisagem(int j)
        {
            static Color C(uint v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v); var d = new DrawingGroup(); using var g = d.Open();
            g.DrawRectangle(new LinearGradientBrush(C(j == 2 ? 0x1F5FAEu : 0xB9C6D0u), C(j == 2 ? 0x8CC0E8u : 0xDDE2E4u), 90), null, new Rect(0, 0, Largura, 92)); var nuvem = Tokens.Pincel(j == 2 ? Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x90, 0xF2, 0xF4, 0xF5));
            foreach (var (x, y, r) in new[] { (46.0, 32.0, 9.0), (58.0, 27.0, 12.0), (72.0, 32.0, 9.0), (188.0, 22.0, 7.0), (198.0, 18.0, 9.0), (209.0, 22.0, 7.0) }) g.DrawEllipse(nuvem, null, new Point(x, y), r, r); g.DrawRectangle(nuvem, null, new Rect(46, 32, 26, 9)); g.DrawRectangle(nuvem, null, new Rect(188, 21, 21, 8));
            g.DrawGeometry(Tokens.Pincel(C(j == 3 ? 0x8FA9A0u : 0x8D9A9Eu)), null, Geometry.Parse("M0,84 L40,50 L74,76 L112,42 L160,82 L200,58 L248,86 L248,100 L0,100 Z"));
            g.DrawRectangle(new LinearGradientBrush(C(j == 1 ? 0x5FB648u : j == 3 ? 0x86AE5Eu : 0x7E8C70u), C(j == 1 ? 0x2F8A2Fu : j == 3 ? 0x5F8A3Eu : 0x58664Eu), 90), null, new Rect(0, 82, Largura, 58));
            // a casa
            g.DrawRectangle(Tokens.Pincel(C(j == 3 ? 0xFFE9C4u : 0xA9A297u)), null, new Rect(152, 72, 44, 32)); g.DrawGeometry(Tokens.Pincel(C(j == 3 ? 0xD8552Fu : 0x7C5E54u)), null, Geometry.Parse("M146,73 L174,52 L202,73 Z")); g.DrawRectangle(Tokens.Pincel(C(j == 3 ? 0x8A4A24u : 0x5B5048u)), null, new Rect(169, 86, 11, 18)); var janela = Tokens.Pincel(C(j == 3 ? 0xFFC83Du : 0x6E747Au)); g.DrawRectangle(janela, null, new Rect(157, 79, 8, 8)); g.DrawRectangle(janela, null, new Rect(184, 79, 8, 8));
            // as flores
            var sorte = new Random(5); for (int i = 0; i < 46; i++) { double x = 14 + sorte.NextDouble() * 136, y = 90 + sorte.NextDouble() * 34; var c = C(j == 1 ? new[] { 0xFF4D6Du, 0xFFC02Eu, 0xFF7AC8u, 0xFFFFFFu }[i % 4] : new[] { 0x9A7A7Eu, 0xA79C78u, 0x9E8797u, 0xB9BBB6u }[i % 4]); g.DrawEllipse(Tokens.Pincel(c), null, new Point(x, y), 2.4, 2.4); }
            g.Close(); d.ClipGeometry = new RectangleGeometry(Tudo); d.Freeze(); return d;
        }
    }
}
