using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Utilo.Addons;

namespace Utilo
{
    /// <summary>
    /// O motor do Ditado no disco: a biblioteca sherpa-onnx (Apache 2.0), o modelo Parakeet TDT 0.6B v3 da NVIDIA (CC BY 4.0) e o detector de voz
    /// Silero (MIT). Nada disso vai no instalador: baixa quando a pessoa liga o Ditado, de endereços de versão fixa e com o SHA-256 conferido.
    /// </summary>
    static class DitadoModelo
    {
        public const string Biblioteca = "sherpa-onnx-c-api", Codificador = "encoder.int8.onnx", Decodificador = "decoder.int8.onnx", Juntador = "joiner.int8.onnx",
            Simbolos = "tokens.txt", Voz = "silero_vad.onnx";

        sealed record Arquivo(string Nome, long Bytes, string Sha256, string Url);
        const string Parakeet = "https://huggingface.co/csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8/resolve/1b9656b62082e659d631466eedad15e7fa75b2e0/";
        static readonly Arquivo[] Modelo =
        {
            new(Codificador, 653312901, "75746d7d8c3c386eb12e4a853f97bc821c577f2635aba078777ed3466c5dfd2f", Parakeet + Codificador),
            new(Decodificador, 11845274, "0222a86147299d4dee90edf95b6d13827edb42ad8b7c9cf0b2582f030937c0b5", Parakeet + Decodificador),
            new(Juntador, 6355277, "cbd02f3696e9944970111fb439d9c3fd365a80374565f13f2b9c7007d253fc98", Parakeet + Juntador),
            new(Simbolos, 93939, "d58544679ea4bc6ac563d1f545eb7d474bd6cfa467f0a6e2c1dc1c7d37e3c35d", Parakeet + Simbolos),
            new(Voz, 643854, "9e2449e1087496d8d4caba907f23e0bd3f78d91fa552479bb9c23ac09cbb1fd6", "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/silero_vad.onnx"),
        };
        // as duas DLLs saem de dentro do pacote oficial do NuGet. Trocou a versão: confira também os lugares em DitadoMotor
        static readonly Arquivo Pacote = new("motor.nupkg", 9050858, "0be6ec94ff038281433a58a7f88d28f44efd33f6b2e7d72d2200e02df3f7d40d",
            "https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx.runtime.win-x64/2.0.4/org.k2fsa.sherpa.onnx.runtime.win-x64.2.0.4.nupkg");
        static readonly Arquivo[] Dlls =
        {
            new("onnxruntime.dll", 17799168, "7f66f939a881baf4f46a2216496798edf4a1429878b646d12674aa62f27d8a25", null),
            new(Biblioteca + ".dll", 5864960, "ed3560d8abd22766f97c873c00e51701fa92be2a2b9a20646e21a8cde681fb6a", null),
        };

        public static string Pasta => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Ditado");
        static string No(Arquivo a) => Path.Combine(Pasta, a.Nome);
        static bool Tem(Arquivo a) => new FileInfo(No(a)) is { Exists: true } f && f.Length == a.Bytes;
        /// <summary>Os arquivos só recebem o nome final depois de conferidos.</summary>
        public static bool Instalado => Modelo.Concat(Dlls).All(Tem);
        static long Total => Modelo.Sum(a => a.Bytes) + Pacote.Bytes;
        public static string Peso => $"{Total / 1_000_000} MB";

        // ---------------- no processo do motor ----------------

        /// <summary>Abre as DLLs travadas contra escrita e confere cada uma. Nulo: alguma não é a esperada. Quem chama carrega e só depois solta.</summary>
        public static IDisposable Travar()
        {
            var t = new Travas();
            foreach (var d in Dlls)
            {
                var f = Integridade.AbrirConferido(No(d), d.Sha256);
                if (f == null) { t.Dispose(); File.Delete(No(d)); return null; }     // estragada: some, e o Ditado pede para baixar de novo
                t.Add(f);
            }
            return t;
        }

        sealed class Travas : List<FileStream>, IDisposable { public void Dispose() { foreach (var f in this) f.Dispose(); } }

