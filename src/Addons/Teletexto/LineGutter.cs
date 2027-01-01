using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.DesligarPC;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// A margem dos números, ao lado do texto e dentro da mesma rolagem (rolar não refaz nada aqui). Linha com velocidade própria ganha uma barra azul e o valor dela na
    /// primeira do grupo; com destaque, um risco na cor. Clicar ou arrastar pelos números escolhe as linhas.
    /// </summary>
    sealed class MargemDeLinhas : FrameworkElement
    {
        public const double Largura = 60;
        const double FimDoNumero = 27, Barra = 32, Valor = 38;
        static readonly Typeface Letra = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        /// <summary>Preso à cor do texto do editor: trocou com o tema, a margem se redesenha.</summary>
        public static readonly DependencyProperty TintaProperty = DependencyProperty.Register("Tinta", typeof(Brush), typeof(MargemDeLinhas), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        double[] _topos = Array.Empty<double>();        // o de cada linha e, no fim, a base da última
        Marca[] _marcas = Array.Empty<Marca>(); double[] _vel = Array.Empty<double>();
        int _de = -1, _ate = -1, _ancora = -1;

        public event Action<int, int> Escolheu;

        public MargemDeLinhas() { Width = Largura; Cursor = Cursors.Arrow; }

        public int Linhas => _marcas.Length;
        public (double Topo, double Base) Onde(int linha) => (_topos[linha], _topos[linha + 1]);

        public void Por(double[] topos, Marca[] marcas) { _topos = topos; _marcas = marcas; _vel = Ritmo.PorLinha(marcas.Select(m => (m.Vel, m.Aberta)).ToArray()); InvalidateVisual(); }
        public void Realcar(int de, int ate) { if ((de, ate) == (_de, _ate)) return; (_de, _ate) = (de, ate); InvalidateVisual(); }

        /// <summary>A linha nesta altura, ou -1 embaixo da última.</summary>
        public int Em(double y)
        {
            if (_marcas.Length == 0 || y >= _topos[^1]) return -1;
            int i = Array.BinarySearch(_topos, y);
            return Math.Clamp(i < 0 ? ~i - 1 : i, 0, _marcas.Length - 1);
        }

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            Brush C(string hex) => Tokens.Pincel((Color)ColorConverter.ConvertFromString(ThemeKit.Map(hex)));
            Brush fraco = C("#7E7E7E"), forte = C("#F2F2F2"), azul = C("#4CC2FF");
            FormattedText T(string t, double tam, Brush cor) => new(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Letra, tam, cor, dpi);
            for (int i = 0; i < _marcas.Length; i++)
            {
                double topo = _topos[i], alto = Math.Max(0, _topos[i + 1] - topo);
                var n = T((i + 1).ToString(CultureInfo.InvariantCulture), 11, i >= _de && i <= _ate ? forte : fraco);
                d.DrawText(n, new Point(FimDoNumero - n.Width, topo + 4));
                if (_vel[i] != 1)
                {
                    bool comeca = i == 0 || _vel[i - 1] != _vel[i], acaba = i == _marcas.Length - 1 || _vel[i + 1] != _vel[i];
                    var r = new Rect(Barra, topo + (comeca ? 3 : 0), 2, Math.Max(0, alto - (comeca ? 3 : 0) - (acaba ? 3 : 0)));
                    d.DrawRectangle(azul, null, r);
                    if (comeca) d.DrawText(T(Ritmo.Vezes(_vel[i]), 9, azul), new Point(Valor, topo + 5.5));
                }
                if (_marcas[i].Cor is { } cor) d.DrawRoundedRectangle(Tokens.Pincel(Paleta.De(cor)), null, new Rect(1, topo + 3, 3, Math.Max(0, alto - 6)), 1.5, 1.5);
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            int i = Em(e.GetPosition(this).Y); if (i < 0) return;
            e.Handled = true;
            _ancora = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && _de >= 0 ? _de : i;
            Realcar(Math.Min(_ancora, i), Math.Max(_ancora, i)); CaptureMouse();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!IsMouseCaptured) return;
            double y = e.GetPosition(this).Y; int i = Em(Math.Max(0, y)); if (i < 0) i = _marcas.Length - 1;
            Realcar(Math.Min(_ancora, i), Math.Max(_ancora, i));
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!IsMouseCaptured) return; e.Handled = true; ReleaseMouseCapture(); Escolheu?.Invoke(_de, _ate); }
    }
}
