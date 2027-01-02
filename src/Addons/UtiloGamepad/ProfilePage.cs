using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>Perfis: o que está em uso, a lista de todos e de qual controle ele é.</summary>
    sealed class ProfilePage : ConfigPage
    {
        readonly TextBox _nome;
        readonly Button _novo, _duplicar, _excluir, _prender;
        readonly StackPanel _lista = new();
        readonly TextBlock _dono;
        readonly CheckBox _sozinho;
        Perfil _mostrado;

        public ProfilePage(UtiloGamepadView v) : base(v)
        {
            _nome = Kit.Estilo(new TextBox { Height = 34, MaxLength = Perfil.MaiorNome, FontSize = 13, Padding = new Thickness(10, 5, 10, 6), VerticalContentAlignment = VerticalAlignment.Center }, "FieldBox");
            System.Windows.Automation.AutomationProperties.SetName(_nome, "Nome do perfil");
            _nome.LostKeyboardFocus += (_, _) => Renomear();
            _nome.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Keyboard.ClearFocus(); } else if (e.Key == Key.Escape) { e.Handled = true; _nome.Text = _mostrado?.Nome ?? ""; Keyboard.ClearFocus(); } };
            _novo = Peca.Botao("BotaoLargo", "Novo", "Um perfil em branco para este controle", () => Criar("Perfil", false));
            _duplicar = Peca.Botao("BotaoLargo", "Duplicar", "Uma cópia deste perfil", () => Criar(M.Perfil.Nome, true));
            _excluir = Peca.Botao("BotaoLargo", "Excluir", null, () => V.Excluir(M.Perfil));
            var acoes = Kit.Colunas("*", "8", "*", "8", "*"); acoes.Children.Add(_novo); acoes.Children.Add(Kit.Em(_duplicar, 2)); acoes.Children.Add(Kit.Em(_excluir, 4));

            _dono = Nota("");
            _prender = Peca.Botao("BotaoLargo", "", null, () => M.Prender(M.Perfil.Modelo == null || M.Perfil.Modelo != M.Atual?.Modelo));
            _sozinho = Peca.Interruptor("Carregar ao conectar", true, sim => M.Editar(p => p.Automatico = sim), out var linha);

            Child = Peca.Rolagem(Peca.Pagina(
                Peca.Cartao(Peca.Titulo("Em uso"), _nome, Abaixo(acoes)),
                Peca.Cartao(Peca.Titulo("Controle deste perfil"), _dono, Abaixo(_prender), Abaixo(linha)),
                Peca.Cartao(Peca.Titulo("Todos os perfis"), _lista)));
        }

        void Renomear() { if (_mostrado == null) return; M.Renomear(_mostrado, _nome.Text); _nome.Text = _mostrado.Nome; }

        void Criar(string nome, bool copiando) { if (M.Criar(nome, copiando) == null) V.Dizer($"O limite é de {Preferencias.MaximoDePerfis} perfis. Exclua um para criar outro.", true); else { _nome.Focus(); _nome.SelectAll(); } }

        public override void Atualizar()
        {
            var p = M.Perfil; var c = M.Demo ? null : M.Atual;
            if (_mostrado != p && _nome.IsKeyboardFocused) Renomear();
            if (_mostrado != p || !_nome.IsKeyboardFocused) _nome.Text = p.Nome;
            _mostrado = p;
            _excluir.IsEnabled = GamepadProfileStore.Valor.Perfis.Count > 1;
            bool dele = p.Modelo != null && p.Modelo == c?.Modelo;
            _dono.Text = p.Modelo != null ? $"Só do {p.ModeloNome ?? "controle"} ({p.Modelo})." : $"Serve a qualquer controle: {Nomes.Da(p.Familia)}.";
            ((TextBlock)_prender.Content).Text = dele || c == null && p.Modelo != null ? "Soltar deste controle" : c == null ? "Conecte um controle para prender" : $"Prender ao {c.Nome}";
            _prender.IsEnabled = c != null;
            _sozinho.IsChecked = p.Automatico;

            _lista.Children.Clear();
            foreach (var x in GamepadProfileStore.Valor.Perfis)
            {
                var g = new StackPanel { Children = { new TextBlock { Text = x.Nome, TextTrimming = TextTrimming.CharacterEllipsis } } };
                var sub = Peca.Fraco(x.Modelo != null ? $"{x.ModeloNome} ({x.Modelo})" : Nomes.Da(x.Familia)); sub.FontSize = 11; sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis; g.Children.Add(sub);
                _lista.Children.Add(Kit.Botao("LinhaMenu", g, null, () => M.UsarPerfil(x)));
                ((Button)_lista.Children[^1]).Tag = x == p ? "on" : null;
            }
        }
    }
}
