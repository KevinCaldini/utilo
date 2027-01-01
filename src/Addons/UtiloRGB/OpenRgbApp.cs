using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Utilo.Addons.Rgb
{
    /// <summary>O programa OpenRGB neste PC, visto de fora: onde está, se abre com o Windows e quem mais mexe nas luzes. Só lê.</summary>
    static class OpenRgbApp
    {
        public const string Site = "https://openrgb.org/releases.html";

        /// <param name="Exe">Nulo: não foi achado.</param>
        /// <param name="Servico">Instalado como serviço que abre com o Windows, com permissão para falar com as memórias.</param>
        /// <param name="PawnIo">O driver por onde o OpenRGB fala com as memórias está instalado.</param>
        /// <param name="Admin">O que está aberto alcança as memórias: roda como administrador ou como serviço.</param>
        /// <param name="Autorizado">A pessoa já deixou o OpenRGB abrir sempre como administrador (a tarefa do Windows existe e serve para este).</param>
        /// <param name="Rivais">Outros programas de luz abertos agora: dois mandando na mesma peça piscam ou se anulam.</param>
        public sealed record Situacao(string Exe, bool Servico, bool Aberto, IReadOnlyList<string> Rivais, bool? InicioRapido, bool PawnIo, bool Admin, bool Autorizado);

        static readonly (string Processo, string Nome)[] Outros =
        [
            ("SignalRgb", "SignalRGB"), ("RGBFusion", "RGB Fusion"), ("GCC", "GIGABYTE Control Center"), ("iCUE", "iCUE"), ("LightingService", "Armoury Crate"), ("ArmouryCrate.UserSessionHelper", "Armoury Crate"),
            ("LEDKeeper2", "Mystic Light"), ("NGENUITY2", "HyperX NGENUITY"), ("HYTE Nexus", "HYTE Nexus"),
        ];

        /// <summary>Lê processos e registro: chame fora da linha da interface.</summary>
        public static Situacao Ver()
        {
            var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase); string rodando = null; bool admin = false;
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    nomes.Add(p.ProcessName);
                    if (!p.ProcessName.Equals("OpenRGB", StringComparison.OrdinalIgnoreCase)) continue;
                    admin |= ComoAdmin(p.Id);
                    if (rodando == null)
                        try { rodando = p.MainModule?.FileName; } catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }    // aberto como administrador: o caminho vem do registro
                }
            var (servico, doServico) = DoServico();
            // o instalado vale mais que o que está aberto: é o que a tarefa e o início do Windows abrem
            var exe = doServico ?? Instalado() ?? rodando;
            return new(exe, servico, nomes.Contains("OpenRGB"), Outros.Where(o => nomes.Contains(o.Processo)).Select(o => o.Nome).Distinct().ToList(), InicioRapido(), OpenRgbInstaller.TemPawnIo, admin || servico && nomes.Contains("OpenRGB"), exe != null && Pedir("ver", exe) == Permissao.Pronta);
        }

        static (bool Automatico, string Exe) DoServico()
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\OpenRGB");
            if (k == null) return (false, null);
            return (k.GetValue("Start") is 2, Existe(k.GetValue("ImagePath") as string));
        }

        static string Instalado()
        {
            foreach (var pasta in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData })
                foreach (var meio in new[] { "OpenRGB", @"Programs\OpenRGB" })
                    if (Existe(Path.Combine(Environment.GetFolderPath(pasta), meio, "OpenRGB.exe")) is { } e) return e;
            foreach (var (raiz, caminho) in new[] { (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"), (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall") })
            {
                using var k = raiz.OpenSubKey(caminho);
                foreach (var n in k?.GetSubKeyNames() ?? [])
                {
                    using var s = k.OpenSubKey(n);
                    if ((s?.GetValue("DisplayName") as string)?.StartsWith("OpenRGB", StringComparison.OrdinalIgnoreCase) == true && s.GetValue("InstallLocation") is string l && l.Length > 0 && Existe(Path.Combine(l, "OpenRGB.exe")) is { } e) return e;
                }
            }
            return null;
        }

        static string Existe(string linha)
        {
            if (string.IsNullOrWhiteSpace(linha)) return null;
            int i = linha.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            var exe = (i > 0 ? linha[..(i + 4)] : linha).Trim('"', ' ');
            return File.Exists(exe) ? exe : null;
        }

        /// <summary>A "Inicialização rápida" do Windows (Opções de Energia). Nulo: não deu para saber.</summary>
        static bool? InicioRapido()
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power");
            return k?.GetValue("HiberbootEnabled") is int v ? v != 0 : null;
        }

        // ---------------- como administrador, com uma permissão só ----------------

        /// <summary>As respostas do Utilo (OpenRgbAdmin.cs), nesta ordem.</summary>
        public enum Permissao { Pronta, Falhou, Recusada, OutraConta, LugarInseguro }

        /// <summary>Quem cria e roda a tarefa é o Utilo; um Utilo antigo não oferece isso às extensões.</summary>
        static Func<string, string, int> Admin => AppDomain.CurrentDomain.GetData("Utilo.OpenRgbAdmin") as Func<string, string, int>;
        public static bool PodeAutorizar => Admin != null;
        static Permissao Pedir(string o, string exe) => Admin is { } a ? (Permissao)a(o, exe) : Permissao.Falhou;

        /// <summary>
        /// Um pedido do Windows, uma vez só: daqui em diante o OpenRGB abre como administrador sem perguntar. O que já está aberto sem essa permissão dá
        /// lugar ao novo. Demora: chame fora da linha da interface.
        /// </summary>
        public static Permissao Autorizar(string exe)
        {
            var r = Pedir("ligar", exe);
            if (r == Permissao.Pronta) AbrirQuieto();
            return r;
        }

        /// <summary>Tira a permissão: o OpenRGB volta a abrir como um programa comum.</summary>
        public static bool Desautorizar() => Pedir("desligar", "") == Permissao.Pronta;

        /// <summary>Fecha os OpenRGB que não alcançam as memórias (abertos sem administrador). Eles não guardam nada ao sair.</summary>
        static void FecharComuns()
        {
            foreach (var p in Process.GetProcessesByName("OpenRGB"))
                using (p)
                    try { if (!ComoAdmin(p.Id)) { p.Kill(); p.WaitForExit(3000); } }
                    catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { Falha.Registrar(ex); }
        }

        /// <summary>O OpenRGB aberto agora roda como administrador ou como serviço do Windows.</summary>
        public static bool AlcancaRam()
        {
            bool sim = false;
            foreach (var p in Process.GetProcessesByName("OpenRGB")) using (p) sim |= ComoAdmin(p.Id);
            return sim;
        }

        /// <summary>O processo roda com privilégio de administrador? O Windows não deixar olhar também quer dizer que sim.</summary>
        static bool ComoAdmin(int id)
        {
            var p = OpenProcess(0x1000 /*PROCESS_QUERY_LIMITED_INFORMATION*/, false, id);
            if (p == IntPtr.Zero) return Marshal.GetLastWin32Error() == 5;
            try
            {
                if (!OpenProcessToken(p, 8 /*TOKEN_QUERY*/, out var t)) return Marshal.GetLastWin32Error() == 5;
                try { return GetTokenInformation(t, 20 /*TokenElevation*/, out int sim, 4, out _) && sim != 0; }
                finally { CloseHandle(t); }
            }
            finally { CloseHandle(p); }
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint acesso, bool herda, int id);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, uint acesso, out IntPtr t);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr t, int o, out int valor, int tam, out int veio);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        /// <summary>
        /// Abre o OpenRGB com o servidor ligado, minimizado, só desta vez (um Utilo antigo, ou um OpenRGB fora de Arquivos de Programas). Pede a permissão de administrador, que é a que ele precisa para falar com as memórias.
        /// Falso: a pessoa recusou.
        /// </summary>
        public static bool Abrir(string exe)
        {
            try { using var p = Process.Start(new ProcessStartInfo(exe, "--server --startminimized") { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(exe) }); return true; }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return false; }
        }

        /// <summary>
        /// Sem perguntar nada. Autorizado, abre como administrador e as memórias aparecem; sem isso, só as peças que não precisam dele respondem.
        /// </summary>
        public static void AbrirQuieto()
        {
            var s = Ver();
            if (s.Servico || s.Exe == null || s.Aberto && (s.Admin || !s.Autorizado)) return;
            RgbEffectEngine.VemMaisPecas();
            if (s.Autorizado)
            {
                FecharComuns();
                if (Pedir("abrir", s.Exe) == Permissao.Pronta) { Shell.Log("OpenRGB aberto como administrador, sem perguntar"); return; }
            }
            using var p = Process.Start(new ProcessStartInfo(s.Exe, "--server --startminimized") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(s.Exe) });
        }

        public static void AbrirSite() { using var p = Process.Start(new ProcessStartInfo(Site) { UseShellExecute = true }); }
        /// <summary>A tela do Windows onde a Inicialização rápida se liga.</summary>
        public static void AbrirEnergia() { using var p = Process.Start(new ProcessStartInfo("control.exe", "/name Microsoft.PowerOptions /page pageGlobalSettings") { UseShellExecute = true }); }

        // ---------------- o Utilo com o Windows ----------------

        /// <summary>O próprio Utilo cuida do início com o Windows; um Utilo antigo não oferece a opção às extensões.</summary>
        static Func<bool?, bool> Inicio => AppDomain.CurrentDomain.GetData("Utilo.InicioComWindows") as Func<bool?, bool>;
        public static bool PodeLigarInicio => Inicio != null;
        public static bool ComWindows { get => Inicio?.Invoke(null) == true; set => Inicio?.Invoke(value); }
    }
}
