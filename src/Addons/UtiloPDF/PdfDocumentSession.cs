using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Pdf
{
    enum Problema { Vazio, Danificado, EmUso, Senha, SenhaErrada, Restrito, SemAcesso, Sumiu, Grande }

    /// <summary>Um PDF que não abriu, com a frase que a tela mostra.</summary>
    sealed class PdfNaoAbriu : Exception
    {
        public Problema Qual { get; }
        public string Arquivo { get; }
        public PdfNaoAbriu(Problema p, string arquivo, Exception dentro = null) : base(Frase(p, Path.GetFileName(arquivo)), dentro) { Qual = p; Arquivo = arquivo; }
        static string Frase(Problema p, string n) => p switch
        {
            Problema.Vazio => $"“{n}” está vazio (0 byte).",
            Problema.EmUso => $"“{n}” está aberto em outro programa. Feche e tente de novo.",
            Problema.Senha => $"“{n}” tem senha.",
            Problema.SenhaErrada => "Senha incorreta.",
            Problema.Restrito => $"“{n}” não permite alterações. Digite a senha de permissões.",
            Problema.SemAcesso => $"O Windows não deixou abrir “{n}”.",
            Problema.Sumiu => $"“{n}” não foi encontrado. Se ele estiver no OneDrive, confira a internet.",
            Problema.Grande => $"“{n}” passa de 1,5 GB, o limite do Utilo PDF.",
            _ => $"“{n}” está danificado ou não é um PDF.",
        };
    }

    /// <summary>Um PDF de origem. Os bytes ficam aqui, uma vez só, e nunca mudam: por isso dá para salvar por cima do próprio original.</summary>
    sealed class Origem
    {
        public string Id { get; init; }
        public string Caminho { get; init; }
        public string Nome { get; init; }
        /// <summary>Já sem senha: a proteção nova é escolhida em Proteger.</summary>
        public byte[] Bytes { get; init; }
        public (double W, double H)[] Paginas { get; init; }
        public bool Protegido { get; init; }
        public bool Assinado { get; init; }
        /// <summary>Os campos que o Utilo tinha posto neste arquivo, por página: já não estão nos bytes. Nulo: nenhum.</summary>
        public System.Collections.Immutable.ImmutableArray<Item>[] Campos { get; init; }
        public long Tamanho { get; init; }
        public DateTime Quando { get; init; }
        internal IntPtr Doc; internal GCHandle Preso;
    }

    /// <summary>
    /// Os PDFs abertos nesta janela. A pdfium só recebe um documento quando alguém pede uma página dele, e devolve tudo em <see cref="SoltarNativos"/>.
    /// </summary>
    sealed class PdfDocumentSession : IDisposable
    {
        readonly ConcurrentDictionary<string, Origem> _origens = new();
        bool _fechada;

        public Origem De(string id) => id != null && _origens.TryGetValue(id, out var o) ? o : null;
        public IEnumerable<Origem> Todas => _origens.Values;

        /// <summary>Lê o arquivo inteiro (o OneDrive baixa nessa hora) e confere se a pdfium abre todas as páginas.</summary>
        public async Task<Origem> Abrir(string arquivo, string senha, CancellationToken t)
        {
            byte[] b; FileInfo f = new(arquivo);
            try
            {
                if (!f.Exists) throw new PdfNaoAbriu(Problema.Sumiu, arquivo);
                if (f.Length == 0) throw new PdfNaoAbriu(Problema.Vazio, arquivo);
                if (f.Length > 1_500_000_000) throw new PdfNaoAbriu(Problema.Grande, arquivo);
                using var s = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.Asynchronous | FileOptions.SequentialScan);
                b = new byte[s.Length]; await s.ReadExactlyAsync(b, t).ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException ex) { throw new PdfNaoAbriu(Problema.SemAcesso, arquivo, ex); }
            catch (EndOfStreamException ex) { throw new PdfNaoAbriu(Problema.Danificado, arquivo, ex); }
            catch (IOException ex) { throw new PdfNaoAbriu((ex.HResult & 0xFFFF) is 32 or 33 ? Problema.EmUso : Problema.Sumiu, arquivo, ex); }
            return await Task.Run(() => DeBytes(b, arquivo, senha, f.LastWriteTimeUtc), t).ConfigureAwait(false);
        }

        public unsafe Origem DeBytes(byte[] b, string arquivo, string senha = null, DateTime quando = default)
        {
            long tamanho = b.LongLength; bool protegido, assinado, nosso; (double, double)[] paginas; System.Collections.Immutable.ImmutableArray<Item>[] campos = null;
            lock (Pdfium.Vez)
            {
                Pdfium.Preparar();
                var doc = Carregar(b, senha, arquivo, out var preso);
                try
                {
                    int n = Pdfium.FPDF_GetPageCount(doc);
                    if (n <= 0) throw new PdfNaoAbriu(Problema.Danificado, arquivo);
                    protegido = Pdfium.FPDF_GetSecurityHandlerRevision(doc) >= 0;
                    if (protegido && (Pdfium.FPDF_GetDocPermissions(doc) & 8) == 0) throw new PdfNaoAbriu(Problema.Restrito, arquivo);
                    paginas = new (double, double)[n]; float* wh = stackalloc float[2];
                    for (int i = 0; i < n; i++) paginas[i] = Pdfium.FPDF_GetPageSizeByIndexF(doc, i, wh) != 0 && wh[0] > 0 && wh[1] > 0 ? (wh[0], wh[1]) : (595.276, 841.89);
                    assinado = Pdfium.FPDF_GetSignatureCount(doc) > 0;
                    nosso = !assinado && Pdfium.FPDF_GetFormType(doc) != 0 && Pdfium.Criador(doc) == PdfExportService.Criador;
                    if (protegido) b = Pdfium.Regravar(doc);
                }
                finally { Pdfium.FPDF_CloseDocument(doc); preso.Free(); }
            }
            // um arquivo que saiu daqui: os campos dele voltam a ser objetos, em vez de ficarem presos embaixo dos novos
            if (nosso)
                try { if (PdfFormReader.Soltar(b, paginas) is { } s) (b, campos) = s; }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Falha.Registrar(ex); }
            var o = new Origem { Id = Guid.NewGuid().ToString("N")[..10], Caminho = arquivo, Nome = Path.GetFileNameWithoutExtension(arquivo), Bytes = b, Paginas = paginas, Protegido = protegido, Assinado = assinado, Campos = campos, Tamanho = tamanho, Quando = quando };
            _origens[o.Id] = o;
            return o;
        }

        static unsafe IntPtr Carregar(byte[] b, string senha, string arquivo, out GCHandle preso)
        {
            preso = GCHandle.Alloc(b, GCHandleType.Pinned);
            var doc = Pdfium.FPDF_LoadMemDocument64((byte*)preso.AddrOfPinnedObject(), (nuint)b.LongLength, Pdfium.Texto(senha));
            if (doc != IntPtr.Zero) return doc;
            uint erro = Pdfium.FPDF_GetLastError(); preso.Free();
            throw new PdfNaoAbriu(erro == Pdfium.ERR_PASSWORD ? senha == null ? Problema.Senha : Problema.SenhaErrada : Problema.Danificado, arquivo);
        }

        /// <summary>O documento na pdfium, aberto na primeira vez. Só dentro de <c>lock (Pdfium.Vez)</c>.</summary>
        internal IntPtr Nativo(Origem o)
        {
            ObjectDisposedException.ThrowIf(_fechada, this);
            if (o.Doc == IntPtr.Zero) { Pdfium.Preparar(); o.Doc = Carregar(o.Bytes, null, o.Caminho, out o.Preso); }
            return o.Doc;
        }

        /// <summary>As páginas de um PDF aberto, com os campos que o Utilo já tinha posto nele.</summary>
        public static IEnumerable<Folha> Folhas(Origem o) => o.Paginas.Select((p, n) => new Folha { Origem = o.Id, Indice = n, De = p.W, DeAltura = p.H, Itens = o.Campos == null ? System.Collections.Immutable.ImmutableArray<Item>.Empty : System.Collections.Immutable.ImmutableArray.CreateRange(o.Campos[n], i => i with { Id = Guid.NewGuid().ToString("N")[..10] }) });

        public void SoltarNativos()
        {
            lock (Pdfium.Vez)
                foreach (var o in _origens.Values)
                    if (o.Doc != IntPtr.Zero) { Pdfium.FPDF_CloseDocument(o.Doc); o.Doc = IntPtr.Zero; o.Preso.Free(); }
        }

        public void Dispose() { SoltarNativos(); lock (Pdfium.Vez) _fechada = true; _origens.Clear(); }
    }
}
