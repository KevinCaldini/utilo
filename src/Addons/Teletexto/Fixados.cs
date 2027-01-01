using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Utilo.Addons.DesligarPC;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// Os roteiros fixados, à direita das abas: aparecem só os que cabem inteiros, e a faixa nunca rola. Com espaço, o nome; apertado, as iniciais, com a cor da pasta
    /// embaixo e o nome na dica.
    /// </summary>
    sealed class Fixados : Grid
    {
        const double Alfinete = 24, Vao = 4, Menor = 28, ComNome = 58;
        readonly TeletextoView _v;

        public Fixados(TeletextoView v) { _v = v; ClipToBounds = true; }

        protected override void OnRenderSizeChanged(SizeChangedInfo i) { base.OnRenderSizeChanged(i); if (i.WidthChanged) Dispatcher.BeginInvoke(Montar); }

        /// <summary>Quantos cabem e a largura de cada um.</summary>
        internal static (int Quantos, double Largura) Cabem(double largura, int total)
        {
            int n = Math.Min(total, (int)Math.Floor((largura + Vao) / (Menor + Vao)));
            return n <= 0 ? (0, 0) : (n, Math.Min(110, Math.Floor((largura - Vao * (n - 1)) / n)));
        }

        public void Montar()
        {
            Children.Clear();
            if (ActualWidth < 1) return;
            var fila = new StackPanel { Orientation = Orientation.Horizontal };
            fila.Children.Add(new Border { Width = Alfinete, Background = System.Windows.Media.Brushes.Transparent, ToolTip = "Fixados", Child = PecasDoPainel.Glifo("\uE718", 12, Peca.Cor("#8A8A8A")) });
            var todos = TeletextoStore.Roteiros.Where(r => r.Fixado).ToList();
            var (n, l) = Cabem(ActualWidth - Alfinete, todos.Count);
            if (todos.Count == 0) { var t = Peca.Texto("Fixados", 12, "#8A8A8A"); t.Margin = new Thickness(2, 0, 0, 1); fila.Children.Add(t); }
            foreach (var r in todos.Take(n)) fila.Children.Add(Um(r, l));
            Children.Add(fila);
        }

        Border Um(Roteiro r, double largura)
        {
            bool nome = largura >= ComNome, aberto = _v.RoteiroAberto == r.Id;
            var t = Peca.Texto(nome ? r.Nome : Iniciais(r.Nome), nome ? 12 : 11, aberto ? "#4CC2FF" : "#F2F2F2"); t.Margin = nome ? new Thickness(8, 0, 8, 1) : new Thickness(0, 0, 0, 1); t.HorizontalAlignment = nome ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            if (!nome) { t.FontWeight = FontWeights.SemiBold; t.TextTrimming = TextTrimming.None; }
            var g = new Grid { Children = { t } };
            if (TeletextoStore.Pasta(r.Pasta) is { } p)
                g.Children.Add(new Border { Height = 2, CornerRadius = new CornerRadius(1), Margin = new Thickness(7, 0, 7, 2), VerticalAlignment = VerticalAlignment.Bottom, Background = Peca.Fixa(Paleta.De(p.Cor)) });
            var b = new Border { Child = g, Width = largura, Height = 28, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, Vao, 0), ToolTip = r.Nome };
            System.Windows.Automation.AutomationProperties.SetName(b, r.Nome);
            Peca.Clicavel(b, () => aberto ? "#1F4CC2FF" : "#0FFFFFFF", "#1FFFFFFF", () => _v.Ir(new Lugar(Tela.Editor, r.Id)));
            b.MouseRightButtonUp += (_, e) => { e.Handled = true; MenuDeContexto.Abrir(b, new[] { new MenuDeContexto.Item("\uE77A", "Tirar dos Fixados", () => TeletextoStore.Fixar(r)) }); };
            return b;
        }

        /// <summary>A primeira letra das duas primeiras palavras.</summary>
        internal static string Iniciais(string nome) => string.Concat(nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => StringInfo.GetNextTextElement(p))).ToUpper(Ritmo.Cultura);
    }
}
