using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Utilo.Addons.DesligarPC;

namespace Utilo.Addons.Teletexto
{
    /// <summary>Onde o cartão cabe e o que ele muda nas linhas, sem tela: dá para conferir por contas.</summary>
    static class ContasDoCartao
    {
        const double Vao = 6;

        /// <summary>
        /// Embaixo da linha, se couber até a borda de baixo. Senão, para cima dela. Se nem um nem outro (uma seleção alta), no lugar mais baixo que couber. A área começa logo
        /// depois da faixa de abas, e o cartão nunca sai dela: as abas ficam sempre livres.
        /// </summary>
        public static (double Y, bool ParaCima) Lugar(double topoDaLinha, double baseDaLinha, double alto, double area)
        {
            if (baseDaLinha + Vao + alto <= area) return (Math.Max(0, baseDaLinha + Vao), false);
            if (topoDaLinha - Vao - alto >= 0) return (Math.Min(topoDaLinha - Vao, area) - alto, true);
            return (Math.Max(0, area - alto), true);
        }

        /// <summary>
        /// As marcas de todas as linhas depois da mudança, sempre a partir das que havia quando o cartão abriu: encurtar o intervalo devolve às linhas que saíram dele o que
        /// elas tinham. "Daqui em diante" marca só a primeira linha.
        /// </summary>
        public static Marca[] Aplicar(IReadOnlyList<Marca> antes, int de, int ate, double? vel, bool emDiante, bool mexeuNaCor, string cor)
        {
            var r = antes.ToArray();
            if (vel is { } v)
            {
                // limpa primeiro, para saber que velocidade a linha teria sem a própria: a igual à padrão só fica escrita se alguma de cima ainda vale ali
                int fim = emDiante ? de : ate;
                for (int i = de; i <= fim; i++) r[i] = r[i] with { Vel = null, Aberta = false };
                var sem = Ritmo.PorLinha(r.Select(m => (m.Vel, m.Aberta)).ToArray());
                for (int i = de; i <= fim; i++) if (v != 1 || sem[i] != 1) r[i] = r[i] with { Vel = v, Aberta = emDiante };
            }
            if (mexeuNaCor) for (int i = de; i <= ate; i++) r[i] = r[i] with { Cor = cor };
            return r;
        }
    }

    /// <summary>
    /// O cartão que abre ao lado da linha: a velocidade dela, ou do intervalo, e o destaque. É um elemento da própria página (não uma janela): 8 px de canto, 12 px por dentro,
    /// borda de 1 px e sombra nenhuma. O que muda vale na hora.
    /// </summary>
    sealed class CartaoDaLinha : Border
    {
        public const double Largura = 304;
        readonly Marca[] _antes; readonly Action<Marca[]> _aplicar;
        readonly Slider _vel; readonly TextBlock _titulo, _valor; readonly CampoNumero _de, _ate; readonly StackPanel _partes = new(); readonly Border _escopo = new(); readonly UIElement _textoAte;
        readonly List<(string Cor, Border Anel)> _cores = new();
        readonly System.Windows.Threading.DispatcherTimer _espera = new() { Interval = TimeSpan.FromMilliseconds(140) };
        bool _mexeu, _emDiante, _mexeuNaCor, _pronto, _pendente; string _cor;

        public int De => _de.Valor - 1;
        public int Ate => _emDiante ? De : _ate.Valor - 1;
        /// <summary>O intervalo mudou pelos números: a margem acompanha.</summary>
        public event Action Intervalo;

        /// <param name="padrao">Linhas por minuto da velocidade padrão, para dizer quanto dá a desta.</param>
        public CartaoDaLinha(Marca[] linhas, int de, int ate, double padrao, Action<Marca[]> aplicar)
        {
            _antes = linhas; _aplicar = aplicar;
            var primeira = linhas[de];
            double vale = Ritmo.PorLinha(linhas.Select(m => (m.Vel, m.Aberta)).ToArray())[de];
            _emDiante = de == ate && primeira.Aberta; _cor = primeira.Cor;

            Width = Largura; Padding = new Thickness(12); CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); this.Borda = Bordas.Janela; Background = Peca.Cor("#2C2C2C"); Cursor = Cursors.Arrow;
            UseLayoutRounding = true; SnapsToDevicePixels = true;

            var cab = Peca.Colunas("*", "Auto"); cab.MinHeight = 24;
            _titulo = Peca.Texto(""); _titulo.FontWeight = FontWeights.SemiBold; cab.Children.Add(_titulo);
            var fechar = Peca.BotaoDeIcone("\uE8BB", 9, "Fechar", () => Fechar?.Invoke()); fechar.Width = fechar.Height = 24; fechar.Margin = new Thickness(8, -2, -4, -2); cab.Children.Add(Peca.Na(fechar, 1));
            _partes.Children.Add(cab);

