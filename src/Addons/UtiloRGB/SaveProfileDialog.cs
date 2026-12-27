using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>"Salvar no perfil", do Personalizado: pede o nome, que pode ficar em branco. Cancelar não muda nada.</summary>
    sealed class SaveProfileDialog : FloatingCard
    {
        /// <param name="automatico">O nome de quem não escreve nenhum: "Perfil 3".</param>
        /// <param name="salvar">Recebe o nome escrito; nulo: o automático.</param>
        public SaveProfileDialog(string automatico, Action<string> salvar) : base(440)
        {
            var nome = Kit.Estilo(new TextBox { Height = 34, MaxLength = Perfil.MaiorNome, FontSize = 13.5, Padding = new Thickness(10, 5, 10, 6), VerticalContentAlignment = VerticalAlignment.Center }, "FieldBox");
            // o nome automático fica à vista, apagado, até a primeira letra
            var dica = Peca.Fraco(automatico); dica.FontSize = 13.5; dica.IsHitTestVisible = false; dica.VerticalAlignment = VerticalAlignment.Center; dica.Margin = new Thickness(13, 0, 0, 1);
            nome.TextChanged += (_, __) => dica.Visibility = Peca.Se(nome.Text.Length == 0);
            void Pronto(string n) { Sair(); salvar(string.IsNullOrWhiteSpace(n) ? null : n.Trim()); }
            nome.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Pronto(nome.Text); } };
            Loaded += (_, __) => nome.Focus();

            var pe = Kit.Colunas("Auto", "*", "Auto", "8", "Auto"); pe.Margin = new Thickness(0, 16, 0, 0);
            Button B(string estilo, string texto, Action faz, int coluna) { var b = Peca.Botao(estilo, texto, null, faz); b.Height = 32; b.MinWidth = 92; pe.Children.Add(Kit.Em(b, coluna)); return b; }
            B("BotaoLargo", "Cancelar", Sair, 0);
            B("BotaoLargo", "Prosseguir sem nome", () => Pronto(null), 2);
            B("BotaoPrincipal", "Salvar", () => Pronto(nome.Text), 4);

            var rotulo = Peca.Fraco("Nome do perfil"); rotulo.Margin = new Thickness(0, 0, 0, 6);
            Conteudo = new StackPanel
            {
                Children = { new TextBlock { Text = "Salvar no perfil", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) }, rotulo, new Grid { Children = { nome, dica } }, pe },
            };
        }
    }
}
