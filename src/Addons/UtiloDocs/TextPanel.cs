using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>Texto: o que o OCR leu, com pesquisa e correção. O que for corrigido aqui é o que sai no PDF, no Word e nas tabelas.</summary>
    sealed class TextPanel : Grid, IPainel
    {
        readonly UtiloDocsViewModel _m;
        readonly TextBox _texto, _procura;
        readonly TextBlock _conta = Kit.Fixos(Peca.Fraco()), _estado = Peca.Fraco();
        readonly Button _copiar, _voltar, _ler, _antes, _depois;
        readonly List<int> _achados = new();
        int _qual = -1;
        bool _pondo;
        Pagina _de;

        public string Titulo => "Texto";
        public double Largura => 380;
        public event Action PedirLeitura;

        public TextPanel(UtiloDocsViewModel m)
        {
            _m = m;
            foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) RowDefinitions.Add(new RowDefinition { Height = h });
            // o mesmo respiro dos cartões dos outros painéis
            Margin = new Thickness(Tokens.Respiro, 0, Tokens.Respiro, Tokens.Respiro);

            _procura = Kit.Estilo(new TextBox { Tag = "Pesquisar (Ctrl+F)" }, "SearchBox");
            _procura.TextChanged += (_, __) => Procurar(true);
            _procura.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { Achar(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1); e.Handled = true; }
                else if (e.Key == Key.Escape && _procura.Text != "") { _procura.Clear(); e.Handled = true; }
            };
            _conta.VerticalAlignment = VerticalAlignment.Center; _conta.Margin = new Thickness(10, 0, 4, 0); _conta.TextWrapping = TextWrapping.NoWrap;
            _antes = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Cima, 11), "Anterior (Shift+Enter)", () => Achar(-1)); _depois = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Baixo, 11), "Próximo (Enter)", () => Achar(1));
            var topo = Kit.Colunas("*", "Auto", "Auto", "Auto"); topo.Margin = new Thickness(0, 0, 0, Tokens.Respiro);
            topo.Children.Add(_procura); topo.Children.Add(Kit.Em(_conta, 1)); topo.Children.Add(Kit.Em(_antes, 2)); topo.Children.Add(Kit.Em(_depois, 3));

            _texto = Kit.Estilo(new TextBox { SpellCheck = { IsEnabled = false }, UndoLimit = 200 }, "CaixaDeTexto");
            _texto.TextChanged += (_, __) => Mudou();
            _estado.HorizontalAlignment = HorizontalAlignment.Center; _estado.TextAlignment = TextAlignment.Center;
            _ler = Peca.Botao("BotaoPrincipal", "Executar OCR", null, () => PedirLeitura?.Invoke()); _ler.HorizontalAlignment = HorizontalAlignment.Center; _ler.Margin = new Thickness(0, 12, 0, 0);
            _vazio = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _estado, _ler } };

            _copiar = Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Copiar, "Copiar tudo"), null, Copiar);
            _voltar = Peca.Botao("BotaoLargo", "Desfazer correções", "Volta para o texto que o OCR leu", () => { if (_m.Atual is { } p) { p.TextoEditado = null; Atualizar(); _m.Mexeram(p); } });
            var baixo = Kit.Colunas("*", "Auto"); baixo.Margin = new Thickness(0, Tokens.Respiro, 0, 0);
            _voltar.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            baixo.Children.Add(_copiar); baixo.Children.Add(Kit.Em(_voltar, 1));
            Children.Add(topo); Children.Add(Kit.Em(_texto, 0, 1)); Children.Add(Kit.Em(_vazio, 0, 1)); Children.Add(Kit.Em(baixo, 0, 2));
            _m.LeituraMudou += Atualizar;
        }

        readonly StackPanel _vazio;

        public void Atualizar()
        {
            var p = _m.Atual;
            var t = p?.TextoEditado ?? (p?.Leitura is { } l ? TextLayout.Texto(l) : null);
            bool tem = t != null;
            _texto.Visibility = Peca.Se(tem); _vazio.Visibility = Peca.Se(!tem);
            _copiar.IsEnabled = _procura.IsEnabled = tem;
            _estado.Text = _m.Lendo ? "Lendo..." : p is { Erro: null } ? "Esta página ainda não foi lida." : "Abra um documento para ver o texto dele.";
            _ler.Visibility = Peca.Se(!_m.Lendo && p is { Erro: null });
            _voltar.Visibility = Peca.Se(p?.TextoEditado != null && p.Leitura != null);
            // o que a pessoa está digitando não é reescrito por baixo do cursor
            if (_de == p && (_texto.Text == (t ?? "") || _texto.Text.Replace("\r\n", "\n") == t)) return;
            _de = p;
            _pondo = true; _texto.Text = t ?? ""; _texto.ScrollToHome(); _pondo = false;
            Procurar(false);
        }

        void Mudou()
        {
            if (_pondo || _m.Atual is not { } p || p != _de) return;
            var t = _texto.Text.Replace("\r\n", "\n");
            // apagou a correção à mão: volta a ser o texto do OCR
            p.TextoEditado = p.Leitura != null && t == TextLayout.Texto(p.Leitura) ? null : t;
            _voltar.Visibility = Peca.Se(p.TextoEditado != null && p.Leitura != null);
            Procurar(false);
            _m.Mexeram(p);
        }

        // ---------------- pesquisar ----------------

        public void FocarPesquisa() { _procura.Focus(); _procura.SelectAll(); }

        void Procurar(bool ir)
        {
            _achados.Clear(); _qual = -1;
            var q = _procura.Text.Trim();
            if (q != "" && _texto.Visibility == Visibility.Visible)
            {
                // sem diferença de acento nem de maiúscula: "acao" acha "Ação"
                var c = System.Globalization.CultureInfo.GetCultureInfo("pt-BR").CompareInfo; var t = _texto.Text;
                for (int i = 0; i < t.Length && _achados.Count < 2000;)
                {
                    int a = c.IndexOf(t.AsSpan(i), q, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace, out int n);
                    if (a < 0) break;
                    _achados.Add(i + a); i += a + Math.Max(1, n); _tamanho = Math.Max(1, n);
                }
            }
            _antes.Visibility = _depois.Visibility = _conta.Visibility = Peca.Se(q != "");
            if (ir && _achados.Count > 0) Achar(1); else Contar();
        }
        int _tamanho;

        void Achar(int lado)
        {
            if (_achados.Count == 0) return;
            _qual = _qual < 0 ? (lado > 0 ? 0 : _achados.Count - 1) : (_qual + lado + _achados.Count) % _achados.Count;
            _texto.Select(_achados[_qual], _tamanho);
            int linha = _texto.GetLineIndexFromCharacterIndex(_achados[_qual]);
            if (linha >= 0) _texto.ScrollToLine(linha);
            Contar();
        }

        void Contar() => _conta.Text = _achados.Count == 0 ? "Nenhum" : $"{_qual + 1} / {_achados.Count}";

        void Copiar()
        {
            try { Clipboard.SetDataObject(_texto.Text, true); ((TextBlock)((StackPanel)_copiar.Content).Children[1]).Text = "Copiado"; Voltar(); }
            // outro programa está com a área de transferência presa
            catch (System.Runtime.InteropServices.COMException ex) { Falha.Registrar(ex); ((TextBlock)((StackPanel)_copiar.Content).Children[1]).Text = "Tente de novo"; Voltar(); }
        }

        async void Voltar() { await System.Threading.Tasks.Task.Delay(1600); ((TextBlock)((StackPanel)_copiar.Content).Children[1]).Text = "Copiar tudo"; }
    }
}
