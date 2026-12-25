using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Pdf;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>Em cima, à esquerda: o nome do projeto, desfazer, exportar, remover e guardar uma versão.</summary>
    sealed class FilePanel : Border
    {
        readonly UtiloFotosViewModel _m; readonly InlineName _nome = new(); readonly Button _lapis, _desfazer, _refazer, _exportar, _seta, _remover, _versao;
        public event Action Remover; public event Action<bool?> Exportar;

        public FilePanel(UtiloFotosViewModel m)
        {
            _m = m; CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            _nome.Rotulo.FontSize = 13.5; _nome.Rotulo.FontWeight = FontWeights.SemiBold; _nome.Mudou += t => { if (t != "") _m.Batizar(t); }; _lapis = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Lapis, 12), "Renomear", _nome.Editar); _lapis.Width = _lapis.Height = 28;
            var topo = Kit.Colunas("*", "Auto"); topo.Margin = new Thickness(14, 8, 8, 4); topo.Children.Add(_nome); topo.Children.Add(Kit.Em(_lapis, 1));
            _desfazer = Kit.Botao("BotaoQuadrado", Kit.Glifo("\uE7A7", 14), "Desfazer (Ctrl+Z)", _m.Desfazer); _refazer = Kit.Botao("BotaoQuadrado", Kit.Glifo("\uE7A6", 14), "Refazer (Ctrl+Y)", _m.Refazer);
            _exportar = Kit.Botao("MetadeDoPrincipal", Peca.ComIcone("\uEDE1", "Exportar", 13), null, () => Exportar?.Invoke(null)); _seta = Kit.Botao("MetadeDoPrincipal", Kit.Glifo(Icone.Baixo, 9), "Escolher como exportar", Menu); _seta.Tag = "seta";
            var dupla = Kit.Colunas("*", "1", "30"); dupla.Children.Add(_exportar); dupla.Children.Add(Kit.Em(_seta, 2)); var linha = Kit.Colunas("Auto", "8", "Auto", "8", "*"); linha.Children.Add(_desfazer); linha.Children.Add(Kit.Em(_refazer, 2)); linha.Children.Add(Kit.Em(dupla, 4));
            _remover = Dicas.Remover(Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Tirar, "Remover arquivo", 11), null, () => Remover?.Invoke())); _versao = Dicas.Versao(Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Mais, "Salvar versão", 11), null, () => _m.GuardarVersao()));
            var acoes = new StackPanel { Margin = new Thickness(8, 0, 8, 8) }; foreach (var x in new FrameworkElement[] { linha, _remover, _versao }) { x.Margin = new Thickness(0, acoes.Children.Count == 0 ? 0 : Tokens.Respiro, 0, 0); acoes.Children.Add(x); } Child = new StackPanel { Children = { topo, acoes } };
            foreach (var b in new[] { _desfazer, _refazer, _remover, _versao }) ToolTipService.SetShowOnDisabled(b, true); _m.Mudou += _ => Situar(); _m.Escolheu += Situar; Situar();
        }

        void Menu() => Suspensa.Abrir(_exportar, _exportar.ActualWidth + 31, s =>
        {
            s.LetraNormal(); bool sep = UtiloFotosSettings.Valor.Separadas; s.Item("Exportar imagem única", !sep, () => Exportar?.Invoke(false), "Junta todas as molduras visíveis"); s.Item("Exportar molduras separadas", sep, () => Exportar?.Invoke(true), "Um arquivo para cada moldura");
        });

        public void Situar()
        {
            bool ha = _m.Aberto; if (!_nome.Editando) { _nome.Rotulo.Text = ha ? _m.Atual.Nome : "Projeto sem título"; _nome.Rotulo.ToolTip = ha ? _m.Atual.Nome : null; } _nome.Rotulo.Opacity = ha ? 1 : 0.6;
            _lapis.IsEnabled = _exportar.IsEnabled = _seta.IsEnabled = _remover.IsEnabled = _versao.IsEnabled = ha; _desfazer.IsEnabled = _m.PodeDesfazer; _refazer.IsEnabled = _m.PodeRefazer; var c = _m.Camada;
            _desfazer.ToolTip = "Desfazer (Ctrl+Z)" + (c == null ? "" : _m.PodeDesfazer ? $"\nSó as mudanças de “{c.Nome}”." : $"\nNada mais para desfazer em “{c.Nome}”. Clique fora dela para desfazer o resto."); _refazer.ToolTip = "Refazer (Ctrl+Y)" + (c == null ? "" : $"\nSó as mudanças de “{c.Nome}”.");
        }
    }

    /// <summary>As versões guardadas: só os valores das edições, nunca imagens inteiras. Um clique troca na hora.</summary>
    sealed class VersionsPanel : Border
    {
        const double Alto = 34; readonly UtiloFotosViewModel _m; readonly StackPanel _lista = new(); readonly TextBlock _conta = Peca.Fraco();
        public VersionsPanel(UtiloFotosViewModel m)
        {
            _m = m; CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda); _conta.VerticalAlignment = VerticalAlignment.Center; _conta.Margin = new Thickness(8, 1, 0, 0);
            var topo = Kit.Fila(new TextBlock { Text = "Versões", FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }, _conta); topo.Margin = new Thickness(14, 8, 8, 0);
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition()); g.Children.Add(topo); g.Children.Add(Kit.Em(Rolavel.De(_lista), 0, 1)); Child = g; _m.MudaramVersoes += Listar; Listar();
        }
        void Listar()
        {
            _lista.Children.Clear(); _conta.Text = _m.Versoes.Count > 1 ? _m.Versoes.Count.ToString() : "";
            foreach (var v in _m.Versoes)
            {
                var nome = new InlineName { MinHeight = 22 }; nome.Rotulo.Text = v.Nome; nome.Mudou += t => { if (t != "") _m.RenomearVersao(v, t); }; var hora = Peca.Fraco(v.Original ? "" : v.Quando.ToString("HH:mm")); hora.FontSize = 11; hora.VerticalAlignment = VerticalAlignment.Center; hora.Margin = new Thickness(8, 0, 4, 0);
                var i = Kit.Glifo(v.Original ? "\uEB9F" : "\uE81C", 13); i.Width = 18; i.Margin = new Thickness(0, 0, 8, 0); var g = Kit.Colunas("Auto", "*", "Auto"); g.Children.Add(i); g.Children.Add(Kit.Em(nome, 1)); g.Children.Add(Kit.Em(hora, 2));
                var l = Kit.Estilo(new ContentControl { Content = g, Height = Alto, Padding = new Thickness(10, 0, 6, 0), Margin = new Thickness(0, 0, 0, 4), Tag = v.Id == _m.VersaoId ? "on" : null, ToolTip = v.Original ? "As fotos como chegaram" : "Voltar para esta versão" }, "LinhaDeCamada");
                l.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2 && !v.Original) { e.Handled = true; nome.Editar(); } }; l.MouseLeftButtonUp += (_, e) => { if (nome.Editando) return; e.Handled = true; if (_m.VersaoId != v.Id || !v.Estado.Equals(_m.Atual)) _m.IrPara(v); };
                l.MouseRightButtonUp += (_, e) => { e.Handled = true; MenuDeContexto.Abrir(l, new[] { new MenuDeContexto.Item(Icone.Lapis, "Renomear", nome.Editar, !v.Original), new MenuDeContexto.Item(Icone.Lixeira, "Excluir", () => _m.ExcluirVersao(v), !v.Original, Perigo: true) }); }; _lista.Children.Add(l);
            }
            if (_m.Versoes.Count == 0) { var t = Peca.Fraco("Nenhuma versão ainda."); t.Margin = new Thickness(6, 0, 6, 0); _lista.Children.Add(t); }
        }
    }
}
