using System;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// O cartão da direita, na altura toda: as duas abas em cima, o que cada uma configura no meio, rolando, e embaixo, sempre à vista, a
    /// sincronização e os botões de aplicar e salvar.
    /// </summary>
    sealed class LightPanel : Border
    {
        readonly WorkspacePage _p;
        readonly RadioButton _simples, _sequencia;
        readonly Palco _palco = new();
        readonly SimplePanel _aSimples; readonly SequencePanel _aSequencia;
        readonly CheckBox _sincronizar;
        readonly Button _salvar;
        // voltar ao Modo Simples devolve o que estava escolhido nele
        TipoDeLuz _ultimo = TipoDeLuz.DaPeca;

        public LightPanel(WorkspacePage p)
        {
            _p = p; CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);
            var g = new Grid(); foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.RowDefinitions.Add(new RowDefinition { Height = h });

            var abas = Kit.Colunas("*", "*");
            _simples = Aba("Modo Simples", null, () => Trocar(false)); _sequencia = Aba("Modo Personalizado", "fim", () => Trocar(true));
            abas.Children.Add(_simples); abas.Children.Add(Kit.Em(_sequencia, 1)); g.Children.Add(abas);

            _aSimples = new SimplePanel(p); _aSequencia = new SequencePanel(p);
            g.Children.Add(Kit.Em(_palco, 0, 1));

            var pe = new StackPanel { Margin = new Thickness(12, 8, 12, 12) };
            _sincronizar = Peca.Interruptor("Sincronizar com todo o PC", true, p.Sincronizar, out var linha); pe.Children.Add(linha);
            var botoes = Kit.Colunas("*", "8", "*"); botoes.Margin = new Thickness(0, 8, 0, 0);
            botoes.Children.Add(Peca.Botao("BotaoPrincipal", "Aplicar efeito", null, p.Aplicar));
            _salvar = Peca.Botao("BotaoLargo", "Salvar no perfil", null, p.Salvar); botoes.Children.Add(Kit.Em(_salvar, 2));
            pe.Children.Add(botoes);
            var tudo = new StackPanel { Children = { Kit.Divisor(), pe } };
            g.Children.Add(Kit.Em(tudo, 0, 2));
            Child = g;
        }

        RadioButton Aba(string nome, string lado, Action abrir)
        {
            var b = Kit.Estilo(new RadioButton { Content = nome, Tag = lado, GroupName = "Utilo.RGB.Abas." + GetHashCode() }, "AbaDoCartao");
            b.Click += (_, __) => abrir();
            return b;
        }

        void Trocar(bool sequencia)
        {
            if (_p.Luz.Tipo == TipoDeLuz.Sequencia == sequencia) return;
            if (sequencia) _ultimo = _p.Luz.Tipo;
            _p.Mudar(l =>
            {
                l.Tipo = sequencia ? TipoDeLuz.Sequencia : _ultimo;
                // o exemplo só entra numa sequência vazia, e sai se ninguém mexeu nele
                if (sequencia && l.Etapas.Count == 0) l.Etapas = SequencePanel.Exemplo();
                else if (!sequencia && SequencePanel.EhExemplo(l)) l.Etapas = [];
            });
            Montar();
        }

        public void Montar()
        {
            bool s = _p.Luz.Tipo == TipoDeLuz.Sequencia;
            _simples.IsChecked = !s; _sequencia.IsChecked = s;
            if (s) _aSequencia.Montar(); else _aSimples.Montar();
            _palco.Trocar(s ? _aSequencia : _aSimples, _palco.Atual == null ? 0 : s ? 1 : -1);
            Rodape();
        }

        public void Rodape()
        {
            _sincronizar.IsChecked = _p.Cena.Sincronizar;
            _salvar.IsEnabled = !_p.EhPerfil || _p.TemRascunho;
        }
    }
}
