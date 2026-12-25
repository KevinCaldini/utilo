using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>Em cima, à esquerda: o nome do arquivo, desfazer, salvar, sair e os rascunhos.</summary>
    sealed class DocumentPanel : Border
    {
        readonly UtiloPdfViewModel _m; readonly PageImages _imagens;
        readonly InlineName _nome = new();
        readonly Button _lapis, _desfazer, _refazer, _salvar, _sair, _descartar, _novo;
        readonly StackPanel _lista = new() { Margin = Tokens.Pagina8 };
        readonly TextBlock _nenhum = Peca.Fraco("Guarde um momento do documento para voltar a ele depois.");
        readonly ScrollViewer _rolagem;

        public event Action<FrameworkElement> Salvar;
        public event Action Sair, Descartar, NovoRascunho;
        public event Action<Rascunho> ExcluirRascunho, NomeDoRascunho;

        public DocumentPanel(UtiloPdfViewModel m, PageImages imagens)
        {
            _m = m; _imagens = imagens; CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            _nome.Rotulo.FontSize = 13.5; _nome.Rotulo.FontWeight = FontWeights.SemiBold; _nome.Mudou += t => { if (t != "") _m.Fazer(_m.Atual with { Nome = t }); };
            _lapis = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Lapis, 12), "Renomear", _nome.Editar); _lapis.Width = _lapis.Height = 28;
            var topo = Kit.Colunas("*", "Auto"); topo.Margin = new Thickness(14, 8, 8, 4); topo.Children.Add(_nome); topo.Children.Add(Kit.Em(_lapis, 1));

            Button Volta(string g, string n, string dica, Action faz) => Kit.Botao("BotaoLargo", Peca.ComIcone(g, n, 13), dica, faz);
            _desfazer = Volta("\uE7A7", "Desfazer", null, _m.Desfazer); _refazer = Volta("\uE7A6", "Refazer", "Ctrl+Y", _m.Refazer);
            var historico = Kit.Colunas("*", "8", "*"); historico.Children.Add(_desfazer); historico.Children.Add(Kit.Em(_refazer, 2));

            _salvar = Kit.Botao("BotaoPrincipal", Kit.Meio("Salvar"), "Salvar (Ctrl+S)", () => Salvar?.Invoke(_salvar)); _salvar.Tag = "lista"; _salvar.HorizontalContentAlignment = HorizontalAlignment.Center;
            _sair = Peca.Botao("BotaoLargo", "Sair", "Fechar o documento", () => Sair?.Invoke());
            _descartar = Kit.Botao("BotaoDescartar", Peca.ComIcone(Icone.Lixeira, "Descartar alterações", 13), "Voltar ao último salvo", () => Descartar?.Invoke()); _descartar.Height = 32;
            var acoes = new StackPanel { Margin = new Thickness(8, 0, 8, 8) };
            foreach (var x in new FrameworkElement[] { historico, _salvar, new Grid { Children = { _sair, _descartar } } }) { x.Margin = new Thickness(0, acoes.Children.Count == 0 ? 0 : Tokens.Respiro, 0, 0); acoes.Children.Add(x); }

            _novo = UtiloPdfTooltips.Rascunho(Peca.Botao("PilulaCurta", "+ Salvar rascunho", null, () => NovoRascunho?.Invoke())); _novo.Height = 26;
            var titulo = Kit.Colunas("*", "Auto"); titulo.Margin = new Thickness(14, 8, 8, 8);
            titulo.Children.Add(new TextBlock { Text = "Rascunhos", FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }); titulo.Children.Add(Kit.Em(_novo, 1));
            _nenhum.Margin = new Thickness(14, 0, 14, 0);
            _rolagem = Peca.Rolagem(_lista);
            var g = new Grid(); foreach (var h in new[] { "Auto", "Auto", "Auto", "Auto", "*" }) g.RowDefinitions.Add(new RowDefinition { Height = (GridLength)new GridLengthConverter().ConvertFromInvariantString(h) });
            int n = 0; foreach (var x in new UIElement[] { topo, acoes, Kit.Divisor(), titulo, new Grid { Children = { _nenhum, _rolagem } } }) g.Children.Add(Kit.Em(x, 0, n++));
            Child = g;
            ToolTipService.SetShowOnDisabled(_desfazer, true); _m.Mudou += _ => Situar(); _m.Escolheu += Situar; Situar(); Listar();
            _imagens.Chegou += k => { foreach (var v in _lista.Children.OfType<FrameworkElement>().Select(x => x.DataContext as PageVisual)) if (v?.Folha != null && PageImages.De(v.Folha).Contains(k)) v.InvalidateVisual(); };
        }

        void Situar()
        {
            bool ha = _m.Aberto, sujo = _m.Sujo;
            if (!_nome.Editando) { _nome.Rotulo.Text = ha ? _m.Atual.Nome : "Nenhum documento"; _nome.Rotulo.ToolTip = ha ? _m.Atual.Nome + ".pdf" : null; }
            _nome.Rotulo.Opacity = ha ? 1 : 0.6; _lapis.IsEnabled = ha; _desfazer.IsEnabled = _m.PodeDesfazer; _refazer.IsEnabled = _m.PodeRefazer; _salvar.IsEnabled = _novo.IsEnabled = ha;
            var quem = _m.Escolhido is { } i ? "deste objeto (" + OptionsPanel.Nome(i.Tipo) + ")" : _m.Marcada is { } p ? "da página marcada (" + _m.Atual.NomeDe(_m.Atual.Onde(p)) + ")" : null;
            _desfazer.ToolTip = quem == null ? "Ctrl+Z" : _m.PodeDesfazer ? "Só as mudanças " + quem + "  ·  Ctrl+Z" : "Nada mais para desfazer " + quem + ". Solte a escolha para desfazer o resto.";
            _salvar.Content = sujo ? Peca.ComIcone(Icone.Salvar, "Salvar", 13) : Kit.Meio("Salvar");
            _sair.Visibility = Peca.Se(!sujo); _sair.IsEnabled = ha; _descartar.Visibility = Peca.Se(sujo);
        }

        public void Listar()
        {
            _lista.Children.Clear(); _nenhum.Visibility = Peca.Se(_m.Rascunhos.Count == 0);
            foreach (var r in _m.Rascunhos)
            {
                var foto = new PageVisual(_imagens.Tela) { Width = 34, Height = 44, Folha = r.Estado.Folhas[0] }; foreach (var k in PageImages.De(foto.Folha)) _imagens.PedirMini(k);
                var nome = new InlineName { MinHeight = 22 }; nome.Rotulo.Text = r.Nome; nome.Mudou += t => { if (t == "") return; r.Nome = t; NomeDoRascunho?.Invoke(r); Listar(); };
                int n = r.Estado.Folhas.Length; var hora = Peca.Fraco($"{r.Quando:HH:mm}  ·  {n} página{(n == 1 ? "" : "s")}"); hora.FontSize = 11;
                var textos = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Children = { nome, hora } };
                Button B(string g, string dica, Action faz) { var b = Kit.Botao("BotaoIcone", Kit.Glifo(g, 12), dica, faz); b.Width = b.Height = 26; return b; }
                var botoes = Kit.Fila(B(Icone.Lapis, "Renomear", nome.Editar), B(Icone.Lixeira, "Excluir rascunho", () => { _m.Rascunhos.Remove(r); ExcluirRascunho?.Invoke(r); Listar(); })); botoes.Opacity = 0; botoes.IsHitTestVisible = false;
                var g = Kit.Colunas("Auto", "*", "Auto"); g.Children.Add(foto); g.Children.Add(Kit.Em(textos, 1)); g.Children.Add(Kit.Em(botoes, 2));
                var linha = Kit.Estilo(new ContentControl { Content = g, Padding = new Thickness(8, 6, 6, 6), Margin = new Thickness(0, 0, 0, Tokens.Respiro), DataContext = foto, ToolTip = "Voltar para este rascunho" }, "LinhaDePagina");
                linha.MouseEnter += (_, __) => Surgir(botoes, true); linha.MouseLeave += (_, __) => Surgir(botoes, false);
                linha.MouseLeftButtonUp += (_, e) => { if (!nome.Editando && !botoes.IsMouseOver) { e.Handled = true; _m.Voltar(r); } };
                _lista.Children.Add(linha);
            }
        }

        public static void Surgir(UIElement el, bool sim)
        {
            el.IsHitTestVisible = sim;
            el.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(sim ? 1 : 0, Hover.Duracao) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
        }
    }
}
