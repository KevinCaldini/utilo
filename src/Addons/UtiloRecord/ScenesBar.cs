using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>O cartão de cenas, em cima da prévia: um clique troca de cena com a animação dela. Na ponta direita, guardar o arranjo de agora numa cena nova.</summary>
    sealed class BarraDeCenas : Border
    {
        readonly UtiloRecordView _v; readonly StackPanel _cenas = new() { Orientation = Orientation.Horizontal }; string _montada;

        public BarraDeCenas(UtiloRecordView v)
        {
            _v = v; Height = 48; CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); Padding = new Thickness(7, 0, 7, 0);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);
            var rola = new ScrollViewer { Content = _cenas, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
            // muitas cenas: a barra anda de lado com a roda, sem precisar clicar antes
            rola.PreviewMouseWheel += (_, e) => { if (rola.ScrollableWidth <= 0) return; rola.ScrollToHorizontalOffset(rola.HorizontalOffset - e.Delta / 2.0); e.Handled = true; };
            var nova = Kit.Botao("BotaoDoCabecalho", Peca.ComIcone(Icone.Mais, "Nova cena", 12), null, () => _v.NovaCena()); nova.Height = 32;
            Kit.Dica(nova, "Nova cena", "Salva o arranjo de agora numa cena nova: a fonte, o lugar da tela, o da webcam e a transição. Depois é só mudar o que quiser nela.");
            var g = Kit.Colunas("*", "8", "Auto"); g.Children.Add(rola); g.Children.Add(Kit.Em(nova, 2)); Child = g;
        }

        static string Desenho(Cena c) => !c.Tela ? "\uE77B" : c.Cam ? "\uE8B8" : c.Fonte.Tipo switch { "janela" => "\uE737", "regiao" => "\uE7A8", _ => "\uE7F4" };

        public void Atualizar()
        {
            var a = Escolhas.A; var como = string.Join("|", a.Cenas.Select(c => c.Id + c.Nome + Desenho(c)));
            if (como != _montada)
            {
                _montada = como; _cenas.Children.Clear();
                foreach (var c in a.Cenas)
                {
                    var g = Kit.Glifo(Desenho(c), 14); g.FontWeight = FontWeights.Normal; g.Margin = new Thickness(0, 0, 8, 0);
                    var r = Kit.Estilo(new RadioButton { Content = Kit.Fila(g, Kit.Meio(c.Nome)), GroupName = "Record.Cenas", Tag = c.Id, Margin = new Thickness(_cenas.Children.Count == 0 ? 0 : Tokens.Respiro, 0, 0, 0) }, "PilulaDeAba");
                    r.Click += (_, __) => Cenas.Ir(c.Id); r.ToolTipOpening += (_, __) => r.ToolTip = Nomes.DaCena(c); r.ToolTip = c.Nome;
                    r.MouseRightButtonUp += (_, e) =>
                    {
                        e.Handled = true;
                        MenuDeContexto.Abrir(r, new MenuDeContexto.Item[] { new(Icone.Lapis, "Editar", () => { Cenas.Ir(c.Id); _v.EditarCena(); }), new(Icone.Copiar, "Duplicar", () => { Cenas.Ir(c.Id); _v.NovaCena(); }), new(Icone.Lixeira, "Excluir", () => Cenas.Excluir(c), !c.Pronta, true) });
                    };
                    _cenas.Children.Add(r);
                }
            }
            foreach (RadioButton r in _cenas.Children) { bool esta = Equals(r.Tag, a.CenaAtual); if (esta && r.IsChecked != true) r.BringIntoView(); r.IsChecked = esta; }
        }
    }
}
