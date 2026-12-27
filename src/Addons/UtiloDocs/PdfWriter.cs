using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// Escreve um PDF em que cada página é uma imagem, com o texto do OCR invisível por cima (modo de texto 3): dá para pesquisar, selecionar
    /// e copiar em qualquer leitor. Vai direto para o arquivo, página por página: um documento de 50 fotos não fica na memória.
    /// </summary>
    sealed class PdfWriter : IDisposable
    {
        readonly Stream _s;
        readonly List<long> _onde = new() { 0 };        // o objeto 0 não existe
        readonly List<int> _paginas = new();
        readonly List<Fonte> _fontes = new() { new Fonte() };
        static readonly Encoding Latim = Encoding.Latin1;

        /// <summary>
        /// Helvetica no alfabeto do Windows (português inteiro). Letra que não cabe nele (grego, cirílico, setas) ganha uma fonte extra, com
        /// a tabela que diz ao leitor qual letra cada código é.
        /// </summary>
        sealed class Fonte { public int Objeto; public Dictionary<char, byte> Extras; }

        public PdfWriter(Stream s)
        {
            _s = s;
            Escrever("%PDF-1.7\n%\u00E2\u00E3\u00CF\u00D3\n");
            Novo(); Novo();         // 1: catálogo, 2: lista de páginas; escritos no fim
            _fontes[0].Objeto = Novo();
        }

        int Novo() { _onde.Add(0); return _onde.Count - 1; }
        void Escrever(string t) { var b = Latim.GetBytes(t); _s.Write(b, 0, b.Length); }
        void Objeto(int n, string corpo) { _onde[n] = _s.Position; Escrever($"{n} 0 obj\n{corpo}\nendobj\n"); }
        void Fluxo(int n, string dicionario, byte[] dados)
        {
            _onde[n] = _s.Position;
            Escrever($"{n} 0 obj\n<<{dicionario}/Length {dados.Length}>>\nstream\n"); _s.Write(dados, 0, dados.Length); Escrever("\nendstream\nendobj\n");
        }
        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        /// <param name="w">Tamanho da página em pontos (1/72 de polegada).</param>
        /// <param name="onde">Onde a imagem fica na página, em pontos, a partir do canto de cima.</param>
        public void Pagina(byte[] jpeg, int pxw, int pxh, bool cinza, double w, double h, Ret onde, IReadOnlyList<LinhaLida> linhas)
        {
            int img = Novo(), cont = Novo(), pag = Novo();
            Fluxo(img, $"/Type/XObject/Subtype/Image/Width {pxw}/Height {pxh}/ColorSpace/{(cinza ? "DeviceGray" : "DeviceRGB")}/BitsPerComponent 8/Filter/DCTDecode", jpeg);
            var s = new StringBuilder();
            s.Append($"q {N(onde.W)} 0 0 {N(onde.H)} {N(onde.X)} {N(h - onde.Embaixo)} cm /I Do Q\n");
            if (linhas != null && linhas.Count > 0)
            {
                s.Append("BT 3 Tr\n");
                foreach (var l in linhas) if (l.Palavras.Count > 0) Linha(s, l, h, onde);
                s.Append("ET\n");
            }
            using var z = new MemoryStream();
            using (var c = new System.IO.Compression.ZLibStream(z, System.IO.Compression.CompressionLevel.Optimal, true)) c.Write(Latim.GetBytes(s.ToString()));
            Fluxo(cont, "/Filter/FlateDecode", z.ToArray());
            // as fontes extras podem nascer em páginas seguintes, mas esta só usa as que já existem
            var fontes = string.Concat(_fontes.Select((f, i) => $"/F{i} {f.Objeto} 0 R"));
            Objeto(pag, $"<</Type/Page/Parent 2 0 R/MediaBox[0 0 {N(w)} {N(h)}]/Resources<</XObject<</I {img} 0 R>>/Font<<{fontes}>>>>/Contents {cont} 0 R>>");
            _paginas.Add(pag);
        }

        void Linha(StringBuilder s, LinhaLida l, double h, Ret onde)
        {
            var (corpo, desce) = TextLayout.Corpo(l);
            double tam = Math.Clamp(corpo * onde.H, 1, 400), pe = l.Caixa.Embaixo - desce;
            foreach (var p in l.Palavras)
            {
                double x = onde.X + p.Caixa.X * onde.W, largo = Math.Max(0.5, p.Caixa.W * onde.W), y = h - (onde.Y + pe * onde.H);
                // numa linha levemente torta cada palavra desce com a dela
                double torto = (p.Caixa.Cy - l.Caixa.Cy) * onde.H; if (Math.Abs(torto) > tam * 0.6) y -= torto;
                var partes = Codificar(p.Texto).ToList();
                double natural = partes.Sum(q => q.Codigos.Sum(c => Larguras[c]) / 1000.0) * tam;
                if (natural <= 0) continue;
                s.Append($"{N(largo / natural * 100)} Tz 1 0 0 1 {N(x)} {N(y)} Tm");
                for (int i = 0; i < partes.Count; i++)
                    // o espaço depois da palavra separa as palavras ao copiar
                    s.Append($" /F{partes[i].Fonte} {N(tam)} Tf <{Convert.ToHexString(partes[i].Codigos)}{(i == partes.Count - 1 ? "20" : "")}> Tj");
                s.Append('\n');
            }
        }

        static readonly char[] Win = Enumerable.Range(0, 256).Select(i => i is >= 0x80 and <= 0x9F ? "€\0‚ƒ„…†‡ˆ‰Š‹Œ\0Ž\0\0‘’“”•–—˜™š›œ\0žŸ"[i - 0x80] : (char)i).ToArray();
        static readonly Dictionary<char, byte> ParaWin = Win.Select((c, i) => (c, i)).Where(x => x.i >= 32 && x.c != 0 && x.i != 0x7F).ToDictionary(x => x.c, x => (byte)x.i);

        /// <summary>O texto em pedaços, cada um com a fonte que tem aquelas letras.</summary>
        IEnumerable<(int Fonte, byte[] Codigos)> Codificar(string t)
        {
            var atual = new List<byte>(); int fonte = 0;
            foreach (var c in t.Normalize(NormalizationForm.FormC))
            {
                int f = 0;
                if (!ParaWin.TryGetValue(c, out byte b))
                {
                    if (char.IsControl(c)) continue;
                    f = _fontes.FindIndex(1, x => x.Extras.ContainsKey(c));
                    if (f < 0)
                    {
                        f = _fontes.FindIndex(1, x => x.Extras.Count < 200);
                        if (f < 0) { _fontes.Add(new Fonte { Objeto = Novo(), Extras = new() }); f = _fontes.Count - 1; }
                        _fontes[f].Extras[c] = (byte)(33 + _fontes[f].Extras.Count);
                    }
                    b = _fontes[f].Extras[c];
                }
                if (f != fonte && atual.Count > 0) { yield return (fonte, atual.ToArray()); atual.Clear(); }
                fonte = f; atual.Add(b);
            }
            if (atual.Count > 0) yield return (fonte, atual.ToArray());
        }

        public void Terminar(string titulo)
        {
            foreach (var f in _fontes)
            {
                string tabela = "";
                if (f.Extras != null)
                {
                    int n = Novo();
                    var m = new StringBuilder("/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CIDSystemInfo <</Registry (Adobe)/Ordering (UCS)/Supplement 0>> def /CMapName /Adobe-Identity-UCS def /CMapType 2 def 1 begincodespacerange <00> <FF> endcodespacerange\n");
                    foreach (var parte in f.Extras.Append(new KeyValuePair<char, byte>(' ', 32)).Chunk(100))
                    {
                        m.Append($"{parte.Length} beginbfchar\n");
                        foreach (var (c, b) in parte) m.Append($"<{b:X2}> <{(int)c:X4}>\n");
                        m.Append("endbfchar\n");
                    }
                    m.Append("endcmap CMapName currentdict /CMap defineresource pop end end");
                    Fluxo(n, "", Latim.GetBytes(m.ToString()));
                    tabela = $"/ToUnicode {n} 0 R";
                }
                Objeto(f.Objeto, $"<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding/FirstChar 0/LastChar 255/Widths[{string.Join(" ", Larguras)}]{tabela}>>");
            }
            int info = Novo();
            Objeto(info, $"<</Title {Texto(titulo)}/Producer (Utilo Docs)/CreationDate (D:{DateTime.UtcNow:yyyyMMddHHmmss}Z)>>");
            Objeto(2, $"<</Type/Pages/Count {_paginas.Count}/Kids[{string.Join(" ", _paginas.Select(p => p + " 0 R"))}]>>");
            Objeto(1, "<</Type/Catalog/Pages 2 0 R/Lang(pt-BR)/ViewerPreferences<</DisplayDocTitle true>>>>");
            long x = _s.Position;
            Escrever($"xref\n0 {_onde.Count}\n0000000000 65535 f \n");
            foreach (var o in _onde.Skip(1)) Escrever($"{o:0000000000} 00000 n \n");
            Escrever($"trailer\n<</Size {_onde.Count}/Root 1 0 R/Info {info} 0 R>>\nstartxref\n{x}\n%%EOF\n");
            _s.Flush();
        }

        static string Texto(string t) => "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(t ?? "")) + ">";

        public void Dispose() => _s.Dispose();

        /// <summary>Larguras da Helvetica no alfabeto do Windows, em milésimos do corpo.</summary>
        static readonly int[] Larguras = MontarLarguras();
        static int[] MontarLarguras()
        {
            var w = Enumerable.Repeat(556, 256).ToArray();
            int[] ascii = { 278,278,355,556,556,889,667,191,333,333,389,584,278,333,278,278,556,556,556,556,556,556,556,556,556,556,278,278,584,584,584,556,1015,667,667,722,722,667,611,778,722,278,500,667,556,833,722,778,667,778,722,667,611,722,667,944,667,667,611,278,278,278,469,556,333,556,556,500,556,556,278,556,556,222,222,500,222,833,556,556,556,556,333,500,278,556,500,722,500,500,500,334,260,334,584 };
            Array.Copy(ascii, 0, w, 32, ascii.Length);
            // acentuada tem a largura da letra sem acento
            for (int i = 0xC0; i < 256; i++) { char b = ((char)i).ToString().Normalize(NormalizationForm.FormD)[0]; if (b < 127) w[i] = w[b]; }
            foreach (var (c, v) in new[] { (0x85, 1000), (0x89, 1000), (0x8C, 1000), (0x91, 222), (0x92, 222), (0x82, 222), (0x93, 333), (0x94, 333), (0x84, 333), (0x95, 350), (0x97, 1000), (0x99, 1000), (0xA0, 278), (0xA6, 260), (0xA7, 556), (0xA8, 333), (0xA9, 737), (0xAA, 370), (0xAE, 737), (0xB0, 400), (0xB2, 333), (0xB3, 333), (0xB7, 278), (0xB9, 333), (0xBA, 365), (0xBC, 834), (0xBD, 834), (0xBE, 834), (0xC6, 1000), (0xD7, 584) }) w[c] = v;
            return w;
        }
    }
}
