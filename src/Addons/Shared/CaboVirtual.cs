using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Utilo.Addons
{
    /// <summary>
    /// Instala os dois cabos de áudio virtuais da VB-Audio (vb-audio.com/Cable), sem a pessoa procurar nada: baixa o pacote
    /// oficial do site deles, confere e roda o instalador do próprio pacote, sem mudar nenhum arquivo.
    ///
    /// - VB-CABLE: só o microfone virtual;
    /// - HI-FI Cable: só a saída de som do Windows, para o som do PC chegar à mesa separado da voz.
    ///
    /// Só a tela "Preparar o Utilo Sound" chama, quando a pessoa pede. O instalador do Utilo não traz, não instala nem pergunta.
    /// O Utilo não tem driver próprio. Os dois são gratuitos para a pessoa, com doação para quem quiser; a licença
    /// (vb-audio.com/Services/licensing.htm) pede que fique claro de quem eles são, por isso o nome e o site aparecem sempre.
    /// </summary>
    public static class CaboVirtual
    {
        public enum Driver { VbCable, HiFi }
        public enum Resultado { Instalado, Reiniciar, Cancelado, SemInternet, Recusado, Falhou }
        public enum Etapa { Baixando, Instalando, Procurando }
        /// <summary>SemVersao: a VB-Audio não faz este driver para o processador deste PC.</summary>
        public enum Estado { Falta, Reiniciar, Instalado, SemVersao }

        public const string Site = "https://vb-audio.com/Cable/";
        const long LimitePacote = 40L * 1024 * 1024;

        /// <summary>
        /// "Conhecido" é o pacote usado se a página não disser qual é o mais novo; "Hash", o SHA-256 dele (um mais novo
        /// vale pela assinatura). O instalador do VB-CABLE tem o modo sem janela documentado (-i -h); o do HI-FI Cable não, e abre a dele.
        /// </summary>
        sealed record Pacote(string Nome, string Conhecido, string Hash, Regex Links, Regex Instalador, string Argumentos, TimeSpan Limite);

        static readonly Dictionary<Driver, Pacote> Pacotes = new()
        {
            // SHA-256 dos pacotes baixados do site oficial em dezembro de 2026. Os dois instaladores são assinados por Vincent Burel; o do
            // HI-FI Cable é de 2015, com a assinatura SHA-1 da época, que um Windows mais novo pode não aceitar: por isso o hash dele vale também
            [Driver.VbCable] = new("VB-CABLE", "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip", "BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90",
                new(@"https://download\.vb-audio\.com/Download_CABLE/VBCABLE_Driver_Pack(\d{2,4})\.zip", RegexOptions.IgnoreCase), new(@"^VBCABLE_Setup_x64\.exe$", RegexOptions.IgnoreCase), "-i -h", TimeSpan.FromMinutes(4)),
            [Driver.HiFi] = new("HI-FI Cable", "https://download.vb-audio.com/Download_CABLE/HiFiCableAsioBridgeSetup_v1007.zip", "3ECF204BFD8579D36BB918F9856EB1EADDD49C75146F5E8A8F59DCB8375AE89A",
                new(@"https://download\.vb-audio\.com/Download_CABLE/HiFiCableAsioBridgeSetup_v(\d{3,5})\.zip", RegexOptions.IgnoreCase), new(@"^HiFiCable\w*Setup\w*\.exe$", RegexOptions.IgnoreCase), "", TimeSpan.FromMinutes(15)),
        };
        static int _ocupado;

        public static string Nome(Driver d) => Pacotes[d].Nome;

        /// <summary>Como está este driver agora. Só lê o registro.</summary>
        public static Estado Ver(Driver d) => Ligado(d) ? Estado.Instalado
            : d == Driver.HiFi && RuntimeInformation.OSArchitecture == Architecture.Arm64 ? Estado.SemVersao
            : NoWindows(d) ? Estado.Reiniciar : Estado.Falta;

        /// <summary>
        /// Baixa, confere e instala. "Reiniciar": o driver entrou, mas o Windows só mostra os aparelhos novos depois de
        /// reiniciar o PC. Nunca lança por falha de rede ou recusa: devolve o resultado.
        /// </summary>
        public static async Task<Resultado> Instalar(Driver qual, Action<Etapa> etapa, CancellationToken fim)
        {
            if (Interlocked.Exchange(ref _ocupado, 1) != 0) return Resultado.Cancelado;
            var pct = Pacotes[qual];
            string pasta = null;
            var presos = new List<FileStream>();
            try
            {
                if (Ligado(qual)) return Resultado.Instalado;
                etapa?.Invoke(Etapa.Baixando);
                byte[] pacote;
                try { pacote = await Baixar(pct, fim).ConfigureAwait(false); }
                catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !fim.IsCancellationRequested)) { Falha.Registrar(ex); return Resultado.SemInternet; }

                pasta = NovaPasta();
                Extrair(pacote, pasta);
                // abertos para leitura até o fim: ninguém troca um arquivo entre a conferência e a instalação
                foreach (var f in Directory.EnumerateFiles(pasta, "*", SearchOption.AllDirectories)) presos.Add(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read));
                var exe = Directory.EnumerateFiles(pasta, "*.exe", SearchOption.AllDirectories).FirstOrDefault(f => pct.Instalador.IsMatch(Path.GetFileName(f)));
                bool conhecido = Convert.ToHexString(SHA256.HashData(pacote)) == pct.Hash;
                if (exe == null || !(conhecido || AssinadoPelaVbAudio(exe)))
                {
                    Falha.Registrar(new InvalidDataException(pct.Nome + ": o pacote baixado não é o da VB-Audio; nada foi executado"));
                    return Resultado.Recusado;
                }

                etapa?.Invoke(Etapa.Instalando);
                var antes = Padroes();
                try
                {
                    // sem argumentos, o instalador da VB-Audio abre a janela dele e a pessoa segue por lá. O pedido de administrador e o de confiar no driver são do Windows
                    using var p = Process.Start(new ProcessStartInfo(exe, pct.Argumentos) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(exe) });
                    if (p == null) return Resultado.Falhou;
                    using var limite = CancellationTokenSource.CreateLinkedTokenSource(fim);
                    limite.CancelAfter(pct.Limite);
                    // passou do limite (a pergunta do Windows ficou sem resposta): segue e vê se o cabo entrou
                    try { await p.WaitForExitAsync(limite.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (!fim.IsCancellationRequested) { Falha.Registrar(new TimeoutException(pct.Nome + ": o instalador não terminou a tempo")); }
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode == 1223 /*ERROR_CANCELLED*/) { return Resultado.Cancelado; }

                etapa?.Invoke(Etapa.Procurando);
                bool ligou = await Esperar(qual, TimeSpan.FromSeconds(qual == Driver.HiFi ? 6 : 20), fim).ConfigureAwait(false);
                await DevolverPadroes(antes, fim).ConfigureAwait(false);
                return ligou ? Resultado.Instalado : NoWindows(qual) ? Resultado.Reiniciar : Resultado.Falhou;
            }
            catch (OperationCanceledException) { return Resultado.Cancelado; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception or CryptographicException or COMException or InvalidOperationException)
            {
                Falha.Registrar(ex);
                return Resultado.Falhou;
            }
            finally
            {
                foreach (var f in presos) f.Dispose();
                if (pasta != null)
                    try { Directory.Delete(pasta, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
                Volatile.Write(ref _ocupado, 0);
            }
        }

        // ---------------- já está no Windows? ----------------

        /// <summary>Há um aparelho deste cabo ligado agora (o Windows já mostra a entrada dele)?</summary>
        public static bool Ligado(Driver qual)
        {
            const string nomeDaPlaca = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
            using var raiz = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var saidas = raiz.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render");
            foreach (var id in saidas?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                using var d = saidas.OpenSubKey(id);
                if (d?.GetValue("DeviceState") is not int estado || (estado & 0xF) != 1) continue;
                using var p = d.OpenSubKey("Properties");
                if (De(p?.GetValue(nomeDaPlaca) as string) == qual) return true;
            }
            return false;
        }

        /// <summary>O driver está instalado, mesmo que os aparelhos ainda não tenham aparecido?</summary>
        static bool NoWindows(Driver qual)
        {
            using var raiz = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var classe = raiz.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e96c-e325-11ce-bfc1-08002be10318}");
            foreach (var n in classe?.GetSubKeyNames() ?? Array.Empty<string>())
                try { using var k = classe.OpenSubKey(n); if (De(k?.GetValue("DriverDesc") as string) == qual) return true; }
                catch (System.Security.SecurityException) { continue; }   // "Properties": só o sistema lê, e não é um aparelho
            return false;
        }

        /// <summary>De qual driver é a placa com este nome (nulo: de nenhum dos dois).</summary>
        internal static Driver? De(string placa) => placa == null || !placa.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) ? null
            : EhHiFi(placa) ? Driver.HiFi : placa.Contains("Cable", StringComparison.OrdinalIgnoreCase) ? Driver.VbCable : null;

        /// <summary>"VB-Audio Hi-Fi Cable", com qualquer jeito de escrever o Hi-Fi.</summary>
        public static bool EhHiFi(string nome) => nome != null && HiFi.IsMatch(nome);
        static readonly Regex HiFi = new(@"\bhi-?\s?fi\b.*cable", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static async Task<bool> Esperar(Driver qual, TimeSpan quanto, CancellationToken fim)
        {
            for (var q = Stopwatch.StartNew(); q.Elapsed < quanto; await Task.Delay(400, fim).ConfigureAwait(false)) if (Ligado(qual)) return true;
            return Ligado(qual);
        }

        // ---------------- baixar e conferir ----------------

        static async Task<byte[]> Baixar(Pacote p, CancellationToken fim)
        {
            using var c = new HttpClient { Timeout = TimeSpan.FromSeconds(90), MaxResponseContentBufferSize = LimitePacote };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Utilo");
            string url = p.Conhecido;
            try
            {
                using var curto = CancellationTokenSource.CreateLinkedTokenSource(fim);
                curto.CancelAfter(TimeSpan.FromSeconds(12));
                url = MaisNovo(await c.GetStringAsync(Site, curto.Token).ConfigureAwait(false), p.Links) ?? url;
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !fim.IsCancellationRequested)) { Falha.Registrar(ex); }
            try { return await c.GetByteArrayAsync(url, fim).ConfigureAwait(false); }
            catch (HttpRequestException ex) when (url != p.Conhecido) { Falha.Registrar(ex); return await c.GetByteArrayAsync(p.Conhecido, fim).ConfigureAwait(false); }
        }

        /// <summary>O pacote de número mais alto citado na página oficial (sempre do servidor deles).</summary>
        internal static string MaisNovo(string pagina, Regex links) =>
            links.Matches(pagina ?? "").OrderByDescending(m => int.Parse(m.Groups[1].Value)).Select(m => m.Value).FirstOrDefault();
        internal static string MaisNovo(string pagina, Driver d) => MaisNovo(pagina, Pacotes[d].Links);

        static string NovaPasta()
        {
            var pasta = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "Utilo-VBAudio-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8))));
            using var eu = WindowsIdentity.GetCurrent();
            if (new WindowsPrincipal(eu).IsInRole(WindowsBuiltInRole.Administrator))
            {
                // rodando como administrador (o Utilo aberto assim): a pasta fica fechada para programas comuns
                var s = new DirectorySecurity();
                s.SetAccessRuleProtection(true, false);
                foreach (var quem in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
                    s.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(quem, null), FileSystemRights.FullControl,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                pasta.Create(s);
            }
            else pasta.Create();
            return pasta.FullName;
        }

        internal static void Extrair(byte[] pacote, string pasta)
        {
            using var z = new ZipArchive(new MemoryStream(pacote));
            if (z.Entries.Count > 200 || z.Entries.Sum(e => e.Length) > 4 * LimitePacote) throw new InvalidDataException("VB-Audio: pacote fora do esperado");
            foreach (var e in z.Entries)
            {
                if (e.Name.Length == 0) continue;
                var alvo = Path.GetFullPath(Path.Combine(pasta, e.FullName));
                if (!alvo.StartsWith(pasta + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("VB-Audio: caminho fora da pasta");
                Directory.CreateDirectory(Path.GetDirectoryName(alvo));
                e.ExtractToFile(alvo);
            }
        }

        /// <summary>
        /// Assinatura do Windows válida e feita por Vincent Burel (a VB-Audio). Os drivers não precisam ser conferidos aqui:
        /// o próprio Windows só carrega os assinados, com o .inf coberto pelo catálogo da Microsoft.
        /// </summary>
        static bool AssinadoPelaVbAudio(string exe)
        {
            if (!AssinaturaValida(exe)) return false;
#pragma warning disable SYSLIB0057 // CreateFromSignedFile: não há substituto para ler o certificado de um executável
            using var c = X509Certificate.CreateFromSignedFile(exe);
#pragma warning restore SYSLIB0057
            using var c2 = new X509Certificate2(c);
            var nome = c2.GetNameInfo(X509NameType.SimpleName, false);
            return nome.Contains("BUREL VINCENT", StringComparison.OrdinalIgnoreCase) || nome.Contains("VINCENT BUREL", StringComparison.OrdinalIgnoreCase) || nome.Contains("VB-AUDIO", StringComparison.OrdinalIgnoreCase);
        }

        static bool AssinaturaValida(string arquivo)
        {
            var acao = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            var caminho = Marshal.StringToHGlobalUni(arquivo);
            var info = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
            try
            {
                Marshal.StructureToPtr(new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(), pcwszFilePath = caminho }, info, false);
                var d = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(), dwUIChoice = 2 /*nenhuma janela*/, dwUnionChoice = 1 /*arquivo*/,
                    pFile = info, dwStateAction = 1 /*conferir*/, dwProvFlags = 0x1000 /*só o que já está no cache da internet*/
                };
                int r = WinVerifyTrust(new IntPtr(-1), ref acao, ref d);
                d.dwStateAction = 2; // soltar
                WinVerifyTrust(new IntPtr(-1), ref acao, ref d);
                return r == 0;
            }
            finally { Marshal.FreeHGlobal(info); Marshal.FreeHGlobal(caminho); }
        }

        // ---------------- aparelho padrão: o cabo novo não pode ficar com o som do Windows ----------------

        static readonly (int Fluxo, int Papel)[] Escolhas =
            { (AparelhoPadrao.Saida, AparelhoPadrao.Geral), (AparelhoPadrao.Saida, AparelhoPadrao.Midia), (AparelhoPadrao.Saida, AparelhoPadrao.Chamadas),
              (AparelhoPadrao.Microfone, AparelhoPadrao.Geral), (AparelhoPadrao.Microfone, AparelhoPadrao.Midia), (AparelhoPadrao.Microfone, AparelhoPadrao.Chamadas) };

        static string[] Padroes() => Escolhas.Select(e => AparelhoPadrao.Ler(e.Fluxo, e.Papel)).ToArray();

        /// <summary>
        /// Ao entrar, o cabo costuma virar o aparelho padrão do Windows, e o som do PC sumiria das caixas. Por alguns segundos
        /// (a troca acontece um pouco depois), devolve o que a pessoa usava, só onde o padrão novo é mesmo o cabo.
        /// </summary>
        static async Task DevolverPadroes(string[] antes, CancellationToken fim)
        {
            for (int volta = 0; volta < 8; volta++)
            {
                var agora = Padroes();
                for (int i = 0; i < Escolhas.Length; i++)
                    if (antes[i] != null && agora[i] != null && agora[i] != antes[i] && De(NomeDaPlaca(agora[i], Escolhas[i].Fluxo)) != null)
                        AparelhoPadrao.Trocar(antes[i], Escolhas[i].Papel);
                await Task.Delay(400, fim).ConfigureAwait(false);
            }
        }

        static string NomeDaPlaca(string id, int fluxo)
        {
            // "{0.0.0.00000000}.{guid}": a segunda parte é a chave no registro
            int ponto = id.LastIndexOf(".{", StringComparison.Ordinal);
            if (ponto < 0) return null;
            using var raiz = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var p = raiz.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\{(fluxo == 0 ? "Render" : "Capture")}\{id[(ponto + 1)..]}\Properties");
            return p?.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WINTRUST_FILE_INFO { public uint cbStruct; public IntPtr pcwszFilePath, hFile, pgKnownSubject; }
        [StructLayout(LayoutKind.Sequential)]
        struct WINTRUST_DATA
        {
            public uint cbStruct; public IntPtr pPolicyCallbackData, pSIPClientData; public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice;
            public IntPtr pFile; public uint dwStateAction; public IntPtr hWVTStateData, pwszURLReference; public uint dwProvFlags, dwUIContext; public IntPtr pSignatureSettings;
        }
        [DllImport("wintrust.dll", ExactSpelling = true)] static extern int WinVerifyTrust(IntPtr janela, ref Guid acao, ref WINTRUST_DATA dados);
    }
}
