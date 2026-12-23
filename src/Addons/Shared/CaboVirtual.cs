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
    /// Instala o VB-CABLE, o cabo de áudio virtual da VB-Audio (www.vb-cable.com), sem a pessoa procurar nada: baixa o
    /// pacote oficial do site deles, confere e roda o instalador do próprio pacote, sem mudar nenhum arquivo.
    ///
    /// Só o Utilo Sound usa ("Ativar microfone virtual"), quando a pessoa pede. O instalador do Utilo não instala nem pergunta.
    /// O Utilo não tem driver próprio. O VB-CABLE é gratuito, com doação para quem quiser; a licença
    /// (vb-audio.com/Services/licensing.htm) pede que fique claro de quem ele é, por isso o nome e o site aparecem sempre.
    /// </summary>
    public static class CaboVirtual
    {
        public enum Resultado { Instalado, Reiniciar, Cancelado, SemInternet, Recusado, Falhou }
        public enum Etapa { Baixando, Instalando, Procurando }

        public const string Site = "https://vb-audio.com/Cable/";
        const string PacoteConhecido = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip";
        /// <summary>SHA-256 do Pack46 baixado do site oficial em dezembro de 2026, com as assinaturas conferidas no Windows.</summary>
        const string HashConhecido = "BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90";
        const string Instalador = "VBCABLE_Setup_x64.exe";
        const long LimitePacote = 40L * 1024 * 1024;
        static readonly TimeSpan LimiteInstalador = TimeSpan.FromMinutes(4);
        static int _ocupado;

        /// <summary>
        /// Baixa, confere e instala. "Reiniciar": o driver entrou, mas o Windows só mostra os aparelhos novos depois de
        /// reiniciar o PC. Nunca lança por falha de rede ou recusa: devolve o resultado.
        /// </summary>
        public static async Task<Resultado> Instalar(Action<Etapa> etapa, CancellationToken fim)
        {
            if (Interlocked.Exchange(ref _ocupado, 1) != 0) return Resultado.Cancelado;
            string pasta = null;
            var presos = new List<FileStream>();
            try
            {
                if (Ligado()) return Resultado.Instalado;
                etapa?.Invoke(Etapa.Baixando);
                byte[] pacote;
                try { pacote = await Baixar(fim).ConfigureAwait(false); }
                catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !fim.IsCancellationRequested)) { Falha.Registrar(ex); return Resultado.SemInternet; }

                pasta = NovaPasta();
                Extrair(pacote, pasta);
                // abertos para leitura até o fim: ninguém troca um arquivo entre a conferência e a instalação
                foreach (var f in Directory.EnumerateFiles(pasta, "*", SearchOption.AllDirectories)) presos.Add(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read));
                var exe = Path.Combine(pasta, Instalador);
                bool conhecido = Convert.ToHexString(SHA256.HashData(pacote)) == HashConhecido;
                if (!File.Exists(exe) || !(conhecido || AssinadoPelaVbAudio(exe)))
                {
                    Falha.Registrar(new InvalidDataException("VB-CABLE: o pacote baixado não é o da VB-Audio; nada foi executado"));
                    return Resultado.Recusado;
                }

                etapa?.Invoke(Etapa.Instalando);
                var antes = Padroes();
                try
                {
                    // -i: instalar, -h: sem a janela do instalador. O pedido de administrador e o de confiar no driver são do Windows
                    using var p = Process.Start(new ProcessStartInfo(exe, "-i -h") { UseShellExecute = true, Verb = "runas", WorkingDirectory = pasta });
                    if (p == null) return Resultado.Falhou;
                    using var limite = CancellationTokenSource.CreateLinkedTokenSource(fim);
                    limite.CancelAfter(LimiteInstalador);
                    // passou do limite (a pergunta do Windows ficou sem resposta): segue e vê se o cabo entrou
                    try { await p.WaitForExitAsync(limite.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (!fim.IsCancellationRequested) { Falha.Registrar(new TimeoutException("VB-CABLE: o instalador não terminou a tempo")); }
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode == 1223 /*ERROR_CANCELLED*/) { return Resultado.Cancelado; }

                etapa?.Invoke(Etapa.Procurando);
                bool ligou = await Esperar(TimeSpan.FromSeconds(20), fim).ConfigureAwait(false);
                await DevolverPadroes(antes, fim).ConfigureAwait(false);
                return ligou ? Resultado.Instalado : NoWindows() ? Resultado.Reiniciar : Resultado.Falhou;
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

        /// <summary>Há um aparelho do VB-CABLE ligado agora (o Windows já mostra a entrada dele)?</summary>
        public static bool Ligado()
        {
            const string nomeDaPlaca = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
            using var raiz = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var saidas = raiz.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render");
            foreach (var id in saidas?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                using var d = saidas.OpenSubKey(id);
                if (d?.GetValue("DeviceState") is not int estado || (estado & 0xF) != 1) continue;
                using var p = d.OpenSubKey("Properties");
                if (EhCabo(p?.GetValue(nomeDaPlaca) as string)) return true;
            }
            return false;
        }

        /// <summary>O driver do VB-CABLE está instalado, mesmo que os aparelhos ainda não tenham aparecido?</summary>
        static bool NoWindows()
        {
            using var raiz = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var classe = raiz.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e96c-e325-11ce-bfc1-08002be10318}");
            foreach (var n in classe?.GetSubKeyNames() ?? Array.Empty<string>())
                try { using var k = classe.OpenSubKey(n); if (EhCabo(k?.GetValue("DriverDesc") as string)) return true; }
                catch (System.Security.SecurityException) { continue; }   // "Properties": só o sistema lê, e não é um aparelho
            return false;
        }

        static bool EhCabo(string nome) => nome != null && nome.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) && nome.Contains("Cable", StringComparison.OrdinalIgnoreCase);

        static async Task<bool> Esperar(TimeSpan quanto, CancellationToken fim)
        {
            for (var q = Stopwatch.StartNew(); q.Elapsed < quanto; await Task.Delay(400, fim).ConfigureAwait(false)) if (Ligado()) return true;
            return Ligado();
        }

        // ---------------- baixar e conferir ----------------

        static async Task<byte[]> Baixar(CancellationToken fim)
        {
            using var c = new HttpClient { Timeout = TimeSpan.FromSeconds(90), MaxResponseContentBufferSize = LimitePacote };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Utilo");
            string url = PacoteConhecido;
            try
            {
                using var curto = CancellationTokenSource.CreateLinkedTokenSource(fim);
                curto.CancelAfter(TimeSpan.FromSeconds(12));
                url = MaisNovo(await c.GetStringAsync(Site, curto.Token).ConfigureAwait(false)) ?? url;
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !fim.IsCancellationRequested)) { Falha.Registrar(ex); }
            try { return await c.GetByteArrayAsync(url, fim).ConfigureAwait(false); }
            catch (HttpRequestException ex) when (url != PacoteConhecido) { Falha.Registrar(ex); return await c.GetByteArrayAsync(PacoteConhecido, fim).ConfigureAwait(false); }
        }

        /// <summary>O pacote de número mais alto citado na página oficial (sempre do servidor deles).</summary>
        internal static string MaisNovo(string pagina) =>
            Regex.Matches(pagina ?? "", @"https://download\.vb-audio\.com/Download_CABLE/VBCABLE_Driver_Pack(\d{2,4})\.zip", RegexOptions.IgnoreCase)
                 .OrderByDescending(m => int.Parse(m.Groups[1].Value)).Select(m => m.Value).FirstOrDefault();

        static string NovaPasta()
        {
            var pasta = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "Utilo-VBCABLE-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8))));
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
            if (z.Entries.Count > 200 || z.Entries.Sum(e => e.Length) > 4 * LimitePacote) throw new InvalidDataException("VB-CABLE: pacote fora do esperado");
            foreach (var e in z.Entries)
            {
                if (e.Name.Length == 0) continue;
                var alvo = Path.GetFullPath(Path.Combine(pasta, e.FullName));
                if (!alvo.StartsWith(pasta + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("VB-CABLE: caminho fora da pasta");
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

        static readonly (int Fluxo, int Papel)[] Escolhas = { (0, 0), (0, 1), (0, 2), (1, 0), (1, 1), (1, 2) }; // saída e microfone; geral, mídia, chamadas

        static string[] Padroes()
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            try { return Escolhas.Select(e => Padrao(en, e.Fluxo, e.Papel)).ToArray(); }
            finally { Marshal.ReleaseComObject(en); }
        }

        static string Padrao(IMMDeviceEnumerator en, int fluxo, int papel)
        {
            if (en.GetDefaultAudioEndpoint(fluxo, papel, out var d) != 0 || d == null) return null;
            try { return d.GetId(out var id) == 0 ? id : null; }
            finally { Marshal.ReleaseComObject(d); }
        }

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
                    if (antes[i] != null && agora[i] != null && agora[i] != antes[i] && EhCabo(NomeDaPlaca(agora[i], Escolhas[i].Fluxo)))
                    {
                        var pol = (IPolicyConfig)new PolicyConfigClient();
                        try { pol.SetDefaultEndpoint(antes[i], Escolhas[i].Papel); }
                        finally { Marshal.ReleaseComObject(pol); }
                    }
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

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }
        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigClient { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints();
            [PreserveSig] int GetDefaultAudioEndpoint(int fluxo, int papel, out IMMDevice aparelho);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            void Activate();
            void OpenPropertyStore();
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        // a interface que o próprio painel de Som do Windows usa (só SetDefaultEndpoint é chamado)
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            void M1(); void M2(); void M3(); void M4(); void M5(); void M6(); void M7(); void M8(); void M9(); void M10();
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int papel);
        }
    }
}
