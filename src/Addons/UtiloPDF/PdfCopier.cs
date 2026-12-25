using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// Leva páginas de um PDF de origem para o arquivo novo com tudo o que elas usam, e nada além disso: o que só servia às páginas deixadas
    /// para trás (ou cobertas por uma tarja) não entra. Texto, desenhos, fontes, links e campos continuam os originais.
    /// </summary>
    sealed class PdfCopier
    {
        readonly PdfDocument _de, _para;
        readonly PdfDictionary[] _paginas;
        readonly Dictionary<PdfObject, PdfItem> _feitos = new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<PdfObject, PdfObject> _novas = new(ReferenceEqualityComparer.Instance);       // página velha, página nova
        readonly HashSet<PdfObject> _anotacoes = new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<PdfObject, bool> _campos = new(ReferenceEqualityComparer.Instance);
        readonly Queue<(PdfObject De, PdfObject Para)> _fila = new();
        Dictionary<string, PdfArray> _destinos;

        static readonly HashSet<string> Fora = new() { "/Thumb", "/PieceInfo", "/StructParents", "/StructParent", "/Metadata", "/B", "/Tabs", "/LastModified" };

        public PdfCopier(PdfDocument de, PdfDocument para)
        {
            _de = de; _para = para;
            _paginas = Enumerable.Range(0, de.PageCount).Select(i => (PdfDictionary)de.Pages[i]).ToArray();
        }
        public PdfDocument De => _de;
        public int Quantas => _paginas.Length;
        public PdfDictionary Pagina(int i) => _paginas[i];

        /// <summary>Antes de copiar: quais páginas vão, para os links e os campos saberem quem existe do outro lado.</summary>
        public void Registrar(int indice, PdfDictionary nova)
        {
            var v = _paginas[indice]; _novas[v] = nova;
            foreach (var a in v.Arr("Annots")?.Elements.Select(Obj.Achar).OfType<PdfDictionary>() ?? Array.Empty<PdfDictionary>()) _anotacoes.Add(a);
        }

        public PdfItem Copiar(PdfItem i)
        {
            var r = Trazer(i);
            while (_fila.Count > 0) { var (de, para) = _fila.Dequeue(); Encher(de, para); }
            return r;
        }

        PdfItem Trazer(PdfItem i)
        {
            if (i is PdfReference rf)
            {
                var alvo = rf.Value;
                if (alvo == null) return PdfNull.Value;
                if (_novas.TryGetValue(alvo, out var nova)) return Obj.Ref(_para, nova);
                if (alvo is PdfPage || alvo is PdfDictionary pg && pg.Nome("Type") is "Page" or "Pages") return PdfNull.Value;     // página que ficou de fora
                if (_feitos.TryGetValue(alvo, out var feito)) return feito;
                if (Simples(alvo) is { } s) return _feitos[alvo] = s;
                PdfObject novo = alvo is PdfArray ? new PdfArray(_para) : new PdfDictionary(_para);
                var r = Obj.Ref(_para, novo); _feitos[alvo] = r; _fila.Enqueue((alvo, novo));
                return r;
            }
            switch (i)
            {
                case PdfArray a: var na = new PdfArray(_para); Encher(a, na); return na;
                case PdfDictionary d: var nd = new PdfDictionary(_para); Encher(d, nd); return nd;
                case PdfObject o: return Simples(o) ?? PdfNull.Value;
                default: return i.Clone();
            }
        }

        static PdfItem Simples(PdfObject o) => o switch
        {
            PdfIntegerObject x => new PdfInteger(x.Value), PdfRealObject x => new PdfReal(x.Value), PdfBooleanObject x => new PdfBoolean(x.Value), PdfNameObject x => new PdfName(x.Value),
            PdfStringObject x => new PdfString(x.Value, x.Encoding), PdfNullObject => PdfNull.Value, PdfArray or PdfDictionary => null, _ => PdfNull.Value,
        };

        void Encher(PdfObject de, PdfObject para)
        {
            if (de is PdfArray a) { foreach (var x in a.Elements) ((PdfArray)para).Elements.Add(Trazer(x)); return; }
            var d = (PdfDictionary)de; var n = (PdfDictionary)para;
            bool campo = d.Elements.ContainsKey("/FT") || d.Elements.ContainsKey("/T") && d.Elements.ContainsKey("/Kids") || d.Nome("Subtype") == "Widget";
            foreach (var (k, v) in d.Elements)
            {
                if (Fora.Contains(k) || v == null) continue;
                if (campo && k == "/Kids" && Obj.Achar(v) is PdfArray filhos)
                {
                    var l = new PdfArray(_para);
                    foreach (var f in filhos.Elements) if (Obj.Achar(f) is PdfDictionary fd && Fica(fd)) l.Elements.Add(Trazer(f));
                    n.Elements[k] = l; continue;
                }
                // a assinatura digital vale para o arquivo original; num arquivo regravado ela só acusaria erro
                if (k is "/V" or "/Lock" or "/SV" && campo && TipoDoCampo(d) == "Sig") continue;
                if (k is "/Dest" or "/D" && NomeDoDestino(v) is { } nd && (k == "/Dest" || d.Nome("S") == "GoTo"))
                { if (Destinos().TryGetValue(nd, out var alvo)) n.Elements[k] = Trazer(alvo); continue; }
                n.Elements[k] = Trazer(v);
            }
            if (d.Stream != null) n.CreateStream(d.Stream.Value);
        }

        static string TipoDoCampo(PdfDictionary d) { for (int n = 0; d != null && n < 20; n++, d = d.Dic("Parent")) if (d.Nome("FT") is { } t) return t; return null; }
        /// <summary>Um campo só vai se alguma das caixinhas dele está numa página que vai.</summary>
        bool Fica(PdfDictionary f)
        {
            if (_anotacoes.Contains(f)) return true;
            if (_campos.TryGetValue(f, out var r)) return r;
            _campos[f] = false;
            return _campos[f] = f.Arr("Kids")?.Elements.Select(Obj.Achar).OfType<PdfDictionary>().Any(Fica) == true;
        }

        // ---------------- links para um nome ("capítulo 3"): viram links para a página ----------------

        static string NomeDoDestino(PdfItem v) => Obj.Achar(v) is { } x ? Obj.Texto(x) ?? Obj.NomeDe(x) : null;
        Dictionary<string, PdfArray> Destinos()
        {
            if (_destinos != null) return _destinos;
            _destinos = new();
            PdfDictionary raiz = _de.Internals.Catalog; int limite = 20000;
            void Por(string nome, PdfItem v) { if (nome != null && (Obj.Achar(v) as PdfArray ?? (Obj.Achar(v) as PdfDictionary).Arr("D")) is { } a) _destinos.TryAdd(nome, a); }
            if (raiz.Dic("Dests") is { } velhos) foreach (var (k, v) in velhos.Elements) Por(k.TrimStart('/'), v);
            void No(PdfDictionary no)
            {
                if (no == null || --limite < 0) return;
                if (no.Arr("Names") is { } l) for (int i = 0; i + 1 < l.Elements.Count; i += 2) Por(Obj.Texto(Obj.Achar(l.Elements[i])), l.Elements[i + 1]);
                foreach (var f in no.Arr("Kids")?.Elements ?? Enumerable.Empty<PdfItem>()) No(Obj.Achar(f) as PdfDictionary);
            }
            No(raiz.Dic("Names").Dic("Dests"));
            return _destinos;
        }

        // ---------------- o que é do documento inteiro ----------------

        /// <summary>Os campos do formulário que vão junto, e o resto do formulário (fontes e aparência padrão).</summary>
        public (List<PdfReference> Campos, PdfDictionary Fontes, PdfItem Aparencia) Formulario()
        {
            var campos = new List<PdfReference>();
            if (((PdfDictionary)_de.Internals.Catalog).Dic("AcroForm") is not { } f) return (campos, null, null);
            foreach (var x in f.Arr("Fields")?.Elements ?? Enumerable.Empty<PdfItem>())
                if (x is PdfReference && Obj.Achar(x) is PdfDictionary d && Fica(d) && Copiar(x) is PdfReference r) campos.Add(r);
            return (campos, f.Dic("DR") is { } dr ? (PdfDictionary)Copiar(dr) : null, f.Em("DA") is { } da ? Copiar(da) : null);
        }

        public sealed record Marcador(string Titulo, PdfItem Destino, List<Marcador> Filhos, bool Aberto);
        /// <summary>O índice lateral, só com o que ainda leva a uma página que existe.</summary>
        public List<Marcador> Indice()
        {
            int limite = 20000;
            List<Marcador> Ramo(PdfDictionary pai, int fundo)
            {
                var r = new List<Marcador>(); if (fundo > 30) return r;
                for (var i = pai.Dic("First"); i != null && --limite > 0; i = i.Dic("Next"))
                {
                    var filhos = Ramo(i, fundo + 1);
                    var d = i.Em("Dest") ?? (i.Dic("A") is { } a && a.Nome("S") == "GoTo" ? a.Em("D") : null);
                    if (NomeDoDestino(d) is { } n) d = Destinos().GetValueOrDefault(n);
                    var alvo = d is PdfArray l && l.Elements.Count > 0 && Obj.Achar(l.Elements[0]) is PdfObject pg && _novas.ContainsKey(pg) ? Copiar(l) : null;
                    if (alvo != null || filhos.Count > 0) r.Add(new(Obj.Texto(i.Em("Title")) ?? "", alvo, filhos, i.Num("Count", 0) > 0));
                }
                return r;
            }
            return ((PdfDictionary)_de.Internals.Catalog).Dic("Outlines") is { } o ? Ramo(o, 0) : new();
        }

        /// <summary>As camadas: sem isto, uma camada escondida no original apareceria no arquivo novo.</summary>
        public (List<PdfItem> Todas, List<PdfItem> Desligadas) Camadas()
        {
            var t = new List<PdfItem>(); var off = new List<PdfItem>();
            if (((PdfDictionary)_de.Internals.Catalog).Dic("OCProperties") is not { } oc) return (t, off);
            var d = oc.Dic("D"); bool nasceDesligada = d.Nome("BaseState") == "OFF";
            var ligadas = new HashSet<PdfItem>((d.Arr("ON")?.Elements ?? Enumerable.Empty<PdfItem>()).Select(Obj.Achar), ReferenceEqualityComparer.Instance);
            var desligadas = new HashSet<PdfItem>((d.Arr("OFF")?.Elements ?? Enumerable.Empty<PdfItem>()).Select(Obj.Achar), ReferenceEqualityComparer.Instance);
            foreach (var g in oc.Arr("OCGs")?.Elements ?? Enumerable.Empty<PdfItem>())
            {
                if (Obj.Achar(g) is not PdfDictionary gd || !_feitos.TryGetValue(gd, out var novo)) continue;      // camada que nenhuma página copiada usa
                t.Add(novo); if (desligadas.Contains(gd) || nasceDesligada && !ligadas.Contains(gd)) off.Add(novo);
            }
            return (t, off);
        }

        public PdfItem Lingua() => ((PdfDictionary)_de.Internals.Catalog).Em("Lang") is { } l && Obj.Texto(l) is { Length: > 0 } s ? Obj.T(s) : null;

        // ---------------- uma página ----------------

        /// <summary>A caixa visível da página, no sistema do arquivo, e o giro em graus.</summary>
        public (double X0, double Y0, double X1, double Y1, int Giro) Caixa(int i)
        {
            var p = _paginas[i]; double[] Ler(string k) { var v = Obj.Numeros(p.Em(k)); return v is { Length: >= 4 } ? new[] { Math.Min(v[0], v[2]), Math.Min(v[1], v[3]), Math.Max(v[0], v[2]), Math.Max(v[1], v[3]) } : null; }
            var m = Ler("MediaBox"); if (m == null || m[2] - m[0] <= 0 || m[3] - m[1] <= 0) m = new[] { 0, 0, 612.0, 792 };
            if (Ler("CropBox") is { } c && c[2] > c[0] && c[3] > c[1])
            {
                var x = new[] { Math.Max(m[0], c[0]), Math.Max(m[1], c[1]), Math.Min(m[2], c[2]), Math.Min(m[3], c[3]) };
                if (x[2] > x[0] && x[3] > x[1]) m = x;
            }
            int g = (int)p.Num("Rotate", 0) % 360; if (g < 0) g += 360;
            return (m[0], m[1], m[2], m[3], g / 90 * 90);
        }

        /// <summary>Uma página como desenho único, para servir de papel de fundo; nulo se o conteúdo dela não se abre.</summary>
        public PdfReference ComoForma(int i)
        {
            var p = _paginas[i]; if (Varredura.Conteudo(p) is not { } b) return null;
            var c = Caixa(i);
            var f = Obj.Fluxo(_para, b, ("Type", Obj.N("XObject")), ("Subtype", Obj.N("Form")), ("BBox", Obj.Numeros(_para, c.X0, c.Y0, c.X1, c.Y1)), ("Group", Obj.Dic(_para, ("S", Obj.N("Transparency")))));
            if (p.Elements.TryGetValue("/Resources", out var r)) f.Elements["/Resources"] = Copiar(r);
            return Obj.Ref(_para, f);
        }

        /// <summary>Do sistema da tela (y para baixo, já girada) para o do arquivo.</summary>
        public static Matrix ParaArquivo((double X0, double Y0, double X1, double Y1, int Giro) c) => c.Giro switch
        {
            90 => new Matrix(0, 1, 1, 0, c.X0, c.Y0), 180 => new Matrix(-1, 0, 0, 1, c.X1, c.Y0), 270 => new Matrix(0, -1, -1, 0, c.X1, c.Y1), _ => new Matrix(1, 0, 0, -1, c.X0, c.Y1),
        };
    }
}
