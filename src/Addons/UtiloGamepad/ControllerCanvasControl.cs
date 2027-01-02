using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>
    /// O controle desenhado, em três camadas: o aparelho parado (<see cref="ControllerArt"/>), o que se mexe (analógicos, botões apertados, gatilhos e
    /// luz) e, por cima, uma forma invisível para cada botão. É ela que recebe o mouse e acende em azul.
    /// </summary>
    sealed class ControllerCanvasControl : Viewbox
    {
        readonly ControllerArt _arte = new();
        readonly Vida _vida = new();
        readonly Canvas _zonas = new() { Width = Desenhos.Largura, Height = Desenhos.Altura };
        readonly Dictionary<Botao, Path> _formas = [];
        readonly TranslateTransform _treme = new();
        Familia? _familia; bool _palhetas;
        Botao? _escolhido;

        /// <summary>Clicaram num botão do desenho.</summary>
        public event Action<Botao> Escolheu;

        /// <summary>O que a dica de um botão diz embaixo do nome.</summary>
        public Func<Botao, string> Faz { get; set; }

        public ControllerCanvasControl()
        {
            Stretch = Stretch.Uniform; StretchDirection = StretchDirection.Both;
            Child = new Grid { Width = Desenhos.Largura, Height = Desenhos.Altura, Children = { _arte, _vida, _zonas }, RenderTransform = _treme };
        }

        public void Mostrar(Familia f, bool palhetas)
        {
            if (f == _familia && palhetas == _palhetas) return;
            _familia = f; _palhetas = palhetas;
            var d = Desenhos.De(f);
            _arte.Mostrar(d, palhetas); _vida.Mostrar(d, b => Desenhos.Tem(f, b, palhetas));
            _zonas.Children.Clear(); _formas.Clear();
            // os ombros primeiro: onde as formas se encostam, vale a de cima
            foreach (var (b, g) in d.Zonas)
            {
                if (!Desenhos.Tem(f, b, palhetas)) continue;
                var p = new Path { Data = g, StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round, Cursor = Cursors.Hand, Opacity = 0, Tag = b, ToolTip = "" };
                p.Fill = Tokens.Pincel(Color.FromArgb(0x5C, Tokens.Acento.R, Tokens.Acento.G, Tokens.Acento.B)); p.Stroke = Tokens.Pincel(Tokens.Acento);
                p.MouseEnter += (_, _) => Acender(p); p.MouseLeave += (_, _) => Acender(p);
                p.ToolTipOpening += (_, _) => p.ToolTip = Kit.Dica(Nomes.Inteiro(b, f), Faz?.Invoke(b) ?? "");
                ToolTipService.SetPlacement(p, System.Windows.Controls.Primitives.PlacementMode.Top); ToolTipService.SetPlacementRectangle(p, g.Bounds); ToolTipService.SetVerticalOffset(p, -6);
                p.MouseLeftButtonDown += (_, e) => { e.Handled = true; Escolheu?.Invoke(b); };
                _zonas.Children.Add(p); _formas[b] = p;
            }
            Marcar(_escolhido);
        }

        public void Marcar(Botao? b)
        {
            var era = _escolhido; _escolhido = b;
            if (era is { } e && _formas.TryGetValue(e, out var x)) Acender(x);
            if (b is { } n && _formas.TryGetValue(n, out var y)) Acender(y);
        }

        /// <summary>Com o mouse, metade da força; escolhido, inteiro e parado. 150 ms, desacelerando, na entrada e na saída.</summary>
        void Acender(Path p) => p.BeginAnimation(OpacityProperty, new DoubleAnimation(Equals(p.Tag, _escolhido) ? 1 : p.IsMouseOver ? 0.55 : 0, Hover.Duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

        public void Atualizar(in Leitura l, Color? luz) => _vida.Atualizar(l, luz);

        /// <summary>A vibração da demonstração: a figura treme, mais ou menos conforme a força.</summary>
        public void Tremer(double forca, int ms)
        {
            if (forca <= 0) return;
            var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            for (int t = 0, i = 0; t < ms; t += 32, i++) a.KeyFrames.Add(new LinearDoubleKeyFrame((i % 2 == 0 ? 1 : -1) * 3.5 * forca, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(t))));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
            _treme.BeginAnimation(TranslateTransform.XProperty, a);
        }

        /// <summary>A camada que se mexe. Só redesenha quando a leitura muda.</summary>
        sealed class Vida : FrameworkElement
        {
            static readonly Brush Apertado = Tokens.Pincel(Color.FromArgb(0x8C, Tokens.Acento.R, Tokens.Acento.G, Tokens.Acento.B)), Cheio = Tokens.Pincel(Color.FromArgb(0xB0, Tokens.Acento.R, Tokens.Acento.G, Tokens.Acento.B)), Ponto = Tokens.Pincel(Tokens.Acento);
            static readonly Color SemCor = Color.FromRgb(0x6C, 0x7A, 0x90);
            Desenho _d; Func<Botao, bool> _tem; Leitura _l; Color? _luz;

            public Vida() { Width = Desenhos.Largura; Height = Desenhos.Altura; IsHitTestVisible = false; }
            public void Mostrar(Desenho d, Func<Botao, bool> tem) { _d = d; _tem = tem; InvalidateVisual(); }

            public void Atualizar(in Leitura l, Color? luz) { if (l.Equals(_l) && luz == _luz) return; _l = l; _luz = luz; InvalidateVisual(); }

            protected override void OnRender(DrawingContext c)
            {
                if (_d is not { } d) return;
                if (d.Luz != null)
                {
                    var cor = _luz ?? SemCor;
                    c.DrawGeometry(null, ControllerArt.Risco(Color.FromArgb(0x48, cor.R, cor.G, cor.B), 5), d.Luz); c.DrawGeometry(Tokens.Pincel(cor), null, d.Luz);
                }
                Gatilho(c, d.Zonas[Botao.LT], _l.Lt); Gatilho(c, d.Zonas[Botao.RT], _l.Rt);
                foreach (var (b, g) in d.Zonas) if (b is not (Botao.L3 or Botao.R3) && _l.Tem(b) && _tem(b)) c.DrawGeometry(Apertado, null, g);
                Alavanca(c, d, d.Le, _l.Lx, _l.Ly, _l.Tem(Botao.L3)); Alavanca(c, d, d.Ld, _l.Rx, _l.Ry, _l.Tem(Botao.R3));
            }

            /// <summary>Enche de baixo para cima.</summary>
            static void Gatilho(DrawingContext c, Geometry g, double v)
            {
                if (v <= 0.004) return;
                var r = g.Bounds;
                c.PushClip(new RectangleGeometry(new Rect(r.X, r.Bottom - r.Height * v, r.Width, r.Height * v))); c.DrawGeometry(Cheio, null, g); c.Pop();
            }

            static void Alavanca(DrawingContext c, Desenho d, Point p, double x, double y, bool apertada)
            {
                double r = d.Alavanca - 8, k = Math.Max(1, Math.Sqrt(x * x + y * y));
                var m = new Point(p.X + x / k * 9, p.Y - y / k * 9);
                var tinta = d.Claro.G > 0xC0 ? Color.FromRgb(0x33, 0x35, 0x39) : d.Peca;
                // a haste fica para trás: a cabeça parece mais alta que o poço
                c.DrawEllipse(Tokens.Pincel(Color.FromArgb(0x66, 0, 0, 0)), null, new Point(p.X + (m.X - p.X) * 0.35, p.Y + (m.Y - p.Y) * 0.35 + 3), r, r);
                c.DrawEllipse(ControllerArt.De(ControllerArt.Mais(tinta, 0.3), ControllerArt.Mais(tinta, -0.4)), ControllerArt.Risco(Color.FromArgb(0x70, 0, 0, 0), 1), m, r, r);
                c.DrawEllipse(ControllerArt.De(ControllerArt.Mais(tinta, -0.45), ControllerArt.Mais(tinta, 0.1)), null, m, r - 5.5, r - 5.5);
                if (apertada) c.DrawEllipse(Apertado, null, m, r, r);
                // onde o analógico está de verdade: parado fora do centro, é desvio
                c.DrawEllipse(Ponto, null, new Point(m.X + x / k * 12, m.Y - y / k * 12), 3.4, 3.4);
            }
        }
    }
}
