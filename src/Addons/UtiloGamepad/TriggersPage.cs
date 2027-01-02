using System;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>A pressão dos dois gatilhos, a folga de cada um e a vibração.</summary>
    sealed class TriggersPage : ConfigPage
    {
        readonly TextBlock _nomeE, _nomeD, _pressaoE, _pressaoD, _semMotor;
        readonly TriggerBar _barraE = new(), _barraD = new();
        readonly Slider _folgaE, _folgaD, _forca;
        readonly Button _testar;

        public TriggersPage(UtiloGamepadView v) : base(v)
        {
            StackPanel Lado(TriggerBar b, out TextBlock nome, out TextBlock pressao, FrameworkElement folga)
            {
                nome = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold }; pressao = Kit.Fixos(Peca.Fraco());
                var topo = Kit.Colunas("*", "Auto"); topo.Children.Add(nome); topo.Children.Add(Kit.Em(pressao, 1));
                return new StackPanel { Children = { topo, Abaixo(b, 6), folga } };
            }
            const string dica = "O gatilho só conta como apertado depois deste ponto, marcado na barra.";
            _folgaE = Barra("Zona morta", n => M.Editar(p => p.FolgaLt = n), out var c1, dica); _folgaD = Barra("Zona morta", n => M.Editar(p => p.FolgaRt = n), out var c2, dica);
            var esq = Lado(_barraE, out _nomeE, out _pressaoE, c1); var dir = Lado(_barraD, out _nomeD, out _pressaoD, c2);
            _forca = Barra("Intensidade", n => M.Editar(p => p.Vibracao = n), out var c3); c3.Margin = new Thickness();
            _testar = Kit.Botao("BotaoPrincipal", Kit.Meio("Testar vibração"), null, () => V.Vibrar()); _testar.Height = 34;
            _semMotor = Abaixo(Nota("Este controle não aceita vibração pelo Utilo."));
            var nota = Abaixo(Nota("Vale para o teste. Nos jogos, a força da vibração é a que o jogo mandar."));
            Child = Peca.Rolagem(Peca.Pagina(Peca.Cartao(esq), Peca.Cartao(dir), Peca.Cartao(Peca.Titulo("Vibração"), c3, Abaixo(_testar, 10), _semMotor, nota)));
        }

        public override void Atualizar()
        {
            var p = M.Perfil; var f = M.Familia;
            _nomeE.Text = Nomes.Inteiro(Botao.LT, f); _nomeD.Text = Nomes.Inteiro(Botao.RT, f);
            Peca.Por(_folgaE, p.FolgaLt); Peca.Por(_folgaD, p.FolgaRt); Peca.Por(_forca, p.Vibracao);
            _testar.IsEnabled = M.Atual is { Vibra: true };
            _semMotor.Visibility = Peca.Se(M.Atual is { Vibra: false });
        }

        public override void Viver(in Leitura l, bool vivo)
        {
            _barraE.Por(l.Lt, M.Perfil.FolgaLt); _barraD.Por(l.Rt, M.Perfil.FolgaRt);
            Texto(_pressaoE, l.Lt); Texto(_pressaoD, l.Rt);
        }
        static void Texto(TextBlock t, float v) { var x = Math.Round(v * 100) + "%"; if (t.Text != x) t.Text = x; }
    }
}
