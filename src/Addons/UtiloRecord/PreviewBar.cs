using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>A barra embaixo da prévia: as cenas, a transição, o tempo e os botões de pausar, parar e capturar.</summary>
    sealed class BarraDaPrevia : Border
    {
        static readonly string[] Trocas = { "suave", "deslizar", "vidro", "zoom", "corte" };
        readonly StackPanel _cenas = new() { Orientation = Orientation.Horizontal }; readonly Button _trocar, _qual, _pausar, _parar; readonly TextBlock _tempo; readonly Ellipse _ponto;
        string _montada; string _antes;

        public BarraDaPrevia()
        {
            Height = 48; CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); Padding = new Thickness(7, 0, 7, 0);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);
            _trocar = Kit.Botao("BotaoIcone", Kit.Glifo("\uE8AB", 15), "Trocar de cena com a transição", Cenas.Alternar); _trocar.Width = _trocar.Height = 32;
            _qual = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Baixo, 9), "Escolher a transição", Listar); _qual.Width = 22; _qual.Height = 32;
            var cenas = new ScrollViewer { Content = _cenas, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
            // a barra das cenas anda de lado com a roda, sem precisar clicar antes
            cenas.PreviewMouseWheel += (_, e) => { if (cenas.ScrollableWidth <= 0) return; cenas.ScrollToHorizontalOffset(cenas.HorizontalOffset - e.Delta / 2.0); e.Handled = true; };

            _ponto = Cores.Pintar(new Ellipse { Width = 8, Height = 8, Margin = new Thickness(12, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center }, Shape.FillProperty, Color.FromRgb(0xE8, 0x48, 0x3F));
            _tempo = Kit.Fixos(new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, MinWidth = 58, Text = "0:00" });
            _pausar = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Pausar, 14), "Pausar", Motor.Pausar); _parar = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Parar, 14), "Parar e salvar", Motor.Parar);
            var foto = Kit.Botao("BotaoIcone", Kit.Glifo("\uE722", 15), "Capturar uma foto da imagem", Motor.Fotografar);
            foreach (var b in new[] { _pausar, _parar, foto }) { b.Width = b.Height = 32; b.Margin = new Thickness(2, 0, 0, 0); ToolTipService.SetShowOnDisabled(b, true); }

            var troca = Kit.Fila(_trocar, _qual); troca.Margin = new Thickness(6, 0, 0, 0);
            var esquerda = Kit.Colunas("*", "Auto"); esquerda.HorizontalAlignment = HorizontalAlignment.Left; esquerda.Children.Add(cenas); esquerda.Children.Add(Kit.Em(troca, 1));
            var g = Kit.Colunas("*", "Auto"); g.Children.Add(esquerda); g.Children.Add(Kit.Em(Kit.Fila(_ponto, _tempo, _pausar, _parar, foto), 1)); Child = g;
        }

        void Listar() => Suspensa.Abrir(_qual, 190, s =>
        {
            s.Titulo("Transição"); var a = Escolhas.A;
            foreach (var t in Trocas) s.Item(Nomes.DaTransicao(t), a.Transicao == t, () => Escolhas.Mudar(x => x.Transicao = t));
            if (a.TransicaoArquivo != null) s.Item("Do arquivo", a.Transicao == "arquivo", () => Escolhas.Mudar(x => x.Transicao = "arquivo"), System.IO.Path.GetFileName(a.TransicaoArquivo));
        });

        public void Atualizar()
        {
            var a = Escolhas.A; var como = string.Join("|", a.Cenas.Select(c => c.Id + c.Nome));
            if (como != _montada)
            {
                _montada = como; _cenas.Children.Clear();
                foreach (var c in a.Cenas)
                {
                    var g = Kit.Glifo(c.Id switch { "ambas" => "\uE8B8", "tela" => "\uE7F4", "cam" => "\uE77B", _ => "\uE81E" }, 14); g.FontWeight = FontWeights.Normal; g.Margin = new Thickness(0, 0, 8, 0);
                    var r = Kit.Estilo(new RadioButton { Content = Kit.Fila(g, Kit.Meio(c.Nome)), GroupName = "Record.Cenas", Tag = c.Id, Margin = new Thickness(_cenas.Children.Count == 0 ? 0 : 6, 0, 0, 0) }, "PilulaDeAba"); r.Click += (_, __) => Cenas.Ir(c.Id);
                    _cenas.Children.Add(r);
                }
            }
            foreach (RadioButton r in _cenas.Children) r.IsChecked = Equals(r.Tag, a.CenaAtual);
            bool anda = Motor.Fase != Fase.Parado, pausada = Motor.Fase == Fase.Pausado; _pausar.IsEnabled = _parar.IsEnabled = anda; _pausar.Opacity = _parar.Opacity = anda ? 1 : 0.4;
            _pausar.Content = Kit.Glifo(pausada ? Icone.Tocar : Icone.Pausar, 14); _pausar.ToolTip = pausada ? "Continuar" : "Pausar";
            _ponto.Opacity = Motor.Fase == Fase.Gravando ? 1 : pausada ? 0.45 : 0; if (!anda) { _tempo.Text = _antes = "0:00"; } _tempo.Opacity = anda ? 1 : 0.55;
        }

        public void Medir() { if (Motor.Fase == Fase.Parado) return; var t = Kit.Relogio(Quadros.Tempo); if (t != _antes) _tempo.Text = _antes = t; }
    }
}
