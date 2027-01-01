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
            (CurvaDeToque.Leve, "Leve", "Um toque fraco já sai forte"), (CurvaDeToque.Normal, "Normal", "Do bem suave ao bem forte"),
            (CurvaDeToque.Firme, "Firme", "É preciso apertar mais"), (CurvaDeToque.Fixa, "Fixa", "Todas iguais, para teclados que não sentem a força"),
        };
        static readonly (ModoDoPedal Valor, string Nome, string Sub)[] Pedais =
        {
            (ModoDoPedal.Pedal, "Do teclado", "Vale o pedal ligado no teclado"), (ModoDoPedal.JaAtivo, "Já ativo", "Para o piano ligado com o pé no pedal: as notas continuam, e pisar corta"), (ModoDoPedal.Ligado, "Sempre", "As notas continuam ao soltar as teclas"), (ModoDoPedal.Desligado, "Nunca", "O pedal é ignorado"),
        };
        readonly Button _curva, _pedal, _niveis;

        public TouchCard(UtiloSynthView v) : base(v, "\uE815", "Toque", out var corpo)
        {
            _curva = Lista(Curvas, () => P.Curva, c => P.Curva = c); _pedal = Lista(Pedais, () => P.Pedal, m => P.Pedal = m);
            _niveis = Kit.Botao("BotaoDeIcone", Kit.Glifo("\uE9E9", 14), null, () => Suspensa.Abrir(_niveis, 268, Niveis));
            _niveis.Margin = new Thickness(6, 0, 0, 0); ToolTipService.SetShowOnDisabled(_niveis, true);
            Kit.Dica(_niveis, "Níveis de força", "Com que força sai cada faixa do toque: a baixa, a média e a alta. Baixe a primeira se o toque mais leve ainda sai alto. Não vale para a força Fixa.");
            var tom = Peca.Barra("Transposição", -Preferencias.MaximoDeTom, Preferencias.MaximoDeTom, x => { P.Tom = (int)Math.Round(x); V.MudouToque(); }, out var linha,
                x => Math.Round(x) switch { 0 => "0", 1 => "+1 semitom", -1 => "-1 semitom", var n => n.ToString("+0;-0") + " semitons" });
            tom.TickFrequency = 1; tom.IsSnapToTickEnabled = true; tom.LargeChange = 1;
            Peca.Por(tom, P.Tom);
            linha.Margin = new Thickness(0, Assunto, 0, 0);
            Kit.Dica(linha, "Transposição", "Sobe ou desce tudo o que você toca, de semitom em semitom. 12 semitons são uma oitava. Dois cliques na barra voltam ao zero.");
            corpo.Children.Add(new StackPanel { Children = { Linha("Força das teclas", _curva, 0, _niveis), Linha("Pedal", _pedal, Tokens.Respiro), linha } });
        }

        static Grid Linha(string nome, Button lista, double emCima, Button junto = null)
        {
            var g = Kit.Colunas("*", "150"); g.Margin = new Thickness(0, emCima, 0, 0);
            var f = Kit.Fila(new TextBlock { Text = nome, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center }); if (junto != null) f.Children.Add(junto);
            g.Children.Add(f); g.Children.Add(Kit.Em(lista, 1));
            return g;
        }

        /// <summary>As três faixas do toque, cada uma com a força em que sai. Uma nunca passa da de cima: ela a empurra.</summary>
        void Niveis(Suspensa s)
        {
            var barras = new Slider[3]; Button padrao = null;
            NiveisDeForca Agora() => P.Niveis ?? NiveisDeForca.DeFabrica;
            void Por(NiveisDeForca n) { P.Niveis = n == NiveisDeForca.DeFabrica ? null : n; V.MudouToque(); Mostrar(); }
            void Mostrar() { var n = Agora(); foreach (var (b, v) in new[] { (barras[0], n.Baixa), (barras[1], n.Media), (barras[2], n.Alta) }) if (!b.IsMouseCaptureWithin) Peca.Por(b, v); padrao.IsEnabled = P.Niveis != null; }
            padrao = Peca.Botao("BotaoLargo", "Restaurar padrão", null, () => Por(NiveisDeForca.DeFabrica));
            s.Titulo("Níveis de força");
            string[] nomes = { "Baixa (toque suave)", "Média (toque normal)", "Alta (toque forte)" };
            for (int i = 0; i < 3; i++)
            {
                int q = i;
                barras[i] = Peca.Barra(nomes[i], 1, 100, x =>
                {
                    int v = (int)Math.Round(x); var n = Agora();
                    Por(q == 0 ? new(v, Math.Max(v, n.Media), Math.Max(v, n.Alta)) : q == 1 ? new(Math.Min(v, n.Baixa), v, Math.Max(v, n.Alta)) : new(Math.Min(v, n.Baixa), Math.Min(v, n.Media), v));
                }, out var linha, x => Math.Round(x) + "%");
                linha.Margin = new Thickness(10, i == 0 ? 4 : Assunto, 10, 0); s.Por(linha);
            }
            padrao.Height = 32; padrao.HorizontalAlignment = HorizontalAlignment.Stretch; padrao.Margin = new Thickness(10, Assunto, 10, 8); s.Por(padrao);
            Mostrar();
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

        public override void Atualizar() { _niveis.IsEnabled = P.Curva != CurvaDeToque.Fixa; Escrever(_curva, Array.Find(Curvas, c => c.Valor == P.Curva).Nome); Escrever(_pedal, Array.Find(Pedais, m => m.Valor == P.Pedal).Nome); }
    }
}
