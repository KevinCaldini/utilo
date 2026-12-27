using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// A barra embaixo da prévia: o tempo à esquerda, pausar, parar e capturar no meio exato e, à direita, como está sendo gravado. As duas pontas têm a mesma
    /// largura, então os botões nunca saem do lugar.
    /// </summary>
    sealed class BarraDaPrevia : Border
    {
        readonly Button _pausar, _parar; readonly TextBlock _tempo, _como = Peca.Fraco(); readonly Ellipse _ponto; string _antes;

        public BarraDaPrevia()
        {
            Height = 48; CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); Padding = new Thickness(15, 0, 15, 0);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);
            _ponto = Cores.Pintar(new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }, Shape.FillProperty, Color.FromRgb(0xE8, 0x48, 0x3F));
            _tempo = Kit.Fixos(new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Text = "0:00", LineHeight = 20, LineStackingStrategy = LineStackingStrategy.BlockLineHeight });
            _pausar = Botao(Pecas.Barras(), "Pausar", Motor.Pausar); _parar = Botao(Pecas.Quadrado(), "Parar e salvar", Motor.Parar);
            var foto = Botao(Kit.Glifo("\uE722", 16), "Salvar uma foto da imagem", Motor.Fotografar);
            var meio = Kit.Fila(_pausar, _parar, foto); _parar.Margin = foto.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            _como.VerticalAlignment = VerticalAlignment.Center; _como.HorizontalAlignment = HorizontalAlignment.Right; _como.TextWrapping = TextWrapping.NoWrap; _como.TextTrimming = TextTrimming.CharacterEllipsis;
            var g = Kit.Colunas("*", "Auto", "*"); g.Children.Add(Kit.Fila(_ponto, _tempo)); g.Children.Add(Kit.Em(meio, 1)); g.Children.Add(Kit.Em(_como, 2)); _como.Margin = new Thickness(12, 0, 0, 0); Child = g;
        }

        static Button Botao(FrameworkElement desenho, string dica, Action faz)
        {
            var b = Kit.Botao("BotaoIcone", desenho, dica, faz); b.Width = b.Height = 34; ToolTipService.SetShowOnDisabled(b, true);
            return b;
        }

        public void Atualizar()
        {
            bool anda = Motor.Fase != Fase.Parado, pausada = Motor.Fase == Fase.Pausado; _pausar.IsEnabled = _parar.IsEnabled = anda; _pausar.Opacity = _parar.Opacity = anda ? 1 : 0.4;
            if (!Equals(_pausar.Tag, pausada)) { _pausar.Tag = pausada; _pausar.Content = pausada ? Kit.Glifo(Icone.Tocar, 14) : Pecas.Barras(); _pausar.ToolTip = pausada ? "Continuar" : "Pausar"; }
            _ponto.Visibility = Peca.Se(anda); _ponto.Opacity = pausada ? 0.45 : 1; if (!anda) { _tempo.Text = _antes = "0:00"; } _tempo.Opacity = anda ? 1 : 0.55;
            _como.Text = pausada ? "Pausada" : anda ? Motor.Plano : Motor.Maquina == null ? "" : Nomes.Plano(Escolhas.A).Resumo;
        }

        public void Medir() { if (Motor.Fase == Fase.Parado) return; var t = Kit.Relogio(Quadros.Tempo); if (t != _antes) _tempo.Text = _antes = t; }
    }
}
