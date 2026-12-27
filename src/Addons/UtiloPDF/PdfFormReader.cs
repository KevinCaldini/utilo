using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// Os campos que o próprio Utilo pôs num PDF voltam a ser objetos ao abrir o arquivo de novo. Sem isto eles ficavam presos na página como parte
    /// do original: quem refazia um botão desenhava outro por cima, e o de baixo continuava saindo no papel, qualquer que fosse a opção do novo.
    /// Os campos de outros programas não são tocados: aqui não caberia tudo o que eles têm.
    /// </summary>
    static class PdfFormReader
    {
        /// <summary>A chave particular, em cada campo, com a aparência e as opções dele.</summary>
        public const string Chave = "UtiloPDF";
        sealed record Guardado(Estilo E, Campo C, string Texto, bool Preso);
        static readonly JsonSerializerOptions _formato = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

        public static PdfItem Marca(Item i) => Obj.T(JsonSerializer.Serialize(new Guardado(i.E, i.C, i.Texto, i.Preso), _formato));

        /// <summary>O arquivo sem os campos do Utilo, e eles em objetos, página por página. Nulo: não há nenhum.</summary>
        public static (byte[] Bytes, ImmutableArray<Item>[] Campos)? Soltar(byte[] b, (double W, double H)[] tamanhos)
        {
            using var d = PdfReader.Open(new MemoryStream(b, false), PdfDocumentOpenMode.Modify);
            if (d.PageCount != tamanhos.Length) return null;
            var c = new PdfCopier(d, null); var r = new ImmutableArray<Item>[tamanhos.Length]; var soltos = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance);
            for (int n = 0; n < r.Length; n++)
            {
                r[n] = ImmutableArray<Item>.Empty; if (c.Pagina(n).Arr("Annots") is not { } an) continue;
                var f = new Folha { De = tamanhos[n].W, DeAltura = tamanhos[n].H }; var volta = PdfExportService.DaFolha(f, c.Caixa(n)); if (!volta.HasInverse) continue; volta.Invert(); double k = 1 / volta.Transform(new Vector(1, 0)).Length;
                var l = new List<Item>();
                for (int j = 0; j < an.Elements.Count; j++)
                {
                    if (Obj.Achar(an.Elements[j]) is not PdfDictionary w || w.Nome("Subtype") != "Widget" || Ler(w, f, volta, k) is not { } i) continue;
                    l.Add(i); soltos.Add(w); an.Elements.RemoveAt(j--);
                }
                r[n] = l.ToImmutableArray(); if (l.Count > 0 && an.Elements.Count == 0) c.Pagina(n).Elements.Remove("/Annots");
            }
            if (soltos.Count == 0) return null;
            PdfDictionary raiz = d.Internals.Catalog;
            if (raiz.Dic("AcroForm") is { } form && form.Arr("Fields") is { } campos) { Podar(campos, soltos, 0); if (campos.Elements.Count == 0) raiz.Elements.Remove("/AcroForm"); }
            var m = new MemoryStream(); d.Save(m, false); return (m.ToArray(), r);
        }

        /// <summary>Tira da árvore do formulário os que viraram objetos, e os grupos que ficaram vazios.</summary>
        static void Podar(PdfArray l, HashSet<PdfObject> soltos, int nivel)
        {
            for (int i = l.Elements.Count - 1; i >= 0; i--)
            {
                if (Obj.Achar(l.Elements[i]) is not PdfDictionary f) continue;
                if (soltos.Contains(f)) { l.Elements.RemoveAt(i); continue; }
                if (nivel < 20 && f.Arr("Kids") is { Elements.Count: > 0 } k) { Podar(k, soltos, nivel + 1); if (k.Elements.Count == 0) l.Elements.RemoveAt(i); }
            }
        }

        static Item Ler(PdfDictionary w, Folha f, Matrix volta, double k)
        {
            if (Obj.Numeros(w.Em("Rect")) is not { Length: >= 4 } q || Qual(w) is not { } t) return null;
            Guardado g = null;
            if (Obj.Texto(w.Em(Chave)) is { } s) { try { g = JsonSerializer.Deserialize<Guardado>(s, _formato); } catch (JsonException ex) { Falha.Registrar(ex); } }
            if (g?.E == null || g.C == null) { if (!Antigo(w)) return null; g = Deduzir(w, t, k); }
            var r = new Rect(volta.Transform(new Point(q[0], q[1])), volta.Transform(new Point(q[2], q[3])));
            // o nome e o preenchimento valem como estão no arquivo: alguém pode ter preenchido o formulário depois
            var pai = w.Dic("Parent"); var c = g.C;
            if (t == Tipo.CampoOpcao) c = c with { Grupo = Obj.Texto(pai.Em("T")) ?? c.Grupo, Marcado = w.Nome("AS") is { } a && a != "Off" };
            else
            {
                c = c with { Nome = Obj.Texto(w.Em("T")) ?? c.Nome };
                if (t == Tipo.CampoMarcar) c = c with { Marcado = w.Nome("AS") is { } a2 && a2 != "Off" };
                else if (t != Tipo.CampoBotao) c = c with { Valor = w.Em("V") switch { PdfArray l => string.Join("\n", l.Elements.Select(x => Obj.Texto(Obj.Achar(x))).Where(x => x != null)), { } v => Obj.Texto(v) ?? "", _ => "" } };
            }
            return new Item { Tipo = t, X = r.X / f.W, Y = r.Y / f.H, W = r.Width / f.W, H = r.Height / f.H, E = g.E.Conferir(), C = c, Texto = g.Texto ?? "", Preso = g.Preso };
        }

        static Tipo? Qual(PdfDictionary w)
        {
            var pai = w.Dic("Parent"); int ff = (int)(w.Em("Ff") != null ? w.Num("Ff", 0) : pai.Num("Ff", 0));
            return (w.Nome("FT") ?? pai.Nome("FT")) switch
            {
                "Tx" => (ff & 1 << 12) != 0 ? Tipo.CampoArea : w.Dic("AA") != null ? Tipo.CampoData : Tipo.CampoTexto,
                "Ch" => (ff & 1 << 17) != 0 ? Tipo.CampoLista : Tipo.CampoMultipla,
                "Btn" => (ff & 1 << 16) != 0 ? Tipo.CampoBotao : (ff & 1 << 15) != 0 ? Tipo.CampoOpcao : Tipo.CampoMarcar,
                _ => null,
            };
        }

        // ---------------- arquivos feitos antes de existir a chave ----------------

        static readonly Regex _comeco = new(@"^([\d.]+) 0 0 -\1 0 [\d.]+ cm\s", RegexOptions.CultureInvariant);
        /// <summary>A aparência que o Utilo escreve sempre começa virando o eixo para baixo; nenhum outro programa faz assim.</summary>
        static bool Antigo(PdfDictionary w)
        {
            var n = w.Dic("AP").Dic("N"); if (n != null && n.Stream == null) n = n.Dic("Off");
            return n?.Stream != null && Obj.Aberto(n) is { } b && _comeco.IsMatch(System.Text.Encoding.Latin1.GetString(b, 0, Math.Min(b.Length, 80)));
        }

        static Guardado Deduzir(PdfDictionary w, Tipo t, double k)
        {
            var mk = w.Dic("MK"); var pai = w.Dic("Parent"); var e = Estilo.De(t); int ff = (int)(w.Em("Ff") != null ? w.Num("Ff", 0) : pai.Num("Ff", 0));
            static string Cor(double[] v) => v is { Length: 3 } ? $"#{(int)Math.Round(v[0] * 255):X2}{(int)Math.Round(v[1] * 255):X2}{(int)Math.Round(v[2] * 255):X2}" : null;
            static double N(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
            var da = (Obj.Texto(w.Em("DA")) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries); int tf = Array.IndexOf(da, "Tf"), rg = Array.IndexOf(da, "rg");
            e = e with { Traco = Cor(Obj.Numeros(mk.Em("BC"))), Fundo = Cor(Obj.Numeros(mk.Em("BG"))), Espessura = Math.Round(w.Dic("BS").Num("W", 1) / k, 2), Letra = rg >= 3 ? Cor(new[] { N(da[rg - 3]), N(da[rg - 2]), N(da[rg - 1]) }) : e.Letra };
            if (tf >= 2 && t is not (Tipo.CampoMarcar or Tipo.CampoOpcao))
                foreach (var familia in Base14.Familias)
                    for (int j = 0; j < 4; j++) if ("/" + RecursosDoPdf.Apelido(Base14.Nome(familia, (j & 1) != 0, (j & 2) != 0)) == da[tf - 2]) e = e with { Fonte = familia, Negrito = (j & 1) != 0, Italico = (j & 2) != 0, Corpo = Math.Round(N(da[tf - 1]) / k, 2) };
            var c = new Campo { Dica = Obj.Texto(w.Em("TU")) ?? "", SoLeitura = (ff & 1) != 0, Obrigatorio = (ff & 2) != 0 }; string texto = "";
            string Js() => Obj.Texto(w.Dic("AA").Dic("F").Em("JS"));
            switch (t)
            {
                case Tipo.CampoMarcar or Tipo.CampoOpcao:
                    e = e with { Marca = Obj.Texto(mk.Em("CA")) switch { "l" => Pdf.Marca.Ponto, "8" => Pdf.Marca.X, _ => Pdf.Marca.Check } };
                    if (pai.Arr("Opt") is { } nomes && pai.Arr("Kids") is { } filhos) for (int j = 0; j < Math.Min(nomes.Elements.Count, filhos.Elements.Count); j++) if (ReferenceEquals(Obj.Achar(filhos.Elements[j]), w)) c = c with { Nome = Obj.Texto(Obj.Achar(nomes.Elements[j])) ?? "" };
                    break;
                case Tipo.CampoBotao:
                    texto = Obj.Texto(mk.Em("CA")) ?? ""; var a = w.Dic("A");
                    c = c with { Imprime = ((int)w.Num("F", 0) & 4) != 0, Endereco = Obj.Texto(a.Em("URI")) ?? "", Acao = a.Nome("S") switch { "URI" => AcaoDoBotao.Abrir, "Named" => AcaoDoBotao.Imprimir, _ => AcaoDoBotao.Limpar } };
                    break;
                case Tipo.CampoLista or Tipo.CampoMultipla: e = e with { Itens = string.Join("\n", w.Arr("Opt")?.Elements.Select(x => Obj.Texto(Obj.Achar(x)) ?? "") ?? Array.Empty<string>()) }; break;
                case Tipo.CampoData: if (Js()?.Split('"') is { Length: >= 3 } p) e = e with { Formato = p[1].Replace("mm", "MM") }; break;
            }
            if (t is Tipo.CampoTexto or Tipo.CampoArea or Tipo.CampoData) e = e with { Alinhar = (Alinhar)Math.Clamp((int)w.Num("Q", 0), 0, 2) };
            return new(e, c, texto, false);
        }
    }
}
