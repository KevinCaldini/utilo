using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>As cores que um perfil acende de verdade, e o botão dele na barra lateral pintado com elas.</summary>
    static class ProfileColors
    {
        const int Mais = 5;
        const double Legivel = 3.2;

        /// <summary>
        /// Até cinco cores, na ordem em que aparecem: as da luz geral ou, com cada peça por si, as de todas. Um efeito da peça que não aceita cor
        /// (arco-íris, ciclo) mostra a roda dele, e não a cor que ficou guardada sem uso.
        /// </summary>
        public static List<Color> De(Cena c)
        {
            var todas = Luzes(c).SelectMany(Da).Distinct().ToList();
            if (todas.Count == 0) return [Tokens.Acento];
            // cores demais viram uma amostra delas, da primeira à última
            return todas.Count <= Mais ? todas : Enumerable.Range(0, Mais).Select(i => todas[(int)Math.Round(i * (todas.Count - 1.0) / (Mais - 1))]).ToList();
        }

        static IEnumerable<Luz> Luzes(Cena c)
        {
            if (c.Sincronizar) return [c.Geral];
            // com as peças à vista, só o que chega a alguma delas; sem elas, o que foi configurado
            var pc = RgbEffectEngine.Atual.Pc;
            if (pc.Pedacos.Count > 0) return pc.Pedacos.Select(p => pc.Luz(c, p)).Distinct();
            var partes = c.Luzes.Where(l => l.Key != Cena.Tudo).Select(l => l.Value).ToList();
            return partes.Count > 0 ? partes : [c.Geral];
        }

        static IEnumerable<Color> Da(Luz l)
        {
            var nomes = l.Tipo == TipoDeLuz.Sequencia && l.Etapas.Count > 0 ? l.Etapas.SelectMany(e => e.Movimento == Movimento.Fixa ? e.Cores.Take(1) : e.Cores)
                : l.Tipo != TipoDeLuz.DaPeca ? l.Cores
                : l.Modo == "Off" ? ["#000000"]
                : Tocador.SemCor(l) ? RgbPresets.Etapas.First(e => e.Movimento == Movimento.ArcoIris).Cores
                : RgbPresets.Parecido(l.Modo) == Movimento.Fixa ? l.Cores.Take(1) : l.Cores;
            return nomes.Select(CorDoBotao.Ler).Where(c => c != null).Select(c => c.Value);
        }

        /// <summary>
        /// O fundo do botão e a cor da letra. A letra tem de ser lida em qualquer ponto do degradê: quando nenhuma das duas serve, as cores escurecem
        /// (ou clareiam) por igual, só o bastante.
        /// </summary>
        public static (Brush Fundo, Color Letra) Pintura(IReadOnlyList<Color> cores)
        {
            Color branca = Colors.White, escura = Color.FromRgb(0x1A, 0x1A, 0x1A);
            for (double k = 0; ; k += 0.08)
                foreach (var (letra, para) in new[] { (branca, Colors.Black), (escura, Colors.White) })
                {
                    var tons = cores.Select(c => Mistura(c, para, k)).ToList();
                    if (k < 0.8 && Meios(tons).Min(c => CorDoBotao.Contraste(c, letra)) < Legivel) continue;
                    Brush b = tons.Count == 1 ? new SolidColorBrush(tons[0]) : new LinearGradientBrush(new GradientStopCollection(tons.Select((c, i) => new GradientStop(c, i / (tons.Count - 1.0)))), new Point(0, 0), new Point(1, 1));
                    b.Freeze(); return (b, letra);
                }
        }

        // entre uma cor e outra o degradê passa por tons que não são nenhuma das duas
        static IEnumerable<Color> Meios(List<Color> c) => c.Concat(c.Zip(c.Skip(1), (a, b) => Mistura(a, b, 0.5)));
        static Color Mistura(Color a, Color b, double k) => Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
    }
}
