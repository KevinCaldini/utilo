using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// O FFmpeg com o x264, para gravar melhor num PC sem placa que codifique. A licença dele é GPL, então ele não vai no pacote da extensão: só é baixado no
    /// clique da pessoa, de uma versão fixa e com o SHA-256 conferido aqui, para uma pasta à parte. O FFmpeg que vem com o Utilo Record é o LGPL.
    /// </summary>
    static class X264
    {
        const string Url = "https://github.com/BtbN/FFmpeg-Builds/releases/download/autobuild-2026-11-30-12-45/ffmpeg-n8.1.3-1018-g945159fc5b-win64-gpl-shared-8.1.zip";
        const string Sha256 = "c857d67074b27ebbe31f22aaffea840dbf471d199c141b7fa89f1f18c28c4022";
        const long Bytes = 90965317;
        static readonly string[] Partes = { "avcodec-62.dll", "avdevice-62.dll", "avfilter-11.dll", "avformat-62.dll", "avutil-60.dll", "swresample-6.dll", "swscale-9.dll" };

        public static readonly string Pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Record", "ffmpeg-gpl-8.1.3");
        /// <summary>A pasta só recebe este nome depois de tudo conferido.</summary>
        public static bool Instalado => Directory.Exists(Pasta);
        public static string Peso => (Bytes / 1048576.0).ToString("0") + " MB";
        /// <summary>De 0 a 1 enquanto baixa; negativo: parado.</summary>
        public static double Andamento { get; private set; } = -1;

        public sealed class Recusado : Exception { public Recusado(string m, Exception e = null) : base(m, e) { } }

        public static async Task Baixar(IProgress<double> diz, CancellationToken fim)
        {
            if (Instalado || Andamento >= 0) return;
            var raiz = Path.GetDirectoryName(Pasta); var zip = Path.Combine(raiz, "x264.parcial"); var nova = Pasta + ".nova";
            Andamento = 0;
            try
            {
                Directory.CreateDirectory(raiz);
                using var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; c.DefaultRequestHeaders.UserAgent.ParseAdd("Utilo");
                using var parado = CancellationTokenSource.CreateLinkedTokenSource(fim); parado.CancelAfter(TimeSpan.FromSeconds(45));
                using var r = await c.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, parado.Token).ConfigureAwait(false); r.EnsureSuccessStatusCode();
                // o mesmo arquivo aberto, travado para outros, do primeiro byte à última cópia: o que foi conferido é o que se usa
                await using var f = new FileStream(zip, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 17, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); long feito = 0;
                await using (var de = await r.Content.ReadAsStreamAsync(parado.Token).ConfigureAwait(false))
                {
                    var b = new byte[1 << 17]; int n;
                    while ((n = await de.ReadAsync(b, parado.Token).ConfigureAwait(false)) > 0)
                    {
                        if ((feito += n) > Bytes) break;
                        sha.AppendData(b, 0, n); await f.WriteAsync(b.AsMemory(0, n), parado.Token).ConfigureAwait(false);
                        Andamento = (double)feito / Bytes; diz?.Report(Andamento); parado.CancelAfter(TimeSpan.FromSeconds(45));
                    }
                }
                if (feito != Bytes || !Convert.ToHexString(sha.GetHashAndReset()).Equals(Sha256, StringComparison.OrdinalIgnoreCase)) throw new Recusado("O arquivo chegou diferente do esperado e foi descartado. Tente de novo.");
                f.Position = 0; if (Directory.Exists(nova)) Directory.Delete(nova, true); Directory.CreateDirectory(nova);
                using (var z = new ZipArchive(f, ZipArchiveMode.Read, true))
                {
                    foreach (var p in Partes)
                    {
                        var e = z.Entries.FirstOrDefault(x => x.FullName.EndsWith("/bin/" + p, StringComparison.OrdinalIgnoreCase)) ?? throw new Recusado("Falta uma parte no arquivo baixado. Nada foi instalado.");
                        e.ExtractToFile(Path.Combine(nova, p), true);
                    }
                    z.Entries.FirstOrDefault(x => x.Name.Equals("LICENSE.txt", StringComparison.OrdinalIgnoreCase))?.ExtractToFile(Path.Combine(nova, "LICENCA.txt"), true);
                }
                Directory.Move(nova, Pasta);
            }
            catch (Exception ex) when (!fim.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or IOException { InnerException: System.Net.Sockets.SocketException })
            { throw new Recusado("Não deu para baixar o x264. Confira a internet e tente de novo.", ex); }
            finally { Andamento = -1; }
        }

        public static void Remover()
        {
            try { if (Instalado) Directory.Delete(Pasta, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        }
    }
}