        public static void Carregar()
        {
            // o System32 do Windows 11 tem outra onnxruntime.dll: a nossa entra primeiro, pelo caminho inteiro. O resto só do próprio Windows
            const uint SYSTEM32 = 0x800, PASTA_DELA = 0x100;
            IntPtr Abrir(Arquivo a, uint onde) => LoadLibraryEx(No(a), IntPtr.Zero, onde) is var h && h != IntPtr.Zero ? h : throw new System.ComponentModel.Win32Exception();
            Abrir(Dlls[0], SYSTEM32);
            var motor = Abrir(Dlls[1], SYSTEM32 | PASTA_DELA);
            NativeLibrary.SetDllImportResolver(typeof(DitadoModelo).Assembly, (nome, _, _) => nome == Biblioteca ? motor : IntPtr.Zero);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string arquivo, IntPtr zero, uint onde);

        // ---------------- baixar e apagar (linha da interface) ----------------

        static CancellationTokenSource _baixando;
        static long _feito;
        public static bool Baixando => _baixando != null;
        /// <summary>De 0 a 1.</summary>
        public static double Andamento => (double)Interlocked.Read(ref _feito) / Total;
        /// <summary>O que deu errado no último download, em palavras para a pessoa.</summary>
        public static string Erro { get; private set; }
        /// <summary>Começou, terminou, falhou ou foi apagado. Sempre na linha de quem pediu.</summary>
        public static event Action Mudou;

        public static void Cancelar() => _baixando?.Cancel();

        public static async Task Baixar()
        {
            if (Baixando || Instalado) return;
            using var fim = _baixando = new CancellationTokenSource();
            Erro = null; _feito = 0;
            Mudou?.Invoke();
            try { await Task.Run(() => Tudo(fim.Token)); }
            catch (OperationCanceledException) when (fim.IsCancellationRequested) { }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 112 or 39) { Erro = "Não há espaço no disco para o motor."; Falha.Registrar(ex); }
            catch (InvalidDataException ex) { Erro = "O motor chegou diferente do esperado e foi descartado. Tente de novo."; Falha.Registrar(ex); }
            catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException) { Erro = "Não deu para baixar o motor. Confira a internet e tente de novo."; Falha.Registrar(ex); }
            catch (UnauthorizedAccessException ex) { Erro = "O Windows não deixou gravar o motor no disco."; Falha.Registrar(ex); }
            finally { _baixando = null; }
            Mudou?.Invoke();
        }

        static async Task Tudo(CancellationToken fim)
        {
            Directory.CreateDirectory(Pasta);
            using var web = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            web.DefaultRequestHeaders.UserAgent.ParseAdd("Utilo");
            foreach (var a in Modelo)
                if (Tem(a)) Interlocked.Add(ref _feito, a.Bytes); else await Pegar(web, a, fim);
            if (Dlls.All(Tem)) { Interlocked.Add(ref _feito, Pacote.Bytes); return; }
            await Pegar(web, Pacote, fim);
            using (var zip = ZipFile.OpenRead(No(Pacote)))
                foreach (var d in Dlls)
                {
                    var dentro = zip.GetEntry("runtimes/win-x64/native/" + d.Nome) ?? throw new InvalidDataException(d.Nome);
                    dentro.ExtractToFile(No(d), true);
                }
            File.Delete(No(Pacote));
        }

        static async Task Pegar(HttpClient web, Arquivo a, CancellationToken fim)
        {
            var parcial = No(a) + ".parcial";
            var limite = TimeSpan.FromSeconds(45);     // sem nada chegando por este tempo, a conexão morreu
            using var parado = CancellationTokenSource.CreateLinkedTokenSource(fim);
            parado.CancelAfter(limite);
            try
            {
                using var r = await web.GetAsync(a.Url, HttpCompletionOption.ResponseHeadersRead, parado.Token);
                r.EnsureSuccessStatusCode();
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long feito = 0;
                await using (var de = await r.Content.ReadAsStreamAsync(parado.Token))
                await using (var para = new FileStream(parcial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 17, true))
                {
                    var b = new byte[1 << 17]; int n;
                    while ((n = await de.ReadAsync(b, parado.Token)) > 0)
                    {
                        if ((feito += n) > a.Bytes) break;      // maior que o esperado: nem termina de baixar
                        sha.AppendData(b, 0, n);
                        await para.WriteAsync(b.AsMemory(0, n), parado.Token);
                        Interlocked.Add(ref _feito, n);
                        parado.CancelAfter(limite);
                    }
                }
                if (feito != a.Bytes || !Convert.ToHexString(sha.GetHashAndReset()).Equals(a.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(a.Nome);
                File.Move(parcial, No(a), true);
            }
            finally { File.Delete(parcial); }
        }

        public static void Apagar()
        {
            try { if (Directory.Exists(Pasta)) Directory.Delete(Pasta, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
            Mudou?.Invoke();
        }
    }
}
