using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// As fontes que todo leitor de PDF tem, sem precisar embutir nada. Na tela elas são a Arial, a Times New Roman e a Courier New, que têm
    /// exatamente as mesmas larguras: a linha quebra no mesmo lugar aqui e no arquivo.
    /// </summary>
    static class Base14
    {
        public const string Helvetica = "Helvetica", Times = "Times-Roman", Courier = "Courier";
        public static readonly string[] Familias = { Helvetica, Times, Courier };

        /// <summary>O nome que vai no PDF.</summary>
        public static string Nome(string familia, bool n, bool i) => familia switch
        {
            Times => n ? i ? "Times-BoldItalic" : "Times-Bold" : i ? "Times-Italic" : "Times-Roman",
            Courier => "Courier" + Estilo(n, i),
            _ => "Helvetica" + Estilo(n, i),
        };
        static string Estilo(bool n, bool i) => n ? i ? "-BoldOblique" : "-Bold" : i ? "-Oblique" : "";

        public static FontFamily NaTela(string familia) => new(familia switch { Times => "Times New Roman", Courier => "Courier New", _ => "Arial" });

        static readonly ConcurrentDictionary<(string, bool, bool), GlyphTypeface> _letras = new();
        public static GlyphTypeface Letra(string familia, bool n, bool i) => _letras.GetOrAdd((familia, n, i), _ =>
        {
            foreach (var f in new[] { NaTela(familia), new FontFamily("Arial"), new FontFamily("Segoe UI") })
                if (new Typeface(f, i ? FontStyles.Italic : FontStyles.Normal, n ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var g)) return g;
            throw new InvalidOperationException("nenhuma fonte do Windows para " + familia);
        });

        // ---------------- texto do PDF (WinAnsi: o português inteiro, aspas, travessão e euro) ----------------

        static readonly Encoding Ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252, new EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback);
        public static byte[] Bytes(string t) => Ansi.GetBytes(t);
        /// <summary>O texto como vai sair: o que estas fontes não têm (emoji, outros alfabetos) vira "?", na tela também.</summary>
        public static string Limpar(string t) => string.IsNullOrEmpty(t) ? "" : Ansi.GetString(Ansi.GetBytes(t.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\t', ' ')));
        public static bool Tudo(string t) => Limpar(t).Count(c => c == '?') == (t ?? "").Count(c => c == '?');

        /// <summary>A fonte embutida num PDF ("ABCDEF+Calibri-BoldItalic") na família mais parecida daqui.</summary>
        public static (string Familia, bool Negrito, bool Italico) Parecida(string nome, int peso, double inclinacao, bool serifa, bool fixa)
        {
            var n = (nome ?? "").ToLowerInvariant(); int mais = n.IndexOf('+'); if (mais == 6) n = n[7..];
            bool Tem(params string[] p) => p.Any(n.Contains);
            var f = Tem("courier", "consol", "mono", "menlo", "typewriter", "cmtt") ? Courier
                : Tem("sans", "helvet", "arial", "calibri", "segoe", "verdana", "tahoma", "roboto", "inter", "aptos", "lato", "ubuntu", "trebuchet", "futura", "gotham", "montserrat", "poppins") ? Helvetica
                : Tem("times", "serif", "roman", "georgia", "garamond", "cambria", "palatino", "book", "minion", "baskerville", "didot", "cmr", "century") ? Times
                : fixa ? Courier : serifa ? Times : Helvetica;
            return (f, peso >= 600 || Tem("bold", "black", "heavy", "semibd", "demi"), inclinacao != 0 || Tem("italic", "oblique"));
        }
    }

    /// <summary>Texto já quebrado em linhas. A mesma conta serve para a tela e para o arquivo.</summary>
    sealed class Linhas
    {
        public readonly record struct Linha(string Texto, double Largura);
        public const double Entrelinha = 1.18, Subida = 0.93;   // em relação ao corpo: a altura da linha e onde fica a base das letras
        public IReadOnlyList<Linha> Todas { get; init; }
        public double Largura { get; init; }
        public double Altura { get; init; }
        public GlyphTypeface Letra { get; init; }
        public double Corpo { get; init; }
        public Estilo E { get; init; }

        public static double Medir(GlyphTypeface g, double corpo, string t)
        {
            double w = 0;
            foreach (char c in t) w += Passo(g, c);
            return w * corpo;
        }
        static double Passo(GlyphTypeface g, char c) => g.AdvanceWidths[g.CharacterToGlyphMap.TryGetValue(c, out var i) ? i : g.CharacterToGlyphMap.TryGetValue('?', out var q) ? q : (ushort)0];

        /// <param name="largura">Em pontos; infinita: só quebra onde a pessoa apertou Enter.</param>
        public static Linhas De(string texto, Estilo e, double largura)
        {
            var g = Base14.Letra(e.Fonte, e.Negrito, e.Italico); double k = e.Corpo;
            var r = new List<Linha>();
            foreach (var paragrafo in Base14.Limpar(texto).Split('\n'))
            {
                if (double.IsInfinity(largura)) { r.Add(new(paragrafo, Medir(g, k, paragrafo))); continue; }
                int de = 0, quebra = -1; double w = 0;
                for (int i = 0; i < paragrafo.Length; i++)
                {
                    char c = paragrafo[i]; w += Passo(g, c) * k;
                    if (c == ' ') { quebra = i; continue; }     // o espaço que passa da borda não conta
                    if (w <= largura + 0.01 || i == de) continue;
                    // palavra maior que a caixa: parte no meio
                    int ate = quebra >= de ? quebra : i, segue = quebra >= de ? quebra + 1 : i;
                    var t = paragrafo[de..ate].TrimEnd(' '); r.Add(new(t, Medir(g, k, t)));
                    de = segue; quebra = -1; w = Medir(g, k, paragrafo[de..(i + 1)]);
                }
                var fim = paragrafo[de..]; r.Add(new(fim, Medir(g, k, fim)));
            }
            return new Linhas { Todas = r, E = e, Letra = g, Corpo = k, Largura = r.Max(x => x.Largura), Altura = r.Count * k * Entrelinha };
        }

        public double Esquerda(int i, Alinhar a, double x, double largura) => a switch { Alinhar.Centro => x + (largura - Todas[i].Largura) / 2, Alinhar.Direita => x + largura - Todas[i].Largura, _ => x };
        public double Base(int i, double y) => y + i * Corpo * Entrelinha + Corpo * Subida;

        /// <summary>Uma linha como desenho de letras, com os avanços exatos da fonte (o FormattedText aplicaria kerning, que o PDF não tem).</summary>
        public GlyphRun Desenho(int i, Point onde)
        {
            var t = Todas[i].Texto; if (t.Length == 0) return null;
            var ids = new ushort[t.Length]; var av = new double[t.Length];
            for (int n = 0; n < t.Length; n++) { ids[n] = Letra.CharacterToGlyphMap.TryGetValue(t[n], out var id) ? id : Letra.CharacterToGlyphMap.TryGetValue('?', out var q) ? q : (ushort)0; av[n] = Letra.AdvanceWidths[ids[n]] * Corpo; }
            return new GlyphRun(Letra, 0, false, Corpo, 1, ids, onde, av, null, null, null, null, null, null);
        }
    }
}
