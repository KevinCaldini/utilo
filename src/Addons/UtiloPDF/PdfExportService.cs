using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// Monta o arquivo final: as páginas originais copiadas (texto continua texto), o fundo atrás ou por cima, o que foi desenhado e os campos.
    /// Grava sempre num .tmp que só toma o lugar do arquivo quando está inteiro.
    /// </summary>
    sealed class PdfExportService
    {
        public const string Criador = "Utilo PDF";
        readonly PdfDocumentSession _s;
        readonly Dictionary<string, byte[]> _limpos = new();
        public PdfExportService(PdfDocumentSession s) => _s = s;

        /// <param name="andamento">De 0 a 1.</param>
        public byte[] Montar(Estado e, IReadOnlyList<Folha> folhas, Nivel nivel, Protecao senha, Action<double> andamento, CancellationToken t)
        {
            using var d = Documento(e.Nome, folhas, x => andamento?.Invoke(x * (nivel == Nivel.Nenhum ? 0.95 : 0.6)), t);
            PdfCompressionService.Juntar(d);      // o mesmo PDF aberto duas vezes não leva as imagens em dobro
            PdfCompressionService.Aplicar(d, nivel, x => andamento?.Invoke(0.6 + x * 0.35), t);
            PdfSecurityService.Aplicar(d, senha);
            t.ThrowIfCancellationRequested();
            var m = new MemoryStream(); d.Save(m, false);
            andamento?.Invoke(1);
            return m.ToArray();
        }

        public static void Gravar(string arquivo, byte[] b, CancellationToken t)
        {
            var tmp = arquivo + "." + Guid.NewGuid().ToString("N")[..6] + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(arquivo));
                using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20)) { f.Write(b); f.Flush(true); }
                t.ThrowIfCancellationRequested();
                if (File.Exists(arquivo)) File.Replace(tmp, arquivo, null, true); else File.Move(tmp, arquivo);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        // ---------------- montagem ----------------

        PdfDocument Documento(string nome, IReadOnlyList<Folha> folhas, Action<double> andamento, CancellationToken t)
        {
            var d = new PdfDocument(); d.Options.CompressContentStreams = false;     // os nossos já saem comprimidos
            var r = new RecursosDoPdf(d); var formulario = new PdfFormFieldService(d, r);
            var copias = new Dictionary<string, PdfCopier>(); var ordem = new List<PdfCopier>();
            bool tarja = folhas.Any(PdfRedactionService.Tem);
            _emUnidades = folhas.Any(f => f.Regua > 1.01 && f.Itens.Any(i => i.EhCampo));
            var paginas = folhas.Select(_ => (PdfDictionary)d.AddPage()).ToArray();
            foreach (var p in paginas) p.Elements.Remove("/Group");
            try
            {
                // primeiro todas as páginas que vão, depois o conteúdo: um link da primeira pode levar à última
                for (int i = 0; i < folhas.Count; i++)
                    if (!PdfRedactionService.Tem(folhas[i])) Copia(folhas[i].Origem).Registrar(folhas[i].Indice, paginas[i]);

                PdfCopier Copia(string origem)
                {
                    if (copias.TryGetValue(origem, out var c)) return c;
                    ordem.Add(c = copias[origem] = new PdfCopier(Ler(_s.De(origem) ?? throw new InvalidOperationException("origem fechada")), d));
                    return c;
                }
                for (int i = 0; i < folhas.Count; i++)
                {
                    t.ThrowIfCancellationRequested(); andamento?.Invoke((double)i / folhas.Count);
                    var f = folhas[i];
                    if (PdfRedactionService.Tem(f)) Tarjada(d, r, formulario, paginas[i], f, t);
                    else Pagina(d, r, formulario, paginas[i], f, Copia(f.Origem), Copia, tarja);
                }

                var raiz = (PdfDictionary)d.Internals.Catalog; var marcadores = new List<PdfCopier.Marcador>(); List<PdfItem> camadas = new(), apagadas = new();
                foreach (var c in ordem)
                {
                    formulario.Juntar(c.Formulario());
                    marcadores.AddRange(c.Indice());
                    var (todas, off) = c.Camadas(); camadas.AddRange(todas); apagadas.AddRange(off);
                    if (!raiz.Elements.ContainsKey("/Lang") && c.Lingua() is { } l) raiz.Elements["/Lang"] = l;
                }
                // a ordem importa: os campos novos pegam os nomes que sobraram dos originais
                foreach (var (f, p) in folhas.Zip(paginas)) Campos(d, formulario, p, f, copias);
                formulario.Fechar();
                if (marcadores.Count > 0) { raiz.Elements["/Outlines"] = Indice(d, marcadores); raiz.Elements["/PageMode"] = Obj.N("UseOutlines"); }
                if (camadas.Count > 0) raiz.Elements["/OCProperties"] = Obj.Dic(d, ("OCGs", Obj.Lista(d, camadas.ToArray())), ("D", Obj.Dic(d, ("Order", Obj.Lista(d, camadas.ToArray())), ("OFF", Obj.Lista(d, apagadas.ToArray())))));
                d.Info.Title = nome ?? "";
                if (!tarja && ordem.Count == 1 && ordem[0].De.Info.Author is { Length: > 0 } autor) d.Info.Author = autor;
                d.Info.Creator = Criador;
                return d;
            }
            catch { d.Dispose(); throw; }
            finally { foreach (var c in copias.Values) c.De.Dispose(); }
        }

        PdfDocument Ler(Origem o)
        {
            PdfDocument Abrir(byte[] b) => PdfReader.Open(new MemoryStream(b, false), PdfDocumentOpenMode.Import);
            if (_limpos.TryGetValue(o.Id, out var limpo)) return Abrir(limpo);
            try { var d = Abrir(o.Bytes); if (d.PageCount == o.Paginas.Length) return d; d.Dispose(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Falha.Registrar(ex); }
            // estrutura que o PDFsharp não entende (índice quebrado, por exemplo): a PDFium regrava e a leitura é refeita
            byte[] novo; lock (Pdfium.Vez) novo = Pdfium.Regravar(_s.Nativo(o));
            _limpos[o.Id] = novo;
            return Abrir(novo);
        }

        /// <summary>
        /// Uma página de escaneado com metros de largura e campos nela sai num papel comum, com a escala dela no UserUnit: o tamanho de verdade é o
        /// mesmo. O Chrome desenha a setinha e a barra de uma lista sempre com 13 pontos: numa página de 2544, ninguém acertava o clique nelas. Vale
        /// para todas as grandes do documento, senão uma sairia pequena ao lado de outra enorme.
        /// </summary>
        bool _emUnidades;
        bool EmUnidades(Folha f) => _emUnidades && !f.A4 && f.Regua > 1.01;

        /// <summary>Da folha na tela para o arquivo, numa página que sai do tamanho que veio.</summary>
        public static Matrix DaFolha(Folha f, (double X0, double Y0, double X1, double Y1, int Giro) c)
        {
            bool deitada = c.Giro is 90 or 270; double w = c.X1 - c.X0, h = c.Y1 - c.Y0;
            return new Matrix((deitada ? h : w) / f.W, 0, 0, (deitada ? w : h) / f.H, 0, 0) * PdfCopier.ParaArquivo(c);
        }
        static Matrix DaFolhaNova(Folha f, int giro) => giro is 90 or 270 ? PdfCopier.ParaArquivo((0, 0, f.H, f.W, giro)) : PdfCopier.ParaArquivo((0, 0, f.W, f.H, giro));

        void Pagina(PdfDocument d, RecursosDoPdf r, PdfFormFieldService formulario, PdfDictionary p, Folha f, PdfCopier c, Func<string, PdfCopier> outra, bool limpar)
        {
            var velha = c.Pagina(f.Indice); var caixa = c.Caixa(f.Indice); var antes = PdfCopier.ParaArquivo(caixa);
            // a pdfium pode arredondar o tamanho da página: a folha da tela se ajusta à caixa do arquivo
            bool deitada = caixa.Giro is 90 or 270; double bw = caixa.X1 - caixa.X0, bh = caixa.Y1 - caixa.Y0;
            if (deitada) (bw, bh) = (bh, bw);
            Matrix tela, conteudo = Matrix.Identity;
            if (caixa.Giro != 0) p.Elements["/Rotate"] = Obj.I(caixa.Giro); else p.Elements.Remove("/Rotate");
            bool nova = f.A4 || EmUnidades(f);
            if (nova)
            {
                var (k, x, y) = f.Lugar(); double w = deitada ? f.H : f.W, h = deitada ? f.W : f.H;
                p.Elements["/MediaBox"] = Obj.Numeros(d, 0, 0, Math.Round(w, 3), Math.Round(h, 3));
                tela = DaFolhaNova(f, caixa.Giro);
                if (!f.A4) p.Elements["/UserUnit"] = Obj.N(f.Regua * velha.Num("UserUnit", 1));
                var volta = antes; volta.Invert();
                conteudo = volta * new Matrix(k * f.De / bw, 0, 0, k * f.DeAltura / bh, x, y) * tela;
            }
            else
            {
                p.Elements["/MediaBox"] = c.Copiar(velha.Em("MediaBox")) is PdfArray or PdfRectangle ? Obj.Numeros(d, Obj.Numeros(velha.Em("MediaBox"))) : Obj.Numeros(d, caixa.X0, caixa.Y0, caixa.X1, caixa.Y1);
                p.Elements["/CropBox"] = Obj.Numeros(d, caixa.X0, caixa.Y0, caixa.X1, caixa.Y1);
                if (velha.Em("UserUnit") is { } u) p.Elements["/UserUnit"] = c.Copiar(u);
                tela = DaFolha(f, caixa);
            }

            var recursos = velha.Elements.TryGetValue("/Resources", out var rv) && Obj.Achar(rv) is PdfDictionary vr ? Recursos(d, c, velha, vr, limpar) : new PdfDictionary(d);
            var xs = recursos.Dic("XObject"); var nossos = new PdfDictionary(d);
            if (xs != null) foreach (var (k, v) in xs.Elements) nossos.Elements[k] = v;
            recursos.Elements["/XObject"] = nossos;

            var partes = new List<PdfItem>();
            void Linha(string s) => partes.Add(Obj.Ref(d, Obj.Fluxo(d, System.Text.Encoding.Latin1.GetBytes(s))));
            string Mat(Matrix m) => new PdfContentWriter(r).Matriz(m).ToString();
            string Usar(PdfReference forma, Matrix m) { var id = "Utilo" + forma.ObjectNumber; nossos.Elements["/" + id] = forma; return $"q {Mat(m)}/{id} Do Q\n"; }

            var fundo = f.Fundo != null ? DoFundo(d, r, f, outra) : null;
            string comeco = f.Fundo?.Atras == true && fundo != null ? Usar(fundo, tela) : "", fim = "\nQ\n";
            comeco += "q\n";
            if (nova) comeco += Mat(conteudo) + $"{PdfContentWriter.F(caixa.X0)} {PdfContentWriter.F(caixa.Y0)} {PdfContentWriter.F(caixa.X1 - caixa.X0)} {PdfContentWriter.F(caixa.Y1 - caixa.Y0)} re W n\n";
            if (Varredura.Conteudo(velha) is { } cru) for (int n = Varredura.Ler(cru).Abertos; n > 0; n--) fim += "Q\n";
            if (f.Fundo?.Atras == false && fundo != null) fim += Usar(fundo, tela);
            var w1 = new PdfContentWriter(r); foreach (var i in f.Itens.Where(i => !i.EhCampo)) foreach (var x in Desenho.De(i, f)) w1.Parte(x);
            if (!w1.Vazio) fim += Usar(w1.Forma(f.W, f.H), tela);

            bool embrulha = comeco != "q\n" || fim != "\nQ\n";      // nada a pôr: salvar de novo não empilha comandos vazios
            if (embrulha) Linha(comeco);
            if (velha.Elements.TryGetValue("/Contents", out var ct))
            {
                if (Obj.Achar(ct) is PdfArray l) foreach (var x in l.Elements) { if (x is PdfReference) partes.Add(c.Copiar(x)); }
                else if (ct is PdfReference) partes.Add(c.Copiar(ct));
            }
            if (embrulha) Linha(fim);
            p.Elements["/Contents"] = Obj.Lista(d, partes.ToArray());
            p.Elements["/Resources"] = recursos;
            if (velha.Elements.TryGetValue("/Group", out var g)) p.Elements["/Group"] = c.Copiar(g);
            foreach (var chave in new[] { "/Trans", "/Dur" }) if (velha.Elements.TryGetValue(chave, out var v)) p.Elements[chave] = c.Copiar(v);

            if (velha.Arr("Annots") is { } an)
            {
                var novas = Obj.Lista(d);
                foreach (var x in an.Elements) if (Obj.Achar(x) is PdfDictionary) { var n = c.Copiar(x); novas.Elements.Add(n); if (nova) Mudar(d, Obj.Achar(n) as PdfDictionary, conteudo); }
                if (novas.Elements.Count > 0) p.Elements["/Annots"] = novas;
            }
        }

        /// <summary>Links e campos antigos acompanham a página que encolheu para caber no A4.</summary>
        static void Mudar(PdfDocument d, PdfDictionary a, Matrix m)
        {
            if (a == null) return;
            foreach (var k in new[] { "Rect", "QuadPoints", "L", "Vertices" })
            {
                if (Obj.Numeros(a.Em(k)) is not { } v) continue;
                for (int i = 0; i + 1 < v.Length; i += 2) { var q = m.Transform(new Point(v[i], v[i + 1])); v[i] = q.X; v[i + 1] = q.Y; }
                a.Elements["/" + k] = Obj.Numeros(d, v);
            }
        }

        /// <summary>
        /// Os recursos da página. Havendo tarja no documento, saem as imagens que a página lista mas não usa: há programas que põem as de todas as
        /// páginas numa lista só, e a que estava debaixo da tarja iria junto.
        /// </summary>
        static PdfDictionary Recursos(PdfDocument d, PdfCopier c, PdfDictionary pagina, PdfDictionary velhos, bool limpar)
        {
            var r = new PdfDictionary(d); HashSet<string> usados = null;
            if (limpar && Varredura.Conteudo(pagina) is { } b) usados = Varredura.Ler(b).Usos.Select(u => u.Nome).ToHashSet();
            foreach (var (k, v) in velhos.Elements)
            {
                if (k != "/XObject") { r.Elements[k] = c.Copiar(v); continue; }
                if (Obj.Achar(v) is not PdfDictionary xs) continue;
                var n = new PdfDictionary(d);
                foreach (var (nome, x) in xs.Elements) if (usados == null || usados.Contains(nome.TrimStart('/'))) n.Elements[nome] = c.Copiar(x);
                r.Elements[k] = n;
            }
            return r;
        }

        PdfReference DoFundo(PdfDocument d, RecursosDoPdf r, Folha f, Func<string, PdfCopier> outra)
        {
            var u = f.Fundo; var w = new PdfContentWriter(r); w.Opacidade(u.Opacidade);
            if (u.Fonte == FonteDoFundo.Pdf)
            {
                if (_s.De(u.Chave) is not { } o) return null;
                var (sw, sh) = o.Paginas[Math.Clamp(u.Pagina, 0, o.Paginas.Length - 1)]; var onde = PdfWatermarkService.Lugar(sw, sh, f, u.Encaixe == Encaixe.Preencher);
                var c = outra(o.Id);
                if (c.ComoForma(u.Pagina) is { } forma)
                {
                    var volta = PdfCopier.ParaArquivo(c.Caixa(u.Pagina)); volta.Invert();
                    w.Matriz(volta * new Matrix(onde.Width / sw, 0, 0, onde.Height / sh, onde.X, onde.Y)); w.Usar(forma);
                }
                else
                {
                    int px = (int)(onde.Width * 200 / 72), py = (int)(onde.Height * 200 / 72);
                    w.Parte(new Figura(null, Midia.Pronta(PdfRenderService.Pagina(_s, o, u.Pagina, px, py, new Int32Rect(0, 0, px, py), false)), onde));
                }
            }
            else
            {
                var (partes, giro) = PdfWatermarkService.De(u, f); if (!giro.IsIdentity) w.Matriz(giro);
                foreach (var x in partes) w.Parte(x);
            }
            return w.Forma(f.W, f.H, null, true);
        }

        /// <summary>Monta a página sozinha, transforma em imagem com as tarjas queimadas e põe só a imagem no arquivo.</summary>
        void Tarjada(PdfDocument d, RecursosDoPdf r, PdfFormFieldService formulario, PdfDictionary p, Folha f, CancellationToken t)
        {
            // as tarjas não entram na montagem: são queimadas depois, nos pixels
            double u1 = EmUnidades(f) ? 1 : f.Regua, rw = f.W * u1, rh = f.H * u1;      // a página sai do tamanho que veio
            var so = f with { Itens = f.Itens.RemoveAll(i => i.Tipo == Tipo.Tarja || i.EhCampo) };
            byte[] sozinha; using (var u = new PdfExportService(_s).Documento("", new[] { so }, null, t)) { var m = new MemoryStream(); u.Save(m, false); sozinha = m.ToArray(); }
            var jpeg = PdfRedactionService.Queimar(sozinha, f, t);
            p.Elements["/MediaBox"] = Obj.Numeros(d, 0, 0, rw, rh); p.Elements.Remove("/Rotate"); if (EmUnidades(f)) p.Elements["/UserUnit"] = Obj.N(f.Regua);
            var img = r.Jpeg(jpeg);
            p.Elements["/Resources"] = Obj.Dic(d, ("XObject", Obj.Dic(d, ("Im", img))));
            p.Elements["/Contents"] = Obj.Ref(d, Obj.Fluxo(d, System.Text.Encoding.Latin1.GetBytes($"q {PdfContentWriter.F(rw)} 0 0 {PdfContentWriter.F(rh)} 0 0 cm /Im Do Q")));
        }

        void Campos(PdfDocument d, PdfFormFieldService formulario, PdfDictionary p, Folha f, Dictionary<string, PdfCopier> copias)
        {
            bool tarja = PdfRedactionService.Tem(f);
            var campos = f.Itens.Where(i => i.EhCampo && !(tarja && PdfRedactionService.Cobre(f, i))).ToList(); if (campos.Count == 0) return;
            var c = tarja ? default : copias[f.Origem].Caixa(f.Indice);
            double k = EmUnidades(f) ? 1 : f.Regua;
            var m = tarja ? new Matrix(k, 0, 0, k, 0, 0) * PdfCopier.ParaArquivo((0, 0, f.W * k, f.H * k, 0)) : f.A4 || EmUnidades(f) ? DaFolhaNova(f, c.Giro) : DaFolha(f, c);
            var an = p.Arr("Annots"); if (an == null) p.Elements["/Annots"] = an = Obj.Lista(d);
            foreach (var i in campos) an.Elements.Add(formulario.Por(i, f, p, m, c.Giro));
        }

        static PdfReference Indice(PdfDocument d, List<PdfCopier.Marcador> topo)
        {
            var raiz = Obj.Dic(d, ("Type", Obj.N("Outlines"))); var rr = Obj.Ref(d, raiz);
            int Ramo(PdfDictionary pai, PdfReference rp, List<PdfCopier.Marcador> l)
            {
                PdfDictionary antes = null; int visiveis = l.Count;
                foreach (var m in l)
                {
                    var n = Obj.Dic(d, ("Title", Obj.T(m.Titulo)), ("Parent", rp), ("Dest", m.Destino)); var rn = Obj.Ref(d, n);
                    if (antes == null) pai.Elements["/First"] = rn; else { antes.Elements["/Next"] = rn; n.Elements["/Prev"] = antes.Reference; }
                    pai.Elements["/Last"] = rn; antes = n;
                    if (m.Filhos.Count > 0) { int f = Ramo(n, rn, m.Filhos); n.Elements["/Count"] = Obj.I(m.Aberto ? f : -f); if (m.Aberto) visiveis += f; }
                }
                return visiveis;
            }
            raiz.Elements["/Count"] = Obj.I(Ramo(raiz, rr, topo));
            return rr;
        }
    }
}
