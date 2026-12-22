using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// Desfaz a integração antiga pelo protetor de tela do Windows (versão 1.1.0: TelaDeDescanso.scr como protetor).
    ///
    /// Por que saiu: o Windows abre o protetor de tela numa área de trabalho separada ("Screen-saver"), não na área de
    /// trabalho normal onde ficam as janelas do Utilo; e a tela de bloqueio/senha (LogonUI) roda na área de trabalho
    /// segura do Winlogon, que nenhum programa comum pode substituir (só um Credential Provider, que é a tela de senha
    /// em si, ou mexer em arquivos do sistema — nada disso é seguro). Na prática o Windows bloqueava com a própria tela.
    ///
    /// Agora: a Tela de Descanso aparece enquanto o PC está parado e, no tempo de bloquear, o Utilo chama o bloqueio de
    /// verdade do Windows (LockWorkStation). Aqui só devolvemos o protetor de tela de antes e apagamos o .scr.
    /// </summary>
    static class Protetor
    {
        const string Arquivo = "TelaDeDescanso.scr";
        const string Desktop = @"Control Panel\Desktop";
        const uint SPI_SETSCREENSAVETIMEOUT = 0x0F, SPI_SETSCREENSAVEACTIVE = 0x11, SPI_SETSCREENSAVESECURE = 0x77, SPIF = 0x3;

        static string Caminho => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", Arquivo);

        /// <summary>Se o protetor de tela do Windows ainda é o nosso, volta ao de antes (fora da linha da interface).</summary>
        public static void Desfazer(Config c)
        {
            var anterior = c.Anterior;
            bool nosso;
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(Desktop, true);
                string atual = k?.GetValue("SCRNSAVE.EXE") as string;
                nosso = Nosso(atual);
                if (nosso)
                {
                    if (anterior == null || string.IsNullOrEmpty(anterior.Arquivo)) k.DeleteValue("SCRNSAVE.EXE", false);
                    else k.SetValue("SCRNSAVE.EXE", anterior.Arquivo);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                global::Utilo.Addons.Falha.Registrar(ex);
                return;
            }
            if (anterior != null) { c.Anterior = null; Settings.Touch(); }
            if (!nosso && !File.Exists(Caminho)) return;
            // o aviso ao sistema (SENDCHANGE) espera todas as janelas responderem: numa linha própria
            System.Threading.Tasks.Task.Run(() =>
            {
                if (nosso)
                {
                    if (anterior != null && anterior.Segundos > 0) SystemParametersInfo(SPI_SETSCREENSAVETIMEOUT, (uint)anterior.Segundos, IntPtr.Zero, SPIF);
                    SystemParametersInfo(SPI_SETSCREENSAVESECURE, anterior?.Seguro == true ? 1u : 0u, IntPtr.Zero, SPIF);
                    SystemParametersInfo(SPI_SETSCREENSAVEACTIVE, anterior is { Ativo: true } && !string.IsNullOrEmpty(anterior.Arquivo) ? 1u : 0u, IntPtr.Zero, SPIF);
                }
                try { if (File.Exists(Caminho)) File.Delete(Caminho); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { global::Utilo.Addons.Falha.Registrar(ex); }
            });
            Shell.Log("protetor de tela do Windows: devolvido ao de antes (a integração agora bloqueia direto)");
        }

        static bool Nosso(string valor) => !string.IsNullOrEmpty(valor) && valor.Trim('"').EndsWith(Arquivo, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(valor) && valor.Trim('"').IndexOf("TELADE~", StringComparison.OrdinalIgnoreCase) >= 0
            || !string.IsNullOrEmpty(valor) && string.Equals(Longo(valor.Trim('"')), Caminho, StringComparison.OrdinalIgnoreCase);

        static string Longo(string curto)
        {
            var sb = new System.Text.StringBuilder(1024);
            uint n = GetLongPathName(curto, sb, (uint)sb.Capacity);
            return n > 0 && n < sb.Capacity ? sb.ToString() : curto;
        }

        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, IntPtr pv, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetLongPathName(string curto, System.Text.StringBuilder longo, uint n);
    }
}
