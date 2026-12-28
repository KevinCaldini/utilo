using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// As barras dos controles do plugin, embaixo do som. Valem nos dois sentidos: arrastar muda o som na hora, e o que a pessoa mexe na janela do
    /// plugin ou no teclado aparece aqui. Dois cliques voltam ao valor de fábrica.
    /// </summary>
    sealed class PluginControls : UniformGrid
    {
        /// <summary>Cabem duas linhas embaixo do som: até dois controles, um por linha; depois, duas ou três colunas.</summary>
        const int Linhas = 2;
        readonly Action<uint, double> _mudou;
        readonly List<Linha> _linhas = new();
        IReadOnlyList<ControleDoPlugin> _de = Array.Empty<ControleDoPlugin>();

        public PluginControls(Action<uint, double> mudou) { _mudou = mudou; VerticalAlignment = VerticalAlignment.Top; }

        /// <summary>Os controles deste plugin; os mesmos de antes, nada é refeito.</summary>
        public void Mostrar(IReadOnlyList<ControleDoPlugin> l)
        {
            if (_de.SequenceEqual(l)) return;
            _de = l; _linhas.Clear(); Children.Clear();
            Columns = Math.Max(1, (l.Count + Linhas - 1) / Linhas);
            for (int i = 0; i < l.Count; i++)
            {
                // o vão entre as colunas é repartido por igual, para todas as barras ficarem do mesmo tamanho
                double vao = Card.Assunto, parte = vao / Columns; int c = i % Columns;
                var x = new Linha(l[i], _mudou) { Margin = new Thickness(c * parte, Card.Junto, vao - parte - c * parte, 0) };
                _linhas.Add(x); Children.Add(x);
            }
        }

        /// <summary>O que o plugin diz agora.</summary>
        public void Por(Func<uint, (double Valor, string Texto)?> valores) { foreach (var x in _linhas) if (valores(x.Id) is { } v) x.Por(v.Valor, v.Texto); }

        sealed class Linha : StackPanel
        {
            /// <summary>Depois de um arrasto, o plugin ainda responde aos valores do caminho: eles não puxam a bolinha de volta.</summary>
            static readonly TimeSpan Calma = TimeSpan.FromMilliseconds(300);
            readonly ControleDoPlugin _c; readonly Slider _s; readonly TextBlock _valor;
            readonly DispatcherTimer _depois = new(DispatcherPriority.Background) { Interval = Calma };
            (double, string)? _espera; string _texto = "";
            public uint Id => _c.Id;

            public Linha(ControleDoPlugin c, Action<uint, double> mudou)
            {
                _c = c;
                _valor = Kit.Fixos(Peca.Fraco()); _valor.TextAlignment = TextAlignment.Right; _valor.Margin = new Thickness(4, 0, 0, 0);
                _s = Kit.Estilo(new Slider { Maximum = 1, LargeChange = 0.05, SmallChange = 0.01, Margin = new Thickness(-1, 2, -1, 0) }, "Deslizante");
                if (c.Passos > 0) { _s.TickFrequency = 1.0 / c.Passos; _s.IsSnapToTickEnabled = true; }
                _s.ValueChanged += (_, e) =>
                {
                    _valor.Text = _c.Escrever(e.NewValue, SemUnidade ? null : _texto);
                    if (Equals(_s.Tag, "quieto")) return;
                    _depois.Stop(); _depois.Start();
                    mudou(c.Id, e.NewValue);
                };
                _depois.Tick += (_, _) => { if (_s.IsMouseCaptureWithin) return; _depois.Stop(); if (_espera is { } v) { _espera = null; Por(v.Item1, v.Item2); } };
                Unloaded += (_, _) => _depois.Stop();
                // depois do clique, senão o segundo aperto levaria a bolinha para o ponteiro de novo
                _s.MouseDoubleClick += (_, e) => { if (e.ChangedButton == MouseButton.Left) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => _s.Value = c.Padrao); };
                var topo = Kit.Colunas("*", "Auto");
                topo.Children.Add(new TextBlock { Text = c.Nome, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis }); topo.Children.Add(Kit.Em(_valor, 1));
                Children.Add(topo); Children.Add(_s);
                _valor.Text = c.Escrever(0, null);
            }

            /// <summary>O valor lido é o próprio número: dá para escrevê-lo sem esperar a resposta do plugin.</summary>
            bool SemUnidade => _c.Unidade.Length == 0 && _c.Escrever(_ultimo, _texto).EndsWith('%');
            double _ultimo;

            public void Por(double v, string texto)
            {
                if (_depois.IsEnabled)
                {
                    _espera = (v, texto);
                    // o texto do plugin para o ponto em que a bolinha está já pode aparecer
                    if (Math.Abs(v - _s.Value) < 0.005) { _texto = texto; _ultimo = v; _valor.Text = _c.Escrever(v, texto); }
                    return;
                }
                _texto = texto; _ultimo = v;
                Peca.Por(_s, v); _valor.Text = _c.Escrever(v, texto);
            }
        }
    }
}
