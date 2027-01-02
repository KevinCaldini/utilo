using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>Configurações: o tema, o remapeamento e procurar os controles de novo.</summary>
    sealed class SettingsDrawer : Gaveta
    {
        readonly CheckBox _remapear, _fechada;
        static Preferencias P => GamepadProfileStore.Valor;

        public SettingsDrawer(GamepadViewModel m) : base(esquerda: true)
        {
            _remapear = Peca.Interruptor("Enviar teclas, cliques e mídia", P.Remapear, sim => { P.Remapear = sim; GamepadProfileStore.Touch(); m.Acertar(); }, out var l1);
            _fechada = Peca.Interruptor("Continuar com a janela fechada", P.ComAJanelaFechada, sim => { P.ComAJanelaFechada = sim; GamepadProfileStore.Touch(); m.Acertar(); }, out var l2);
            var nota = Peca.Fraco("Com a janela fechada, o Utilo só lê o controle se algum perfil mudar um botão, usar um analógico ou guardar uma cor de luz."); nota.Margin = new Thickness(0, 8, 0, 0); nota.LineHeight = 16.5;
            var procurar = Peca.Botao("BotaoLargo", "Procurar controles de novo", null, m.Procurar);
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            var topo = Topo("Configurações"); topo.Margin = new Thickness(16, 8, 8, 8);
            g.Children.Add(topo); g.Children.Add(Kit.Em(Peca.Rolagem(Peca.Pagina(Peca.Aparencia(), Peca.Cartao(Peca.Titulo("Remapeamento"), l1, l2, nota), Peca.Cartao(Peca.Titulo("Controles"), procurar))), 0, 1));
            Child = g;
        }

        protected override void Abrindo() => Atualizar();
        public override void Atualizar() { _remapear.IsChecked = P.Remapear; _fechada.IsChecked = P.ComAJanelaFechada; }
    }
}
