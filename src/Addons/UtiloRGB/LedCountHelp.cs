using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// A explicação embaixo da caixa do número de LEDs. Abre com o mouse em cima ou com o foco na caixa e, ao contrário de uma dica comum, espera o
    /// mouse chegar até ela, porque tem um botão. Uma só na tela, sem sombra.
    /// </summary>
    static class LedCountHelp
    {
        const double Largo = 300;
        static Popup _p;
        static TextBox _dona;
        static Action _exemplo;
        static DispatcherTimer _espera;

        public static void Ligar(TextBox t, Action verExemplo)
        {
            t.MouseEnter += (_, __) => Marcar(t, verExemplo, 250);
            t.MouseLeave += (_, __) => Marcar(t, verExemplo, 300);
            t.GotKeyboardFocus += (_, __) => Marcar(t, verExemplo, 1);
            t.LostKeyboardFocus += (_, __) => Marcar(t, verExemplo, 100);
            t.Unloaded += (_, __) => { if (_dona == t) Fechar(); };
        }

        /// <summary>Daqui a pouco confere se é para estar aberta: o mouse pode só estar passando, ou indo da caixa para a explicação.</summary>
        static void Marcar(TextBox t, Action verExemplo, int ms)
        {
            _espera?.Stop();
            var e = _espera = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            e.Tick += (_, __) =>
            {
                e.Stop(); if (_espera == e) _espera = null;
                bool quer = t.IsVisible && (t.IsMouseOver || t.IsKeyboardFocused || _dona == t && _p?.IsMouseOver == true);
                if (quer) Abrir(t, verExemplo); else if (_dona == t) Fechar();
            };
            e.Start();
        }

        static void Abrir(TextBox t, Action verExemplo)
        {
            if (_dona == t && _p != null) return;
            Fechar();
            _dona = t; _exemplo = verExemplo;
            var texto = new TextBlock
            {
                Text = "Pode digitar um número aqui sem medo: isso não queima nem danifica a sua placa-mãe ou as suas fans. Ele só diz ao Utilo quantos LEDs existem na fila desta saída, para as animações ficarem fluidas e no tempo certo.",
                FontSize = 12, LineHeight = 17, TextWrapping = TextWrapping.Wrap,
            };
            Cores.Pintar(texto, TextBlock.ForegroundProperty, Tokens.Texto);
            var ver = Kit.Botao("BotaoLargo", Peca.ComIcone("\uE768", "Ver exemplo"), null, () => { var faz = _exemplo; Fechar(); faz?.Invoke(); });
            ver.Height = 28; ver.HorizontalAlignment = HorizontalAlignment.Left; ver.Margin = new Thickness(0, 10, 0, 0);
            var caixa = new Border { Width = Largo, CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Padding = new Thickness(12, 10, 12, 12), Child = new StackPanel { Children = { texto, ver } }, UseLayoutRounding = true, SnapsToDevicePixels = true };
            Cores.Vestir(caixa);      // fica fora da árvore da janela
            Cores.Pintar(caixa, Border.BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C)); Cores.Pintar(caixa, Border.BorderBrushProperty, Bordas.Janela);
            System.Windows.Documents.TextElement.SetFontFamily(caixa, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            var p = _p = new Popup
            {
                PlacementTarget = t, Placement = PlacementMode.Custom, AllowsTransparency = true, StaysOpen = true, Child = caixa,
                // no meio da caixa: embaixo dela ou, sem espaço, em cima
                CustomPopupPlacementCallback = (eu, alvo, _) => [new(new Point((alvo.Width - eu.Width) / 2, alvo.Height + 6), PopupPrimaryAxis.Horizontal), new(new Point((alvo.Width - eu.Width) / 2, -eu.Height - 6), PopupPrimaryAxis.Horizontal)],
            };
            caixa.MouseLeave += (_, __) => Marcar(t, verExemplo, 300);
            SemSombra.Vestir(p);
            p.IsOpen = true;
            caixa.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        /// <summary>Verdadeiro: estava aberta.</summary>
        public static bool Fechar()
        {
            _espera?.Stop(); _espera = null;
            var p = _p; _p = null; _dona = null; _exemplo = null;
            if (p == null) return false;
            p.IsOpen = false; return true;
        }
    }
}
