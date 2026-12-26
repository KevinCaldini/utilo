using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
        /// <param name="Rivais">Outros programas de luz abertos agora: dois mandando na mesma peça piscam ou se anulam.</param>
        public sealed record Situacao(string Exe, bool Servico, bool Aberto, IReadOnlyList<string> Rivais, bool? InicioRapido, bool PawnIo);

        static readonly (string Processo, string Nome)[] Outros =
        [
            ("SignalRgb", "SignalRGB"), ("RGBFusion", "RGB Fusion"), ("GCC", "GIGABYTE Control Center"), ("iCUE", "iCUE"), ("LightingService", "Armoury Crate"), ("ArmouryCrate.UserSessionHelper", "Armoury Crate"),
            ("LEDKeeper2", "Mystic Light"), ("NGENUITY2", "HyperX NGENUITY"), ("HYTE Nexus", "HYTE Nexus"),
        ];

        /// <summary>Lê processos e registro: chame fora da linha da interface.</summary>
        public static Situacao Ver()
        {
            var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase); string rodando = null;
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    nomes.Add(p.ProcessName);
                    if (rodando == null && p.ProcessName.Equals("OpenRGB", StringComparison.OrdinalIgnoreCase))
                        try { rodando = p.MainModule?.FileName; } catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }    // aberto como administrador: o caminho vem do registro
                }
            var (servico, doServico) = DoServico();
            return new(rodando ?? doServico ?? Instalado(), servico, nomes.Contains("OpenRGB"), Outros.Where(o => nomes.Contains(o.Processo)).Select(o => o.Nome).Distinct().ToList(), InicioRapido(), OpenRgbInstaller.TemPawnIo);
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

        /// <summary>
        /// Abre o OpenRGB com o servidor ligado, minimizado. Pede a permissão de administrador, que é a que ele precisa para falar com as memórias.
        /// Falso: a pessoa recusou.
        /// </summary>
        public static bool Abrir(string exe)
        {
            try { using var p = Process.Start(new ProcessStartInfo(exe, "--server --startminimized") { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(exe) }); return true; }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return false; }
        }

        /// <summary>No início do Windows, sem perguntar nada: sem administrador, só as peças que não precisam dele respondem.</summary>
        public static void AbrirQuieto()
        {
            var s = Ver();
            if (s.Aberto || s.Servico || s.Exe == null) return;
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
