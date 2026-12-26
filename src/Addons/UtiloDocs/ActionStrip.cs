using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>A linha de ações: abrir e o modo de ver à esquerda, as ferramentas no meio e Exportar à direita.</summary>
    sealed class ActionStrip : Border
    {
        readonly Dictionary<Ferramenta, ToggleButton> _ferramentas = new();
        readonly Border _modos;
        readonly Button _exportar, _remover;

        public event Action AbrirArquivo, RemoverArquivo;
        public event Action<Modo> Modo;
        public event Action<Ferramenta> Ferramenta;
        public event Action<FrameworkElement> Exportar;

        public ActionStrip()
        {
            CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); Padding = new Thickness(Tokens.Respiro);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);

            var arquivo = UtiloDocsTooltips.AbrirArquivo(Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Abrir, "Abrir arquivo"), null, () => AbrirArquivo?.Invoke()));
            _remover = UtiloDocsTooltips.RemoverArquivo(Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Tirar, "Remover arquivo", 11), null, () => RemoverArquivo?.Invoke())); ToolTipService.SetShowOnDisabled(_remover, true);
            _modos = Peca.Partes<Modo>("Modo", 3, m => Modo?.Invoke(m), (Docs.Modo.LadoALado, "Lado a lado", UtiloDocsTooltips.LadoALado), (Docs.Modo.Original, "Original", UtiloDocsTooltips.SoOriginal), (Docs.Modo.Resultado, "Resultado", UtiloDocsTooltips.SoResultado));
            _modos.Height = 32; _modos.Padding = new Thickness(0);
            var esquerda = Kit.Fila(arquivo, _remover, _modos); Vao(esquerda);

            ToggleButton T(Ferramenta f, string glifo, string nome, Func<ToggleButton, ToggleButton> dica) => _ferramentas[f] = dica(Kit.Chave("Ferramenta", Peca.ComIcone(glifo, nome), null, sim => Ferramenta?.Invoke(sim ? f : Docs.Ferramenta.Nenhuma)));
            var meio = Kit.Fila(T(Docs.Ferramenta.Alinhar, "\uE7A8", "Alinhar", UtiloDocsTooltips.Alinhar), T(Docs.Ferramenta.Ocr, "\uE8FE", "OCR", UtiloDocsTooltips.Ocr), T(Docs.Ferramenta.Assinar, "\uEE56", "Assinar", UtiloDocsTooltips.Assinar), T(Docs.Ferramenta.Texto, "\uE8D2", "Texto", UtiloDocsTooltips.Texto));
            Vao(meio, 4);

            _exportar = UtiloDocsTooltips.Exportar(Kit.Botao("BotaoPrincipal", Kit.Meio("Exportar"), null, () => Exportar?.Invoke(_exportar))); _exportar.Tag = "lista";
            Child = new TresLados { Children = { esquerda, meio, _exportar } };
        }

        static void Vao(StackPanel s, double v = Tokens.Respiro) { for (int i = 1; i < s.Children.Count; i++) ((FrameworkElement)s.Children[i]).Margin = new Thickness(v, 0, 0, 0); }

        public FrameworkElement BotaoExportar => _exportar;

        public void Mostrar(Modo m, Ferramenta f, bool haPagina)
        {
            Peca.Marcar(_modos, m);
            foreach (var (k, b) in _ferramentas) { b.IsChecked = k == f; b.IsEnabled = haPagina; }
            _modos.IsEnabled = _exportar.IsEnabled = _remover.IsEnabled = haPagina;
            foreach (UIElement r in ((Panel)_modos.Child).Children) r.IsEnabled = haPagina;
        }

        /// <summary>
        /// Três grupos: um em cada ponta e o do meio no centro exato da linha. Numa janela estreita o do meio cede para o lado que tem espaço, em
        /// vez de passar por cima dos outros.
        /// </summary>
        sealed class TresLados : Panel
        {
            const double Folga = 16;
            protected override Size MeasureOverride(Size s)
            {
                double w = 0, h = 0;
                foreach (UIElement x in InternalChildren) { x.Measure(new Size(double.PositiveInfinity, s.Height)); w += x.DesiredSize.Width; h = Math.Max(h, x.DesiredSize.Height); }
                return new Size(double.IsInfinity(s.Width) ? w + 2 * Folga : s.Width, h);
            }
            protected override Size ArrangeOverride(Size s)
            {
                Size a = InternalChildren[0].DesiredSize, b = InternalChildren[1].DesiredSize, c = InternalChildren[2].DesiredSize;
                InternalChildren[0].Arrange(new Rect(0, 0, a.Width, s.Height));
                InternalChildren[2].Arrange(new Rect(Math.Max(0, s.Width - c.Width), 0, c.Width, s.Height));
                double x = Math.Max(a.Width + Folga, Math.Min((s.Width - b.Width) / 2, s.Width - c.Width - Folga - b.Width));
                InternalChildren[1].Arrange(new Rect(x, 0, b.Width, s.Height));
                return s;
            }
        }
    }
}
