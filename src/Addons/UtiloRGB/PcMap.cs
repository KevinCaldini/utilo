using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Utilo.Addons.Rgb
{
    /// <summary>As partes do PC que a tela mostra. São também as chaves de <see cref="Cena.Luzes"/>.</summary>
    static class Parte
    {
        public const string Placa = "placa", Ram = "ram", Saidas = "saidas", Video = "video", Outros = "outros";
        public static string Nome(string parte) => parte switch { Placa => "Placa-mãe", Ram => "Memória RAM", Saidas => "Saídas RGB / ARGB", Video => "Placa de vídeo", _ => "Outros" };
    }

    /// <summary>Uma zona que o OpenRGB informou, com o lugar dela no PC.</summary>
    sealed class Pedaco
    {
        public Aparelho Aparelho { get; init; }
        public Zona Zona { get; init; }
        public string Grupo { get; init; }
        /// <summary>A chave da luz só dela: "ram/2", "saidas/D_LED1".</summary>
        public string Chave { get; init; }
        /// <summary>O nome curto na tela.</summary>
        public string Nome { get; init; }
        /// <summary>Saída endereçável (5 V): cada LED com a própria cor.</summary>
        public bool Argb { get; init; }
        public Ponto[] Leds { get; init; }
        /// <summary>Uma saída de fita sem o número de LEDs: nada acende nela até a pessoa dizer.</summary>
        public bool SemTamanho => Zona.Ajustavel && Zona.Leds == 0;
    }

    /// <summary>
    /// O PC visto pelas luzes: que zona é da placa, que zona é uma saída, qual é cada módulo de memória, e onde cada LED fica, para um efeito
    /// atravessar tudo em sequência.
    /// </summary>
    sealed class PcMap
    {
        // as saídas (conectores) nas marcas que o OpenRGB conhece; o que não é saída é luz da própria placa
        static readonly Regex Saida = new(@"^D_?LED|^LED_C|JRGB|JRAINBOW|JARGB|D_?RGB|ARGB|ADDRESSABLE|HEADER|\b12V\b|\b5V\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Enderecavel = new(@"^D_?LED|RAINBOW|ARGB|D_?RGB|ADDRESSABLE|\b5V\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static readonly PcMap Vazio = new([]);
        public IReadOnlyList<Aparelho> Aparelhos { get; }
        public IReadOnlyList<Pedaco> Pedacos { get; }

        public PcMap(IReadOnlyList<Aparelho> aparelhos)
        {
            Aparelhos = aparelhos;
            var todos = new List<Pedaco>();
            int modulos = aparelhos.Where(a => a.Tipo == TipoDeAparelho.Memoria).Sum(a => a.Zonas.Count), modulo = 0, argb = 0, rgb = 0, naPlaca = 0, outros = 0;
            foreach (var a in aparelhos)
                foreach (var z in a.Zonas)
                    switch (a.Tipo)
                    {
                        case TipoDeAparelho.PlacaMae when z.Ajustavel || Saida.IsMatch(z.Nome):
                        {
                            bool e = z.Ajustavel || Enderecavel.IsMatch(z.Nome);
                            // as fitas correm pelas beiradas do gabinete; as de 12 V são um ponto só
                            Ponto[] onde;
                            if (e) { float y = argb % 2 == 0 ? 0.03f : 0.97f; onde = argb % 2 == 0 ? Linha(z.Leds, 0, y, 1, y) : Linha(z.Leds, 1, y, 0, y); argb++; }
                            else { var (x, y) = z.Nome.Contains("CPU", StringComparison.OrdinalIgnoreCase) ? (0.42f, 0.32f) : rgb++ % 2 == 0 ? (0.06f, 0.42f) : (0.92f, 0.78f); onde = Linha(z.Leds, x, y, x, y); }
                            todos.Add(new Pedaco { Aparelho = a, Zona = z, Grupo = Parte.Saidas, Chave = Parte.Saidas + "/" + z.Nome, Nome = z.Nome, Argb = e, Leds = onde });
                            break;
                        }
                        case TipoDeAparelho.PlacaMae:
                            todos.Add(new Pedaco { Aparelho = a, Zona = z, Grupo = Parte.Placa, Chave = Parte.Placa + "/" + z.Nome, Nome = z.Nome, Leds = Linha(z.Leds, 0.30f, 0.25f + 0.14f * naPlaca, 0.60f, 0.30f + 0.14f * naPlaca) }); naPlaca++;
                            break;
                        case TipoDeAparelho.Memoria:
                        {
                            modulo++;
                            float x = 0.64f + 0.16f * (modulo - 1) / Math.Max(1, modulos - 1);
                            todos.Add(new Pedaco { Aparelho = a, Zona = z, Grupo = Parte.Ram, Chave = Parte.Ram + "/" + modulo, Nome = "Módulo " + modulo, Leds = Linha(z.Leds, x, 0.52f, x, 0.12f) });
                            break;
                        }
                        case TipoDeAparelho.Video:
                            todos.Add(new Pedaco { Aparelho = a, Zona = z, Grupo = Parte.Video, Chave = Parte.Video + "/" + z.Nome, Nome = z.Nome, Leds = Linha(z.Leds, 0.10f, 0.70f, 0.66f, 0.70f) });
                            break;
                        default:
                            todos.Add(new Pedaco { Aparelho = a, Zona = z, Grupo = Parte.Outros, Chave = Parte.Outros + "/" + a.Nome + "/" + z.Nome, Nome = a.Nome, Leds = Linha(z.Leds, 0, 0.90f - 0.05f * (outros % 6), 1, 0.90f - 0.05f * (outros % 6)) }); outros++;
                            break;
                    }
            Pedacos = todos;
        }

        static Ponto[] Linha(int n, float x0, float y0, float x1, float y1)
        {
            var p = new Ponto[Math.Max(0, n)];
            for (int i = 0; i < p.Length; i++) { float t = n == 1 ? 0.5f : i / (n - 1f); p[i] = new(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t); }
            return p;
        }

        public Aparelho PlacaMae => Aparelhos.FirstOrDefault(a => a.Tipo == TipoDeAparelho.PlacaMae);
        /// <summary>A placa só tem saídas: nenhuma luz soldada que o OpenRGB controle. Escolher a placa é escolher todas as saídas.</summary>
        public bool PlacaSemLuz => PlacaMae != null && !Pedacos.Any(p => p.Grupo == Parte.Placa);

        /// <summary>A parte foi achada no PC.</summary>
        public bool Tem(string grupo) => grupo == Parte.Placa ? PlacaMae != null : Pedacos.Any(p => p.Grupo == grupo);

        /// <summary>A chave da luz de uma parte. Na placa sem luz própria, a das saídas.</summary>
        public string Chave(string parte) => parte == Parte.Placa && PlacaSemLuz ? Parte.Saidas : parte;

        /// <summary>As zonas de uma parte, ou uma zona só ("ram/2").</summary>
        public IEnumerable<Pedaco> De(string parte)
        {
            parte = Chave(parte);
            return Pedacos.Where(p => p.Grupo == parte || p.Chave == parte);
        }

        /// <summary>Os aparelhos em que a parte manda sozinha: neles valem os efeitos da própria peça, que não se dividem por zona.</summary>
        public List<Aparelho> Inteiros(string parte)
        {
            var dela = parte == null ? Pedacos.ToList() : De(parte).ToList();
            return dela.GroupBy(p => p.Aparelho).Where(g => g.Count() == g.Key.Zonas.Count).Select(g => g.Key).ToList();
        }

        /// <summary>Os modos que todas as peças da parte têm, para uma escolha só servir a elas.</summary>
        public List<Modo> Modos(string parte)
        {
            var la = Inteiros(parte).Where(a => a.DaPeca.Any()).ToList();
            var dela = (parte == null ? Pedacos : De(parte)).Select(p => p.Aparelho).Distinct().Count();
            if (la.Count == 0 || la.Count != dela) return [];
            // o nome muda de marca para marca ("Blink", "Flashing"): vale o em português
            return la[0].DaPeca.Where(m => la.All(a => Igual(a, m.Nome) != null)).ToList();
        }

        /// <summary>O modo de um aparelho que é o mesmo que "nome" em outro.</summary>
        public static Modo Igual(Aparelho a, string nome) => a.DaPeca.FirstOrDefault(m => m.Nome == nome) ?? a.DaPeca.FirstOrDefault(m => RgbPresets.NomeDoModo(m.Nome) == RgbPresets.NomeDoModo(nome));

        /// <summary>A luz que vale numa zona.</summary>
        public Luz Luz(Cena c, Pedaco p) => c.Da(p.Chave);
    }
}
