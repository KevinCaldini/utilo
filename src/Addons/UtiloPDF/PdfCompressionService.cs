using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Utilo.Addons.Pdf
{
    enum Nivel { Nenhum, Leve, Equilibrada, Maxima }

    /// <summary>
    /// Diminui o arquivo refazendo só as imagens grandes demais para o tamanho em que aparecem, e juntando dados repetidos. Texto e desenhos
    /// continuam vetoriais. Uma imagem que não fica menor permanece a original.
    /// </summary>
    static class PdfCompressionService
    {
        static (double Dpi, int Qualidade) De(Nivel n) => n switch { Nivel.Leve => (200, 85), Nivel.Equilibrada => (150, 75), _ => (100, 55) };

        public static void Aplicar(PdfDocument d, Nivel n, Action<double> andamento, CancellationToken t)
        {
            if (n == Nivel.Nenhum) return;
            var (dpi, qualidade) = De(n);
            var tamanhos = Tamanhos(d);
            var fluxos = d.Internals.GetAllObjects().OfType<PdfDictionary>().Where(x => x.Stream != null).ToList();
            var mascaras = new HashSet<PdfItem>(fluxos.Select(x => x.Em("SMask")).Where(x => x != null), ReferenceEqualityComparer.Instance);
            for (int i = 0; i < fluxos.Count; i++)
            {
                t.ThrowIfCancellationRequested(); andamento?.Invoke((double)i / fluxos.Count);
                var x = fluxos[i];
                try
                {
                    if (x.Nome("Subtype") == "Image") { if (!mascaras.Contains(x) && tamanhos.TryGetValue(x, out var pt)) Imagem(x, pt, dpi, qualidade); }
                    else if (x.Em("Filter") == null && x.Stream.Length > 200)
                    {
                        var b = Obj.Encolher(x.Stream.Value);
                        if (b.Length < x.Stream.Length) { x.Stream.Value = b; x.Elements["/Filter"] = Obj.N("FlateDecode"); x.Elements.Remove("/DecodeParms"); }
                    }
                }
                // imagem fora do padrão: fica como veio
                catch (Exception ex) when (ex is NotSupportedException or System.IO.IOException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException) { Falha.Registrar(ex); }
            }
            Juntar(d);
        }

        static void Imagem(PdfDictionary x, Size pt, double dpi, int qualidade)
        {
            int w = (int)x.Num("Width", 0), h = (int)x.Num("Height", 0), bits = (int)x.Num("BitsPerComponent", 8);
            if (w < 32 || h < 32 || bits != 8 || x.Em("ImageMask") is PdfBoolean { Value: true } || x.Em("Mask") != null || x.Em("Decode") != null) return;
            int velho = x.Stream.Length; if (velho < 6000) return;
            if (Abrir(x, w, h) is not { } b) return;
            double k = Math.Min(1, Math.Max(pt.Width * dpi / 72 / w, pt.Height * dpi / 72 / h));
            if (k < 0.92) { b = new TransformedBitmap(b, new ScaleTransform(Math.Max(1, Math.Round(w * k)) / w, Math.Max(1, Math.Round(h * k)) / h)); b = Midia.Pronta(b, b.Format == PixelFormats.Gray8 ? PixelFormats.Gray8 : PixelFormats.Bgr24); }
            var novo = Midia.Jpeg(b, qualidade);
            if (novo.Length > velho * 0.92) return;
            x.Stream.Value = novo;
            foreach (var chave in new[] { "/DecodeParms", "/Intent", "/Name" }) x.Elements.Remove(chave);
            x.Elements["/Filter"] = Obj.N("DCTDecode"); x.Elements["/Width"] = Obj.I(b.PixelWidth); x.Elements["/Height"] = Obj.I(b.PixelHeight); x.Elements["/BitsPerComponent"] = Obj.I(8);
        }

        /// <summary>Só cinza e RGB de 8 bits (os de sempre). CMYK, paletas e preto e branco puro ficam de fora: refazê-los mudaria a cor ou pioraria a letra.</summary>
        static BitmapSource Abrir(PdfDictionary x, int w, int h)
        {
            int canais = x.Em("ColorSpace") switch
            {
                PdfArray a when Obj.NomeDe(Obj.Achar(a.Elements[0])) == "ICCBased" => (int)(Obj.Achar(a.Elements[1]) as PdfDictionary).Num("N", 0),
                PdfArray a when Obj.NomeDe(Obj.Achar(a.Elements[0])) is "CalRGB" => 3,
                PdfArray a when Obj.NomeDe(Obj.Achar(a.Elements[0])) is "CalGray" => 1,
                { } i when Obj.NomeDe(i) == "DeviceRGB" => 3, { } i when Obj.NomeDe(i) == "DeviceGray" => 1, _ => 0,
            };
            if (canais is not (1 or 3)) return null;
            var filtros = x.Em("Filter") is PdfArray f ? f.Elements.Select(e => Obj.NomeDe(Obj.Achar(e))).ToList() : new List<string> { x.Nome("Filter") };
            if (filtros.Count > 0 && filtros[^1] == "DCTDecode")
            {
                var cru = x.Stream.Value;
                if (filtros.Count > 1)      // um JPEG embrulhado em mais um filtro: tira só os de fora
                {
                    var fora = new PdfDictionary(); fora.CreateStream(cru); fora.Elements["/Filter"] = new PdfArray(null, filtros.SkipLast(1).Select(Obj.N).ToArray());
                    if ((cru = Obj.Aberto(fora)) == null) return null;
                }
                var q = BitmapDecoder.Create(new System.IO.MemoryStream(cru), BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
                return q.PixelWidth == w && q.PixelHeight == h && (q.Format == PixelFormats.Gray8 && canais == 1 || q.Format == PixelFormats.Bgr24 && canais == 3) ? Midia.Pronta(q, q.Format) : null;
            }
            if (Obj.Aberto(x) is not { } p || p.Length < w * h * canais) return null;
            var b = BitmapSource.Create(w, h, 96, 96, canais == 1 ? PixelFormats.Gray8 : PixelFormats.Rgb24, null, p, w * canais); b.Freeze(); return b;
        }

        /// <summary>O maior tamanho, em pontos, em que cada imagem aparece no documento.</summary>
        static Dictionary<PdfDictionary, Size> Tamanhos(PdfDocument d)
        {
            var r = new Dictionary<PdfDictionary, Size>(ReferenceEqualityComparer.Instance);
            void Ver(byte[] b, PdfDictionary recursos, Matrix m, int fundo)
            {
                if (b == null || fundo > 6 || recursos.Dic("XObject") is not { } xs) return;
                foreach (var u in Varredura.Ler(b).Usos)
                {
                    if (xs.Dic(u.Nome) is not { } x) continue; var onde = u.Onde * m;
                    if (x.Nome("Subtype") == "Image")
                    {
                        double w = Math.Sqrt(onde.M11 * onde.M11 + onde.M12 * onde.M12), h = Math.Sqrt(onde.M21 * onde.M21 + onde.M22 * onde.M22);
                        r[x] = r.TryGetValue(x, out var s) ? new Size(Math.Max(s.Width, w), Math.Max(s.Height, h)) : new Size(w, h);
                    }
                    else if (x.Nome("Subtype") == "Form")
                    {
                        var mm = Obj.Numeros(x.Em("Matrix")) is { Length: 6 } v ? new Matrix(v[0], v[1], v[2], v[3], v[4], v[5]) : Matrix.Identity;
                        Ver(Obj.Aberto(x), x.Dic("Resources") ?? recursos, mm * onde, fundo + 1);
                    }
                }
            }
            foreach (PdfDictionary p in d.Pages) Ver(Varredura.Conteudo(p), p.Dic("Resources"), Matrix.Identity, 0);
            return r;
        }

        /// <summary>
        /// Dois PDFs iguais (ou o mesmo aberto duas vezes) trazem tudo em dobro. Vale em qualquer nível, porque não muda nada do que se vê. A volta
        /// de novo pega quem só ficou igual depois que a máscara dele virou uma só.
        /// </summary>
        public static void Juntar(PdfDocument d)
        {
            for (int volta = 0; volta < 3; volta++) if (!Repetidos(d, d.Internals.GetAllObjects().OfType<PdfDictionary>().Where(x => x.Stream != null).ToList())) return;
        }

        /// <summary>O mesmo logotipo ou a mesma fonte gravados várias vezes passam a ser um só.</summary>
        static bool Repetidos(PdfDocument d, List<PdfDictionary> fluxos)
        {
            var vistos = new Dictionary<string, PdfReference>(); var troca = new Dictionary<PdfReference, PdfReference>(ReferenceEqualityComparer.Instance);
            foreach (var x in fluxos.Where(x => x.Reference != null && x.Stream.Length > 256))
            {
                var chave = Convert.ToHexString(SHA256.HashData(x.Stream.Value)) + string.Join("|", x.Elements.Where(e => e.Key != "/Length").OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => e.Key + "=" + (e.Value is PdfReference r ? (troca.GetValueOrDefault(r) ?? r).ObjectNumber + " R" : e.Value?.ToString())));
                if (!vistos.TryAdd(chave, x.Reference)) troca[x.Reference] = vistos[chave];
            }
            if (troca.Count == 0) return false;
            void Trocar(PdfItem i)
            {
                if (i is PdfArray a) for (int n = 0; n < a.Elements.Count; n++) { if (a.Elements[n] is PdfReference r) { if (troca.TryGetValue(r, out var novo)) a.Elements[n] = novo; } else Trocar(a.Elements[n]); }
                else if (i is PdfDictionary q) foreach (var k in q.Elements.Keys.ToList()) { if (q.Elements[k] is PdfReference r) { if (troca.TryGetValue(r, out var novo)) q.Elements[k] = novo; } else Trocar(q.Elements[k]); }
            }
            foreach (var o in d.Internals.GetAllObjects()) Trocar(o);
            foreach (var r in troca.Keys) d.Internals.RemoveObject(r.Value);
            return true;
        }
    }
}
