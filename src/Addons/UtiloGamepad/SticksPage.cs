using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>Os dois analógicos ao vivo, com o desvio de cada um, e as folgas, a curva e o uso do que está escolhido.</summary>
    sealed class SticksPage : ConfigPage
    {
        readonly StickVisualizerControl _esq = new(), _dir = new();
        readonly TextBlock _desvioE, _desvioD;
        readonly Border _qual;
        readonly Slider _interna, _externa, _curva;
        readonly Button _uso;
        bool _direito;

        public SticksPage(UtiloGamepadView v) : base(v)
        {
            TextBlock D() { var t = Kit.Fixos(Nota("")); t.HorizontalAlignment = HorizontalAlignment.Center; return Abaixo(t, 6); }
            _desvioE = D(); _desvioD = D();
            var dois = Kit.Colunas("*", "16", "*"); dois.Children.Add(new StackPanel { Children = { _esq, _desvioE } }); dois.Children.Add(Kit.Em(new StackPanel { Children = { _dir, _desvioD } }, 2));
            _qual = Peca.Partes<bool>("Analogico", 2, sim => { _direito = sim; if (M.Selecionado is Botao.L3 or Botao.R3) M.Selecionar(sim ? Botao.R3 : Botao.L3); Atualizar(); }, (false, "Esquerdo", null), (true, "Direito", null));
            _interna = Barra("Zona morta interna", n => Mudar(a => a with { Interna = n }), out var c1, "Quanto o analógico anda perto do centro sem contar. Ponha um pouco acima do desvio.");
            _externa = Barra("Zona morta externa", n => Mudar(a => a with { Externa = n }), out var c2, "Quanto falta para o fim do curso quando já vale o máximo.");
            _curva = Barra("Curva de resposta", n => Mudar(a => a with { Curva = n }), out var c3, "Em 50% a resposta é reta. Abaixo, mais precisão perto do centro. Acima, chega mais rápido ao máximo.");
            _uso = Lista(null, s => { foreach (var (u, n) in Nomes.Usos) s.Item(n, Da.Uso == u, () => Mudar(a => a with { Uso = u })); });
            var rotulo = new TextBlock { Text = "O que ele controla", FontSize = 12.5 };
            var limite = Peca.Cartao(Peca.Titulo("Dentro dos jogos"), Nota("As zonas mortas e a curva valem aqui e quando o analógico move o mouse, rola a página ou aperta teclas. O jogo lê o analógico direto do controle e usa os ajustes dele."));
            Child = Peca.Rolagem(Peca.Pagina(Peca.Cartao(Peca.Titulo("Ao vivo"), dois), Peca.Cartao(_qual, c1, c2, c3, Abaixo(rotulo, 12), Abaixo(_uso)), limite));
        }

        Analogico Da => _direito ? M.Perfil.Direito : M.Perfil.Esquerdo;
        void Mudar(Func<Analogico, Analogico> faz) => M.Editar(p => { if (_direito) p.Direito = faz(p.Direito); else p.Esquerdo = faz(p.Esquerdo); });

        public override void Atualizar()
        {
            if (M.Selecionado is Botao.L3 or Botao.R3) _direito = M.Selecionado == Botao.R3;
            Peca.Marcar(_qual, _direito);
            var a = Da; Peca.Por(_interna, a.Interna); Peca.Por(_externa, a.Externa); Peca.Por(_curva, a.Curva);
            Escrever(_uso, Nomes.Usos.First(x => x.Uso == a.Uso).Nome);
            _esq.Ajustar(M.Perfil.Esquerdo, !_direito); _dir.Ajustar(M.Perfil.Direito, _direito);
        }

        public override void Viver(in Leitura l, bool vivo)
        {
            _esq.Por(l.Lx, l.Ly, vivo); _dir.Por(l.Rx, l.Ry, vivo);
            Texto(_desvioE, _esq, vivo); Texto(_desvioD, _dir, vivo);
        }

        static void Texto(TextBlock t, StickVisualizerControl v, bool vivo)
        {
            var x = !vivo ? "Sem controle" : v.Desvio is { } d ? d == 0 ? "Sem desvio" : $"Desvio de {d}%" : "Em movimento";
            if (t.Text != x) t.Text = x;
        }
    }
}
