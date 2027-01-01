using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>O lado esquerdo: a ligação e a bateria, a demonstração e o controle desenhado no meio.</summary>
    sealed class StagePanel : Border
    {
        static readonly Color Verde = Color.FromRgb(0x5E, 0xD8, 0x7A), Cinza = Color.FromRgb(0x8A, 0x8A, 0x8A);
        readonly GamepadViewModel _m;
        readonly ControllerCanvasControl _controle = new();
        readonly Button _estado, _familia;
        readonly Ellipse _ponto = new() { Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock _ligacao = Kit.Meio(""), _carga = Kit.Fixos(Kit.Meio("")), _nome = Kit.Meio("");
        readonly TextBlock _pilha = Kit.Glifo("\uE83F", 16);
        readonly CheckBox _demo;
        readonly StackPanel _vazio;
        Bateria _bateria; bool _escreveu, _eraVivo;

        public event Action<Botao> Escolheu;

        public StagePanel(GamepadViewModel m)
        {
            _m = m;
            CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); Padding = new Thickness(12);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);

            _pilha.Margin = new Thickness(12, 0, 6, 0); _nome.Margin = new Thickness(12, 0, 0, 0); _nome.TextTrimming = TextTrimming.CharacterEllipsis; _nome.MaxWidth = 190;
            Cores.Pintar(_nome, TextBlock.ForegroundProperty, Tokens.TextoFraco);
            _estado = Kit.Botao("PilulaCurta", Kit.Fila(_ponto, _ligacao, _pilha, _carga, _nome), null, AbrirControles); _estado.Height = 30; _estado.HorizontalAlignment = HorizontalAlignment.Left;
            _familia = Kit.Botao("Caixa", new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }, "Controle da demonstração", AbrirFamilias); _familia.Width = 184; _familia.Height = 30; _familia.Margin = new Thickness(0, 0, 12, 0);
            _demo = Kit.Dica(Kit.Estilo(new CheckBox(), "Switch"), "Modo Demonstração", "Um controle de mentira que se mexe sozinho, para ver a tela sem nada ligado. Desliga quando um controle de verdade é conectado.");
            _demo.Click += (_, _) => m.Demonstrar(_demo.IsChecked == true);
            var rotulo = Kit.Meio("Modo Demonstração"); rotulo.FontSize = 12.5; rotulo.Margin = new Thickness(0, 0, 10, 0);
            var direita = Kit.Fila(_familia, rotulo, _demo); direita.HorizontalAlignment = HorizontalAlignment.Right;
            var topo = Kit.Colunas("*", "Auto"); topo.Children.Add(_estado); topo.Children.Add(Kit.Em(direita, 1));

            _controle.Faz = b => { var a = m.Perfil.Da(b); return a.Tipo switch { TipoDeAcao.Padrao => "Sem mudança", TipoDeAcao.Desativado => "Desativado no Utilo", _ => a.Envia ? "Envia " + Nomes.Da(a) : Nomes.Da(a) }; };
            _controle.Escolheu += b => Escolheu?.Invoke(b); _controle.Margin = new Thickness(4, 8, 4, 8);

            var titulo = new TextBlock { Text = "Nenhum controle conectado", FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            var texto = Peca.Fraco("Ligue pelo cabo USB, pelo Bluetooth ou pelo adaptador sem fio. Ele aparece aqui sozinho."); texto.Margin = new Thickness(0, 6, 0, 12); texto.TextAlignment = TextAlignment.Center;
            var ver = Peca.Botao("BotaoPrincipal", "Ver a demonstração", null, () => m.Demonstrar(true)); ver.HorizontalAlignment = HorizontalAlignment.Center; ver.Height = 34; ver.MinWidth = 168;
            _vazio = new StackPanel { Children = { titulo, texto, ver }, Margin = new Thickness(0, 0, 0, 12) };

            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(topo); g.Children.Add(Kit.Em(_controle, 0, 1)); g.Children.Add(Kit.Em(_vazio, 0, 2));
            Child = g;
        }

        // ---------------- listas ----------------

        void AbrirControles()
        {
            if (_m.Controles.Length == 0) return;
            Suspensa.Abrir(_estado, 264, s => { foreach (var c in _m.Controles) s.Item(c.Nome, !_m.Demo && c == _m.Atual, () => _m.Usar(c), $"{Nomes.Da(c.Ligacao)}, {c.Modelo}"); });
        }

        void AbrirFamilias() => Suspensa.Abrir(_familia, 232, s => { foreach (var (f, n) in Nomes.Familias) s.Item(n, f == _m.Familia, () => _m.Demonstrar(true, f)); });

        // ---------------- estado ----------------

        public void Atualizar()
        {
            bool vivo = _m.Vivo; var c = _m.Atual;
            _controle.Mostrar(_m.Familia, _m.Palhetas); _controle.Marcar(_m.Selecionado);
            if (vivo != _eraVivo || !_escreveu) _controle.BeginAnimation(OpacityProperty, new DoubleAnimation(vivo ? 1 : 0.6, Hover.Duracao));
            _eraVivo = vivo;
            _ligacao.Text = _m.Demo ? "Demonstração" : Nomes.Da(c?.Ligacao ?? Ligacao.Nenhuma);
            _nome.Text = _m.Demo ? "" : c?.Nome ?? ""; _nome.Visibility = Peca.Se(_nome.Text != "");
            Cores.Pintar(_ponto, Shape.FillProperty, _m.Demo ? Tokens.Acento : vivo ? Verde : Cinza);
            _demo.IsChecked = _m.Demo; _familia.Visibility = Peca.Se(_m.Demo); ((TextBlock)_familia.Content).Text = Nomes.Da(_m.Familia);
            _vazio.Visibility = Peca.Se(!vivo);
            _escreveu = false;
        }

        public void Viver(in Leitura l, Bateria b, bool vivo)
        {
            _controle.Atualizar(l, GamepadViewModel.CorDaLuz(_m.Perfil));
            if (b == _bateria && _escreveu) return;
            _bateria = b; _escreveu = true;
            bool tem = vivo && b.Carga != null;
            _pilha.Visibility = _carga.Visibility = Peca.Se(tem);
            if (b.Carga is { } n)
            {
                // os onze desenhos da bateria na fonte do Windows; o de cheia fica fora da sequência
                int i = (int)Math.Round(n / 10.0);
                _pilha.Text = ((char)(b.Carregando ? i >= 10 ? 0xEA93 : i == 9 ? 0xE83E : 0xE85A + i : i >= 10 ? 0xE83F : 0xE850 + i)).ToString(); _carga.Text = n + "%";
            }
            var q = _m.Atual;
            _estado.ToolTip = !vivo ? "Ligue um controle para começar" : tem ? b.Carregando ? "Carregando" : "Carga da bateria"
                : q is { Ligacao: Ligacao.Usb } ? "No cabo, este controle não informa a bateria" : q?.Familia is Familia.DualSense or Familia.DualShock4 ? "No Bluetooth, a bateria aparece depois de um teste de vibração ou de uma cor de luz" : "Este controle não informa a bateria";
        }

        public void Tremer(double forca, int ms) => _controle.Tremer(forca, ms);
    }
}
