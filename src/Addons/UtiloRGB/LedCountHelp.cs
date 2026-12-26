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
        const double Largo = 356;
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
            // a dica herda o alinhamento da caixa do número, que é centralizado
            var texto = new StackPanel(); TextBlock.SetTextAlignment(texto, TextAlignment.Left);
            texto.Children.Add(Cores.Pintar(new TextBlock { Text = "Quantidade de LEDs (5 V ARGB)", FontSize = 13, FontWeight = FontWeights.SemiBold }, TextBlock.ForegroundProperty, Tokens.Texto));
            texto.Children.Add(Topico("Sem risco para o PC", "Digitar um número maior ou menor não queima nem danifica sua placa-mãe ou suas fans."));
            texto.Children.Add(Topico("Para que serve", "Informa ao Utilo quantos LEDs existem na fila desta saída, mantendo o ritmo e a fluidez das animações."));
            texto.Children.Add(Topico("Como ajustar", "Se a animação cortar antes do fim, aumente o número. Se houver uma pequena pausa no ciclo, diminua."));
            var ver = Kit.Botao("BotaoLargo", Peca.ComIcone("\uE768", "Ver exemplo"), null, () => { var faz = _exemplo; Fechar(); faz?.Invoke(); });
            ver.Height = 28; ver.HorizontalAlignment = HorizontalAlignment.Center; ver.Margin = new Thickness(0, 12, 0, 0);
            var caixa = new Border { Width = Largo, CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Padding = new Thickness(12), Child = new StackPanel { Children = { texto, ver } }, UseLayoutRounding = true, SnapsToDevicePixels = true };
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

        /// <summary>Um ponto discreto, o assunto em destaque e a explicação embaixo, alinhada com ele até a outra ponta.</summary>
        static FrameworkElement Topico(string assunto, string texto)
        {
            var ponto = new System.Windows.Shapes.Ellipse { Width = 5, Height = 5, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1, 7, 0, 0) };
            Cores.Pintar(ponto, System.Windows.Shapes.Shape.FillProperty, Tokens.TextoFraco);
            var titulo = Cores.Pintar(new TextBlock { Text = assunto, FontSize = 12, FontWeight = FontWeights.SemiBold, LineHeight = 18, LineStackingStrategy = LineStackingStrategy.BlockLineHeight }, TextBlock.ForegroundProperty, Tokens.Texto);
            var corpo = Cores.Pintar(new TextBlock { Text = texto, FontSize = 12, LineHeight = 17, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextWrapping = TextWrapping.Wrap }, TextBlock.ForegroundProperty, Tokens.TextoFraco);
            var g = Kit.Colunas("15", "*"); g.Margin = new Thickness(0, 8, 0, 0);
            g.Children.Add(ponto); g.Children.Add(Kit.Em(new StackPanel { Children = { titulo, corpo } }, 1));
            return g;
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
