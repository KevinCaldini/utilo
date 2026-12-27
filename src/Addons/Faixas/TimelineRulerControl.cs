using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// A régua do tempo. Clicar ou arrastar em qualquer ponto dela leva o ponteiro; é o único lugar, além da barra de andamento, em que
    /// o mouse muda o ponto da música. O ponteiro branco é um elemento à parte, movido sem redesenhar a régua.
    /// </summary>
    sealed class TimelineRulerControl : Grid
    {
        public const double LarguraDoPonteiro = 13;
        static readonly double[] Saltos = { 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 1200 };
        static readonly Typeface Letra = new("Segoe UI Variable Text, Segoe UI");
        readonly Vista _v;
        readonly HoverBorder _ponteiro;
        readonly TranslateTransform _lugar = new();
        bool _arrasta;

        /// <summary>A pessoa levou o ponteiro a este quadro.</summary>
        public event Action<long> Ir;
        /// <summary>Começou (sim) ou terminou (não) de arrastar.</summary>
        public event Action<bool> Arrastando;
        public long A = -1, B = -1;

        public TimelineRulerControl(Vista v)
        {
            _v = v; Background = Brushes.Transparent; ClipToBounds = false; Cursor = Cursors.Hand;
            _ponteiro = new HoverBorder { Width = LarguraDoPonteiro, Height = 19, CornerRadius = new CornerRadius(3, 3, 6.5, 6.5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, RenderTransform = _lugar, Cursor = Cursors.SizeWE };
            FaixasTooltips.Ponteiro(_ponteiro);
            Children.Add(_ponteiro);
            _v.Mudou += InvalidateVisual;
            Acender();
        }

        public void Repintar() { Acender(); InvalidateVisual(); }
        void Acender() => _ponteiro.Background = Tokens.Pincel(_arrasta || _ponteiro.IsMouseOver ? Cores.Da(Tokens.Acento) : Paleta.Ponteiro);

        /// <summary>Põe o ponteiro em cima do ponto da música.</summary>
        public void Apontar(double x)
        {
            _lugar.X = x - LarguraDoPonteiro / 2;
            _ponteiro.Visibility = x < -LarguraDoPonteiro / 2 || x > ActualWidth + LarguraDoPonteiro / 2 ? Visibility.Hidden : Visibility.Visible;
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Acender(); if (_arrasta) Levar(e.GetPosition(this).X); }
        protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); Acender(); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            e.Handled = true;
            if (!(_arrasta = CaptureMouse())) return;
            Arrastando?.Invoke(true);
            Acender();
            Levar(e.GetPosition(this).X);
        }

        /// <summary>Arrastando para fora da borda, a tela acompanha. Chamado a cada quadro.</summary>
        public void Quadro()
        {
            if (!_arrasta) return;
            double x = Mouse.GetPosition(this).X;
            double fora = x < 0 ? x : x > ActualWidth ? x - ActualWidth : 0;
            if (fora == 0 || !_v.Rola) return;
            _v.Rolar(_v.Inicio + Math.Clamp(fora, -60, 60) * 0.35 / _v.Px);
            Levar(x);
        }

        void Levar(double x) => Ir?.Invoke((long)Math.Round(_v.Quadro(Math.Clamp(x, 0, ActualWidth)) / Som.QuadrosPorMs) * Som.QuadrosPorMs);

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); if (_arrasta) { e.Handled = true; ReleaseMouseCapture(); } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (!_arrasta) return; _arrasta = false; Acender(); Arrastando?.Invoke(false); }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth, h = ActualHeight, porSeg = _v.Px * Som.Taxa;
            if (w < 2 || h < 2 || porSeg <= 0) return;
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
            double salto = Saltos[^1];
            foreach (var s in Saltos) if (s * porSeg >= 78) { salto = s; break; }
            int partes = salto is 15 or 30 or 0.15 ? 3 : salto is 2 or 0.2 or 0.02 or 60 or 120 or 600 or 1200 ? 4 : 5;
            var fraco = Tokens.Pincel(Cores.Da(Tokens.TextoFraco));
            var forte = new Pen(Tokens.Pincel(Cores.Da(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF))), 1); forte.Freeze();
            var leve = new Pen(Tokens.Pincel(Cores.Da(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF))), 1); leve.Freeze();
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            if (A >= 0)
            {
                var azul = Cores.Da(Tokens.Acento);
                double xa = _v.X(A), xb = _v.X(B > A ? B : A);
                if (B > A) dc.DrawRectangle(Tokens.Pincel(Paleta.Fraca(azul, 0x2E)), null, new Rect(xa, 0, Math.Max(1, xb - xa), h));
                Letreiro(dc, "A", xa, azul, dpi, false);
                if (B > A) Letreiro(dc, "B", xb, azul, dpi, true);
            }

            double passo = salto / partes;
            for (long i = (long)Math.Floor(_v.Inicio / Som.Taxa / passo); ; i++)
            {
                double x = _v.X(i * passo * Som.Taxa);
                if (x > w) break;
                bool grande = i % partes == 0;
                double px = Math.Round(x * dpi) / dpi + 0.5 / dpi;
                dc.DrawLine(grande ? forte : leve, new Point(px, h - (grande ? 9 : 5)), new Point(px, h));
                if (!grande) continue;
                var t = Texto(Rotulo(i * passo, salto), 11, fraco, dpi);
                // o do zero encosta na borda, em vez de sair pela metade
                double tx = Math.Max(2, x - t.Width / 2);
                if (x >= -1 && tx + t.Width <= w) dc.DrawText(t, new Point(tx, h - 13 - t.Height));
            }
            dc.Pop();
        }

        static void Letreiro(DrawingContext dc, string letra, double x, Color azul, double dpi, bool antes)
        {
            var t = Texto(letra, 10, Tokens.Pincel(Cores.Claro ? Colors.White : Colors.Black), dpi);
            t.SetFontWeight(FontWeights.SemiBold);
            var r = new Rect(antes ? x - 14 : x, 0, 14, 13);
            dc.DrawRectangle(Tokens.Pincel(azul), null, r);
            dc.DrawText(t, new Point(r.X + (r.Width - t.Width) / 2, r.Y + (r.Height - t.Height) / 2));
        }

        static FormattedText Texto(string s, double tam, Brush cor, double dpi)
        {
            var t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Letra, tam, cor, dpi);
            return t;
        }

        static string Rotulo(double seg, double salto)
        {
            long ms = (long)Math.Round(seg * 1000), s = ms / 1000, m = s / 60;
            string t = m >= 60 ? $"{m / 60}:{m % 60:00}:{s % 60:00}" : $"{m}:{s % 60:00}";
            return salto >= 1 ? t : salto >= 0.1 ? $"{t},{ms % 1000 / 100}" : $"{t},{ms % 1000 / 10:00}";
        }
    }
}
