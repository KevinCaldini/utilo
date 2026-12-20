using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Utilo.Addons.Cartao
{
    public enum OriginKind { Site, Mail, WhatsApp, Usb, Internet }

    /// <summary>De onde o arquivo veio, já no jeito de mostrar no cartão.</summary>
    public sealed class OriginInfo
    {
        public OriginKind Kind;
        public string Title;      // "Baixado de um site"
        public string Host;       // "nfe.prefeitura.sp.gov.br"
        public string Detail;     // linha de baixo (página, caminho no pendrive...)
        public string OpenUrl;    // botão "Abrir o site / e-mail / WhatsApp"
        public string CopyUrl;    // botão "Copiar link"
        public string SourcePath; // pendrive: onde estava
    }

    /// <summary>
    /// Lê a origem:
    ///  - downloads: o fluxo ":Zone.Identifier" que o navegador grava (HostUrl = o arquivo, ReferrerUrl = a página);
    ///  - pendrive/HD externo: o fluxo ":Utilo.Origem" que o próprio cartão grava na hora da cópia (veja UsbTracker).
    /// </summary>
    public static class Origin
    {
        public const string UsbStream = ":Utilo.Origem";

        public static OriginInfo Read(string path, bool isDir)
        {
            var usb = ReadUsb(path);
            if (usb != null) return usb;
            if (isDir) return null;
            var zone = ReadText(path + ":Zone.Identifier");
            if (zone == null) return null;
            int zoneId = -1; string host = null, referrer = null;
            foreach (var raw in zone.Split('\n'))
            {
                var l = raw.Trim();
                int eq = l.IndexOf('=');
                if (eq <= 0) continue;
                var k = l.Substring(0, eq).Trim(); var v = l.Substring(eq + 1).Trim();
                if (k.Equals("ZoneId", StringComparison.OrdinalIgnoreCase)) int.TryParse(v, out zoneId);
                else if (k.Equals("HostUrl", StringComparison.OrdinalIgnoreCase)) host = v;
                else if (k.Equals("ReferrerUrl", StringComparison.OrdinalIgnoreCase)) referrer = v;
            }
            if (IsJunk(host)) host = null;
            if (IsJunk(referrer)) referrer = null;
            if (host == null && referrer == null)
            {
                if (zoneId < 3) return null;
                var name = Path.GetFileName(path);
                if (name.StartsWith("WhatsApp ", StringComparison.OrdinalIgnoreCase)) return WhatsApp();
                return new OriginInfo { Kind = OriginKind.Internet, Title = "Baixado da internet", Host = "Endereço não informado" };
            }
            return Classify(host, referrer);
        }

        static bool IsJunk(string u) => string.IsNullOrWhiteSpace(u) || u.StartsWith("about:", StringComparison.OrdinalIgnoreCase);

        static OriginInfo WhatsApp() => new OriginInfo
        {
            Kind = OriginKind.WhatsApp, Title = "Recebido no WhatsApp", Host = "WhatsApp Web", Detail = "web.whatsapp.com", OpenUrl = "https://web.whatsapp.com/"
        };

        static OriginInfo Classify(string host, string referrer)
        {
            string hHost = HostOf(host), rHost = HostOf(referrer);
            bool Any(params string[] parts)
            {
                foreach (var p in parts)
                    if ((hHost != null && hHost.Contains(p)) || (rHost != null && rHost.Contains(p))) return true;
                return false;
            }
            string copy = host != null && !host.StartsWith("blob:", StringComparison.OrdinalIgnoreCase) && !host.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? host : null;

            if (Any("whatsapp.com", "whatsapp.net")) return WhatsApp();
            if (Any("mail.google.com", "mail-attachment.googleusercontent.com"))
                return new OriginInfo
                {
                    Kind = OriginKind.Mail, Title = "Anexo de e-mail", Host = "mail.google.com", Detail = "Gmail",
                    OpenUrl = rHost == "mail.google.com" ? referrer : "https://mail.google.com/", CopyUrl = rHost == "mail.google.com" ? referrer : null
                };
            if (Any("outlook.live.com", "outlook.office.com", "outlook.office365.com", "attachments.office.net", "outlook.cloud.microsoft"))
            {
                var h = rHost != null && rHost.StartsWith("outlook") ? rHost : "outlook.live.com";
                return new OriginInfo
                {
                    Kind = OriginKind.Mail, Title = "Anexo de e-mail", Host = h, Detail = "Outlook",
                    OpenUrl = rHost != null && rHost.StartsWith("outlook") ? referrer : "https://" + h + "/", CopyUrl = rHost != null && rHost.StartsWith("outlook") ? referrer : null
                };
            }
            if (Any("mail.yahoo.com"))
                return new OriginInfo { Kind = OriginKind.Mail, Title = "Anexo de e-mail", Host = "mail.yahoo.com", Detail = "Yahoo Mail", OpenUrl = "https://mail.yahoo.com/" };

            // site comum: o nome grande é a página onde a pessoa clicou (ou o próprio arquivo, se não tiver a página)
            var big = Strip(rHost ?? hHost) ?? "Site";
            var detail = referrer != null ? Short(referrer) : Short(host);
            return new OriginInfo
            {
                Kind = OriginKind.Site, Title = "Baixado de um site", Host = big, Detail = detail,
                OpenUrl = referrer ?? (hHost != null ? "https://" + hHost + "/" : null), CopyUrl = copy
            };
        }

        static string HostOf(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            var u = url.StartsWith("blob:", StringComparison.OrdinalIgnoreCase) ? url.Substring(5) : url;
            return Uri.TryCreate(u, UriKind.Absolute, out var x) && !string.IsNullOrEmpty(x.Host) ? x.Host.ToLowerInvariant() : null;
        }

        static string Strip(string h) => h != null && h.StartsWith("www.") ? h.Substring(4) : h;

        static string Short(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            var u = url.StartsWith("blob:", StringComparison.OrdinalIgnoreCase) ? url.Substring(5) : url;
            int s = u.IndexOf("://", StringComparison.Ordinal);
            if (s >= 0) u = u.Substring(s + 3);
            if (u.StartsWith("www.")) u = u.Substring(4);
            u = u.TrimEnd('/');
            return u.Length > 70 ? u.Substring(0, 69) + "…" : u;
        }

        // ---------------- pendrive ----------------

        static OriginInfo ReadUsb(string path)
        {
            var t = ReadText(path.TrimEnd('\\') + UsbStream);
            if (t == null) return null;
            var p = t.Replace("\r\n", "\n").Split('\n');
            if (p.Length < 3 || p[0].Trim() != "usb") return null;
            return new OriginInfo { Kind = OriginKind.Usb, Title = "Copiado de um pendrive", Host = p[1].Trim(), Detail = p[2].Trim(), SourcePath = p[2].Trim() };
        }

        public static void WriteUsb(string path, string label, string source)
        {
            var text = "usb\n" + label + "\n" + source + "\n" + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            var bytes = Encoding.UTF8.GetBytes(text);
            bool dir = Directory.Exists(path);
            DateTime? write = null, access = null;
            try { write = dir ? Directory.GetLastWriteTimeUtc(path) : File.GetLastWriteTimeUtc(path); access = dir ? Directory.GetLastAccessTimeUtc(path) : File.GetLastAccessTimeUtc(path); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try
            {
                using var h = CreateFileW(path.TrimEnd('\\') + UsbStream, 0x40000000, 1, IntPtr.Zero, 2, 0x02000000, IntPtr.Zero);
                if (h.IsInvalid) return;
                using var fs = new FileStream(h, FileAccess.Write);
                fs.Write(bytes, 0, bytes.Length);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try
            {
                if (write != null) { if (dir) Directory.SetLastWriteTimeUtc(path, write.Value); else File.SetLastWriteTimeUtc(path, write.Value); }
                if (access != null) { if (dir) Directory.SetLastAccessTimeUtc(path, access.Value); else File.SetLastAccessTimeUtc(path, access.Value); }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        static string ReadText(string stream)
        {
            try
            {
                using var h = CreateFileW(stream, 0x80000000, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                using var fs = new FileStream(h, FileAccess.Read);
                if (fs.Length > 32 * 1024) return null;
                using var r = new StreamReader(fs, Encoding.UTF8, true);
                return r.ReadToEnd();
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
    }
}
