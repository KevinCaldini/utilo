using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>As 16 cores prontas, em duas linhas de oito. A escolhida tem um anel azul e um visto na cor da letra.</summary>
    sealed class CoresProntas : Grid
    {
        const double Lado = 24, Vao = 5, EntreLinhas = 3;
        readonly List<(Color Cor, Border Anel, TextBlock Visto)> _todas = new();

        public CoresProntas(Action<Color> escolher)
        {
            int metade = CorDoBotao.Prontas.Length / 2;
            for (int i = 0; i < metade; i++) ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Lado + (i < metade - 1 ? Vao : 0)) });
            for (int i = 0; i < 2; i++) RowDefinitions.Add(new RowDefinition { Height = new GridLength(Lado + (i == 0 ? EntreLinhas : 0)) });
            HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Center;
            Margin = new Thickness(-2.5, 0, 0, 0);      // o anel transparente não conta: a primeira cor fica alinhada com os campos
            for (int i = 0; i < CorDoBotao.Prontas.Length; i++)
            {
                var (nome, cor) = CorDoBotao.Prontas[i];
                var visto = Kit.Glifo("\uE73E", 10); visto.Foreground = Tokens.Pincel(CorDoBotao.Letra(cor)); visto.Visibility = Visibility.Hidden;
                // o anel fica por fora do quadrado, com 1 px de respiro; no hover ele aparece fraco
                var anel = new Border
                {
                    Width = Lado, Height = Lado, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.5), Padding = new Thickness(1), ToolTip = nome, Cursor = Cursors.Hand, Background = Brushes.Transparent,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Child = new Border { CornerRadius = new CornerRadius(4), Background = Tokens.Pincel(cor), Child = visto },
                };
                anel.MouseEnter += (_, __) => Hover.Fundo(anel, Tokens.Pincel(Cores.Da(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF))));
                anel.MouseLeave += (_, __) => Hover.Fundo(anel, Brushes.Transparent);
                anel.MouseLeftButtonUp += (_, e) => { e.Handled = true; escolher(cor); };
                Children.Add(Kit.Em(anel, i % metade, i / metade));
                _todas.Add((cor, anel, visto));
            }
        }

        /// <summary>Marca a cor do botão; falso: não é uma das prontas (ou não há cor).</summary>
        public bool Marcar(Color? cor)
        {
            foreach (var (c, anel, visto) in _todas)
            {
                bool esta = c == cor;
                visto.Visibility = esta ? Visibility.Visible : Visibility.Hidden;
                if (esta) Cores.Pintar(anel, Border.BorderBrushProperty, Tokens.Acento); else anel.BorderBrush = Brushes.Transparent;
            }
            return _todas.Any(x => x.Cor == cor);
        }
    }

    /// <summary>
    /// Seletor de cor livre: o quadrado de saturação (para o lado) e brilho (para cima), a faixa do matiz e os números R, G, B e Hex, todos
    /// presos à mesma cor.
    /// </summary>
    sealed class SeletorDeCor : Grid
    {
        const double Campo = 26;
        readonly QuadroDeCor _quadro; readonly FaixaDeMatiz _matiz;
        readonly TextBox[] _rgb = new TextBox[3];
        readonly TextBox _hex;
        // guardados à parte da cor: num cinza ou no preto o matiz não está nela, e o quadrado pularia para o vermelho
        double _m, _s, _b;
        bool _escrevendo;

        public Color Cor { get; private set; }
        public event Action<Color> Mudou;

        /// <param name="previa">Fica em cima dos números.</param>
        public SeletorDeCor(FrameworkElement previa)
        {
            foreach (var l in new[] { "*", "12", "16", "14", "112" }) ColumnDefinitions.Add(new ColumnDefinition { Width = (GridLength)new GridLengthConverter().ConvertFromInvariantString(l) });
            _quadro = new QuadroDeCor((s, b) => { _s = s; _b = b; Mexeu(CorDoBotao.DeHsb(_m, _s, _b)); });
            _matiz = new FaixaDeMatiz(m => { _m = m; Mexeu(CorDoBotao.DeHsb(_m, _s, _b)); });
            Children.Add(_quadro); Children.Add(Kit.Em(_matiz, 2));

            var lado = new Grid();
            lado.RowDefinitions.Add(new RowDefinition());
            previa.Margin = new Thickness(0, 0, 0, 8);
            lado.Children.Add(previa);
            for (int i = 0; i < 3; i++)
            {
                int qual = i;
                var t = _rgb[i] = Numero();
                t.TextChanged += (_, __) => DigitouRgb(t);
                t.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key is not (Key.Up or Key.Down)) return;
                    e.Handled = true;
                    Passo(qual, e.Key == Key.Up ? 1 : -1);
                };
                Linha(lado, "RGB"[i].ToString(), t, i + 1);
            }
            _hex = Kit.Estilo(new TextBox { Height = Campo, MaxLength = 7, FontSize = 12, Padding = new Thickness(7, 2, 4, 3) }, "FieldBox");
            _hex.TextChanged += (_, __) => { if (!_escrevendo && CorDoBotao.Ler(_hex.Text) is { } c) Digitou(c, _hex); };
            _hex.LostKeyboardFocus += (_, __) => Escrever(null);
            Linha(lado, "Hex", _hex, 4);
            Children.Add(Kit.Em(lado, 4));
        }

        static void Linha(Grid g, string nome, TextBox caixa, int linha)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = Kit.Colunas("30", "*"); l.Margin = new Thickness(0, linha == 1 ? 0 : 4, 0, 0);
            l.Children.Add(Cores.Pintar(new TextBlock { Text = nome, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }, TextBlock.ForegroundProperty, Tokens.TextoFraco));
            l.Children.Add(Kit.Em(caixa, 1));
            g.Children.Add(Kit.Em(l, 0, linha));
        }

        TextBox Numero()
        {
            var t = Kit.Estilo(new TextBox { Height = Campo, MaxLength = 3, FontSize = 12, Padding = new Thickness(7, 2, 4, 3) }, "FieldBox");
            t.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
            DataObject.AddPastingHandler(t, (_, e) => { if ((e.DataObject.GetData(typeof(string)) as string)?.Trim().All(char.IsAsciiDigit) != true) e.CancelCommand(); });
            t.GotKeyboardFocus += (_, __) => t.Dispatcher.BeginInvoke(t.SelectAll);
            t.LostKeyboardFocus += (_, __) => Escrever(null);      // vazio ou acima de 255: volta para o que vale
            return t;
        }

        /// <summary>Mostra esta cor sem avisar ninguém.</summary>
        public void Por(Color c)
        {
            Cor = c;
            var (m, s, b) = CorDoBotao.ParaHsb(c);
            if (s > 0 && b > 0) _m = m;
            if (b > 0) _s = s;
            _b = b;
            Desenhar(null);
        }

        void DigitouRgb(TextBox t)
        {
            if (_escrevendo || _rgb.Any(x => x == null)) return;
            var v = _rgb.Select(x => int.TryParse(x.Text, out int n) ? Math.Min(n, 255) : -1).ToArray();
            if (v.All(x => x >= 0)) Digitou(Color.FromRgb((byte)v[0], (byte)v[1], (byte)v[2]), t);
        }

        void Passo(int qual, int d)
        {
            var v = new[] { (int)Cor.R, Cor.G, Cor.B };
            v[qual] = Math.Clamp(v[qual] + d, 0, 255);
            Digitou(Color.FromRgb((byte)v[0], (byte)v[1], (byte)v[2]), null);
        }

        /// <summary>A cor veio de uma caixa: as outras se acertam, e a que está sendo digitada fica como a pessoa escreveu.</summary>
        void Digitou(Color c, TextBox dela)
        {
            if (c == Cor) return;
            var (m, s, b) = CorDoBotao.ParaHsb(c);
            if (s > 0 && b > 0) _m = m;
            if (b > 0) _s = s;
            _b = b;
            Cor = c;
            Desenhar(dela);
            Mudou?.Invoke(c);
        }

        void Mexeu(Color c)
        {
            bool outra = c != Cor;
            Cor = c;
            Desenhar(null);
            if (outra) Mudou?.Invoke(c);
        }

        void Desenhar(TextBox menos) { _quadro.Por(_m, _s, _b, Cor); _matiz.Por(_m); Escrever(menos); }

        void Escrever(TextBox menos)
        {
            _escrevendo = true;
            try
            {
                var v = new[] { Cor.R, Cor.G, Cor.B };
                for (int i = 0; i < 3; i++) if (_rgb[i] != menos) _rgb[i].Text = v[i].ToString();
                if (_hex != menos) _hex.Text = CorDoBotao.Texto(Cor);
            }
            finally { _escrevendo = false; }
        }

        // ---------------- o que se arrasta ----------------

        /// <summary>Uma área que responde ao arrasto, também quando o mouse sai dela.</summary>
        abstract class Arrasto : FrameworkElement
        {
            protected const double Raio = 8;
            protected static readonly Pen Contorno = Risco(Color.FromArgb(0x60, 0, 0, 0), 1), Fora = Risco(Color.FromArgb(0x73, 0, 0, 0), 4), Dentro = Risco(Colors.White, 2);
            static Pen Risco(Color c, double e) { var p = new Pen(Tokens.Pincel(c), e); p.Freeze(); return p; }

            protected Arrasto() { ClipToBounds = false; UseLayoutRounding = true; SnapsToDevicePixels = true; }
            protected abstract void Em(double x, double y);      // de 0 a 1 em cada sentido, de cima para baixo

            void Ir(MouseEventArgs e)
            {
                if (ActualWidth < 1 || ActualHeight < 1) return;
                var p = e.GetPosition(this);
                Em(Math.Clamp(p.X / ActualWidth, 0, 1), Math.Clamp(p.Y / ActualHeight, 0, 1));
            }
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; Focus(); Keyboard.ClearFocus(); CaptureMouse(); Ir(e); }
            protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Ir(e); }
            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (IsMouseCaptured) { e.Handled = true; ReleaseMouseCapture(); } }

            protected static GradientBrush Congelar(GradientBrush b) { b.Freeze(); return b; }
        }

        sealed class QuadroDeCor : Arrasto
        {
            static readonly Brush Branco = Congelar(new LinearGradientBrush(Colors.White, Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 0)), Preto = Congelar(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90));
            readonly Action<double, double> _mudou;
            double _m = -1, _s, _b;
            Color _cor;
            Brush _fundo = Brushes.Red;

            public QuadroDeCor(Action<double, double> mudou) { _mudou = mudou; Cursor = Cursors.Cross; }
            protected override void Em(double x, double y) => _mudou(x, 1 - y);

            public void Por(double m, double s, double b, Color cor)
            {
                if (m != _m) _fundo = Tokens.Pincel(CorDoBotao.DeHsb(m, 1, 1));
                (_m, _s, _b, _cor) = (m, s, b, cor);
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext d)
            {
                var r = new Rect(0, 0, ActualWidth, ActualHeight);
                foreach (var f in new[] { _fundo, Branco, Preto }) d.DrawRoundedRectangle(f, null, r, Raio, Raio);
                // o puxador fica inteiro dentro do quadro, também nos cantos
                const double k = 7;
                var p = new Point(Math.Clamp(_s * r.Width, k, Math.Max(k, r.Width - k)), Math.Clamp((1 - _b) * r.Height, k, Math.Max(k, r.Height - k)));
                d.DrawEllipse(null, Fora, p, 5.5, 5.5);
                d.DrawEllipse(Tokens.Pincel(_cor), Dentro, p, 5.5, 5.5);
            }
        }

        sealed class FaixaDeMatiz : Arrasto
        {
            static readonly Brush Todas = Congelar(new LinearGradientBrush(new GradientStopCollection(Enumerable.Range(0, 7).Select(i => new GradientStop(CorDoBotao.DeHsb(i * 60 % 360, 1, 1), i / 6.0))), 90));
            readonly Action<double> _mudou;
            double _m;

            public FaixaDeMatiz(Action<double> mudou) { _mudou = mudou; Cursor = Cursors.SizeNS; }
            protected override void Em(double x, double y) => _mudou(Math.Min(359.9, y * 360));
            public void Por(double m) { _m = m; InvalidateVisual(); }

            protected override void OnRender(DrawingContext d)
            {
                d.DrawRoundedRectangle(Todas, null, new Rect(0, 0, ActualWidth, ActualHeight), Raio, Raio);
                const double alto = 8;
                var r = new Rect(1, Math.Clamp(_m / 360 * ActualHeight - alto / 2, 1, Math.Max(1, ActualHeight - alto - 1)), Math.Max(0, ActualWidth - 2), alto);
                d.DrawRoundedRectangle(null, Fora, r, 3, 3);
                d.DrawRoundedRectangle(Tokens.Pincel(CorDoBotao.DeHsb(_m, 1, 1)), Dentro, r, 3, 3);
            }
        }
    }
}
