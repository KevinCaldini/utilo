using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// Os oito campos como campos de verdade do PDF (AcroForm). Cada um leva a própria aparência já desenhada, então aparece igual em leitor que
    /// não sabe montar campos, e o formulário dos PDFs de origem continua funcionando ao lado.
    /// </summary>
    sealed class PdfFormFieldService
    {
        readonly PdfDocument _d; readonly RecursosDoPdf _r;
        readonly PdfArray _campos; readonly PdfDictionary _fontes;
        readonly HashSet<string> _nomes = new(StringComparer.Ordinal);
        readonly Dictionary<string, PdfDictionary> _grupos = new(StringComparer.Ordinal);
        PdfItem _aparencia;

        public PdfFormFieldService(PdfDocument d, RecursosDoPdf r) { _d = d; _r = r; _campos = new PdfArray(d); _fontes = new PdfDictionary(d); }

        /// <summary>Os campos que já vinham num dos PDFs. Dois arquivos com um campo de mesmo nome teriam o valor de um copiado no outro: o segundo ganha um número.</summary>
        public void Juntar((List<PdfReference> Campos, PdfDictionary Fontes, PdfItem Aparencia) f)
        {
            foreach (var c in f.Campos)
            {
                var d = (PdfDictionary)c.Value; var nome = Obj.Texto(d.Em("T")) ?? "Campo"; var livre = Livre(nome);
                if (livre != nome) d.Elements["/T"] = Obj.T(livre);
                _campos.Elements.Add(c);
            }
            if (f.Fontes.Dic("Font") is { } fs) foreach (var (k, v) in fs.Elements) if (!_fontes.Elements.ContainsKey(k)) _fontes.Elements[k] = v;
            _aparencia ??= f.Aparencia;
        }

        string Livre(string nome)
        {
            nome = (nome ?? "").Replace('.', '_').Trim(); if (nome == "") nome = "Campo";
            var r = nome; for (int n = 2; !_nomes.Add(r); n++) r = nome + "_" + n;
            return r;
        }

        /// <param name="m">Da folha na tela para o sistema da página.</param>
        public PdfReference Por(Item i, Folha f, PdfDictionary pagina, Matrix m, int giro)
        {
            var c = i.C ?? new Campo(); var r = Forma.Caixa(i, f); var e = i.E with { Corpo = Desenho.Corpo(i, r) };
            var a = m.Transform(r.TopLeft); var b = m.Transform(r.BottomRight);
            // a régua da folha: o leitor refaz o campo nas medidas do arquivo quando a pessoa digita, então letra e borda vão nelas
            double k = m.Transform(new Vector(1, 0)).Length; if (!(k > 0)) k = 1;
            var mk = Obj.Dic(_d);
            if (giro != 0) mk.Elements["/R"] = Obj.I(giro);
            PdfArray Cor(string cor) => Forma.Cor(cor) is { } x ? Obj.Numeros(_d, x.R / 255.0, x.G / 255.0, x.B / 255.0) : null;
            if (Cor(e.Traco) is { } bc && e.Espessura > 0) mk.Elements["/BC"] = bc;
            if (Cor(e.Fundo) is { } bg) mk.Elements["/BG"] = bg;
            var w = Obj.Dic(_d, ("Type", Obj.N("Annot")), ("Subtype", Obj.N("Widget")), ("F", Obj.I(NoPapel(i) ? 4 : 0)), ("P", Obj.Ref(_d, pagina)), ("MK", mk),
                ("Rect", Obj.Numeros(_d, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y))),
                ("BS", Obj.Dic(_d, ("W", Obj.N(e.Traco == null ? 0 : e.Espessura * k)), ("S", Obj.N("S")))));
            var rw = Obj.Ref(_d, w);

            // os sinais comuns: 1 só leitura, 2 obrigatório
            int ff = (c.SoLeitura ? 1 : 0) | (c.Obrigatorio && i.Tipo != Tipo.CampoBotao ? 2 : 0);
            var fonte = Base14.Nome(e.Fonte, e.Negrito, e.Italico); var apelido = RecursosDoPdf.Apelido(fonte);
            if (i.Tipo is not (Tipo.CampoMarcar or Tipo.CampoOpcao)) { _fontes.Elements["/" + apelido] = _r.Fonte(fonte); w.Elements["/DA"] = Obj.T($"/{apelido} {PdfContentWriter.F(e.Corpo * k)} Tf {PdfContentWriter.Tinta(Forma.Cor(e.Letra) ?? Colors.Black)} rg"); }
            w.Elements["/" + PdfFormReader.Chave] = PdfFormReader.Marca(i);
            if (c.Dica != "") w.Elements["/TU"] = Obj.T(c.Dica);

            if (i.Tipo == Tipo.CampoOpcao) { Opcao(i, c, w, rw, r, giro, ff, k); return rw; }

            w.Elements["/T"] = Obj.T(Livre(c.Nome));
            _campos.Elements.Add(rw);
            var itens = Forma.Itens(e.Itens);
            switch (i.Tipo)
            {
                case Tipo.CampoMarcar:
                    w.Elements["/FT"] = Obj.N("Btn");
                    w.Elements["/V"] = w.Elements["/DV"] = Obj.N(c.Marcado ? "Sim" : "Off"); w.Elements["/AS"] = Obj.N(c.Marcado ? "Sim" : "Off");
                    Botoes(i, w, r, giro, "Sim", k); break;
                case Tipo.CampoBotao:
                    w.Elements["/FT"] = Obj.N("Btn"); ff |= 1 << 16; w.Elements["/H"] = Obj.N("P");
                    mk.Elements["/CA"] = Obj.T(string.IsNullOrEmpty(i.Texto) ? "Botão" : i.Texto);
                    w.Elements["/A"] = c.Acao switch
                    {
                        AcaoDoBotao.Limpar => Obj.Dic(_d, ("S", Obj.N("ResetForm"))),
                        AcaoDoBotao.Imprimir => Obj.Dic(_d, ("S", Obj.N("Named")), ("N", Obj.N("Print"))),
                        _ => Endereco(c.Endereco) is { } url ? Obj.Dic(_d, ("S", Obj.N("URI")), ("URI", new PdfString(url, PdfStringEncoding.RawEncoding))) : null,
                    } ?? Obj.Dic(_d, ("S", Obj.N("ResetForm")), ("Fields", Obj.Lista(_d)), ("Flags", Obj.I(0)));
                    break;
                case Tipo.CampoLista: case Tipo.CampoMultipla:
                    w.Elements["/FT"] = Obj.N("Ch"); ff |= i.Tipo == Tipo.CampoLista ? 1 << 17 : 1 << 21;
                    w.Elements["/Opt"] = Obj.Lista(_d, itens.Select(Obj.T).ToArray());
                    var sel = (i.Tipo == Tipo.CampoLista ? new[] { c.Valor } : Forma.Itens(c.Valor)).Where(itens.Contains).Distinct().ToArray();
                    if (sel.Length > 0)
                    {
                        PdfItem Valor() => sel.Length == 1 ? Obj.T(sel[0]) : Obj.Lista(_d, sel.Select(Obj.T).ToArray());
                        w.Elements["/V"] = Valor(); w.Elements["/DV"] = Valor();
                        if (i.Tipo == Tipo.CampoMultipla) w.Elements["/I"] = Obj.Lista(_d, sel.Select(s => Array.IndexOf(itens, s)).Order().Select(Obj.I).ToArray());
                    }
                    break;
                default:
                    w.Elements["/FT"] = Obj.N("Tx"); if (i.Tipo == Tipo.CampoArea) ff |= 1 << 12;
                    if (c.Valor != "") { w.Elements["/V"] = Obj.T(c.Valor); w.Elements["/DV"] = Obj.T(c.Valor); }
                    if (e.Alinhar != Alinhar.Esquerda) w.Elements["/Q"] = Obj.I((int)e.Alinhar);
                    if (i.Tipo == Tipo.CampoData)
                    {
                        // a máscara da data: quem roda os scripts do formulário (Acrobat, Foxit, navegadores) confere e completa
                        var fm = (e.Formato ?? "dd/MM/yyyy").Replace("MM", "mm");
                        PdfDictionary Js(string s) => Obj.Dic(_d, ("S", Obj.N("JavaScript")), ("JS", new PdfString(s, PdfStringEncoding.RawEncoding)));
                        w.Elements["/AA"] = Obj.Dic(_d, ("K", Js($"AFDate_KeystrokeEx(\"{fm}\");")), ("F", Js($"AFDate_FormatEx(\"{fm}\");")));
                    }
                    break;
            }
            if (ff != 0) w.Elements["/Ff"] = Obj.I(ff);
            if (i.Tipo != Tipo.CampoMarcar)
            {
                w.Elements["/AP"] = Obj.Dic(_d, ("N", Aparencia(i, r, giro, false, k)));
            }
            return rw;
        }

        /// <summary>Um botão é para clicar: no papel ele não serve para nada, a não ser que a pessoa peça.</summary>
        public static bool NoPapel(Item i) => i.Tipo != Tipo.CampoBotao || i.C?.Imprime == true;

        public static string Endereco(string s)
        {
            s = (s ?? "").Trim(); if (s == "") return null;
            if (!s.Contains(':')) s = "https://" + s;
            return Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "mailto" ? u.AbsoluteUri : null;
        }

        /// <summary>Os botões de um grupo são um campo só, com uma caixinha para cada opção.</summary>
        void Opcao(Item i, Campo c, PdfDictionary w, PdfReference rw, Rect r, int giro, int ff, double k)
        {
            var grupo = string.IsNullOrWhiteSpace(c.Grupo) ? "Grupo" : c.Grupo.Trim();
            if (!_grupos.TryGetValue(grupo, out var g))
            {
                g = _grupos[grupo] = Obj.Dic(_d, ("FT", Obj.N("Btn")), ("T", Obj.T(Livre(grupo))), ("Ff", Obj.I(ff | 1 << 15 | 1 << 14)), ("Kids", Obj.Lista(_d)), ("V", Obj.N("Off")), ("DV", Obj.N("Off")), ("Opt", Obj.Lista(_d)));
                _campos.Elements.Add(Obj.Ref(_d, g));
            }
            else if (ff != 0) g.Elements["/Ff"] = Obj.I((int)g.Num("Ff", 0) | ff);
            var filhos = g.Arr("Kids"); var valor = filhos.Elements.Count.ToString();      // o nome de cada opção é o número dela; o texto fica no Opt
            g.Arr("Opt").Elements.Add(Obj.T(string.IsNullOrWhiteSpace(c.Nome) ? "Opção " + (filhos.Elements.Count + 1) : c.Nome));
            filhos.Elements.Add(rw);
            w.Elements["/Parent"] = Obj.Ref(_d, g);
            bool este = c.Marcado && g.Nome("V") == "Off";
            if (este) { g.Elements["/V"] = Obj.N(valor); g.Elements["/DV"] = Obj.N(valor); }
            w.Elements["/AS"] = Obj.N(este ? valor : "Off");
            Botoes(i, w, r, giro, valor, k);
        }

        void Botoes(Item i, PdfDictionary w, Rect r, int giro, string sim, double k)
        {
            var mk = w.Dic("MK"); mk.Elements["/CA"] = Obj.T(i.E.Marca switch { Marca.Ponto => "l", Marca.X => "8", _ => "4" });
            var cor = Forma.Cor(i.E.Letra) ?? Colors.Black;
            _fontes.Elements["/ZaDb"] = _r.Fonte("ZapfDingbats"); w.Elements["/DA"] = Obj.T($"/ZaDb 0 Tf {PdfContentWriter.Tinta(cor)} rg");
            w.Elements["/AP"] = Obj.Dic(_d, ("N", Obj.Dic(_d, (sim, Aparencia(i, r, giro, true, k)), ("Off", Aparencia(i, r, giro, false, k)))));
        }

        /// <summary>O desenho do campo parado. O giro desfaz o da página: o campo fica em pé para quem lê.</summary>
        PdfReference Aparencia(Item i, Rect r, int giro, bool marcado, double k)
        {
            var c = new PdfContentWriter(_r); var z = new Rect(0, 0, r.Width, r.Height); double w = r.Width * k, h = r.Height * k;
            c.Cru($"{PdfContentWriter.F(k)} 0 0 {PdfContentWriter.F(-k)} 0 {PdfContentWriter.F(h)} cm");
            foreach (var p in Desenho.Moldura(i, z)) c.Parte(p);
            bool texto = i.Tipo is not (Tipo.CampoMarcar or Tipo.CampoOpcao);
            double m = i.E.Traco == null ? 0 : i.E.Espessura;
            // o "/Tx BMC" marca o pedaço que o leitor troca quando a pessoa digita
            if (texto) c.Cru($"/Tx BMC q {PdfContentWriter.F(m)} {PdfContentWriter.F(m)} {PdfContentWriter.F(Math.Max(0, r.Width - 2 * m))} {PdfContentWriter.F(Math.Max(0, r.Height - 2 * m))} re W n");
            foreach (var p in Desenho.Conteudo(i, z, marcado)) c.Parte(p);
            if (texto) c.Cru("Q EMC");
            Matrix? g = giro switch { 90 => new Matrix(0, 1, -1, 0, h, 0), 180 => new Matrix(-1, 0, 0, -1, w, h), 270 => new Matrix(0, -1, 1, 0, 0, w), _ => null };
            return c.Forma(w, h, g);
        }

        public void Fechar()
        {
            if (_campos.Elements.Count == 0) return;
            if (!_fontes.Elements.ContainsKey("/Helv")) _fontes.Elements["/Helv"] = _r.Fonte("Helvetica");
            var f = Obj.Dic(_d, ("Fields", _campos), ("DR", Obj.Dic(_d, ("Font", _fontes))), ("DA", _aparencia ?? Obj.T("/Helv 0 Tf 0 g")));
            ((PdfDictionary)_d.Internals.Catalog).Elements["/AcroForm"] = Obj.Ref(_d, f);
        }
    }
}
