using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Utilo.Addons.Synth
{
    /// <summary>O que abre fora do Utilo. Só endereços oficiais escritos aqui: nada é baixado nem instalado por conta própria.</summary>
    static class Externo
    {
        public const string Splice = "https://splice.com/instrument";
        public const string Yamaha = "https://usa.yamaha.com/support/updates/usb-midi-driver-win.html";
        public const string Casio = "https://support.casio.com/en/support/information.php?cid=008&pid=998";
        public const string Roland = "https://www.roland.com/us/support/updates_drivers/";
        public const string Korg = "https://www.korg.com/us/support/download/driver/1/285/3541/";

        /// <summary>Fora da linha da interface: o navegador fechado leva até alguns segundos para responder.</summary>
        public static void Abrir(string alvo, string args = "") => Task.Run(() =>
        {
            try { using var p = Process.Start(new ProcessStartInfo(alvo, args) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { Falha.Registrar(ex); }
        });

        public static void Mostrar(string arquivo) => Abrir("explorer.exe", $"/select,\"{arquivo}\"");
    }
}
