using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// A pdfium.dll. Ela não aceita duas linhas ao mesmo tempo no processo inteiro: toda chamada acontece dentro de <c>lock (Pdfium.Vez)</c>.
    /// </summary>
    static unsafe class Pdfium
    {
        public static readonly object Vez = new();
        static bool _pronta;

        /// <summary>A DLL mora na pasta da extensão, não na do Utilo, e só é carregada quando o primeiro PDF abre.</summary>
        public static void Preparar()
        {
            if (_pronta) return;
            NativeLibrary.SetDllImportResolver(typeof(Pdfium).Assembly, (nome, _, _) =>
                nome == D && Path.Combine(Path.GetDirectoryName(typeof(Pdfium).Assembly.Location) ?? "", D + ".dll") is var aqui && File.Exists(aqui) ? NativeLibrary.Load(aqui) : IntPtr.Zero);
            FPDF_InitLibrary();
            _pronta = true;
        }

        const string D = "pdfium";
        public const int ANNOT = 1, LCD = 2, PRINTING = 0x800, BGRA = 4, BGRx = 3;
        public const uint ERR_FILE = 2, ERR_FORMAT = 3, ERR_PASSWORD = 4, ERR_SECURITY = 5;

        [DllImport(D)] static extern void FPDF_InitLibrary();
        [DllImport(D)] public static extern IntPtr FPDF_LoadMemDocument64(byte* dados, nuint tamanho, byte[] senha);
        [DllImport(D)] public static extern uint FPDF_GetLastError();
        [DllImport(D)] public static extern void FPDF_CloseDocument(IntPtr doc);
        [DllImport(D)] public static extern int FPDF_GetPageCount(IntPtr doc);
        [DllImport(D)] public static extern uint FPDF_GetDocPermissions(IntPtr doc);
        [DllImport(D)] public static extern int FPDF_GetSecurityHandlerRevision(IntPtr doc);
        [DllImport(D)] public static extern int FPDF_GetSignatureCount(IntPtr doc);
        [DllImport(D)] public static extern int FPDF_GetFormType(IntPtr doc);
        [DllImport(D)] public static extern uint FPDF_GetMetaText(IntPtr doc, byte[] qual, byte[] texto, uint tamanho);
        [DllImport(D)] public static extern IntPtr FPDF_LoadPage(IntPtr doc, int i);
        [DllImport(D)] public static extern void FPDF_ClosePage(IntPtr p);
        [DllImport(D)] public static extern float FPDF_GetPageWidthF(IntPtr p);
        [DllImport(D)] public static extern float FPDF_GetPageHeightF(IntPtr p);
        [DllImport(D)] public static extern int FPDF_GetPageSizeByIndexF(IntPtr doc, int i, float* tamanho);
        [DllImport(D)] public static extern IntPtr FPDFBitmap_CreateEx(int w, int h, int formato, byte* pixels, int passo);
        [DllImport(D)] public static extern int FPDFBitmap_FillRect(IntPtr b, int x, int y, int w, int h, uint cor);
        [DllImport(D)] public static extern void FPDFBitmap_Destroy(IntPtr b);
        [DllImport(D)] public static extern void FPDF_RenderPageBitmap(IntPtr b, IntPtr p, int x, int y, int w, int h, int giro, int opcoes);
        [DllImport(D)] public static extern int FPDF_DeviceToPage(IntPtr p, int x, int y, int w, int h, int giro, int dx, int dy, double* px, double* py);

        [DllImport(D)] public static extern IntPtr FPDFText_LoadPage(IntPtr p);
        [DllImport(D)] public static extern void FPDFText_ClosePage(IntPtr t);
        [DllImport(D)] public static extern int FPDFText_CountChars(IntPtr t);
        [DllImport(D)] public static extern int FPDFText_GetCharIndexAtPos(IntPtr t, double x, double y, double tolX, double tolY);
        [DllImport(D)] public static extern uint FPDFText_GetUnicode(IntPtr t, int i);
        [DllImport(D)] public static extern double FPDFText_GetFontSize(IntPtr t, int i);
        [DllImport(D)] public static extern int FPDFText_GetFontWeight(IntPtr t, int i);
        [DllImport(D)] public static extern uint FPDFText_GetFontInfo(IntPtr t, int i, byte[] nome, uint tamanho, int* opcoes);
        [DllImport(D)] public static extern int FPDFText_GetFillColor(IntPtr t, int i, uint* r, uint* g, uint* b, uint* a);
        [DllImport(D)] public static extern int FPDFText_GetMatrix(IntPtr t, int i, float* matriz);

        [StructLayout(LayoutKind.Sequential)] struct Escrita { public int Versao; public delegate* unmanaged[Cdecl]<Escrita*, byte*, uint, int> Bloco; public IntPtr Para; }
        [DllImport(D)] static extern int FPDF_SaveAsCopy(IntPtr doc, Escrita* para, uint opcoes);
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        static int Escrever(Escrita* e, byte* p, uint n)
        {
            try { ((MemoryStream)GCHandle.FromIntPtr(e->Para).Target).Write(new ReadOnlySpan<byte>(p, (int)n)); return 1; }
            catch (Exception ex) { Falha.Registrar(ex); return 0; }
        }

        /// <summary>O documento regravado do zero e sem senha: serve para abrir os protegidos e para arrumar os que têm a estrutura quebrada.</summary>
        public static byte[] Regravar(IntPtr doc)
        {
            using var m = new MemoryStream(); var h = GCHandle.Alloc(m);
            try
            {
                var e = new Escrita { Versao = 1, Bloco = &Escrever, Para = GCHandle.ToIntPtr(h) };
                if (FPDF_SaveAsCopy(doc, &e, 3) == 0 || m.Length == 0) throw new InvalidDataException("a PDFium não conseguiu regravar o documento");
                return m.ToArray();
            }
            finally { h.Free(); }
        }

        /// <summary>O programa que o arquivo diz que o fez.</summary>
        public static string Criador(IntPtr doc) { var b = new byte[256]; uint n = FPDF_GetMetaText(doc, Texto("Creator"), b, 256); return n is > 2 and <= 256 ? Encoding.Unicode.GetString(b, 0, (int)n - 2) : ""; }

        public static byte[] Texto(string s) => s == null ? null : Encoding.UTF8.GetBytes(s + "\0");
        /// <summary>O número de caracteres da página, sem contar espaços e quebras: 0 numa página escaneada.</summary>
        public static int Letras(IntPtr t) { int n = FPDFText_CountChars(t), r = 0; for (int i = 0; i < n && r < 50; i++) if (FPDFText_GetUnicode(t, i) > 32) r++; return r; }
    }
}
