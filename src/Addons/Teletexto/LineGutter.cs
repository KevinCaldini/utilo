using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.DesligarPC;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// A margem dos números, ao lado do texto e dentro da mesma rolagem (rolar não refaz nada aqui). Linha com velocidade própria ganha uma barra azul e o valor dela na
    /// primeira do grupo; com destaque, um risco na cor. Clicar ou arrastar pelos números escolhe as linhas, e a linha embaixo do mouse acende.
    /// A largura é a do maior número: 1 a 9, 10 a 99 e assim por diante. O lugar do valor da velocidade só existe quando alguma linha tem um.
    /// </summary>
    sealed class MargemDeLinhas : Canvas
    {
        const double Lado = 8, Algarismo = 6.3, LugarDoValor = 32;
        static readonly Typeface Letra = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        /// <summary>Preso à cor do texto do editor: trocou com o tema, a margem se redesenha.</summary>
        public static readonly DependencyProperty TintaProperty = DependencyProperty.Register("Tinta", typeof(Brush), typeof(MargemDeLinhas), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        double[] _topos = Array.Empty<double>();        // o de cada linha e, no fim, a base da última
        Marca[] _marcas = Array.Empty<Marca>(); double[] _vel = Array.Empty<double>();
        int _de = -1, _ate = -1, _ancora = -1, _sobre = -1;
        // duas luzes: a da linha que o mouse deixou apaga enquanto a da nova acende
        readonly Border[] _luzes = new Border[2]; int _luz;

        public event Action<int, int> Escolheu;

        public MargemDeLinhas()
        {
            Width = Larga(1, false); Cursor = Cursors.Hand;
            for (int i = 0; i < 2; i++) Children.Add(_luzes[i] = new Border { CornerRadius = new CornerRadius(5), Background = Peca.Cor(Peca.Nada), IsHitTestVisible = false });
            MouseLeave += (_, __) => Sobre(-1);
        }

        internal static double Larga(int linhas, bool comValor) => Math.Ceiling(Lado + Algarismo * linhas.ToString(CultureInfo.InvariantCulture).Length + (comValor ? 5 + LugarDoValor : Lado));
        double FimDoNumero => Lado + Algarismo * _marcas.Length.ToString(CultureInfo.InvariantCulture).Length;

        public int Linhas => _marcas.Length;
        public (double Topo, double Base) Onde(int linha) => (_topos[linha], _topos[linha + 1]);

        public void Por(double[] topos, Marca[] marcas) { _topos = topos; _marcas = marcas; _vel = Ritmo.PorLinha(marcas.Select(m => (m.Vel, m.Aberta)).ToArray()); Width = Larga(marcas.Length, _vel.Any(v => v != 1)); Sobre(IsMouseOver ? Em(Mouse.GetPosition(this).Y) : -1, true); InvalidateVisual(); }
        public void Realcar(int de, int ate) { if ((de, ate) == (_de, _ate)) return; (_de, _ate) = (de, ate); InvalidateVisual(); }

        void Sobre(int linha, bool mediu = false)
        {
            if (linha == _sobre && !mediu) return;
            if (linha != _sobre) { Hover.Fundo(_luzes[_luz], Peca.Cor(Peca.Nada)); _luz ^= 1; _sobre = linha; InvalidateVisual(); }
            if (linha < 0) return;
            var l = _luzes[_luz]; SetLeft(l, 1); SetTop(l, _topos[linha]); l.Width = Math.Max(0, Width - 3); l.Height = Math.Max(0, _topos[linha + 1] - _topos[linha]);
            Hover.Fundo(l, Peca.Cor("#1FFFFFFF"));
        }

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
            double fim = FimDoNumero, barra = fim + 5;
            // os números assentam na mesma linha de base do texto ao lado
            double corpo = TeletextoEditorView.CorpoDaLetra, pe = (TeletextoEditorView.AltoDaLinha - Letra.FontFamily.LineSpacing * corpo) / 2 + Letra.FontFamily.Baseline * corpo;
            for (int i = 0; i < _marcas.Length; i++)
            {
                double topo = _topos[i], alto = Math.Max(0, _topos[i + 1] - topo);
                var n = T((i + 1).ToString(CultureInfo.InvariantCulture), 11, i == _sobre ? azul : i >= _de && i <= _ate ? forte : fraco);
                d.DrawText(n, new Point(fim - n.Width, topo + pe - n.Baseline));
                if (_vel[i] != 1)
                {
                    bool comeca = i == 0 || _vel[i - 1] != _vel[i], acaba = i == _marcas.Length - 1 || _vel[i + 1] != _vel[i];
                    var r = new Rect(barra, topo + (comeca ? 3 : 0), 2, Math.Max(0, alto - (comeca ? 3 : 0) - (acaba ? 3 : 0)));
                    d.DrawRectangle(azul, null, r);
                    if (comeca) { var v = T(Ritmo.Vezes(_vel[i]), 9, azul); d.DrawText(v, new Point(barra + 5, topo + pe - v.Baseline)); }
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
            if (!IsMouseCaptured) { Sobre(Em(e.GetPosition(this).Y)); return; }
            double y = e.GetPosition(this).Y; int i = Em(Math.Max(0, y)); if (i < 0) i = _marcas.Length - 1;
            Realcar(Math.Min(_ancora, i), Math.Max(_ancora, i)); Sobre(i);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!IsMouseCaptured) return; e.Handled = true; ReleaseMouseCapture(); Escolheu?.Invoke(_de, _ate); }
    }
}
