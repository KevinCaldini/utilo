using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Fotos
{
    enum Modulo { Fundo, Apagador, Nitidez }

    /// <summary>
    /// Os módulos de IA. Não vão no instalador nem no pacote da extensão: cada um é baixado quando a pessoa pede e só é aceito se o SHA-256 for
    /// exatamente o conferido aqui. O endereço aponta para uma versão fixa do arquivo, e não para "a mais nova".
    /// </summary>
    sealed class Modelo
    {
        public Modulo Qual { get; init; } public string Id { get; init; } public string Nome { get; init; } public string Sobre { get; init; } public string Url { get; init; } public string Sha256 { get; init; } public long Bytes { get; init; } public string Credito { get; init; }

        public static readonly Modelo[] Todos =
        {
            new() { Qual = Modulo.Fundo, Id = "isnet-general-fp16", Nome = "Removedor de fundo", Sobre = "Recorta a pessoa ou o objeto e deixa o resto transparente.", Bytes = 88152708, Sha256 = "2eb4b5dda7ec41c617e59706e5aafa1f978c9a5f983d2518d9f0ae4d6eb04f20", Credito = "IS-Net (MIT)", Url = "https://huggingface.co/imgly/isnet-general-onnx/resolve/440dea96dd4a3b06bbbf5abec3e26569dd7ec49f/onnx/model_fp16.onnx" },
            new() { Qual = Modulo.Apagador, Id = "lama-2025jan", Nome = "Apagador mágico", Sobre = "Pinte por cima do que quer tirar, e a foto é completada ali.", Bytes = 92591623, Sha256 = "7df918ac3921d3daf0aae1d219776cf0dc4e4935f035af81841b40adcf74fdf2", Credito = "LaMa (Apache 2.0)", Url = "https://huggingface.co/opencv/inpainting_lama/resolve/aee6d22f0a13e5e35af1c9a1c3afd62841fc6f3f/inpainting_lama_2025jan.onnx" },
            new() { Qual = Modulo.Nitidez, Id = "realesr-general-x4v3", Nome = "Aumentar nitidez", Sobre = "Amplia a foto 2 ou 4 vezes, refazendo os detalhes.", Bytes = 4866420, Sha256 = "7b10e80021ec3e0ff35017ae5022791879d93a799b2e201e1010a37510202266", Credito = "Real-ESRGAN (BSD)", Url = "https://huggingface.co/vlad-grig/realesr-general-x4v3-onnx/resolve/0e95d93e454cf6b5de9bdf5a1c9e7ec340d38231/onnx/model.onnx" },
        };
        public static Modelo De(Modulo m) => Todos.First(x => x.Qual == m);
        public static string Pasta => Path.Combine(UtiloFotosSettings.Local, "Modelos");
        public string Arquivo => Path.Combine(Pasta, Id + ".onnx");
        /// <summary>O arquivo só recebe este nome depois de conferido.</summary>
        public bool Instalado => new FileInfo(Arquivo) is { Exists: true } f && f.Length == Bytes;
        public string Peso => Montar.Tamanho(Bytes);
    }

    static class ModelDownloadService
    {
        static readonly SemaphoreSlim _um = new(1, 1);
        /// <summary>Um módulo chegou ou foi apagado.</summary>
        public static event Action Mudou;
        public static long EmDisco => Modelo.Todos.Where(m => m.Instalado).Sum(m => m.Bytes);

        public static async Task Baixar(Modelo m, IProgress<double> andamento, CancellationToken fim)
        {
            await _um.WaitAsync(fim);
            try
            {
                if (m.Instalado) return; await Task.Run(() => Pegar(m, andamento, fim), fim); Mudou?.Invoke();
            }
            finally { _um.Release(); }
        }

        static async Task Pegar(Modelo m, IProgress<double> andamento, CancellationToken fim)
        {
            Directory.CreateDirectory(Modelo.Pasta); var parcial = m.Arquivo + ".parcial";
            try
            {
                using var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; c.DefaultRequestHeaders.UserAgent.ParseAdd("Utilo"); using var parado = CancellationTokenSource.CreateLinkedTokenSource(fim); parado.CancelAfter(TimeSpan.FromSeconds(45));
                using var r = await c.GetAsync(m.Url, HttpCompletionOption.ResponseHeadersRead, parado.Token).ConfigureAwait(false); r.EnsureSuccessStatusCode(); using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); long feito = 0;
                await using (var de = await r.Content.ReadAsStreamAsync(parado.Token).ConfigureAwait(false))
                await using (var para = new FileStream(parcial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 17, true))
                {
                    var b = new byte[1 << 17]; int n;
                    while ((n = await de.ReadAsync(b, parado.Token).ConfigureAwait(false)) > 0)
                    {
                        if ((feito += n) > m.Bytes) break;      // maior que o esperado: nem termina de baixar
                        sha.AppendData(b, 0, n); await para.WriteAsync(b.AsMemory(0, n), parado.Token).ConfigureAwait(false); andamento?.Report((double)feito / m.Bytes); parado.CancelAfter(TimeSpan.FromSeconds(45));
                    }
                }
                if (feito != m.Bytes || !Convert.ToHexString(sha.GetHashAndReset()).Equals(m.Sha256, StringComparison.OrdinalIgnoreCase)) throw new ErroDeFoto("O módulo chegou diferente do esperado e foi descartado. Tente de novo.");
                File.Move(parcial, m.Arquivo, true);
            }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 112 or 39) { throw new ErroDeFoto("Não há espaço no disco para o módulo.", ex); }
            catch (Exception ex) when (!fim.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or IOException && !fim.IsCancellationRequested) { throw new ErroDeFoto("Não deu para baixar o módulo. Confira a internet e tente de novo.", ex); }
            finally { Apagar(parcial); }
        }

        public static void Remover(Modelo m) { Apagar(m.Arquivo); Mudou?.Invoke(); }
        static void Apagar(string a) { try { File.Delete(a); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); } }
    }
}
