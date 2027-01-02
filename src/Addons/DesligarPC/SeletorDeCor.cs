using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>
    /// A cor do perfil: as nove prontas, a décima bolinha (a cor da pessoa) e, embaixo dela, o seletor livre com R, G, B e o código.
    /// </summary>
    sealed class CoresDoPerfil : StackPanel
    {
        readonly List<(Color Cor, Border Anel, TextBlock Visto)> _prontas = new();
        readonly Border _propria; readonly Ellipse _dentro; readonly TextBlock _sinal;
        readonly SeletorDeCor _seletor = new() { Margin = new Thickness(0, 12, 0, 2) };
        readonly Action<Color> _mudou;
        Color _cor;

        static readonly Brush Arco = Fixar(new LinearGradientBrush(new GradientStopCollection(Enumerable.Range(0, 7).Select(i => new GradientStop(Paleta.DeHsb(i * 60 % 360, .75, .95), i / 6.0))), 45));
        static Brush Fixar(Brush b) { b.Freeze(); return ThemeKit.Fixa(b); }

        public CoresDoPerfil(Color cor, Action<Color> mudou)
        {
            _mudou = mudou;
            var fila = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-6, 0, -6, 0) };
            foreach (var (nome, texto) in Paleta.Prontas)
            {
                var c = Paleta.De(texto);
                var visto = PecasDoPainel.Glifo("\uE73E", 11, Peca.Fixa(Paleta.Letra(c)));
                var anel = Bolinha(new Ellipse { Fill = Peca.Fixa(c) }, visto, nome, () => { _seletor.Visibility = Visibility.Collapsed; Por(c); });
                _prontas.Add((c, anel, visto)); fila.Children.Add(anel);
            }
            _dentro = new Ellipse(); _sinal = PecasDoPainel.Glifo(Simbolo.Mais, 11);
            _propria = Bolinha(_dentro, _sinal, "Personalizar a cor (RGB)", () =>
            {
                bool abrir = _seletor.Visibility != Visibility.Visible;
                _seletor.Visibility = abrir ? Visibility.Visible : Visibility.Collapsed;
                if (abrir) _seletor.Por(_cor);
            });
            fila.Children.Add(_propria);
            Children.Add(fila); Children.Add(_seletor);
            _seletor.Mudou += Por;
            _cor = cor; Marcar();
            _seletor.Visibility = Visibility.Collapsed;
        }

        // o anel do escolhido fica por fora da cor, com 2 px de respiro; com o mouse em cima aparece fraco
        Border Bolinha(Ellipse e, TextBlock sinal, string dica, Action clique)
        {
            var b = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), BorderThickness = new Thickness(2), Padding = new Thickness(2), Child = new Grid { Children = { e, sinal }, Tag = "cor-fixa" }, ToolTip = dica };
            return Peca.Clicavel(b, () => Peca.Nada, "#40FFFFFF", clique);
        }

        void Por(Color c) { if (c == _cor) { Marcar(); return; } _cor = c; Marcar(); _mudou(c); }

        void Marcar()
        {
            bool pronta = false;
            foreach (var (c, anel, visto) in _prontas)
            {
                bool esta = c == _cor; pronta |= esta;
                visto.Visibility = esta ? Visibility.Visible : Visibility.Hidden;
                Anel(anel, esta);
            }
            _dentro.Fill = pronta ? Arco : Peca.Fixa(_cor);
            _sinal.Text = pronta ? Simbolo.Mais : Simbolo.Lapis; _sinal.Foreground = Peca.Fixa(pronta ? Colors.White : Paleta.Letra(_cor));
            Anel(_propria, !pronta);
        }

        static void Anel(Border b, bool sim) { if (sim) b.Borda = Bordas.Escolhida; else b.BorderBrush = Brushes.Transparent; }
    }

    /// <summary>
    /// O seletor livre: o quadro de saturação (para o lado) e brilho (para cima), a faixa do matiz e os números R, G, B e o código, todos presos à mesma cor.
    /// </summary>
    sealed class SeletorDeCor : Grid
    {
        readonly Quadro _quadro; readonly Matiz _matiz;
        readonly CampoNumero[] _rgb = new CampoNumero[3];
        readonly TextBox _codigo;
        // guardados à parte da cor: num cinza ou no preto o matiz não está nela, e o quadro pularia para o vermelho
        double _m, _s, _b;
        bool _escrevendo;
        Color _cor;

        public event Action<Color> Mudou;

        public SeletorDeCor()
        {
            foreach (var l in new[] { "*", "10", "16", "12", "116" }) ColumnDefinitions.Add(new ColumnDefinition { Width = (GridLength)new GridLengthConverter().ConvertFromInvariantString(l) });
            _quadro = new Quadro((s, b) => { _s = s; _b = b; Mexeu(Paleta.DeHsb(_m, _s, _b), null); });
            _matiz = new Matiz(m => { _m = m; Mexeu(Paleta.DeHsb(_m, _s, _b), null); });
            Children.Add(_quadro); Children.Add(Peca.Na(_matiz, 2));
            var lado = new StackPanel();
            for (int i = 0; i < 3; i++)
            {
                var n = _rgb[i] = new CampoNumero(0, 255, 0, new[] { "Vermelho", "Verde", "Azul" }[i]);
                n.Mudou += () => { if (_escrevendo || _rgb.Any(x => x.Invalido)) return; Digitou(Color.FromRgb((byte)_rgb[0].Valor, (byte)_rgb[1].Valor, (byte)_rgb[2].Valor), n); };
                lado.Children.Add(Linha("RGB"[i].ToString(), n));
            }
            _codigo = new TextBox { Height = 36, MaxLength = 7, FontSize = 13, Padding = new Thickness(8, 6, 6, 6) };
            _codigo.SetResourceReference(StyleProperty, "FieldBox");
            System.Windows.Automation.AutomationProperties.SetName(_codigo, "Código da cor");
            _codigo.TextChanged += (_, __) => { if (!_escrevendo && Paleta.Ler(_codigo.Text) is { } c) Digitou(c, _codigo); };
            _codigo.LostKeyboardFocus += (_, __) => Escrever(null);
            lado.Children.Add(Linha("Hex", _codigo));
            Children.Add(Peca.Na(lado, 4));
        }

        static Grid Linha(string nome, UIElement campo)
        {
            var g = Peca.Colunas("30", "*"); g.Margin = new Thickness(0, nome == "R" ? 0 : 6, 0, 0);
            g.Children.Add(Peca.Texto(nome, 12, "#A8A8A8")); g.Children.Add(Peca.Na(campo, 1));
            return g;
        }

        /// <summary>Mostra esta cor sem avisar ninguém.</summary>
        public void Por(Color c) { Separar(c); Desenhar(null); }

        void Separar(Color c)
        {
            var (m, s, b) = Paleta.ParaHsb(c);
            if (s > 0 && b > 0) _m = m;
            if (b > 0) _s = s;
            _b = b; _cor = c;
        }

        // veio de uma caixa: as outras se acertam, e a que está sendo digitada fica como a pessoa escreveu
        void Digitou(Color c, UIElement dela) { if (c == _cor) return; Separar(c); Desenhar(dela); Mudou?.Invoke(c); }

        void Mexeu(Color c, UIElement dela) { bool outra = c != _cor; _cor = c; Desenhar(dela); if (outra) Mudou?.Invoke(c); }

        void Desenhar(UIElement menos) { _quadro.Por(_m, _s, _b, _cor); _matiz.Por(_m); Escrever(menos); }

        void Escrever(UIElement menos)
        {
            _escrevendo = true;
            var v = new[] { _cor.R, _cor.G, _cor.B };
            for (int i = 0; i < 3; i++) if (_rgb[i] != menos) _rgb[i].Valor = v[i];
            if (_codigo != menos) _codigo.Text = Paleta.Texto(_cor);
            _escrevendo = false;
        }

        // ---------------- o que se arrasta ----------------

        abstract class Arrasto : FrameworkElement
        {
            protected static readonly Pen Fora = Risco(Color.FromArgb(0x73, 0, 0, 0), 4), Dentro = Risco(Colors.White, 2);
            static Pen Risco(Color c, double e) { var p = new Pen(Tokens.Pincel(c), e); p.Freeze(); return p; }
            protected static Brush Pronto(Brush b) { b.Freeze(); return b; }

            protected abstract void Em(double x, double y);      // de 0 a 1 em cada sentido, de cima para baixo
            void Ir(MouseEventArgs e)
            {
                if (ActualWidth < 1 || ActualHeight < 1) return;
                var p = e.GetPosition(this);
                Em(Math.Clamp(p.X / ActualWidth, 0, 1), Math.Clamp(p.Y / ActualHeight, 0, 1));
            }
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; CaptureMouse(); Ir(e); }
            protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Ir(e); }
            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (IsMouseCaptured) { e.Handled = true; ReleaseMouseCapture(); } }
        }

        sealed class Quadro : Arrasto
        {
            static readonly Brush Branco = Pronto(new LinearGradientBrush(Colors.White, Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 0)), Preto = Pronto(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90));
            readonly Action<double, double> _mudou;
            double _s, _b; Color _cor; Brush _fundo = Brushes.Red;

            public Quadro(Action<double, double> mudou) { _mudou = mudou; Cursor = Cursors.Cross; }
            protected override void Em(double x, double y) => _mudou(x, 1 - y);
            public void Por(double m, double s, double b, Color cor) { _fundo = Tokens.Pincel(Paleta.DeHsb(m, 1, 1)); (_s, _b, _cor) = (s, b, cor); InvalidateVisual(); }

            protected override void OnRender(DrawingContext d)
            {
                var r = new Rect(0, 0, ActualWidth, ActualHeight);
                foreach (var f in new[] { _fundo, Branco, Preto }) d.DrawRoundedRectangle(f, null, r, 8, 8);
                // o puxador fica inteiro dentro do quadro, também nos cantos
                const double k = 9;
                var p = new Point(Math.Clamp(_s * r.Width, k, Math.Max(k, r.Width - k)), Math.Clamp((1 - _b) * r.Height, k, Math.Max(k, r.Height - k)));
                d.DrawEllipse(null, Fora, p, 6, 6); d.DrawEllipse(Tokens.Pincel(_cor), Dentro, p, 6, 6);
            }
        }

        sealed class Matiz : Arrasto
        {
            static readonly Brush Todas = Pronto(new LinearGradientBrush(new GradientStopCollection(Enumerable.Range(0, 7).Select(i => new GradientStop(Paleta.DeHsb(i * 60 % 360, 1, 1), i / 6.0))), 90));
            readonly Action<double> _mudou;
            double _m;

            public Matiz(Action<double> mudou) { _mudou = mudou; Cursor = Cursors.SizeNS; }
            protected override void Em(double x, double y) => _mudou(Math.Min(359.9, y * 360));
            public void Por(double m) { _m = m; InvalidateVisual(); }

            protected override void OnRender(DrawingContext d)
            {
                d.DrawRoundedRectangle(Todas, null, new Rect(0, 0, ActualWidth, ActualHeight), 8, 8);
                const double alto = 8;
                var r = new Rect(1, Math.Clamp(_m / 360 * ActualHeight - alto / 2, 1, Math.Max(1, ActualHeight - alto - 1)), Math.Max(0, ActualWidth - 2), alto);
                d.DrawRoundedRectangle(null, Fora, r, 3, 3); d.DrawRoundedRectangle(Tokens.Pincel(Paleta.DeHsb(_m, 1, 1)), Dentro, r, 3, 3);
            }
        }
    }
}
