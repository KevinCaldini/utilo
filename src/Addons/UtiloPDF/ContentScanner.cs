using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Media;
using PdfSharp.Pdf;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// Lê os comandos de uma página o bastante para saber quais imagens ela usa, em que tamanho cada uma aparece e se o desenho deixou
    /// algum "q" sem fechar. Texto e desenhos são pulados.
    /// </summary>
    static class Varredura
    {
        public sealed record Uso(string Nome, Matrix Onde);

        /// <summary>Os "Do" da página e quantos "q" ficaram abertos.</summary>
        public static (List<Uso> Usos, int Abertos) Ler(byte[] b)
        {
            var usos = new List<Uso>(); var pilha = new Stack<Matrix>(); var m = Matrix.Identity;
            var num = new List<double>(); string nome = null; int i = 0, n = b.Length;
            while (i < n)
            {
                byte c = b[i];
                if (Branco(c)) { i++; continue; }
                switch (c)
                {
                    case (byte)'%': while (i < n && b[i] is not (10 or 13)) i++; continue;
                    case (byte)'(':
                        for (int nivel = 0; i < n; i++) { if (b[i] == '\\') { i++; continue; } if (b[i] == '(') nivel++; else if (b[i] == ')' && --nivel == 0) { i++; break; } }
                        continue;
                    case (byte)'<': if (i + 1 < n && b[i + 1] == '<') i += 2; else { while (i < n && b[i] != '>') i++; i++; } continue;
                    case (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)')': i++; continue;
                }
                int de = i++; while (i < n && !Branco(b[i]) && !Marca(b[i])) i++;
                if (c == '/') { nome = Encoding.Latin1.GetString(b, de + 1, i - de - 1); continue; }
                if (c is >= (byte)'0' and <= (byte)'9' or (byte)'-' or (byte)'+' or (byte)'.')
                {
                    num.Add(double.TryParse(Encoding.Latin1.GetString(b, de, i - de), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0); continue;
                }
                switch (i - de)
                {
                    case 1 when c == 'q': pilha.Push(m); break;
                    case 1 when c == 'Q': if (pilha.Count > 0) m = pilha.Pop(); break;
                    case 2 when c == 'c' && b[de + 1] == 'm' && num.Count >= 6: var k = num.Skip(num.Count - 6).ToArray(); m = new Matrix(k[0], k[1], k[2], k[3], k[4], k[5]) * m; break;
                    case 2 when c == 'D' && b[de + 1] == 'o' && nome != null: usos.Add(new(nome, m)); break;
                    case 2 when c == 'I' && b[de + 1] == 'D':       // imagem escrita dentro da página: pula até o EI
                        i++; while (i + 2 < n && !(b[i] == 'E' && b[i + 1] == 'I' && Branco(b[i - 1]) && (i + 2 >= n || Branco(b[i + 2])))) i++;
                        i += 2; break;
                }
                num.Clear(); nome = null;
            }
            return (usos, pilha.Count);
        }
        static bool Branco(byte c) => c is 0 or 9 or 10 or 12 or 13 or 32;
        static bool Marca(byte c) => c is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

        /// <summary>Todos os pedaços do conteúdo da página, abertos e emendados; nulo se algum usa um filtro desconhecido.</summary>
        public static byte[] Conteudo(PdfDictionary pagina)
        {
            var partes = pagina.Em("Contents") switch { PdfArray a => a.Elements.Select(Obj.Achar).OfType<PdfDictionary>().ToList(), PdfDictionary d => new List<PdfDictionary> { d }, _ => new() };
            using var m = new System.IO.MemoryStream();
            foreach (var p in partes) { if (Obj.Aberto(p) is not { } v) return null; m.Write(v); m.WriteByte(10); }
            return m.ToArray();
        }
    }
}
