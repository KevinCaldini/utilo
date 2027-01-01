using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>Configurações: o tema, a conexão com o OpenRGB e o que abre com o Windows.</summary>
    sealed class SettingsDrawer : Gaveta
    {
        readonly UtiloRgbView _v;
        readonly PilulaDoEstado _estado = new();
        readonly TextBlock _pecas = Peca.Fraco(), _rapida = Peca.Fraco();
        readonly CheckBox _inicio, _abrir, _ram;
        readonly FrameworkElement _linhaRam;
        readonly Button _programa, _energia;

        public SettingsDrawer(UtiloRgbView v) : base(esquerda: true)
        {
            _v = v;
            _pecas.Margin = new Thickness(0, 6, 0, 0); _pecas.LineHeight = 17;
            _programa = Peca.Botao("BotaoLargo", "", null, _v.AbrirOpenRgb);
            var tentar = Peca.Botao("BotaoLargo", "Procurar peças", null, _v.TentarDeNovo);
            var botoes = Kit.Colunas("*", "8", "*"); botoes.Margin = new Thickness(0, 10, 0, 0); botoes.Children.Add(_programa); botoes.Children.Add(Kit.Em(tentar, 2));

            _inicio = Peca.Interruptor("Abrir o Utilo com o Windows", false, s => { if (OpenRgbApp.PodeLigarInicio) OpenRgbApp.ComWindows = s; }, out var linha);
            _abrir = Peca.Interruptor("Abrir também o OpenRGB", false, s => { RgbProfileStorage.Valor.AbrirOpenRgb = s; RgbProfileStorage.Touch(); }, out var linha2);
            _ram = Peca.Interruptor("Detectar a memória RAM automaticamente", false, _v.DetectarRam, out _linhaRam); _linhaRam.Margin = new Thickness(0, 8, 0, 0);
            _linhaRam.ToolTip = Kit.Dica("Detectar a memória RAM automaticamente", "O Windows pede a sua permissão uma vez. Depois disso, o OpenRGB abre como administrador sem perguntar.");
            linha.Visibility = Peca.Se(OpenRgbApp.PodeLigarInicio);
            _rapida.Margin = new Thickness(0, 6, 0, 0);
            _energia = Peca.Botao("BotaoLargo", "Opções de energia", null, OpenRgbApp.AbrirEnergia); _energia.Margin = new Thickness(0, 10, 0, 0);

            var p = Peca.Pagina(Peca.Aparencia(), Peca.Cartao(Peca.Titulo("OpenRGB"), _estado, _pecas, _linhaRam, botoes), Peca.Cartao(Peca.Titulo("Início com o Windows"), linha, linha2, _rapida, _energia));
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            var topo = Topo("Configurações"); topo.Margin = new Thickness(16, 8, 8, 8);
            g.Children.Add(topo); g.Children.Add(Kit.Em(Peca.Rolagem(p), 0, 1));
            Child = g;
        }

        protected override void Abrindo() { Atualizar(); _v.Conferir(); }

        public override void Atualizar()
        {
            var e = _v.Estado; var prog = _v.Programa;
            _estado.Atualizar(e);
            _pecas.Text = e.Pc.Aparelhos.Count == 0 ? "Endereço: localhost, porta 6742" : string.Join("\n", e.Pc.Aparelhos.Select(a => $"{a.Nome} ({a.Leds} LEDs)"));
            _programa.Content = Kit.Meio(_v.Instalando != null ? "Instalando…" : prog?.Exe != null ? "Abrir o OpenRGB" : OpenRgbInstaller.Serve ? "Instalar o OpenRGB" : "Baixar o OpenRGB");
            _programa.IsEnabled = _v.Instalando == null && prog is not (null or { Aberto: true }) && !e.Pronto;
            _inicio.IsChecked = OpenRgbApp.ComWindows; _abrir.IsChecked = RgbProfileStorage.Valor.AbrirOpenRgb;
            // como serviço do Windows ele já alcança a memória, e não há o que ligar
            _linhaRam.Visibility = Peca.Se(OpenRgbApp.PodeAutorizar && prog is { Exe: not null, Servico: false }); _ram.IsChecked = prog?.Autorizado == true;
            bool? r = prog?.InicioRapido;
            _rapida.Text = prog?.Servico == true ? (prog.PawnIo ? "O OpenRGB já abre com o Windows, como serviço, e alcança a memória RAM sem pedir permissão. " : "O OpenRGB já abre com o Windows, como serviço. ") + Rapida(r) : Rapida(r);
            _energia.Visibility = Peca.Se(r != true);
        }

        static string Rapida(bool? r) => r switch { true => "A Inicialização rápida do Windows está ligada.", false => "A Inicialização rápida do Windows está desligada: a cor de fábrica aparece por mais tempo ao ligar o PC.", _ => "Não deu para ler a Inicialização rápida do Windows." };
    }
}
