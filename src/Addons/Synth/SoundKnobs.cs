using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Os ajustes do timbre que está sendo editado: Dinâmica, Reverberação, Ganho e Pedal ativo nos botões circulares do Utilo Sound, dois em cima e dois
    /// embaixo, na metade esquerda do cartão; na direita, Panorama e Afinação, cada um na altura de uma linha de botões. Valem nos dois sentidos: mexer muda o som na hora, e o que muda na janela do plugin aparece aqui.
    /// </summary>
    sealed class SoundKnobs : Grid
    {
        const double Lado = 72;
        readonly List<Ajustavel> _pecas = new();

        /// <param name="mudou">A pessoa mexeu: o ajuste e o valor, de 0 a 1.</param>
        public SoundKnobs(Action<Ajuste, double> mudou)
        {
            foreach (var l in new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), new GridLength(Card.Assunto), new GridLength(2, GridUnitType.Star) }) ColumnDefinitions.Add(new ColumnDefinition { Width = l });
            for (int l = 0; l < 2; l++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int i = 0;
            foreach (var (a, nome) in new[] { (Ajuste.Dinamica, "Dinâmica"), (Ajuste.Reverberacao, "Reverberação"), (Ajuste.Ganho, "Ganho"), (Ajuste.Pedal, "Pedal ativo") })
            {
                var c = new Circulo(a, nome, mudou) { Margin = new Thickness(0, i < 2 ? 0 : Card.Junto, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
                _pecas.Add(c); Children.Add(Kit.Em(c, i % 2, i / 2)); i++;
            }
            foreach (var (a, nome, linha) in new[] { (Ajuste.Panorama, "Panorama", 0), (Ajuste.Afinacao, "Afinação", 1) })
            {
                var b = new Barra(a, nome, mudou) { Margin = new Thickness(0, linha * Card.Junto, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                _pecas.Add(b); Children.Add(Kit.Em(b, 3, linha));
            }
        }

        /// <summary>O que o timbre em edição diz agora (nulo num ajuste: ele não deixa mexer nisso).</summary>
        /// <param name="outro">É outro timbre: o que a mão fazia antes não vale para ele.</param>
        public void Por(Func<Ajuste, (double Valor, string Texto, double Padrao)?> valores, bool outro) { foreach (var p in _pecas) p.Chegou(valores(p.Qual), outro); }

        abstract class Ajustavel : StackPanel
        {
            /// <summary>Depois de um arrasto, o plugin ainda responde aos valores do caminho: eles não puxam o botão de volta.</summary>
            static readonly TimeSpan Calma = TimeSpan.FromMilliseconds(300);
            readonly DispatcherTimer _depois = new(DispatcherPriority.Background) { Interval = Calma };
            readonly Action<Ajuste, double> _mudou; readonly string _nome;
            (double, string, double)? _espera; bool? _tem;
            public Ajuste Qual { get; }

            protected Ajustavel(Ajuste a, string nome, Action<Ajuste, double> mudou)
            {
                Qual = a; _nome = nome; _mudou = mudou;
                _depois.Tick += (_, _) => { if (NaMao) return; _depois.Stop(); if (_espera is { } v) { _espera = null; Mostrar(v.Item1, v.Item2, v.Item3); } };
                Unloaded += (_, _) => { _depois.Stop(); _espera = null; };
            }

            protected abstract bool NaMao { get; }
            protected virtual FrameworkElement ComDica => this;
            protected abstract void Mostrar(double v, string texto, double padrao);
            protected abstract void Texto(string dele);
            protected abstract void Ter(bool sim);

            protected void Mexeu(double v) { _depois.Stop(); _depois.Start(); _espera = null; _mudou(Qual, v); }

            public void Chegou((double Valor, string Texto, double Padrao)? v, bool outro)
            {
                if (outro) { _depois.Stop(); _espera = null; }
                if (_tem != v.HasValue)
                {
                    _tem = v.HasValue; IsEnabled = _tem.Value; Opacity = _tem.Value ? 1 : 0.4; Ter(_tem.Value);
                    Background = System.Windows.Media.Brushes.Transparent; ToolTipService.SetShowOnDisabled(ComDica, true);
                    Kit.Dica(ComDica, _nome, _tem.Value ? Explica(Qual) : Qual == Ajuste.Pedal ? "Com o Pedal em Nunca, a nota para quando a tecla sobe. Este tempo vale com o Pedal em Já ativo, em Sempre ou com o pedal do teclado apertado." : "O som escolhido não deixa mudar isso por fora da tela dele.");
                }
                if (v is not { } x) return;
                if (_depois.IsEnabled) { _espera = x; Texto(x.Texto); return; }
                Mostrar(x.Valor, x.Texto, x.Padrao);
            }

            static string Explica(Ajuste a) => a switch
            {
                Ajuste.Dinamica => "O quanto o som é forte e brilhante, do mais suave ao mais intenso. Arraste em volta do círculo, no sentido do relógio para aumentar, ou gire a roda do mouse. Dois cliques voltam ao valor de fábrica.",
                Ajuste.Reverberacao => "O tamanho da sala em volta do som. Arraste em volta do círculo ou gire a roda do mouse. Dois cliques voltam ao valor de fábrica.",
                Ajuste.Ganho => "O volume só deste timbre, para equilibrar uns com os outros. Arraste em volta do círculo ou gire a roda do mouse. Dois cliques voltam ao valor de fábrica.",
                Ajuste.Pedal => "Com o pedal ativo, quanto tempo a nota ainda soa depois que você solta a tecla, só neste timbre (cada um tem o seu). Vai de meio segundo a 8 segundos, e no fim da volta é Ilimitado: a nota dura o quanto o instrumento deixar. Ela termina do jeito natural dele, sem corte. Gire a roda do mouse ou arraste em volta do círculo.",
                Ajuste.Panorama => "Põe este timbre mais à esquerda ou mais à direita. Dois cliques voltam ao centro.",
                _ => "Sobe ou desce só um pouco este timbre, para combinar com outro instrumento. Dois cliques voltam ao afinado.",
            };
        }

        sealed class Circulo : Ajustavel
        {
            readonly CirculoDial _d; bool _vale = true;
            // o do pedal anda em segundos; um passo depois do maior é o sem limite
            const double DoPedal = Instrumento.MaiorPedal + 0.5;
            double Posicao(double v) => Qual == Ajuste.Pedal ? Instrumento.MenorPedal + v * Instrumento.MaiorPedal : v * 100;
            double Valor(double x) => Qual == Ajuste.Pedal ? Math.Max(0, x - Instrumento.MenorPedal) / Instrumento.MaiorPedal : x / 100;
            string Escrever(double x) => !_vale ? "–" : Qual != Ajuste.Pedal ? Math.Round(x) + "%" : x > Instrumento.MaiorPedal ? "Ilimitado" : Math.Max(Instrumento.MenorPedal, x).ToString("0.0", DialBase.PtBr) + " s";

            public Circulo(Ajuste a, string nome, Action<Ajuste, double> mudou) : base(a, nome, mudou)
            {
                _d = new CirculoDial(null, 0, a == Ajuste.Pedal ? DoPedal : 100) { Width = Lado, Height = Lado, Passo = a == Ajuste.Pedal ? 0.5 : 1, EmVolta = true, HorizontalAlignment = HorizontalAlignment.Center, Texto = Escrever };
                _d.Mudou += v => Mexeu(Valor(v));
                Children.Add(_d);
                Children.Add(new TextBlock { Text = nome, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, Card.Junto, 0, 0) });
            }

            protected override bool NaMao => _d.NaMao;
            // a dica é do próprio círculo: ele a fecha assim que o valor anda
            protected override FrameworkElement ComDica => _d;
            protected override void Mostrar(double v, string texto, double padrao) { _d.Padrao = Posicao(padrao); _d.Valor = Posicao(v); }
            protected override void Texto(string dele) { }
            protected override void Ter(bool sim) { _vale = sim; if (!sim) _d.Valor = 0; _d.Reescrever(); }
        }

        sealed class Barra : Ajustavel
        {
            readonly Slider _s; readonly TextBlock _valor; string _dele; double _padrao = 0.5;

            public Barra(Ajuste a, string nome, Action<Ajuste, double> mudou) : base(a, nome, mudou)
            {
                _valor = Kit.Fixos(Peca.Fraco()); _valor.TextWrapping = TextWrapping.NoWrap; _valor.TextAlignment = TextAlignment.Right; _valor.VerticalAlignment = VerticalAlignment.Bottom; _valor.Margin = new Thickness(4, 0, 0, 0);
                _s = Kit.Estilo(new Slider { Maximum = 1, Value = 0.5, LargeChange = 0.05, SmallChange = 0.01, Margin = new Thickness(-1, 2, -1, 0) }, "Deslizante");
                _s.ValueChanged += (_, e) => { Escrever(); if (!Equals(_s.Tag, "quieto")) Mexeu(e.NewValue); };
                // depois do clique, senão o segundo aperto levaria a bolinha para o ponteiro de novo
                _s.MouseDoubleClick += (_, e) => { if (e.ChangedButton == MouseButton.Left) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => _s.Value = _padrao); };
                var topo = Kit.Colunas("Auto", "*"); topo.Children.Add(new TextBlock { Text = nome, FontSize = 12 }); topo.Children.Add(Kit.Em(_valor, 1));
                Children.Add(topo); Children.Add(_s);
                Escrever();
            }

            void Escrever()
            {
                double v = _s.Value;
                if (Qual == Ajuste.Panorama) { int n = (int)Math.Round(Math.Abs(v - 0.5) * 200); _valor.Text = n == 0 ? "Centro" : (v < 0.5 ? "E " : "D ") + n + "%"; return; }
                int c = (int)Math.Round((v - 0.5) * 200);
                _valor.Text = _dele ?? (c == 0 ? "Afinado" : c.ToString("+0;-0") + " cents");
            }

            protected override bool NaMao => _s.IsMouseCaptureWithin;
            protected override void Mostrar(double v, string texto, double padrao) { _padrao = padrao; _dele = texto; Peca.Por(_s, v); Escrever(); }
            protected override void Texto(string dele) { _dele = dele; Escrever(); }
            protected override void Ter(bool sim) { if (!sim) { _dele = null; Peca.Por(_s, 0.5); Escrever(); } }
        }
    }
}
