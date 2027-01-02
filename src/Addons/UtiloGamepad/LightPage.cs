using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>A cor e o brilho da luz. Sem luz no controle, a página diz isso e os ajustes ficam apagados.</summary>
    sealed class LightPage : ConfigPage
    {
        static readonly Color DeInicio = Color.FromRgb(0x2F, 0x6B, 0xFF);
        readonly CoresProntas _prontas;
        readonly SeletorDeCor _livre;
        readonly Border _previa = new() { CornerRadius = Tokens.Raio, MinHeight = 34 };
        readonly Slider _brilho;
        readonly Button _padrao;
        readonly Border _sem, _cor, _luz;
        readonly TextBlock _porque;

        public LightPage(UtiloGamepadView v) : base(v)
        {
            _prontas = new CoresProntas(Por);
            _livre = new SeletorDeCor(_previa) { Height = 176 }; _livre.Mudou += Por;
            _brilho = Barra("Brilho", n => { M.Editar(p => p.Brilho = n); M.Acender(); }, out var c);
            _padrao = Peca.Botao("BotaoLargo", "Deixar como o controle quiser", null, () => { M.Editar(p => p.Luz = null); if (M.Atual != null && !M.Demo) V.Dizer("A cor de fábrica volta quando o controle for desligado e ligado."); });
            _porque = Nota("");
            _sem = Peca.Cartao(Peca.Titulo("Sem luz para ajustar"), _porque);
            _cor = Peca.Cartao(Peca.Titulo("Cor da luz"), _prontas, Abaixo(_livre, 12)); c.Margin = new Thickness();
            _luz = Peca.Cartao(c, Abaixo(_padrao, 10), Abaixo(Nota("Se o jogo ou o Steam mandar outra cor, vale a última. No Bluetooth, mudar a luz ou testar a vibração faz alguns jogos antigos pararem de ler o controle até ele ser religado.")));
            Child = Peca.Rolagem(Peca.Pagina(_sem, _cor, _luz));
        }

        void Por(Color c) { M.Editar(p => p.Luz = CorDoBotao.Texto(c)); M.Acender(); }

        public override void Atualizar()
        {
            bool tem = M.Atual?.Luz ?? M.Familia is Familia.DualSense or Familia.DualShock4;
            _sem.Visibility = Peca.Se(!tem);
            _porque.Text = M.Familia is Familia.DualSense or Familia.DualShock4 ? "Outro programa está usando este controle sozinho." : "A cor da luz só pode ser mudada no DualShock 4 e no DualSense.";
            _cor.IsEnabled = _luz.IsEnabled = tem; _cor.Opacity = _luz.Opacity = tem ? 1 : 0.4;
            var p = M.Perfil; var cor = CorDoBotao.Ler(p.Luz);
            _prontas.Marcar(cor); if (_livre.Cor != (cor ?? DeInicio)) _livre.Por(cor ?? DeInicio);
            _previa.Background = Tokens.Pincel(GamepadViewModel.CorDaLuz(p) ?? DeInicio); _previa.Opacity = cor == null ? 0.35 : 1;
            Peca.Por(_brilho, p.Brilho); _padrao.IsEnabled = p.Luz != null;
        }
    }
}
