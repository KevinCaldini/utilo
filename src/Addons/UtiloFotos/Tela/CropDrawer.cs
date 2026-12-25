using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>Uma proporção pronta. A e B são os dois lados (0 e 0: livre; -1: a da própria foto).</summary>
    sealed record Proporcao(string Nome, string Dica, int A, int B)
    {
        public static readonly Proporcao[] Gerais =
        {
            new("Livre", "Forma livre", 0, 0), new("Original", "A proporção da própria foto", -1, -1), new("1:1", "Quadrado (1:1)", 1, 1), new("9:16", null, 9, 16), new("4:5", null, 4, 5), new("5:7", null, 5, 7), new("3:4", null, 3, 4),
            new("3:5", null, 3, 5), new("2:3", null, 2, 3), new("16:9", null, 16, 9), new("5:4", null, 5, 4), new("4:3", null, 4, 3), new("35 mm", "Foto de 35 mm (3:2)", 3, 2), new("3x4", "3x4 (Documento)", 3, 4),
        };
        public static readonly Proporcao[] Redes =
        {
            new("Instagram Post", "4:5", 4, 5), new("Instagram Post", "1:1", 1, 1), new("Story / Reels", "9:16", 9, 16), new("TikTok", "9:16", 9, 16), new("Pinterest", "2:3", 2, 3), new("YouTube", "16:9", 16, 9),
            new("Facebook Post", "1,91:1", 191, 100), new("Facebook Post", "4:3", 4, 3), new("Capa do X", "3:1 · 1500 × 500", 3, 1), new("Capa do LinkedIn", "4:1 · 1584 × 396", 4, 1),
        };
        /// <summary>O contorno na proporção, dentro de um quadrado de 18.</summary>
        public FrameworkElement Icone()
        {
            double k = A > 0 ? (double)A / B : 1.3, w = k >= 1 ? 17 : 17 * k, h = k >= 1 ? 17 / k : 17; var r = new Rectangle { Width = Math.Max(5, Math.Round(w)), Height = Math.Max(4.5, Math.Round(h)), RadiusX = 1.5, RadiusY = 1.5, StrokeThickness = 1.2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            r.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding { RelativeSource = System.Windows.Data.RelativeSource.Self, Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty) }); if (A == 0) r.StrokeDashArray = new DoubleCollection { 2, 1.6 };
            var g = new Grid { Width = 18, Height = 18, Children = { r } }; if (A == -1) g.Children.Add(new Ellipse { Width = 4, Height = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Fill = Tokens.Pincel(Tokens.Acento) }); return g;
        }
    }

    sealed class CropDrawer : Dentro
    {
        readonly Regua _angulo; readonly ToggleButton _recortar; readonly List<(ToggleButton B, Proporcao P)> _props = new(); readonly Button _sim, _nao; readonly TextBlock _medida = Kit.Fixos(new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }); Proporcao _qual;
        public CropDrawer(UtiloFotosViewModel m) : base(m)
        {
            var i = Kit.Glifo("\uE7A8", 14); i.Margin = new Thickness(0, 0, 8, 0); _recortar = Mais(Kit.Chave("PecaEmLinha", Kit.Fila(i, Kit.Meio("Recortar")), null, v => { if (v) Comecar(Proporcao.Gerais[0]); else M.Pegar(Mao.Mover); }));
            // sempre no mesmo lugar, apagados sem recorte: as proporções não saem de baixo do mouse no primeiro clique
            var pe = Kit.Colunas("*", "8", "*"); pe.Children.Add(_nao = Peca.Botao("BotaoLargo", "Cancelar", "Esc", () => M.Pegar(Mao.Mover))); pe.Children.Add(Kit.Em(_sim = Peca.Botao("BotaoPrincipal", "Aplicar", "Enter", M.AplicarRecorte), 2)); Mais(pe, 6); Mais(Montar.Linha("Tamanho", _medida, 0));
            ToggleButton Por(Proporcao p, FrameworkElement dentro, double alto) { var b = Kit.Chave("Proporcao", dentro, null, _ => Comecar(p)); b.Height = alto; _props.Add((b, p)); return b; }
            Mais(Montar.Rotulo("Gerais e fotografia")); Mais(Montar.Grade(5, Proporcao.Gerais.Select(p => { var t = Por(p, new StackPanel { Children = { p.Icone(), new TextBlock { Text = p.Nome, FontSize = 11, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 0) } } }, 50); t.ToolTip = p.Dica; return (UIElement)t; }).ToArray()));
            Mais(Montar.Rotulo("Redes sociais")); Mais(Montar.Grade(2, Proporcao.Redes.Select(p =>
            {
                var g = Kit.Colunas("Auto", "*"); g.Margin = new Thickness(8, 0, 4, 0); g.Children.Add(p.Icone()); var medida = Peca.Fraco(p.Dica); medida.FontSize = 10.5; g.Children.Add(Kit.Em(new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = p.Nome, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis }, medida } }, 1)); var b = Por(p, g, 40); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; return (UIElement)b;
            }).ToArray()));
            _angulo = Mais(new Regua("Endireitar", -45, 45, 0, v => Girar(Math.Round(v * 2) / 2), v => CaixaDeNumero.Escrever(Math.Round(v * 2) / 2) + "°"), 10);
            Button E(string texto, double giro, bool deitado) { var g = Kit.Glifo("\uE8AB", 13); g.Margin = new Thickness(0, 0, 8, 0); if (giro != 0) { g.RenderTransformOrigin = new Point(0.5, 0.5); g.RenderTransform = new RotateTransform(giro); } return Kit.Botao("BotaoLargo", Kit.Fila(g, Kit.Meio(texto)), deitado ? "Espelhar para os lados" : "Espelhar de cabeça para baixo", () => Espelhar(deitado)); }
            Mais(Montar.Grade(2, E("Horizontal", 0, true), E("Vertical", 90, false)), 8);
        }
        void Comecar(Proporcao p)
        {
            if (M.Mao != Mao.Recortar) M.Pegar(Mao.Recortar); if (M.Rascunho is not { } r || M.SemRecorte() is not { } s) { Situar(); return; } _qual = p; int a = p.A, b = p.B; if (a < 0) { var f = M.Fotos.De(M.Camada.Imagem); var (w, h) = Geometria.Virada(r, f.W, f.H); (a, b) = ((int)w, (int)h); }
            M.Proporcao = a == 0 ? null : (a, b);
            // a maior área com esta proporção, em volta do meio do que já estava escolhido
            if (a > 0) { double fw = (double)a / b * s.H / s.W, w = Math.Min(1, fw), h = Math.Min(1, 1 / fw); r = r with { X = Math.Clamp(r.X + r.W / 2 - w / 2, 0, 1 - w), Y = Math.Clamp(r.Y + r.H / 2 - h / 2, 0, 1 - h), W = w, H = h }; } M.Rascunhar(r);
        }
        void Girar(double a) { if (M.Rascunho is { } r) { M.Rascunhar(r with { Angulo = a }); return; } if (Foto is { } c && M.Fotos.De(c.Imagem) is { } f) M.Mudar("endireitar", x => Geometria.Recortar(x, x.Recorte with { Angulo = a }, f.W, f.H)); }
        void Espelhar(bool deitado) { if (M.Rascunho is { } r) M.Rascunhar(Geometria.Espelhar(r, deitado)); else M.Espelhar(deitado); }
        protected override void Mostrar()
        {
            bool ja = M.Mao == Mao.Recortar; if (!ja) _qual = null; else if (M.Proporcao == null) _qual = Proporcao.Gerais[0]; Ligado(Foto is { Presa: false } || M.Camada == null && M.FotoPrincipal is { Presa: false }); _recortar.IsChecked = ja; foreach (var (b, p) in _props) b.IsChecked = ja && ReferenceEquals(_qual, p); _angulo.Por((M.Rascunho ?? Foto?.Recorte)?.Angulo ?? 0); _sim.IsEnabled = _nao.IsEnabled = ja; _medida.Text = M.TextoDoRecorte();
        }
    }
}
