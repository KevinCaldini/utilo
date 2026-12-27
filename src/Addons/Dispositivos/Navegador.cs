using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>Endereços: completa o que falta e lê a aba aberta no navegador (só lê; não mexe na janela dele).</summary>
    static class Navegador
    {
        static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
        { "chrome", "msedge", "brave", "opera", "opera_gx", "vivaldi", "firefox", "arc", "chromium", "thorium", "librewolf", "waterfox", "zen" };

        static readonly Regex Scheme = new(@"^(https?|file|about|data|blob|view-source|edge|chrome|ftp):", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Completa o endereço: http:// para localhost e IPs da rede, https:// para o resto.</summary>
        public static string Normalizar(string text)
        {
            var t = (text ?? "").Trim();
            if (t.Length == 0) return "about:blank";
            if (Scheme.IsMatch(t)) return t;
            if (Regex.IsMatch(t, @"^[a-zA-Z]:[\\/]") || t.StartsWith(@"\\"))
            {
                try { return new Uri(t).AbsoluteUri; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return t; }
            }
            if (t.StartsWith("//")) t = t[2..];
            var host = t;
            int cut = host.IndexOfAny(new[] { '/', '?', '#' });
            if (cut >= 0) host = host[..cut];
            if (host.StartsWith("["))
            {
                int end = host.IndexOf(']');
                host = end > 0 ? host[1..end] : host;
            }
            else
            {
                int colon = host.LastIndexOf(':');
                if (colon > 0) host = host[..colon];
            }
            return (Local(host) ? "http://" : "https://") + t;
        }

        /// <summary>localhost, 127.x, ::1, IPs de rede local (10.x, 172.16-31.x, 192.168.x, 169.254.x) e nomes .local.</summary>
        public static bool Local(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            host = host.ToLowerInvariant();
            if (host == "localhost" || host.EndsWith(".localhost") || host.EndsWith(".local") || host.EndsWith(".test") || host == "0.0.0.0") return true;
            if (!IPAddress.TryParse(host, out var ip)) return !host.Contains('.'); // nome da máquina na rede (ex.: "servidor:8080")
            if (IPAddress.IsLoopback(ip)) return true;
            if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6) return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || host.StartsWith("fd") || host.StartsWith("fc");
            var b = ip.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
        }

        public static bool LocalUrl(string url)
        {
            try { return Local(new Uri(url).Host); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }

        /// <summary>Endereço da aba aberta no navegador que está mais na frente (Chrome, Edge, Brave, Opera, Vivaldi, Firefox...).
        /// Nulo se não achar em 2,5 s: um navegador travado não responde, e a tela não pode esperar por ele.</summary>
        public static async Task<string> UrlDaAba()
        {
            try
            {
                var url = await Task.Run(Ler).WaitAsync(TimeSpan.FromSeconds(2.5));
                return string.IsNullOrEmpty(url) ? null : url;
            }
            catch (Exception ex) { Shell.Log("aba do navegador: " + ex.Message); return null; }
        }

        static string Ler()
        {
            var own = (uint)Environment.ProcessId;
            var wins = new List<IntPtr>();
            // EnumWindows segue a ordem da frente para trás: a primeira janela de navegador é a que o usuário viu por último
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h)) return true;
                Native.GetWindowThreadProcessId(h, out uint pid);
                if (pid == own) return true;
                string name;
                try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return true; }
                if (Browsers.Contains(name)) wins.Add(h);
                return wins.Count < 6;
            }, IntPtr.Zero);
            foreach (var h in wins)
            {
                try
                {
                    var root = AutomationElement.FromHandle(h);
                    if (root == null) continue;
                    // a barra de endereço vem antes do conteúdo da página na árvore, então a busca para cedo
                    var edit = root.FindFirst(TreeScope.Descendants, new AndCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                        new PropertyCondition(AutomationElement.IsValuePatternAvailableProperty, true)));
                    if (edit == null) continue;
                    if (edit.GetCurrentPattern(ValuePattern.Pattern) is not ValuePattern vp) continue;
                    var v = (vp.Current.Value ?? "").Trim();
                    if (v.Length == 0 || v.Contains(' ')) continue;
                    if (!v.Contains('.') && !v.Contains(':') && !v.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)) continue;
                    return Normalizar(v);
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            return null;
        }
    }
}
