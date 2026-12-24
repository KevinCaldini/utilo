using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>O cartão de cima: a música, o modo de separação, os botões de tocar, o tom, a velocidade e exportar.</summary>
    sealed class ToolsCard : ContentControl
    {
        readonly TextBlock _nome, _agora, _total;
        readonly Button _trocar, _exportar;
        readonly RadioButton _duas, _quatro;
        readonly ButtonBase _tocar, _repetir, _voltar, _avancar;
        readonly Valor _tom, _velocidade;
        readonly BarraDeTempo _barra;
        readonly UIElement[] _soComMusica;

        public event Action PedirArquivo, Inicio, Tocar, Repetir;
        public event Action<int> Passo, Modo;
        public event Action<double> Ir;
        public event Action<int> Tom;
        public event Action<double> Velocidade;
        public event Action<FrameworkElement> Redefinir, Exportar;

        public ToolsCard()
        {
            Kit.Estilo(this, "SoundCard");
            var g = new Grid { Margin = new Thickness(16, 12, 16, 10) };
            foreach (var a in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.RowDefinitions.Add(new RowDefinition { Height = a });

            // ---- a música | 2 ou 4 faixas, exportar ----
            _nome = new TextBlock { FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 12, 1) };
            _trocar = Kit.Botao("BotaoDoCabecalho", null, null, () => PedirArquivo?.Invoke());
            _duas = FaixasTooltips.Duas(Metade("2 faixas", 2)); _quatro = FaixasTooltips.Quatro(Metade("4 faixas", 4));
            var modos = new Border { Child = Kit.Fila(_duas, _quatro), CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Height = 32, Margin = new Thickness(0, 0, 8, 0) };
            Cores.Pintar(modos, Border.BackgroundProperty, Tokens.Cartao); Cores.Pintar(modos, Border.BorderBrushProperty, Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
            _exportar = FaixasTooltips.Exportar(Kit.Botao("Caixa", Kit.Fila(Margem(Kit.Glifo("\uE896", 13), 0, 8), Kit.Meio("Exportar")), null, () => Exportar?.Invoke(_exportar)));
            var nota = Kit.Glifo("\uE8D6", 16); Cores.Pintar(nota, TextBlock.ForegroundProperty, Tokens.Acento);
            var linha = Kit.Colunas("Auto", "Auto", "Auto", "*", "Auto", "Auto");
            // o nome ocupa o que sobrar, sem empurrar "Trocar" para longe dele
            linha.ColumnDefinitions[1].Width = GridLength.Auto;
            linha.SizeChanged += (_, __) => _nome.MaxWidth = Math.Max(120, linha.ActualWidth - 440);
            linha.Children.Add(nota); linha.Children.Add(Kit.Em(_nome, 1)); linha.Children.Add(Kit.Em(_trocar, 2)); linha.Children.Add(Kit.Em(modos, 4)); linha.Children.Add(Kit.Em(_exportar, 5));
            g.Children.Add(linha);

            // ---- tempo | tocar | tom e velocidade ----
            _agora = Kit.Fixos(new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold });
            _total = Kit.Fixos(Cores.Pintar(new TextBlock { FontSize = 15 }, TextBlock.ForegroundProperty, Tokens.TextoFraco));
            var tempo = Kit.Fila(_agora, _total); tempo.HorizontalAlignment = HorizontalAlignment.Left;

            var inicio = FaixasTooltips.Inicio(Kit.Botao("BotaoDeTocar", Kit.Glifo(Icone.Anterior, 14), null, () => Inicio?.Invoke()));
            _voltar = Segurar(Kit.Glifo(Icone.Recuar, 15), -1); _avancar = Segurar(Kit.Glifo(Icone.Avancar, 15), 1);
            _tocar = FaixasTooltips.Tocar(Kit.Botao("BotaoDeTocar", Kit.Glifo(Icone.Tocar, 18), null, () => Tocar?.Invoke())); _tocar.Width = 52; _tocar.Height = 44;
            _repetir = FaixasTooltips.Repetir(Kit.Botao("BotaoDeTocar", Kit.Meio("A-B"), null, () => Repetir?.Invoke())); _repetir.Width = 48; _repetir.FontSize = 12; _repetir.FontWeight = FontWeights.SemiBold;
            var tocar = Kit.Fila(inicio, _voltar, _tocar, _avancar, _repetir); tocar.HorizontalAlignment = HorizontalAlignment.Center;

            _tom = new Valor("Tom", "o tom", "Um semitom", d => Tom?.Invoke(d)); FaixasTooltips.Tom(_tom.Caixa);
            _velocidade = new Valor("Velocidade", "a velocidade", "0,05x", d => Velocidade?.Invoke(d * 0.05)); FaixasTooltips.Velocidade(_velocidade.Caixa);
            _velocidade.Margin = new Thickness(14, 0, 10, 0);
            Button reset = null;
            reset = FaixasTooltips.Redefinir(Kit.Botao("PilulaCurta", Kit.Meio("Reset"), null, () => Redefinir?.Invoke(reset))); reset.Height = 28; reset.VerticalAlignment = VerticalAlignment.Bottom;
            var ajustes = Kit.Fila(_tom, _velocidade, reset); ajustes.HorizontalAlignment = HorizontalAlignment.Right;

            // os botões de tocar ficam no meio exato do cartão, não do que sobrar
            var meio = Kit.Colunas("*", "Auto", "*"); meio.VerticalAlignment = VerticalAlignment.Center;
            meio.Children.Add(tempo); meio.Children.Add(Kit.Em(tocar, 1)); meio.Children.Add(Kit.Em(ajustes, 2));
            g.Children.Add(Kit.Em(meio, 0, 1));

            _barra = new BarraDeTempo(); _barra.Ir += s => Ir?.Invoke(s);
            g.Children.Add(Kit.Em(_barra, 0, 2));
            Content = g;
            _soComMusica = new UIElement[] { _exportar, meio, _barra };
            Passos(); Musica(null, false); Trecho(false, false); Valores(0, 1); Escolher(FaixasSettings.Valor.Modo); Andar(0, 0);
        }

        static T Margem<T>(T el, double esq, double dir) where T : FrameworkElement { el.Margin = new Thickness(esq, 0, dir, 0); return el; }

        RadioButton Metade(string texto, int modo)
        {
            var r = Kit.Estilo(new RadioButton { Content = texto, GroupName = "Utilo.Faixas.Modo" }, "Metade");
            r.Click += (_, __) => Modo?.Invoke(modo);
            return r;
        }

        /// <summary>Anda uma vez no clique e, segurando, continua num ritmo firme.</summary>
        ButtonBase Segurar(object desenho, int lado)
        {
            var b = Kit.Estilo(new RepeatButton { Content = desenho, Delay = 400, Interval = 50 }, "BotaoDeTocar");
            b.Click += (_, __) => Passo?.Invoke(lado);
            return b;
        }

        // ---------------- o que mostrar ----------------

        public void Musica(string nome, bool pronta)
        {
            _nome.Text = nome ?? "Nenhuma música aberta"; _nome.ToolTip = nome;
            _nome.Opacity = nome == null ? 0.7 : 1;
            _trocar.Content = Kit.Meio(nome == null ? "Abrir" : "Trocar"); ((FrameworkElement)_trocar.Content).Height = double.NaN;
            _trocar.ToolTip = nome == null ? "Escolher uma música" : "Escolher outra música";
            foreach (var x in _soComMusica) { x.IsHitTestVisible = pronta; x.Opacity = pronta ? 1 : 0.4; }
        }

        public void Escolher(int modo) { _duas.IsChecked = modo == 2; _quatro.IsChecked = modo == 4; }
        public void Passos() { FaixasTooltips.Voltar(_voltar); FaixasTooltips.Avancar(_avancar); }
        public void Tocando(bool sim) => ((TextBlock)_tocar.Content).Text = sim ? Icone.Pausar : Icone.Tocar;
        /// <summary>A-B: apagado, só com o começo marcado (contorno e texto "A-") ou repetindo.</summary>
        public void Trecho(bool a, bool b) { _repetir.Tag = a ? "on" : null; ((TextBlock)_repetir.Content).Text = a && !b ? "A-" : "A-B"; }

        public void Valores(int tom, double velocidade)
        {
            _tom.Mostrar((tom > 0 ? "+" : tom < 0 ? "−" : "") + Math.Abs(tom) + " st", tom > -6, tom < 6);
            _velocidade.Mostrar(velocidade.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + "x", velocidade > 0.501, velocidade < 1.499);
        }

        long _q = -1, _t = -1;
        public void Andar(long quadro, long total)
        {
            if (quadro == _q && total == _t) return;
            _q = quadro; _t = total;
            _agora.Text = Tempo.Texto(quadro); _total.Text = " / " + Tempo.Texto(total);
            _barra.Andar((double)quadro / Som.Taxa, (double)total / Som.Taxa);
        }

        /// <summary>Nome em cima; embaixo, menos, o valor (que também anda com a roda) e mais.</summary>
        sealed class Valor : StackPanel
        {
            readonly TextBlock _v;
            readonly Button _menos, _mais;
            public ContentControl Caixa { get; }

            public Valor(string nome, string oque, string quanto, Action<int> andar)
            {
                _v = Kit.Estilo(new TextBlock(), "ValorDoLimitador");
                Caixa = Kit.Estilo(new ContentControl { Content = _v }, "CaixaDeRoda"); Caixa.Width = 62; Caixa.Height = 28;
                SmoothWheel.SetOwnWheel(Caixa, true);
                Caixa.MouseWheel += (_, e) => { e.Handled = true; andar(Math.Sign(e.Delta)); };
                _menos = FaixasTooltips.Menos(Kit.Botao("BotaoIcone", Kit.Glifo("\uE738", 11), null, () => andar(-1)), oque, quanto);
                _mais = FaixasTooltips.Mais(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Mais, 11), null, () => andar(1)), oque, quanto);
                var r = Kit.Texto(nome, "Rotulo"); r.Margin = new Thickness(0, 0, 0, 4);
                Children.Add(r); Children.Add(Kit.Fila(_menos, Margem(Caixa, 2, 2), _mais));
            }

            public void Mostrar(string v, bool menos, bool mais) { _v.Text = v; _menos.IsEnabled = menos; _mais.IsEnabled = mais; }
        }
    }
}
