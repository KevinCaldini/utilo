using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>
    /// Um só ambiente do WebView2 para todos os aparelhos (um perfil, menos memória, logins e cookies valem em todos).
    /// Só é criado quando o primeiro aparelho abre; o painel e os cartões nunca abrem WebView2.
    /// </summary>
    static class Web
    {
        static Task<CoreWebView2Environment> _env;
        static bool _limpar;

        public static string Pasta => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Dispositivos", "WebView2");

        /// <summary>Versão do WebView2 Runtime instalado, ou null se não houver.</summary>
        public static string Versao()
        {
            try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        public static async Task<CoreWebView2Environment> Env()
        {
            _env ??= CoreWebView2Environment.CreateAsync(null, Pasta, new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled = false });
            try { return await _env; }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); _env = null; throw; }
        }

        /// <summary>Aparelho novo pronto: se o usuário pediu para limpar os dados sem nenhum aberto, limpa agora.</summary>
        public static async Task AoCriar(CoreWebView2 core)
        {
            if (!_limpar) return;
            _limpar = false;
            try { await core.Profile.ClearBrowsingDataAsync(); } catch (Exception ex) { Shell.Log("limpar dados: " + ex.Message); }
        }

        /// <summary>Apaga cookies, logins, cache e dados dos sites de todos os aparelhos.</summary>
        public static async Task Limpar(CoreWebView2 aberto)
        {
            if (aberto != null)
            {
                try { await aberto.Profile.ClearBrowsingDataAsync(); return; } catch (Exception ex) { Shell.Log("limpar dados: " + ex.Message); }
            }
            if (_env == null)
            {
                try { if (Directory.Exists(Pasta)) Directory.Delete(Pasta, true); return; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            _limpar = true;
        }
    }
}
