using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Utilo.Addons.Ditado
{
    /// <summary>
    /// Uma frase que vai sendo lida de novo enquanto é dita. Cada leitura pode mudar o fim da anterior (a palavra que estava pela metade), então só sai
    /// o que duas leituras seguidas deram igual, e nunca a última palavra. Na leitura da frase inteira sai o que falta.
    /// </summary>
    sealed class Frase
    {
        readonly List<string> _saiu = new();
        string[] _antes = Array.Empty<string>();

        /// <summary>Nada dela saiu ainda.</summary>
        public bool Nova => _saiu.Count == 0;

        /// <summary>As palavras novas desta leitura, ou vazio.</summary>
        public string Ler(string texto, bool inteira)
        {
            // letra presa: nenhuma palavra tem quatro iguais seguidas
            var agora = Regex.Replace(texto, @"(\p{L})\1{3,}", "$1").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var faltam = agora[Ja(agora)..];
            int n = faltam.Length;
            if (!inteira)
            {
                var antes = _antes[Ja(_antes)..];
                for (n = 0; n < faltam.Length - 1 && n < antes.Length && faltam[n] == antes[n]; n++) { }
                _antes = agora;
            }
            _saiu.AddRange(faltam[..n]);
            return string.Join(' ', faltam[..n]);
        }

        /// <summary>
        /// Quantas palavras desta leitura correspondem ao que já saiu. Ela pode trazer uma palavra do começo escrita de outro jeito, a mais ou a menos:
        /// vale o corte com menos diferenças, e não a contagem, senão uma palavra se repetiria ou sumiria.
        /// </summary>
        int Ja(string[] leitura)
        {
            if (Nova) return 0;
            var d = Enumerable.Range(0, leitura.Length + 1).ToArray();
            foreach (var p in _saiu)
            {
                int canto = d[0]++;
                for (int j = 1; j < d.Length; j++)
                {
                    int troca = canto + (Igual(p, leitura[j - 1]) ? 0 : 1);
                    canto = d[j];
                    d[j] = Math.Min(troca, Math.Min(d[j], d[j - 1]) + 1);
                }
            }
            return Enumerable.Range(0, d.Length).OrderBy(j => d[j])
                .ThenBy(j => j > 0 && Igual(_saiu[^1], leitura[j - 1]) ? 0 : 1)      // empate: o que termina na mesma palavra
                .ThenBy(j => Math.Abs(j - _saiu.Count)).First();
        }

        static bool Igual(string a, string b) => string.Equals(So(a), So(b), StringComparison.OrdinalIgnoreCase);
        static string So(string p) => string.Concat(p.Where(char.IsLetterOrDigit));
    }
}
