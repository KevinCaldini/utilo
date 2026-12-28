using System;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>Como as teclas respondem: a força, o pedal e a transposição.</summary>
    sealed class TouchCard : Card
    {
        static readonly (CurvaDeToque Valor, string Nome, string Sub)[] Curvas =
        {
            (CurvaDeToque.Leve, "Leve", "Um toque fraco já sai forte"), (CurvaDeToque.Normal, "Normal", "Como o teclado manda"),
            (CurvaDeToque.Firme, "Firme", "É preciso apertar mais"), (CurvaDeToque.Fixa, "Fixa", "Todas iguais, para teclados que não sentem a força"),
        };
        static readonly (ModoDoPedal Valor, string Nome, string Sub)[] Pedais =
        {
            (ModoDoPedal.Pedal, "Do teclado", "Vale o pedal ligado no teclado"), (ModoDoPedal.JaAtivo, "Já ativo", "Para o piano ligado com o pé no pedal: as notas continuam, e pisar corta"), (ModoDoPedal.Ligado, "Sempre", "As notas continuam ao soltar as teclas"), (ModoDoPedal.Desligado, "Nunca", "O pedal é ignorado"),
        };
        readonly Button _curva, _pedal;

        public TouchCard(UtiloSynthView v) : base(v, "\uE815", "Toque", out var corpo)
        {
            _curva = Lista(Curvas, () => P.Curva, c => P.Curva = c); _pedal = Lista(Pedais, () => P.Pedal, m => P.Pedal = m);
            var tom = Peca.Barra("Transposição", -Preferencias.MaximoDeTom, Preferencias.MaximoDeTom, x => { P.Tom = (int)Math.Round(x); V.MudouToque(); }, out var linha,
                x => Math.Round(x) switch { 0 => "0", 1 => "+1 semitom", -1 => "-1 semitom", var n => n.ToString("+0;-0") + " semitons" });
            tom.TickFrequency = 1; tom.IsSnapToTickEnabled = true; tom.LargeChange = 1;
            Peca.Por(tom, P.Tom);
            linha.Margin = new Thickness(0, Assunto, 0, 0);
            Kit.Dica(linha, "Transposição", "Sobe ou desce tudo o que você toca, de semitom em semitom. 12 semitons são uma oitava. Dois cliques na barra voltam ao zero.");
            corpo.Children.Add(new StackPanel { Children = { Linha("Força das teclas", _curva, 0), Linha("Pedal", _pedal, Tokens.Respiro), linha } });
        }

        static Grid Linha(string nome, Button lista, double emCima)
        {
            var g = Kit.Colunas("*", "150"); g.Margin = new Thickness(0, emCima, 0, 0);
            g.Children.Add(new TextBlock { Text = nome, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center }); g.Children.Add(Kit.Em(lista, 1));
            return g;
        }

        Button Lista<T>((T Valor, string Nome, string Sub)[] itens, Func<T> qual, Action<T> escolhe)
        {
            Button b = null;
            b = Kit.Botao("Caixa", new TextBlock(), null, () => Suspensa.Abrir(b, 236, s =>
            {
                foreach (var (valor, nome, sub) in itens) s.Item(nome, Equals(valor, qual()), () => { escolhe(valor); V.MudouToque(); Atualizar(); }, sub);
            }, true));
            return b;
        }

        public override void Atualizar() { Escrever(_curva, Array.Find(Curvas, c => c.Valor == P.Curva).Nome); Escrever(_pedal, Array.Find(Pedais, m => m.Valor == P.Pedal).Nome); }
    }
}
