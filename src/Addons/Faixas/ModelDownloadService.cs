using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Os modelos de IA. Não vão no instalador nem no pacote da extensão: cada um é baixado na primeira separação que precisa dele (ou
    /// em Configurações) e só é aceito se o SHA-256 for exatamente o conferido aqui.
    /// </summary>
    sealed class Modelo
    {
        public string Id { get; init; }
        public int Faixas { get; init; }
        public string Titulo { get; init; }
        public string Url { get; init; }
        public string Sha256 { get; init; }
        public long Bytes { get; init; }
        public string Credito { get; init; }

        public static readonly Modelo Duas = new()
        {
            Id = "uvr-mdxnet-9482", Faixas = 2, Titulo = "2 faixas (Voz e Instrumental)", Bytes = 29704738,
            Url = "https://github.com/k2-fsa/sherpa-onnx/releases/download/source-separation-models/UVR_MDXNET_9482.onnx",
            Sha256 = "9d78f8566fa8198065214ab628be1de966a500c57786695aa4b13e2b27a7727d", Credito = "MDX-Net, do Ultimate Vocal Remover",
        };
        public static readonly Modelo Quatro = new()
        {
            Id = "htdemucs", Faixas = 4, Titulo = "4 faixas (Voz, Bateria, Baixo e Outros)", Bytes = 165612636,
            // o endereço aponta para uma versão fixa do arquivo, e não para "a mais nova"
            Url = "https://huggingface.co/StemSplitio/htdemucs-onnx/resolve/d54ed9eb60e258ea82131c6ee14578628816456a/htdemucs_fp16weights.onnx",
            Sha256 = "d05c269d0178d2a72ad484b10b11dd370193fc923201c3b27a99f848745db70a", Credito = "HT-Demucs, da Meta (MIT)",
        };
        public static readonly Modelo Seis = new()
        {
            Id = "htdemucs-6s", Faixas = 6, Titulo = "6 faixas (Voz, Bateria, Baixo, Guitarra/Violão, Piano e Outros)", Bytes = 136428532,
            Url = "https://huggingface.co/StemSplitio/htdemucs-6s-onnx/resolve/49df9b6989cf2150840ea65b0bef77a2e471b678/htdemucs_6s_fp16weights.onnx",
            Sha256 = "7ce55792e2231c93fbf92de95f5fd5b3a5e6c89f7db690dfd693e8f1dce56869", Credito = "HT-Demucs 6s, da Meta (MIT)",
        };
        public static readonly Modelo[] Todos = { Duas, Quatro, Seis };
        public static Modelo De(int faixas) => Array.Find(Todos, m => m.Faixas == faixas);

        public string Arquivo => Path.Combine(Pastas.Modelos, Id + ".onnx");
        /// <summary>O arquivo só recebe este nome depois de conferido.</summary>
        public bool Instalado => new FileInfo(Arquivo) is { Exists: true } f && f.Length == Bytes;
        public string Peso => (Bytes / 1048576.0).ToString("0") + " MB";
    }

    static class ModelDownloadService
    {
        public sealed class Recusado : Exception { public Recusado(string m, Exception e = null) : base(m, e) { } }

        static readonly SemaphoreSlim _um = new(1, 1);      // Configurações e a separação podem pedir o mesmo modelo ao mesmo tempo

        public static async Task Garantir(Modelo m, IProgress<double> andamento, CancellationToken fim)
        {
            await _um.WaitAsync(fim).ConfigureAwait(false);
            try
            {
                if (m.Instalado) return;
                Directory.CreateDirectory(Pastas.Modelos);
                var parcial = m.Arquivo + ".parcial";
                try
                {
                    using var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
                    c.DefaultRequestHeaders.UserAgent.ParseAdd("Utilo");
                    using var parado = CancellationTokenSource.CreateLinkedTokenSource(fim);
                    parado.CancelAfter(TimeSpan.FromSeconds(45));
                    using var r = await c.GetAsync(m.Url, HttpCompletionOption.ResponseHeadersRead, parado.Token).ConfigureAwait(false);
                    r.EnsureSuccessStatusCode();
                    using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    long feito = 0;
                    await using (var de = await r.Content.ReadAsStreamAsync(parado.Token).ConfigureAwait(false))
                    await using (var para = new FileStream(parcial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 17, true))
                    {
                        var b = new byte[1 << 17]; int n;
                        while ((n = await de.ReadAsync(b, parado.Token).ConfigureAwait(false)) > 0)
                        {
                            if ((feito += n) > m.Bytes) break;      // maior que o esperado: nem termina de baixar
                            sha.AppendData(b, 0, n);
                            await para.WriteAsync(b.AsMemory(0, n), parado.Token).ConfigureAwait(false);
                            andamento?.Report((double)feito / m.Bytes);
                            parado.CancelAfter(TimeSpan.FromSeconds(45));
                        }
                    }
                    if (feito != m.Bytes || !Convert.ToHexString(sha.GetHashAndReset()).Equals(m.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new Recusado("O modelo de IA chegou diferente do esperado e foi descartado. Tente de novo.");
                    File.Move(parcial, m.Arquivo, true);
                }
                catch (Exception ex) when (!fim.IsCancellationRequested && ex is (HttpRequestException or OperationCanceledException or IOException { InnerException: System.Net.Sockets.SocketException }))
                { throw new Recusado("Não deu para baixar o modelo de IA. Confira a internet e tente de novo.", ex); }
                finally { Pastas.Apagar(parcial); }
            }
            finally { _um.Release(); }
        }

        public static void Remover(Modelo m) => Pastas.Apagar(m.Arquivo);
    }

    /// <summary>Modelos e músicas separadas ficam em %LocalAppData%\Utilo\Faixas; as preferências, em %AppData%\Utilo\Faixas.</summary>
    static class Pastas
    {
        public static readonly string Raiz = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Faixas");
        public static readonly string Modelos = Path.Combine(Raiz, "Modelos"), Cache = Path.Combine(Raiz, "Cache");

        public static void Apagar(string arquivo)
        {
            try { File.Delete(arquivo); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        }

        public static void ApagarPasta(string pasta)
        {
            try { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        }

        public static long Tamanho(string pasta)
        {
            long t = 0;
            try { if (Directory.Exists(pasta)) foreach (var f in new DirectoryInfo(pasta).EnumerateFiles("*", SearchOption.AllDirectories)) t += f.Length; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
            return t;
        }

        /// <summary>Esvazia o cache, menos a música que está aberta.</summary>
        public static void LimparCache(string menos)
        {
            if (!Directory.Exists(Cache)) return;
            foreach (var d in Directory.GetDirectories(Cache)) if (!d.Equals(menos, StringComparison.OrdinalIgnoreCase)) ApagarPasta(d);
        }
    }
}
