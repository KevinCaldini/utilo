using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Utilo.Addons.Pdf
{
    /// <summary>Atalhos para montar e ler os objetos de um PDF (o PDFsharp chama tudo de Elements).</summary>
    static class Obj
    {
        public static PdfItem N(string nome) => new PdfName("/" + nome);
        public static PdfItem N(double v) => new PdfReal(Math.Round(v, 5));
        public static PdfItem I(int v) => new PdfInteger(v);
        public static PdfItem B(bool v) => new PdfBoolean(v);
        /// <summary>Texto de tela (nomes, dicas, valores): em Unicode, com qualquer acento.</summary>
        public static PdfItem T(string s) => new PdfString(s ?? "", (s ?? "").All(c => c < 128) ? PdfStringEncoding.RawEncoding : PdfStringEncoding.Unicode);

        public static PdfArray Lista(PdfDocument d, params PdfItem[] itens) { var a = new PdfArray(d); foreach (var i in itens) a.Elements.Add(i); return a; }
        public static PdfArray Numeros(PdfDocument d, params double[] v) => Lista(d, v.Select(N).ToArray());
        public static PdfDictionary Dic(PdfDocument d, params (string K, PdfItem V)[] itens) { var r = new PdfDictionary(d); foreach (var (k, v) in itens) if (v != null) r.Elements["/" + k] = v; return r; }
        /// <summary>Põe o objeto no documento e devolve a referência a ele.</summary>
        public static PdfReference Ref(PdfDocument d, PdfObject o) { if (o.Reference == null) d.Internals.AddObject(o); return o.Reference; }

        /// <summary>O valor de verdade, atrás de uma ou mais referências; nulo quando ela aponta para nada.</summary>
        public static PdfItem Achar(PdfItem i)
        {
            for (int n = 0; i is PdfReference r && n < 32; n++) i = r.Value;
            return i is PdfNull or PdfNullObject or PdfReference ? null : i;
        }
        public static PdfItem Em(this PdfDictionary d, string k) => d != null && d.Elements.TryGetValue("/" + k, out var v) ? Achar(v) : null;
        public static PdfDictionary Dic(this PdfDictionary d, string k) => Em(d, k) as PdfDictionary;
        public static PdfArray Arr(this PdfDictionary d, string k) => Em(d, k) as PdfArray;
        public static string Nome(this PdfDictionary d, string k) => NomeDe(Em(d, k));
        public static string NomeDe(PdfItem i) => i switch { PdfName n => n.Value.TrimStart('/'), PdfNameObject n => n.Value.TrimStart('/'), _ => null };
        public static string Texto(PdfItem i) => i switch { PdfString s => s.Value, PdfStringObject s => s.Value, _ => null };
        public static double? Num(PdfItem i) => Achar(i) switch { PdfInteger n => n.Value, PdfReal n => n.Value, PdfIntegerObject n => n.Value, PdfRealObject n => n.Value, PdfLongInteger n => n.Value, _ => null };
        public static double Num(this PdfDictionary d, string k, double padrao) => Num(Em(d, k)) ?? padrao;
        public static double[] Numeros(PdfItem i) => Achar(i) switch
        {
            PdfRectangle r => new[] { r.X1, r.Y1, r.X2, r.Y2 },
            PdfArray a => a.Elements.Select(x => Num(x) ?? 0).ToArray(),
            _ => null,
        };

        /// <summary>O conteúdo sem os filtros; nulo se for um filtro que não se abre aqui.</summary>
        public static byte[] Aberto(PdfDictionary d)
        {
            if (d.Stream == null) return null;
            if (d.Em("Filter") == null) return d.Stream.Value;
            try { return d.Stream.UnfilteredValue is { } v && !ReferenceEquals(v, d.Stream.Value) ? v : null; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Falha.Registrar(ex); return null; }
        }

        public static PdfDictionary Fluxo(PdfDocument d, byte[] claro, params (string K, PdfItem V)[] itens)
        {
            var r = Dic(d, itens); var b = Encolher(claro);
            r.CreateStream(b); r.Elements["/Filter"] = N("FlateDecode"); r.Elements["/Length"] = I(b.Length);
            return r;
        }
        public static byte[] Encolher(byte[] claro)
        {
            using var m = new System.IO.MemoryStream();
            using (var z = new System.IO.Compression.ZLibStream(m, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(claro);
            return m.ToArray();
        }
    }

    /// <summary>
    /// Os comandos de desenho de uma página, escritos no mesmo sistema da tela (pontos, y para baixo). Guarda também os recursos que usou.
    /// </summary>
    sealed class PdfContentWriter
    {
        readonly StringBuilder _s = new();
        readonly RecursosDoPdf _r;
        readonly Dictionary<string, PdfItem> _fontes = new(), _imagens = new(), _estados = new();
        public PdfContentWriter(RecursosDoPdf r) => _r = r;
        public bool Vazio => _s.Length == 0;
        public override string ToString() => _s.ToString();

        public static string F(double v) { v = Math.Round(v, 4); return (v == 0 ? 0 : v).ToString("0.####", CultureInfo.InvariantCulture); }
        static string P(Point p) => F(p.X) + " " + F(p.Y);
        public static string Tinta(Color c) => $"{F(c.R / 255.0)} {F(c.G / 255.0)} {F(c.B / 255.0)}";
        public PdfContentWriter Cru(string s) { _s.Append(s).Append('\n'); return this; }
        public PdfContentWriter Matriz(Matrix m) => Cru($"{F6(m.M11)} {F6(m.M12)} {F6(m.M21)} {F6(m.M22)} {F(m.OffsetX)} {F(m.OffsetY)} cm");
        static string F6(double v) => (Math.Abs(v) < 1e-9 ? 0 : v).ToString("0.#######", CultureInfo.InvariantCulture);

        public void Opacidade(double o) { if (o >= 0.999) return; var n = "G" + (int)Math.Round(o * 1000); _estados[n] = _r.Estado(o); Cru("/" + n + " gs"); }

        public void Parte(Parte p)
        {
            switch (p)
            {
                case Caminho c:
                    if (c.Cheio == null && (c.Risco == null || c.Espessura <= 0)) return;
                    bool risca = c.Risco != null && c.Espessura > 0;
                    if (c.Cheio is { } f) Cru(Tinta(f) + " rg");
                    if (risca) Cru($"{Tinta(c.Risco.Value)} RG {F(c.Espessura)} w");
                    bool fechado = Trajeto(c.G);
                    if (risca) _s.Insert(_marca, fechado ? "0 J 0 j\n" : "1 J 1 j\n");
                    Cru(c.Cheio == null ? "S" : risca ? "B" : "f");
                    break;
                case Letras l:
                    var nome = Base14.Nome(l.E.Fonte, l.E.Negrito, l.E.Italico); var apelido = RecursosDoPdf.Apelido(nome);
                    _fontes[apelido] = _r.Fonte(nome);
                    Cru($"BT {Tinta(l.Cor)} rg /{apelido} {F(l.L.Corpo)} Tf 1 0 0 -1 {F(l.X)} {F(l.Base)} Tm <{Convert.ToHexString(Base14.Bytes(l.L.Todas[l.I].Texto))}> Tj ET");
                    break;
                case Figura g:
                    var img = g.Pronta != null ? _r.Imagem(g.Pronta) : _r.Imagem(g.Chave); if (img == null) return;
                    var id = "I" + img.ObjectNumber; _imagens[id] = img;
                    Cru($"q {F(g.Onde.Width)} 0 0 {F(-g.Onde.Height)} {F(g.Onde.X)} {F(g.Onde.Bottom)} cm /{id} Do Q");
                    break;
            }
        }

        int _marca;
        /// <summary>O caminho em comandos do PDF. As curvas saem como Bézier, nunca como pedacinhos de reta.</summary>
        bool Trajeto(Geometry g)
        {
            _marca = _s.Length; bool fechado = true;
            var pg = g as PathGeometry ?? PathGeometry.CreateFromGeometry(g);
            foreach (var f in pg.Figures)
            {
                var a = f.StartPoint; Cru(P(a) + " m"); fechado &= f.IsClosed;
                void C(Point b, Point c, Point d) { Cru($"{P(b)} {P(c)} {P(d)} c"); a = d; }
                void Q(Point b, Point d) => C(a + (b - a) * 2 / 3, d + (b - d) * 2 / 3, d);
                foreach (var s in f.Segments)
                    switch (s)
                    {
                        case LineSegment l: Cru(P(l.Point) + " l"); a = l.Point; break;
                        case PolyLineSegment l: foreach (var p in l.Points) Cru(P(p) + " l"); a = l.Points[^1]; break;
                        case BezierSegment b: C(b.Point1, b.Point2, b.Point3); break;
                        case PolyBezierSegment b: for (int i = 0; i + 2 < b.Points.Count; i += 3) C(b.Points[i], b.Points[i + 1], b.Points[i + 2]); break;
                        case QuadraticBezierSegment q: Q(q.Point1, q.Point2); break;
                        case PolyQuadraticBezierSegment q: for (int i = 0; i + 1 < q.Points.Count; i += 2) Q(q.Points[i], q.Points[i + 1]); break;
                        default: throw new NotSupportedException(s.GetType().Name);
                    }
                if (f.IsClosed) Cru("h");
            }
            return fechado;
        }

        /// <summary>Usa outro desenho pronto (uma página de outro PDF, por exemplo).</summary>
        public void Usar(PdfReference forma) { var id = "X" + forma.ObjectNumber; _imagens[id] = forma; Cru("/" + id + " Do"); }

        /// <summary>O desenho como um objeto próprio, com os recursos dele: não se mistura com os nomes que a página já usa.</summary>
        public PdfReference Forma(double w, double h, Matrix? m = null, bool grupo = false)
        {
            var d = _r.Doc; var rec = Obj.Dic(d);
            void Por(string k, Dictionary<string, PdfItem> de) { if (de.Count > 0) rec.Elements["/" + k] = Obj.Dic(d, de.Select(x => (x.Key, x.Value)).ToArray()); }
            Por("Font", _fontes); Por("XObject", _imagens); Por("ExtGState", _estados);
            var f = Obj.Fluxo(d, Encoding.Latin1.GetBytes(_s.ToString()), ("Type", Obj.N("XObject")), ("Subtype", Obj.N("Form")), ("BBox", Obj.Numeros(d, 0, 0, w, h)), ("Resources", rec));
            if (m is { } x) f.Elements["/Matrix"] = Obj.Numeros(d, x.M11, x.M12, x.M21, x.M22, x.OffsetX, x.OffsetY);
            if (grupo) f.Elements["/Group"] = Obj.Dic(d, ("S", Obj.N("Transparency")));
            return Obj.Ref(d, f);
        }
    }

    /// <summary>Fontes, imagens e transparências do arquivo novo, uma vez só cada uma, por mais páginas que as usem.</summary>
    sealed class RecursosDoPdf
    {
        public PdfDocument Doc { get; }
        public RecursosDoPdf(PdfDocument d) => Doc = d;
        readonly Dictionary<string, PdfReference> _fontes = new(), _imagens = new();
        readonly Dictionary<System.Windows.Media.Imaging.BitmapSource, PdfReference> _prontas = new();
        readonly Dictionary<int, PdfReference> _estados = new();

        /// <summary>O nome curto que os programas de PDF já conhecem para as fontes de formulário.</summary>
        public static string Apelido(string nome) => nome switch
        {
            "Helvetica" => "Helv", "Helvetica-Bold" => "HeBo", "Helvetica-Oblique" => "HeOb", "Helvetica-BoldOblique" => "HeBO",
            "Times-Roman" => "TiRo", "Times-Bold" => "TiBo", "Times-Italic" => "TiIt", "Times-BoldItalic" => "TiBI",
            "Courier" => "Cour", "Courier-Bold" => "CoBo", "Courier-Oblique" => "CoOb", "Courier-BoldOblique" => "CoBO", _ => "ZaDb",
        };

        public PdfReference Fonte(string nome)
        {
            if (_fontes.TryGetValue(nome, out var r)) return r;
            var f = Obj.Dic(Doc, ("Type", Obj.N("Font")), ("Subtype", Obj.N("Type1")), ("BaseFont", Obj.N(nome)));
            if (nome != "ZapfDingbats") f.Elements["/Encoding"] = Obj.N("WinAnsiEncoding");
            return _fontes[nome] = Obj.Ref(Doc, f);
        }
        public PdfReference Estado(double o)
        {
            int k = (int)Math.Round(o * 1000); if (_estados.TryGetValue(k, out var r)) return r;
            return _estados[k] = Obj.Ref(Doc, Obj.Dic(Doc, ("Type", Obj.N("ExtGState")), ("ca", Obj.N(o)), ("CA", Obj.N(o))));
        }
        public PdfReference Imagem(string chave)
        {
            if (chave == null || Midia.Bytes(chave) is not { } b) return null;
            if (_imagens.TryGetValue(chave, out var r)) return r;
            return _imagens[chave] = b.Length > 2 && b[0] == 0xFF && b[1] == 0xD8 ? Jpeg(b) : Pixels(Midia.Abrir(b));
        }
        public PdfReference Imagem(System.Windows.Media.Imaging.BitmapSource s) => _prontas.TryGetValue(s, out var r) ? r : _prontas[s] = Pixels(s);

        /// <summary>O JPEG entra como está, sem perder qualidade de novo.</summary>
        public PdfReference Jpeg(byte[] b)
        {
            var f = System.Windows.Media.Imaging.BitmapDecoder.Create(new System.IO.MemoryStream(b), System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
            bool cinza = f.Format == PixelFormats.Gray8;
            if (!cinza && f.Format != PixelFormats.Bgr24 && f.Format != PixelFormats.Bgr32) return Pixels(Midia.Pronta(f));
            var d = Obj.Dic(Doc, ("Type", Obj.N("XObject")), ("Subtype", Obj.N("Image")), ("Width", Obj.I(f.PixelWidth)), ("Height", Obj.I(f.PixelHeight)), ("BitsPerComponent", Obj.I(8)),
                ("ColorSpace", Obj.N(cinza ? "DeviceGray" : "DeviceRGB")), ("Filter", Obj.N("DCTDecode")), ("Length", Obj.I(b.Length)));
            d.CreateStream(b);
            return Obj.Ref(Doc, d);
        }

        PdfReference Pixels(System.Windows.Media.Imaging.BitmapSource s)
        {
            var p = Midia.Pixels(s); int n = p.Length / 4; var cor = new byte[n * 3]; var alfa = new byte[n]; bool temAlfa = false;
            // onde não aparece nada vai a cor média do desenho: preto ali viraria uma sujeira cinza nos leitores que suavizam a imagem
            long sb = 0, sg = 0, sr = 0, peso = 1;
            for (int i = 0; i < p.Length; i += 4) { int a = p[i + 3]; sb += p[i] * a; sg += p[i + 1] * a; sr += p[i + 2] * a; peso += a; }
            for (int i = 0; i < n; i++)
            {
                alfa[i] = p[4 * i + 3]; temAlfa |= alfa[i] != 255;
                if (alfa[i] == 0) { cor[3 * i] = (byte)(sr / peso); cor[3 * i + 1] = (byte)(sg / peso); cor[3 * i + 2] = (byte)(sb / peso); continue; }
                cor[3 * i] = p[4 * i + 2]; cor[3 * i + 1] = p[4 * i + 1]; cor[3 * i + 2] = p[4 * i];
            }
            (string, PdfItem)[] Cabeca(string espaco) => new[] { ("Type", Obj.N("XObject")), ("Subtype", Obj.N("Image")), ("Width", Obj.I(s.PixelWidth)), ("Height", Obj.I(s.PixelHeight)), ("BitsPerComponent", Obj.I(8)), ("ColorSpace", Obj.N(espaco)) };
            var d = Obj.Fluxo(Doc, cor, Cabeca("DeviceRGB"));
            if (temAlfa) d.Elements["/SMask"] = Obj.Ref(Doc, Obj.Fluxo(Doc, alfa, Cabeca("DeviceGray")));
            return Obj.Ref(Doc, d);
        }
    }
}
