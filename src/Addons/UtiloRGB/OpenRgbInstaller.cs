using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// Instala o OpenRGB e o que falta para ele funcionar, no clique da pessoa e sem ela ir a site nenhum. Cada programa vem do endereço oficial, é
    /// conferido e roda o próprio instalador, sem mudar nada nele. O Utilo não leva nenhum dos três no pacote.
    ///
    /// - Visual C++ da Microsoft: o OpenRGB é feito com ele e o pacote não o traz. Sem ele o serviço não sobe;
    /// - PawnIO (GPL 2.0, de namazso): o driver por onde o OpenRGB alcança as memórias;
    /// - OpenRGB (GPL 2.0, de Adam Honse e colaboradores): entra como serviço do Windows.
    /// </summary>
    static class OpenRgbInstaller
    {
        public enum Resultado { Instalado, SemMemorias, Reiniciar, Cancelado, SemInternet, Recusado, Falhou }

        /// <param name="Hash">O SHA-256 desta versão. Nulo: o endereço traz sempre a mais nova, e vale a assinatura de "Assina".</param>
        /// <param name="Enderecos">O oficial primeiro. O segundo é um espelho do mesmo arquivo, que passa pela mesma conferência.</param>
        internal sealed record Pacote(string Nome, string Arquivo, string Hash, string Assina, string Argumentos, params string[] Enderecos);

        internal static Pacote VisualC = new("Visual C++ da Microsoft", "vc_redist.x64.exe", null, "Microsoft Corporation", "/install /quiet /norestart", "https://aka.ms/vc14/vc_redist.x64.exe");
        internal static Pacote PawnIo = new("PawnIO", "PawnIO_setup.exe", "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032", null, "-install -silent",
            "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe");
        // o motor foi escrito e testado com o protocolo desta versão: trocou, teste de novo e troque o hash junto
        internal static Pacote OpenRgb = new("OpenRGB", "OpenRGB_1.1_Windows_64_8e16de2.msi", "A4CE48A5E1532750AD4F5248424D42F7F2C710775CEE88DB070CCDB63C549CAA", null, "/qn /norestart ADDLOCAL=OpenRGBApplication,OpenRGBRegisterService",
            "https://codeberg.org/OpenRGB/OpenRGB/releases/download/release_1.1/OpenRGB_1.1_Windows_64_8e16de2.msi",
            "https://sourceforge.net/projects/openrgb.mirror/files/release_1.1/OpenRGB_1.1_Windows_64_8e16de2.msi/download");

        const long Limite = 120L * 1024 * 1024;
        static readonly Version MenorVisualC = new(14, 44);
        static readonly TimeSpan Demora = TimeSpan.FromMinutes(6);
        static int _ocupado;

        /// <summary>O pacote do OpenRGB com serviço só existe para o Windows de 64 bits comum.</summary>
        public static bool Serve => RuntimeInformation.OSArchitecture == Architecture.X64;

        // ---------------- já está no Windows? ----------------

        public static bool TemPawnIo { get { using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO"); return k != null; } }

        static bool TemVisualC()
        {
            foreach (var nome in new[] { "msvcp140.dll", "msvcp140_codecvt_ids.dll", "vcruntime140_1.dll" })
            {
                var f = Path.Combine(Environment.SystemDirectory, nome);
                if (!File.Exists(f)) return false;
                var v = FileVersionInfo.GetVersionInfo(f);
                if (new Version(v.FileMajorPart, v.FileMinorPart) < MenorVisualC) return false;
            }
            return true;
        }

        // ---------------- instalar ----------------

        /// <summary>
        /// Baixa tudo o que falta, confere e só então instala: o Windows pede a permissão uma vez para cada programa. Recusar o PawnIO não impede o
        /// OpenRGB; as memórias é que ficam de fora. Nunca lança por falha de rede ou recusa.
        /// </summary>
        /// <param name="diz">O que está acontecendo, para a tela. Chega de outra linha.</param>
        public static async Task<Resultado> Instalar(bool temOpenRgb, Action<string> diz, CancellationToken fim)
        {
            if (Interlocked.Exchange(ref _ocupado, 1) != 0) return Resultado.Cancelado;
            string pasta = null; var presos = new List<FileStream>();
            try
            {
                var lista = new List<Pacote>();
                if (!temOpenRgb && !TemVisualC()) lista.Add(VisualC);
                if (!TemPawnIo) lista.Add(PawnIo);
                if (!temOpenRgb) lista.Add(OpenRgb);
                pasta = PacoteBaixado.NovaPasta("Utilo-OpenRGB-");
                foreach (var p in lista)
                {
                    var f = Path.Combine(pasta, p.Arquivo);
                    var r = await Trazer(p, f, presos, diz, fim).ConfigureAwait(false);
                    if (r != Resultado.Instalado) return r;
                }

                bool reiniciar = false, semMemorias = false;
                foreach (var p in lista)
                {
                    diz($"Instalando o {p.Nome}. O Windows vai pedir a sua permissão.");
                    int? saiu = await Rodar(p, Path.Combine(pasta, p.Arquivo), fim).ConfigureAwait(false);
                    // 3010 e 1641: instalado, falta reiniciar; 1638: já havia um Visual C++ mais novo
                    bool foi = saiu is 0 or 3010 or 1641 || p == VisualC && saiu == 1638;
                    reiniciar |= saiu is 3010 or 1641;
                    if (foi) continue;
                    if (saiu != null) Falha.Registrar(new InvalidOperationException($"{p.Nome}: o instalador terminou com {saiu}"));
                    if (p == PawnIo && !temOpenRgb) { semMemorias = true; continue; }
                    return saiu == null ? Resultado.Cancelado : Resultado.Falhou;
                }
                return reiniciar ? Resultado.Reiniciar : semMemorias ? Resultado.SemMemorias : Resultado.Instalado;
            }
            catch (OperationCanceledException) { return Resultado.Cancelado; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or CryptographicException or InvalidOperationException) { Falha.Registrar(ex); return Resultado.Falhou; }
            finally
            {
                foreach (var f in presos) f.Dispose();
                if (pasta != null)
                    try { Directory.Delete(pasta, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
                Volatile.Write(ref _ocupado, 0);
            }
        }

        /// <summary>Baixa um pacote e o confere já travado: ninguém o troca entre a conferência e a instalação.</summary>
        static async Task<Resultado> Trazer(Pacote p, string arquivo, List<FileStream> presos, Action<string> diz, CancellationToken fim)
        {
            var r = Resultado.SemInternet;
            foreach (var onde in p.Enderecos)
            {
                try { await Baixar(p.Nome, onde, arquivo, diz, fim).ConfigureAwait(false); }
                catch (Exception ex) when (ex is HttpRequestException or IOException || ex is OperationCanceledException && !fim.IsCancellationRequested) { Falha.Registrar(ex); continue; }
                var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.Read);
                bool certo;
                try { certo = p.Hash != null ? Convert.ToHexString(SHA256.HashData(f)) == p.Hash : PacoteBaixado.AssinadoPor(arquivo, p.Assina); }
                catch { f.Dispose(); throw; }
                if (certo) { presos.Add(f); return Resultado.Instalado; }
                f.Dispose(); r = Resultado.Recusado;
                Falha.Registrar(new InvalidDataException($"{p.Nome}: o arquivo de {new Uri(onde).Host} não é o esperado; nada foi executado"));
            }
            return r;
        }

        static async Task Baixar(string nome, string onde, string arquivo, Action<string> diz, CancellationToken fim)
        {
            diz($"Baixando o {nome}…");
            using var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Utilo");
            using var r = await c.GetAsync(onde, HttpCompletionOption.ResponseHeadersRead, fim).ConfigureAwait(false);
            r.EnsureSuccessStatusCode();
            long total = r.Content.Headers.ContentLength ?? 0, veio = 0; int disse = 0;
            if (total > Limite) throw new IOException(nome + ": arquivo grande demais");
            await using var de = await r.Content.ReadAsStreamAsync(fim).ConfigureAwait(false);
            await using var para = new FileStream(arquivo, FileMode.Create, FileAccess.Write, FileShare.None);
            var parte = new byte[81920];
            using var parou = CancellationTokenSource.CreateLinkedTokenSource(fim);
            while (true)
            {
                // a conexão que emudece no meio conta como falta de internet
                parou.CancelAfter(TimeSpan.FromSeconds(30));
                int n = await de.ReadAsync(parte, parou.Token).ConfigureAwait(false);
                if (n == 0) break;
                if ((veio += n) > Limite) throw new IOException(nome + ": arquivo grande demais");
                await para.WriteAsync(parte.AsMemory(0, n), fim).ConfigureAwait(false);
                int pct = total > 0 ? (int)(veio * 100 / total) : 0;
                if (pct >= disse + 5) { disse = pct; diz($"Baixando o {nome}: {pct}%"); }
            }
            if (total > 0 && veio != total) throw new IOException(nome + ": o arquivo veio pela metade");
        }

        /// <summary>O código de saída do instalador. Nulo: a pessoa recusou a permissão.</summary>
        static async Task<int?> Rodar(Pacote p, string arquivo, CancellationToken fim)
        {
            bool msi = arquivo.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
            var info = msi ? new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), $"/i \"{arquivo}\" {p.Argumentos}") : new ProcessStartInfo(arquivo, p.Argumentos);
            info.UseShellExecute = true; info.Verb = "runas"; info.WorkingDirectory = Environment.SystemDirectory; info.WindowStyle = ProcessWindowStyle.Hidden;
            try
            {
                using var x = Process.Start(info) ?? throw new InvalidOperationException(p.Nome + ": o instalador não abriu");
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(fim); limite.CancelAfter(Demora);
                try { await x.WaitForExitAsync(limite.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!fim.IsCancellationRequested) { throw new InvalidOperationException(p.Nome + ": o instalador não terminou a tempo"); }
                return x.ExitCode;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223 /*ERROR_CANCELLED*/) { return null; }
        }
    }
}
