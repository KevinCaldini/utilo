using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace Utilo.Addons.Cursores
{
    /// <summary>Os estados do cursor no Windows (nomes das chaves em HKCU\Control Panel\Cursors).</summary>
    public static class Roles
    {
        public static readonly string[] All =
        {
            "Arrow", "Help", "AppStarting", "Wait", "Crosshair", "IBeam", "NWPen", "No",
            "SizeNS", "SizeWE", "SizeNWSE", "SizeNESW", "SizeAll", "UpArrow", "Hand", "Pin", "Person",
        };

        public static bool Animated(string role) => role is "Wait" or "AppStarting";
    }

    /// <summary>
    /// A cópia dos cursores que a pessoa usava e a volta para eles. Usado ao desligar a extensão e na desinstalação
    /// ("Utilo.exe --limpar"; este arquivo também é compilado dentro do Utilo).
    /// </summary>
    static class Originais
    {
        public const string Key = @"Control Panel\Cursors";
        public const string SchemeName = "Utilo";
        public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Cursores");
        public static string BackupFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", "Cursores", "originais.json");

        public sealed class Backup
        {
            public Dictionary<string, string> Values { get; set; } = new();
            public string Scheme { get; set; }
            public int? SchemeSource { get; set; }
        }

        /// <summary>O esquema "Padrão do Windows" do Windows 10 e 11 (os que faltam aqui são vazios nele: desenho interno).</summary>
        static readonly Dictionary<string, string> Padrao = new()
        {
            ["Arrow"] = "aero_arrow.cur", ["Help"] = "aero_helpsel.cur", ["AppStarting"] = "aero_working.ani", ["Wait"] = "aero_busy.ani",
            ["NWPen"] = "aero_pen.cur", ["No"] = "aero_unavail.cur", ["SizeNS"] = "aero_ns.cur", ["SizeWE"] = "aero_ew.cur",
            ["SizeNWSE"] = "aero_nwse.cur", ["SizeNESW"] = "aero_nesw.cur", ["SizeAll"] = "aero_move.cur", ["UpArrow"] = "aero_up.cur",
            ["Hand"] = "aero_link.cur", ["Pin"] = "aero_pin.cur", ["Person"] = "aero_person.cur",
        };

        /// <summary>
        /// Troca só os cursores que apontam para arquivos do Utilo: pelo da cópia, se o arquivo dele ainda existe, ou pelo
        /// padrão do Windows. O que a pessoa escolheu depois, por fora do Utilo, não é tocado. Devolve se mudou algo.
        /// </summary>
        public static bool Restaurar()
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key, true);
            if (k == null) return false;
            var nossos = Roles.All.Where(r => Nosso(k.GetValue(r) as string)).ToList();
            bool esquema = k.GetValue("") as string == SchemeName;
            if (nossos.Count == 0 && !esquema) return false;
            var b = Ler();
            foreach (var role in nossos)
                k.SetValue(role, b != null && b.Values.TryGetValue(role, out var v) && Serve(v) ? v : PadraoDe(role), RegistryValueKind.ExpandString);
            if (esquema)
            {
                k.SetValue("", b?.Scheme is { } nome && nome != SchemeName ? nome : "Windows Default", RegistryValueKind.String);
                k.SetValue("Scheme Source", b?.SchemeSource ?? 2, RegistryValueKind.DWord);
            }
            return true;
        }

        /// <summary>
        /// Pede ao Windows para ler os cursores do registro. "avisar" também manda o aviso a todas as janelas, que espera
        /// cada programa responder: nunca na linha da interface.
        /// </summary>
        public static bool Recarregar(bool avisar) => SystemParametersInfo(0x0057 /*SPI_SETCURSORS*/, 0, IntPtr.Zero, avisar ? 0x01u | 0x02u /*UPDATEINIFILE | SENDCHANGE*/ : 0);

        static Backup Ler()
        {
            Backup b = null;
            Disk.ReadWithBackup(BackupFile, t =>
            {
                try { b = JsonSerializer.Deserialize<Backup>(t); return b?.Values != null; }
                catch (JsonException ex) { Falha.Registrar(ex); return false; }
            });
            return b?.Values == null ? null : b;
        }

        static bool Nosso(string v) => !string.IsNullOrEmpty(v) && Environment.ExpandEnvironmentVariables(v).StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        /// <summary>Vazio é o desenho interno do Windows; um caminho só serve se o arquivo existe e não é do Utilo.</summary>
        static bool Serve(string v)
        {
            if (string.IsNullOrEmpty(v)) return v != null;
            var f = Environment.ExpandEnvironmentVariables(v);
            return !Nosso(v) && (!Path.IsPathFullyQualified(f) || File.Exists(f));
        }

        static string PadraoDe(string role)
        {
            if (!Padrao.TryGetValue(role, out var nome)) return "";
            var v = @"%SystemRoot%\cursors\" + nome;
            return File.Exists(Environment.ExpandEnvironmentVariables(v)) ? v : "";
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SystemParametersInfo(uint action, uint param, IntPtr pv, uint winIni);
    }
}