            // ---- velocidade ----
            var linha = Peca.Colunas("Auto", "*"); linha.Margin = new Thickness(0, 10, 0, 2);
            linha.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { Peca.Texto("Velocidade"), PecasDoPainel.Explica("Quantas vezes a velocidade padrão. Num intervalo, a linha seguinte já volta à velocidade padrão.") } });
            _valor = Peca.Texto("", 12, "#A8A8A8"); _valor.HorizontalAlignment = HorizontalAlignment.Right; linha.Children.Add(Peca.Na(_valor, 1)); _partes.Children.Add(linha);
            _vel = new Slider { Minimum = Ritmo.Menor, Maximum = Ritmo.Maior, TickFrequency = Ritmo.Passo, SmallChange = Ritmo.Passo, LargeChange = Ritmo.Passo * 4, Value = vale, Margin = new Thickness(-2, 0, -2, 0) };
            _vel.SetResourceReference(StyleProperty, "Slider"); System.Windows.Automation.AutomationProperties.SetName(_vel, "Velocidade da linha"); _partes.Children.Add(_vel);
            void Dizer() => _valor.Text = $"{Ritmo.Vezes(_vel.Value)}  ·  {Ritmo.PorMinuto(padrao * _vel.Value)}";
            _vel.ValueChanged += (_, __) => { Dizer(); _mexeu = true; Depois(); };
            Dizer();

            // ---- onde vale ----
            _escopo.Margin = new Thickness(0, 8, 0, 0); _escopo.Child = PecasDoPainel.Escolha(new[] { ("so", "Só estas linhas"), ("segue", "Daqui em diante") }, _emDiante ? "segue" : "so", q => { _emDiante = q == "segue"; Acertar(); _mexeu |= _vel.Value != 1; Agora(); });
            _escopo.HorizontalAlignment = HorizontalAlignment.Left; _partes.Children.Add(_escopo);
            var faixa = Peca.Colunas("Auto", "*", "Auto", "*"); faixa.Margin = new Thickness(0, 10, 0, 0);
            _de = new CampoNumero(1, linhas.Length, de + 1, "Primeira linha"); _ate = new CampoNumero(1, linhas.Length, ate + 1, "Última linha");
            var a = Peca.Texto("De linha", 12.5, "#C8C8C8"); a.Margin = new Thickness(0, 0, 10, 0); var b = Peca.Texto("até linha", 12.5, "#C8C8C8"); b.Margin = new Thickness(10, 0, 10, 0); _textoAte = b;
            faixa.Children.Add(a); faixa.Children.Add(Peca.Na(_de, 1)); faixa.Children.Add(Peca.Na(b, 2)); faixa.Children.Add(Peca.Na(_ate, 3)); _partes.Children.Add(faixa);
            _de.Mudou += () => { if (!_pronto || _de.Invalido) return; if (_ate.Valor < _de.Valor) _ate.Valor = _de.Valor; Mudou(); };
            _ate.Mudou += () => { if (!_pronto || _ate.Invalido) return; if (_ate.Valor < _de.Valor) _de.Valor = _ate.Valor; Mudou(); };

            // ---- destaque ----
            _partes.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 12, 0, 10), Risco = Bordas.Divisor });
            _partes.Children.Add(Peca.Texto("Destaque"));
            var cores = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-4, 8, -4, 0) };
            cores.Children.Add(Bolinha(null, "Sem destaque"));
            foreach (var (nome, cor) in Paleta.Prontas) cores.Children.Add(Bolinha(cor, nome));
            _partes.Children.Add(cores);

            Child = _partes; MarcarCor(); Acertar(); _pronto = true;
            _espera.Tick += (_, __) => Agora();
        }

        public event Action Fechar;

        Border Bolinha(string cor, string nome)
        {
            FrameworkElement dentro = cor == null
                ? new Grid { Children = { new Ellipse { StrokeThickness = 1, Contorno = Bordas.Controle }, PecasDoPainel.Glifo("\uE711", 8, Peca.Cor("#C8C8C8")) } }
                : new Ellipse { Fill = Peca.Fixa(Paleta.De(cor)) };
            var anel = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(2), Padding = new Thickness(2), Child = dentro, ToolTip = nome };
            System.Windows.Automation.AutomationProperties.SetName(anel, nome);
            _cores.Add((cor, anel));
            return Peca.Clicavel(anel, () => Peca.Nada, "#40FFFFFF", () => { _cor = cor; _mexeuNaCor = true; MarcarCor(); Agora(); });
        }

        void MarcarCor() { foreach (var (cor, anel) in _cores) if (cor == _cor) anel.Borda = Bordas.Escolhida; else anel.BorderBrush = Brushes.Transparent; }

        void Acertar()
        {
            _textoAte.Visibility = _ate.Visibility = _emDiante ? Visibility.Hidden : Visibility.Visible;
            int de = _de.Valor, ate = _emDiante ? de : _ate.Valor;
            _titulo.Text = _emDiante ? $"Da linha {de} em diante" : de == ate ? $"Linha {de}" : $"Linhas {de} a {ate}";
        }

        void Mudou() { Acertar(); _mexeu |= _vel.Value != 1; _mexeuNaCor |= _cor != null; Depois(); Intervalo?.Invoke(); }

        // arrastando, a mudança entra no texto quando a mão para: cada uma é um passo do desfazer
        void Depois() { if (!_pronto) return; _pendente = true; _espera.Stop(); _espera.Start(); }
        void Agora() { _espera.Stop(); _pendente = false; if (_mexeu || _mexeuNaCor) _aplicar(ContasDoCartao.Aplicar(_antes, De, _emDiante ? De : _ate.Valor - 1, _mexeu ? Ritmo.Certa(_vel.Value) : null, _emDiante, _mexeuNaCor, _cor)); }

        /// <summary>Vai sair da tela: o que ainda esperava a mão parar entra já.</summary>
        public void Terminar() { if (_pendente) Agora(); _espera.Stop(); }

        /// <summary>Surge do lado da linha: de cima para baixo, ou de baixo para cima.</summary>
        public void Entrar(bool paraCima)
        {
            var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
            var t = new TranslateTransform(); RenderTransform = t;
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)) { EasingFunction = suave });
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(paraCima ? 6 : -6, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = suave });
        }
    }
}
