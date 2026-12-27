using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// "Ver exemplo": o monitor com o Utilo RGB à esquerda e o gabinete à direita. O número muda na tela e as fans mostram o que acontece com a
    /// animação quando ele é menor, igual ou maior que o real. Passa de um caso para o outro sozinho; um clique num deles fica nele.
    /// </summary>
    sealed class LedCountDemo : FloatingCard
    {
        // o texto mais comprido tem uns 110 letras: 9 s dão para ler sem pressa
        const double PorCaso = 9000;
        static readonly (string Nome, int Leds, string Texto)[] Casos =
        [
            ("Número menor", 12, "Menor que o real: a animação para no meio do caminho, e as últimas fans ficam apagadas."),
            ("Número certo", LedCountScene.Reais, "Igual ao real: a luz corre de ponta a ponta e recomeça sem falha."),
            ("Número maior", 44, "Maior que o real: continua fluida, só faz uma pausa curta no fim da volta. Nada estraga."),
        ];

        readonly LedCountScene _cena = new();
        readonly Stopwatch _relogio = new();
        readonly Border _partes;
        readonly TextBlock _texto = new() { FontSize = 13, LineHeight = 19, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Height = 38, Margin = new Thickness(24, 12, 24, 0) };
        int _caso = -1, _preso = -1;

        public LedCountDemo() : base(LedCountScene.Largo + 34)
        {
            var topo = Kit.Colunas("*", "Auto"); topo.Margin = new Thickness(0, -4, -4, 12);
            topo.Children.Add(new TextBlock { Text = "Quantos LEDs colocar?", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            topo.Children.Add(Kit.Em(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 10), "Fechar", Sair), 1));
            _partes = Peca.Partes<int>("Exemplo", 3, i => { _preso = i; Ir(i); }, Casos.Select((c, i) => (i, c.Nome, (Func<RadioButton, RadioButton>)null)).ToArray());
            _partes.Margin = new Thickness(0, 14, 0, 0);
            Conteudo = new StackPanel { Children = { topo, _cena, _partes, _texto } };
            Ir(0);
            IsVisibleChanged += (_, __) => { if (IsVisible) { _relogio.Start(); Compasso.Entrar(Quadro); } else Parar(); };
        }

        void Quadro()
        {
            double ms = _relogio.Elapsed.TotalMilliseconds; int volta = (int)(ms / PorCaso);
            if (_preso < 0) Ir(volta % Casos.Length);
            _cena.Quadro(ms, volta / Casos.Length);
        }

        void Ir(int caso)
        {
            if (_caso == caso) return;
            _caso = caso; Peca.Marcar(_partes, caso); _texto.Text = Casos[caso].Texto; _cena.Digitar(Casos[caso].Leds);
        }

        void Parar() { Compasso.Sair(Quadro); _relogio.Stop(); }
        protected override void Saindo() => Parar();
    }

    /// <summary>O desenho do exemplo, em vetores. Só as cores mudam a cada quadro; o traço é refeito quando o número muda.</summary>
    sealed class LedCountScene : FrameworkElement
    {
        public const double Largo = 660, Alto = 286;
        /// <summary>O que o gabinete do desenho tem de verdade: três fans de oito LEDs.</summary>
        public const int Fans = 3, PorFan = 8, Reais = Fans * PorFan;
        const double Cauda = 9, PorSegundo = 15;

        static readonly (string Nome, Color[] Cores)[] Estilos =
        [
            ("Cometa azul", [Color.FromRgb(0x2A, 0xC8, 0xFF)]), ("Cometa colorido", [Color.FromRgb(0xFF, 0x3D, 0x9A), Color.FromRgb(0xFF, 0xA0, 0x2E), Color.FromRgb(0x4C, 0xE0, 0x7A), Color.FromRgb(0x5A, 0x7B, 0xFF)]), ("Cometa violeta", [Color.FromRgb(0xA8, 0x5C, 0xFF)]),
        ];

        readonly List<(SolidColorBrush Miolo, GradientStop Halo)> _fans = [];
        readonly List<SolidColorBrush> _fila = [];
        readonly RotateTransform[] _pas = new RotateTransform[Fans];
        int _leds = 12, _estilo;

        public LedCountScene()
        {
            Width = Largo; Height = Alto; SnapsToDevicePixels = true;
            Action muda = InvalidateVisual;
            Loaded += (_, __) => Cores.Mudou += muda; Unloaded += (_, __) => Cores.Mudou -= muda;
        }

        /// <summary>O número que a pessoa escreveu na tela do desenho.</summary>
        public void Digitar(int leds) { if (_leds == leds) return; _leds = leds; InvalidateVisual(); }

        public void Quadro(double ms, int estilo)
        {
            if (_estilo != (estilo %= Estilos.Length)) { _estilo = estilo; InvalidateVisual(); }
            double cabeca = ms / 1000 * PorSegundo % _leds; int volta = (int)(ms / 1000 * PorSegundo / _leds);
            var apagado = Cores.Claro ? Color.FromRgb(0xC8, 0xC8, 0xC8) : Color.FromRgb(0x48, 0x48, 0x48);
            var cores = Estilos[_estilo].Cores;
            (Color, double) Do(int i)
            {
                if (i >= _leds) return (apagado, 0);
                double d = cabeca - i; bool antes = d < 0; if (antes) d += _leds;
                // a ponta chega suave no LED seguinte, e a cauda some atrás dela
                double f = d < Cauda ? Math.Pow(1 - d / Cauda, 1.5) : d > _leds - 1 ? d - (_leds - 1) : 0;
                var c = cores[(volta - (antes && d < Cauda ? 1 : 0) + cores.Length) % cores.Length];
                byte M(byte a, byte b) => (byte)(a + (b - a) * f);
                return (Color.FromRgb(M(apagado.R, c.R), M(apagado.G, c.G), M(apagado.B, c.B)), f);
            }
            for (int i = 0; i < _fans.Count; i++) { var (c, f) = Do(i); if (_fans[i].Miolo.Color != c) _fans[i].Miolo.Color = c; _fans[i].Halo.Color = Color.FromArgb((byte)(0xA0 * f), c.R, c.G, c.B); }
            for (int i = 0; i < _fila.Count; i++) { var (c, _) = Do(i); if (_fila[i].Color != c) _fila[i].Color = c; }
            foreach (var p in _pas) if (p != null) p.Angle = ms * 0.09 % 360;
        }

        // ---------------- desenho ----------------

        protected override void OnRender(DrawingContext d)
        {
            _fans.Clear(); _fila.Clear();
            Brush P(byte a) => Tokens.Pincel(Cores.Claro ? Color.FromArgb((byte)(a * 0.8), 0, 0, 0) : Color.FromArgb(a, 255, 255, 255));
            Pen traco = new(P(0x40), 1.2), fino = new(P(0x22), 1); Brush fundo = P(0x08), chapa = P(0x12), peca = P(0x1E);
            Brush texto = Tokens.Pincel(Cores.Da(Tokens.Texto)), fraco = Tokens.Pincel(Cores.Da(Tokens.TextoFraco)), azul = Tokens.Pincel(Bordas.Cor(Bordas.Escolhida));
            double ppp = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            void Caixa(double x, double y, double w, double h, Brush f, Pen p, double r = 5) => d.DrawRoundedRectangle(f, p, new Rect(x, y, w, h), r, r);
            void Escrever(string t, double x, double y, double tam, Brush cor, bool forte = false, bool centro = false)
            {
                var f = new FormattedText(t, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, forte ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), tam, cor, ppp);
                d.DrawText(f, new Point(centro ? x - f.Width / 2 : x, y - f.Height / 2));
            }

            // ---- o monitor, com o Utilo RGB aberto ----
            const double mx = 4, my = 14, mw = 356, mh = 216;
            Caixa(mx + mw / 2 - 20, my + mh, 40, 26, chapa, fino, 2); Caixa(mx + mw / 2 - 58, my + mh + 26, 116, 8, chapa, traco, 4);
            Caixa(mx, my, mw, mh, fundo, traco, 8);
            double sx = mx + 8, sy = my + 8, sw = mw - 16, sh = mh - 16;
            Caixa(sx, sy, sw, sh, chapa, fino, 5);
            d.DrawEllipse(peca, null, new Point(sx + 13, sy + 11), 4, 4); Escrever("Utilo RGB", sx + sw / 2, sy + 11, 9.5, fraco, centro: true);
            for (int i = 0; i < 4; i++) d.DrawEllipse(peca, null, new Point(sx + sw - 12 - i * 12, sy + 11), 2.5, 2.5);
            d.DrawLine(fino, new Point(sx, sy + 22), new Point(sx + sw, sy + 22));
            Caixa(sx + 8, sy + 30, 26, sh - 38, fundo, fino); for (int i = 0; i < 4; i++) Caixa(sx + 14, sy + 38 + i * 22, 14, 14, peca, null, 4);
            double cx = sx + 42, cw = sw - 50;
            Caixa(cx, sy + 30, cw, 92, fundo, fino);
            Escrever("D_LED1", cx + 12, sy + 48, 13, texto, true); Escrever("5 V ARGB", cx + 12, sy + 64, 10.5, fraco);
            Escrever("LEDs", cx + cw - 104, sy + 56, 11.5, fraco);
            Caixa(cx + cw - 70, sy + 40, 58, 32, chapa, new Pen(azul, 1.5), 6); Escrever(_leds.ToString(), cx + cw - 41, sy + 56, 17, texto, true, true);
            double passo = (cw - 24) / Math.Max(_leds, Reais);
            for (int i = 0; i < _leds; i++) { var b = new SolidColorBrush(Colors.Gray); d.DrawRoundedRectangle(b, null, new Rect(cx + 12 + i * passo, sy + 92, Math.Max(2, passo - 2), 14), 2, 2); _fila.Add(b); }
            Caixa(cx, sy + 130, cw, sh - 138, fundo, fino);
            Escrever("Efeito", cx + 12, sy + 146, 10.5, fraco); Escrever(Estilos[_estilo].Nome, cx + 12, sy + 164, 13, texto, true);
            var amostras = Estilos[_estilo].Cores; for (int i = 0; i < amostras.Length; i++) Caixa(cx + cw - 28 - i * 22, sy + 146, 16, 16, Tokens.Pincel(amostras[amostras.Length - 1 - i]), null, 4);

            // ---- o gabinete, de lado, com as três fans na frente ----
            const double gx = 408, gy = 4, gw = 248, gh = 252;
            Caixa(gx + 16, gy + gh, 34, 7, chapa, fino, 2); Caixa(gx + gw - 50, gy + gh, 34, 7, chapa, fino, 2);
            Caixa(gx, gy, gw, gh, fundo, traco, 8);
            Caixa(gx + 12, gy + 14, 128, 158, chapa, fino); Caixa(gx + 46, gy + 34, 44, 44, peca, fino); for (int i = 0; i < 2; i++) Caixa(gx + 102 + i * 12, gy + 28, 6, 60, peca, null, 2);
            Caixa(gx + 20, gy + 108, 132, 24, peca, traco); Caixa(gx + 12, gy + 184, 140, 54, chapa, fino);
            // o fio da saída da placa até as fans
            d.DrawGeometry(null, traco, Geometry.Parse(FormattableString.Invariant($"M{gx + 132},{gy + 152} H{gx + 158} V{gy + 45} H{gx + 166}")));
            for (int f = 0; f < Fans; f++)
            {
                var c = new Point(gx + 203, gy + 45 + f * 81); const double raio = 35;
                d.DrawEllipse(chapa, traco, c, raio, raio);
                d.PushTransform(_pas[f] = new RotateTransform(0, c.X, c.Y));
                for (int k = 0; k < 7; k++) { double a = k * Math.PI * 2 / 7; d.DrawLine(fino, new Point(c.X + 8 * Math.Cos(a), c.Y + 8 * Math.Sin(a)), new Point(c.X + 21 * Math.Cos(a + 0.6), c.Y + 21 * Math.Sin(a + 0.6))); }
                d.Pop(); d.DrawEllipse(peca, null, c, 7, 7);
                for (int i = 0; i < PorFan; i++)
                {
                    double a = -Math.PI / 2 + i * Math.PI * 2 / PorFan; var onde = new Point(c.X + 28 * Math.Cos(a), c.Y + 28 * Math.Sin(a));
                    var halo = new GradientStop(Colors.Transparent, 0); var miolo = new SolidColorBrush(Colors.Gray);
                    d.DrawEllipse(new RadialGradientBrush(new GradientStopCollection { halo, new GradientStop(Colors.Transparent, 1) }), null, onde, 15, 15);
                    d.DrawEllipse(miolo, null, onde, 5, 5); _fans.Add((miolo, halo));
                }
                if (f < Fans - 1) d.DrawLine(traco, new Point(c.X, c.Y + raio), new Point(c.X, c.Y + 81 - raio));
            }
            Escrever($"{Fans} fans de {PorFan}: {Reais} LEDs de verdade", gx + gw / 2, gy + gh + 20, 11.5, fraco, centro: true);
        }
    }
}
