using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Ditado
{
    /// <summary>Baixar e apagar o motor. Só no Utilo, sempre na linha da interface; o processo do motor não tem esta parte.</summary>
    static partial class DitadoModelo
    {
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
