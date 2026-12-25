using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenCvSharp;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace Utilo.Addons.Docs
{
    /// <summary>Um arquivo que não abre, com o motivo já em português para a tela.</summary>
    sealed class ErroDeArquivo : Exception
    {
        public ErroDeArquivo(string texto, Exception dentro = null) : base(texto, dentro) { }
    }

    /// <summary>
    /// Abre fotos (pelos codecs do Windows, com a orientação da câmera) e páginas de PDF (pelo próprio Windows, Windows.Data.Pdf). Roda sempre
    /// fora da linha da interface. O arquivo só fica aberto enquanto é lido.
    /// </summary>
    static class DocumentLoader
    {
        public static readonly string[] Tipos = { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".tif", ".tiff", ".heic", ".heif", ".pdf" };
        public static bool Serve(string arquivo) => Tipos.Contains(Path.GetExtension(arquivo).ToLowerInvariant());
        public const string Filtro = "Documentos e fotos|*.pdf;*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.tif;*.tiff;*.heic;*.heif|PDF|*.pdf|Fotos|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.tif;*.tiff;*.heic;*.heif";

        /// <summary>Um PDF é desenhado a 300 pontos por polegada, a medida de um bom scanner; páginas enormes (plantas) ficam em 6000 px.</summary>
        const double DpiDoPdf = 300; const int MaiorPdf = 6000;
        const long MaiorFoto = 260_000_000;

        // ---------------- que páginas há ----------------

        /// <summary>Os arquivos que servem, na ordem de nomes do Explorador (2 antes de 10). Pasta sem permissão é pulada.</summary>
        public static List<string> DaPasta(string pasta)
        {
            var o = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = false, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
            var l = Directory.EnumerateFiles(pasta, "*", o).Where(Serve).ToList();
            l.Sort((a, b) => StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b)));
            return l;
        }

        /// <summary>As páginas de um arquivo. Um que não abre vira uma página com o motivo, e os outros da fila seguem.</summary>
        public static async Task<List<Pagina>> Paginas(string arquivo, CancellationToken fim)
        {
            try
            {
                var info = new FileInfo(arquivo);
                if (!info.Exists) throw new ErroDeArquivo("O arquivo não está mais nesse lugar.");
                if (info.Length == 0) throw new ErroDeArquivo("O arquivo está vazio (0 bytes).");
                int n = 1;
                if (EhPdf(arquivo)) n = await ComPdf(arquivo, d => Task.FromResult((int)d.PageCount), fim);
                else if (Path.GetExtension(arquivo).ToLowerInvariant() is ".tif" or ".tiff")
                    using (var s = Ler(arquivo)) n = Decodificar(arquivo, s).Frames.Count;
                if (n == 0) throw new ErroDeArquivo("O arquivo não tem nenhuma página.");
                return Enumerable.Range(0, n).Select(i => new Pagina { Arquivo = arquivo, Indice = i, De = n }).ToList();
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { return new() { new Pagina { Arquivo = arquivo, Erro = Traduzir(ex, arquivo) } }; }
        }

        static bool EhPdf(string a) => Path.GetExtension(a).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

        // ---------------- abrir ----------------

        /// <summary>
        /// A página em pé, em cores (BGR). "Lado" maior que 0 limita o lado maior. Anota na página o tamanho da foto inteira.
        /// </summary>
        public static async Task<Mat> Abrir(Pagina p, int lado, CancellationToken fim)
        {
            try { return p.EhPdf ? await DoPdf(p, lado, fim) : await Task.Run(() => DaFoto(p, lado), fim); }
            catch (OperationCanceledException) { throw; }
            catch (ErroDeArquivo) { throw; }
            catch (Exception ex) { throw new ErroDeArquivo(Traduzir(ex, p.Arquivo), ex); }
        }

        static FileStream Ler(string arquivo) => new(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);

        static BitmapDecoder Decodificar(string arquivo, Stream s) => BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);

        static Mat DaFoto(Pagina p, int lado)
        {
            using var s = Ler(p.Arquivo);
            if (s.Length == 0) throw new ErroDeArquivo("O arquivo está vazio (0 bytes).");
            Mat m; int giro = 1;
            try
            {
                // antes do decodificador: ele lê o arquivo aos poucos, e mexer na posição dele no meio cortaria a foto
                var doJpeg = DoJpeg(s); s.Position = 0;
                var q = Decodificar(p.Arquivo, s).Frames[p.Indice];
                if ((long)q.PixelWidth * q.PixelHeight > MaiorFoto) throw new ErroDeArquivo("A imagem é grande demais para abrir.");
                giro = doJpeg ?? Orientacao(q);
                m = EmBgr(q);
            }
            // sem o codec de WebP instalado no Windows, o do OpenCV resolve
            catch (Exception ex) when (ex is NotSupportedException or COMException && Path.GetExtension(p.Arquivo).Equals(".webp", StringComparison.OrdinalIgnoreCase))
            {
                s.Position = 0; var b = new byte[s.Length]; s.ReadExactly(b);
                m = Cv2.ImDecode(b, ImreadModes.Color);
                if (m.Empty()) { m.Dispose(); throw; }
            }
            m = EmPe(m, giro);
            p.Largura = m.Width; p.Altura = m.Height;
            return Limitar(m, lado);
        }

        static Mat Limitar(Mat m, int lado)
        {
            if (lado <= 0 || Math.Max(m.Width, m.Height) <= lado) return m;
            double k = (double)lado / Math.Max(m.Width, m.Height);
            var r = new Mat();
            Cv2.Resize(m, r, new OpenCvSharp.Size(Math.Max(1, Math.Round(m.Width * k)), Math.Max(1, Math.Round(m.Height * k))), 0, 0, InterpolationFlags.Area);
            m.Dispose();
            return r;
        }

        static Mat EmBgr(BitmapSource q)
        {
            bool alfa = q.Format == PixelFormats.Bgra32 || q.Format == PixelFormats.Pbgra32 || q.Format == PixelFormats.Rgba64 || q.Format == PixelFormats.Prgba64 || q.Format == PixelFormats.Rgba128Float
                || q.Palette?.Colors.Any(c => c.A < 255) == true;
            var f = alfa ? PixelFormats.Pbgra32 : PixelFormats.Bgr24;
            BitmapSource b = q.Format == f ? q : new FormatConvertedBitmap(q, f, null, 0);
            var m = new Mat(b.PixelHeight, b.PixelWidth, alfa ? MatType.CV_8UC4 : MatType.CV_8UC3);
            try
            {
                b.CopyPixels(Int32Rect.Empty, m.Data, checked((int)(m.Step() * m.Height)), (int)m.Step());
                if (!alfa) return m;
                // transparente vira papel branco: com a cor já multiplicada pelo alfa, basta somar o que falta
                using (m)
                {
                    var r = new Mat(); Cv2.CvtColor(m, r, ColorConversionCodes.BGRA2BGR);
                    using var a = m.ExtractChannel(3); Cv2.BitwiseNot(a, a);
                    using var a3 = new Mat(); Cv2.CvtColor(a, a3, ColorConversionCodes.GRAY2BGR);
                    Cv2.Add(r, a3, r);
                    return r;
                }
            }
            catch { m.Dispose(); throw; }
        }

        /// <summary>
        /// A orientação de um JPEG, lida direto do bloco Exif, que é onde toda câmera e celular a gravam. Nulo: não é JPEG ou não tem o bloco.
        /// </summary>
        static int? DoJpeg(Stream s)
        {
            s.Position = 0;
            var b = new byte[(int)Math.Min(s.Length, 256 * 1024)]; int n = s.ReadAtLeast(b, b.Length, false), i = 2;
            if (n < 4 || b[0] != 0xFF || b[1] != 0xD8) return null;
            while (i + 4 <= n && b[i] == 0xFF && b[i + 1] is not (0xDA or 0xD9))
            {
                int fim = i + 2 + (b[i + 2] << 8 | b[i + 3]), t = i + 10;
                if (b[i + 1] == 0xE1 && fim <= n && t + 8 <= fim && b[i + 4] == 'E' && b[i + 5] == 'x' && b[i + 6] == 'i' && b[i + 7] == 'f')
                {
                    bool menor = b[t] == 'I';
                    int Dois(int p) => p < t || p + 2 > fim ? 0 : menor ? b[p] | b[p + 1] << 8 : b[p] << 8 | b[p + 1];
                    int Quatro(int p) => menor ? Dois(p) | Dois(p + 2) << 16 : Dois(p) << 16 | Dois(p + 2);
                    int pasta = Quatro(t + 4); if (pasta < 8 || pasta > fim - t) return null;
                    for (int k = 0, quantos = Dois(t + pasta); k < quantos; k++)
                    {
                        int e = t + pasta + 2 + k * 12; if (e + 12 > fim) break;
                        if (Dois(e) == 274) return Dois(e + 8) is >= 1 and <= 8 and var o ? o : null;
                    }
                }
                i = fim;
            }
            return null;
        }

        /// <summary>A orientação que a câmera gravou (1: já está em pé).</summary>
        static int Orientacao(BitmapFrame q)
        {
            BitmapMetadata d;
            try { d = q.Metadata as BitmapMetadata; } catch (NotSupportedException) { return 1; }
            if (d == null) return 1;
            foreach (var onde in new[] { "/heifProps/Orientation", "System.Photo.Orientation", "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}" })
                try { if (d.GetQuery(onde) is { } v) { int n = Convert.ToInt32(v); if (n is >= 1 and <= 8) return n; } }
                // cada formato só conhece alguns destes caminhos
                catch (Exception ex) when (ex is NotSupportedException or ArgumentException or COMException or InvalidOperationException or InvalidCastException or IOException) { }
            return 1;
        }

        static Mat EmPe(Mat m, int o)
        {
            if (o is 2 or 4 or 5 or 7)
            {
                var e = new Mat(); Cv2.Flip(m, e, o == 4 ? FlipMode.X : FlipMode.Y); m.Dispose(); m = e;
                if (o == 5) return PerspectiveService.Girar(m, 3);
                if (o == 7) return PerspectiveService.Girar(m, 1);
                return m;
            }
            return PerspectiveService.Girar(m, o switch { 3 => 2, 6 => 1, 8 => 3, _ => 0 });
        }

        // ---------------- PDF ----------------

        static async Task<T> ComPdf<T>(string arquivo, Func<PdfDocument, Task<T>> faz, CancellationToken fim)
        {
            using var s = Ler(arquivo);
            using IRandomAccessStream r = s.AsRandomAccessStream();
            var d = await PdfDocument.LoadFromStreamAsync(r).AsTask(fim).ConfigureAwait(false);
            return await faz(d).ConfigureAwait(false);
        }

        static Task<Mat> DoPdf(Pagina p, int lado, CancellationToken fim) => ComPdf(p.Arquivo, async d =>
        {
            using var pag = d.GetPage((uint)p.Indice);
            double w = pag.Size.Width, h = pag.Size.Height, k = DpiDoPdf / 96;        // o tamanho vem em 1/96 de polegada
            k = Math.Min(k, MaiorPdf / Math.Max(w, h));
            p.Largura = (int)Math.Round(w * k); p.Altura = (int)Math.Round(h * k); p.Dpi = 96 * k;
            if (lado > 0) k = Math.Min(k, lado / Math.Max(w, h));
            using var saida = new InMemoryRandomAccessStream();
            // BMP: sem comprimir e abrir um PNG a cada página
            var o = new PdfPageRenderOptions { DestinationWidth = (uint)Math.Max(1, Math.Round(w * k)), DestinationHeight = (uint)Math.Max(1, Math.Round(h * k)), IsIgnoringHighContrast = true, BitmapEncoderId = global::Windows.Graphics.Imaging.BitmapEncoder.BmpEncoderId };
            await pag.RenderToStreamAsync(saida, o).AsTask(fim).ConfigureAwait(false);
            var b = new byte[saida.Size];
            using (var l = saida.GetInputStreamAt(0).AsStreamForRead()) await l.ReadExactlyAsync(b, fim).ConfigureAwait(false);
            var m = Cv2.ImDecode(b, ImreadModes.Color);
            if (m.Empty()) { m.Dispose(); throw new ErroDeArquivo("O Windows não conseguiu desenhar esta página do PDF."); }
            return m;
        }, fim);

        // ---------------- o que deu errado ----------------

        public static string Traduzir(Exception ex, string arquivo)
        {
            if (ex is ErroDeArquivo) return ex.Message;
            Falha.Registrar(ex);
            var ext = Path.GetExtension(arquivo).ToLowerInvariant();
            switch ((uint)ex.HResult)
            {
                case 0x80070020 or 0x80070021: return "O arquivo está aberto em outro programa. Feche-o lá e tente de novo.";
                case 0x8007052B: return "Este PDF é protegido por senha.";
                case >= 0x80070166 and <= 0x8007018F: return "O arquivo está só na nuvem (OneDrive) e não deu para baixar agora.";
                case 0x80070005: return "O Windows não deixou abrir o arquivo: falta permissão.";
            }
            if (ex is UnauthorizedAccessException) return "O Windows não deixou abrir o arquivo: falta permissão.";
            if (ex is FileNotFoundException or DirectoryNotFoundException) return "O arquivo não está mais nesse lugar.";
            if (ex is OutOfMemoryException) return "Faltou memória para abrir esta imagem.";
            if (ex is DllNotFoundException or TypeInitializationException) return "Falta um componente de vídeo do Windows (Media Feature Pack, nas edições N).";
            if (ext is ".heic" or ".heif" && ex is NotSupportedException or COMException) return "Para abrir fotos HEIC, instale as “Extensões de Imagem HEIF”, grátis na Microsoft Store.";
            return ext == ".pdf" ? "O PDF está danificado ou não é um PDF de verdade." : "A imagem está danificada ou num formato que o Windows não conhece.";
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
    }
}
