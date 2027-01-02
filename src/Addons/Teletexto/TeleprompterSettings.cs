using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.DesligarPC;

namespace Utilo.Addons.Teletexto
{
    /// <summary>As opções do teleprompter. As mesmas aparecem nas Configurações do painel e na gaveta do próprio teleprompter, e uma acompanha a outra.</summary>
    sealed class OpcoesDoTeleprompter : StackPanel
    {
        static Ajustes A => TeletextoStore.Ajustes;
        readonly List<Action> _reler = new();
        readonly bool _noTeleprompter;
        bool _lendo;

        /// <param name="noTeleprompter">Sem dicas nem listas suspensas: são janelas à parte, e apareceriam na gravação.</param>
        public OpcoesDoTeleprompter(bool noTeleprompter)
        {
            _noTeleprompter = noTeleprompter;
            Grupo("Transparência",
                Regua("Fundo", 0, 100, 1, v => v + "%", () => A.Fundo, v => A.Fundo = v),
                Regua("Texto", 0, Ajustes.MaisTransparente, 1, v => v + "%", () => A.Texto, v => A.Texto = v),
                Regua("Geral", 0, Ajustes.MaisTransparente, 1, v => v + "%", () => A.Geral, v => A.Geral = v));
            Grupo("Leitura",
                Regua("Letra", 16, 96, 1, v => v + " px", () => A.Letra, v => A.Letra = v),
                Regua("Margens", 0, 35, 1, v => v + "%", () => A.Margem, v => A.Margem = v),
                Regua("Velocidade", Ritmo.MenorPadrao, Ritmo.MaiorPadrao, 1, v => v + "/min", () => A.Velocidade, v => A.Velocidade = v, "Linhas de texto por minuto. Com o teleprompter andando, a roda do mouse em cima dele também muda."),
                Chave("\uE8AB", "Espelhar", "Inverte o texto para ler refletido num vidro.", () => A.Espelhar, v => A.Espelhar = v));
            var voz = new List<UIElement> { Chave("\uE720", "Modo inteligente (Microfone)", "Anda enquanto você fala e espera quando você para. O som é analisado só neste PC, sem gravar nada, e o microfone é solto quando o teleprompter pausa ou fecha.", () => A.Voz, v => A.Voz = v) };
            if (!noTeleprompter) voz.Add(Microfone());
            Grupo("Voz", voz.ToArray());
            TeletextoStore.MudouAjuste += Reler;
            Unloaded += (_, __) => TeletextoStore.MudouAjuste -= Reler;
            Loaded += (_, __) => { TeletextoStore.MudouAjuste -= Reler; TeletextoStore.MudouAjuste += Reler; Reler(); };
        }

        void Reler() { _lendo = true; try { foreach (var r in _reler) r(); } finally { _lendo = false; } }

        void Grupo(string nome, params UIElement[] linhas)
        {
            var t = PecasDoPainel.Secao(nome); t.Margin = new Thickness(6, Children.Count == 0 && _noTeleprompter ? 2 : 12, 0, 8); Children.Add(t);
            var s = new StackPanel(); foreach (var l in linhas) s.Children.Add(l);
            var c = PecasDoPainel.Cartao(s); c.Margin = new Thickness(0); Children.Add(c);
        }

        Grid Regua(string nome, double de, double ate, double passo, Func<double, string> dizer, Func<double> ler, Action<double> por, string explica = null)
        {
            var g = Peca.Colunas(explica != null && !_noTeleprompter ? "104" : "80", "*", "58"); g.MinHeight = 38;
            var rotulo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { Peca.Texto(nome) } };
            if (explica != null && !_noTeleprompter) rotulo.Children.Add(PecasDoPainel.Explica(explica));
            g.Children.Add(rotulo);
            var valor = Peca.Texto("", 12, "#A8A8A8"); valor.HorizontalAlignment = HorizontalAlignment.Right;
            var s = new Slider { Minimum = de, Maximum = ate, TickFrequency = passo, SmallChange = passo, LargeChange = passo * 5, VerticalAlignment = VerticalAlignment.Center };
            s.SetResourceReference(StyleProperty, "Slider"); System.Windows.Automation.AutomationProperties.SetName(s, nome);
            void Mostrar() => valor.Text = dizer(Math.Round(s.Value));
            s.ValueChanged += (_, __) => { Mostrar(); if (_lendo) return; por(Math.Round(s.Value)); TeletextoStore.Ajustou(); };
            _reler.Add(() => { if (Math.Abs(s.Value - ler()) > 0.01) s.Value = ler(); Mostrar(); });
            g.Children.Add(Peca.Na(s, 1)); g.Children.Add(Peca.Na(valor, 2));
            return g;
        }

        Grid Chave(string glifo, string nome, string explica, Func<bool> ler, Action<bool> por)
        {
            var g = PecasDoPainel.Linha(glifo, nome, _noTeleprompter ? null : explica, out var lugar);
            var c = PecasDoPainel.Chave(ler(), sim => { if (_lendo) return; por(sim); TeletextoStore.Ajustou(); });
            System.Windows.Automation.AutomationProperties.SetName(c, nome);
            _reler.Add(() => c.IsChecked = ler());
            lugar.Child = c;
            return g;
        }

        FrameworkElement Microfone()
        {
            var lugar = new Border { Margin = new Thickness(0, 4, 0, 0), MinHeight = 36 };
            async void Encher()
            {
                var todos = new List<(string Id, string Nome)> { ("", "Microfone padrão do Windows") };
                todos.AddRange(await VoiceActivityService.Microfones());
                // o escolhido pode estar desligado agora: continua escolhido
                var atual = A.Microfone ?? ""; if (!todos.Any(m => m.Id == atual)) todos.Add((atual, "Microfone desconectado"));
                lugar.Child = new Lista(todos.ToArray(), atual, id => { A.Microfone = id.Length == 0 ? null : id; TeletextoStore.Ajustou(); });
            }
            lugar.Loaded += (_, __) => Encher();
            return lugar;
        }
    }

    /// <summary>As Configurações do painel: o tema e o teleprompter.</summary>
    sealed class PaginaDeAjustes : Pagina
    {
        public PaginaDeAjustes()
        {
            var p = new StackPanel();
            p.Children.Add(Aparencia.Secao(true));
            p.Children.Add(new OpcoesDoTeleprompter(false));
            Children.Add(Pecas.Rolagem(p));
        }
    }
}
