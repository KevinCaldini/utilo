using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Utilo.Addons.Docs;
using Utilo.Addons.Rgb;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>Uma pergunta dentro do editor, com Cancelar e uma ação. Esc e o clique fora cancelam.</summary>
    sealed class Question : FloatingCard
    {
        readonly Action _enter;

        /// <param name="perde">O sim perde trabalho: o botão é vermelho e o Enter cancela.</param>
        public Question(string titulo, string texto, string acao, bool perde, Action faz) : base(400)
        {
            void Sim() { Sair(); faz(); }
            _enter = perde ? Sair : Sim;
            var nao = Peca.Botao("BotaoLargo", "Cancelar", null, Sair); var sim = Peca.Botao(perde ? "BotaoDescartar" : "BotaoPrincipal", acao, null, Sim); sim.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            foreach (var b in new[] { nao, sim }) { b.MinWidth = 92; b.Height = 32; }
            var pe = Kit.Fila(nao, sim); pe.HorizontalAlignment = HorizontalAlignment.Right; pe.Margin = new Thickness(0, 16, 0, 0);
            Conteudo = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = titulo, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) },
                    new TextBlock { Text = texto, FontSize = 12.5, LineHeight = 18, TextWrapping = TextWrapping.Wrap }, pe,
                },
            };
        }

        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.Key == Key.Enter) { e.Handled = true; _enter(); } }
    }
}
