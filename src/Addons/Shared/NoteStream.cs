using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Utilo.Addons
{
    /// <summary>Uma nota grudada num arquivo ou pasta.</summary>
    public sealed class NoteData
    {
        public string Text = "";
        public string Color = "amarelo";
        public DateTime Updated = DateTime.UtcNow;
        /// <summary>Prazo (hora local): nesse dia e hora o Utilo avisa. Null = sem prazo.</summary>
        public DateTime? Due;
    }

    /// <summary>
    /// A nota fica guardada dentro do próprio arquivo ou pasta, num fluxo alternativo do NTFS (":Utilo.Nota").
    /// Assim ela vai junto quando o item é renomeado, movido ou copiado pelo Explorador, e o conteúdo do arquivo não é tocado.
    /// Formato (UTF-8): 1ª linha = cor, 2ª linha = data (UTC, ISO), 3ª linha opcional "@prazo 2026-12-11T09:00" (hora local), o resto = texto.
    /// </summary>
    public static class NoteStream
    {
        public const string StreamName = ":Utilo.Nota";
        const string FlagKey = @"Software\Utilo\Notas";

        public static readonly (string Id, uint Rgb, string Name)[] Colors =
        {
            ("amarelo", 0xFCD34D, "Amarelo"),
            ("azul", 0x4CC2FF, "Azul"),
            ("verde", 0x6CCB5F, "Verde"),
            ("vermelho", 0xFF7A7A, "Vermelho"),
            ("roxo", 0xC9A0FF, "Roxo"),
        };

        public static uint ColorRgb(string id)
        {
            foreach (var c in Colors) if (c.Id == id) return c.Rgb;
            return Colors[0].Rgb;
        }

        /// <summary>O complemento Notas está ligado (o Explorador e o Histórico do PC só mostram as notas assim).</summary>
        public static bool Enabled
        {
            get
            {
                try { using var k = Registry.CurrentUser.OpenSubKey(FlagKey); return k?.GetValue("Ativo") is int v && v == 1; }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
            }
            set
            {
                try { using var k = Registry.CurrentUser.CreateSubKey(FlagKey); k.SetValue("Ativo", value ? 1 : 0, RegistryValueKind.DWord); }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
        }

        public static NoteData Read(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length < 3) return null;
            try
            {
                using var h = CreateFileW(Long(path) + StreamName, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                    IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                if (h.IsInvalid) return null;
                using var fs = new FileStream(h, FileAccess.Read);
                if (fs.Length > 64 * 1024) return null;
                using var r = new StreamReader(fs, Encoding.UTF8);
                var all = r.ReadToEnd();
                return Parse(all);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        public const string DuePrefix = "@prazo ";

        public static NoteData Parse(string all)
        {
            if (string.IsNullOrEmpty(all)) return null;
            all = all.Replace("\r\n", "\n");
            var parts = all.Split('\n', 3);
            var n = new NoteData();
            if (parts.Length > 0) n.Color = Array.Exists(Colors, c => c.Id == parts[0].Trim()) ? parts[0].Trim() : "amarelo";
            if (parts.Length > 1 && DateTime.TryParse(parts[1].Trim(), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var d)) n.Updated = d;
            var rest = parts.Length > 2 ? parts[2] : "";
            if (rest.StartsWith(DuePrefix))
            {
                int nl = rest.IndexOf('\n');
                var line = (nl < 0 ? rest : rest.Substring(0, nl)).Substring(DuePrefix.Length).Trim();
                if (DateTime.TryParseExact(line, "yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var due))
                    n.Due = DateTime.SpecifyKind(due, DateTimeKind.Local);
                rest = nl < 0 ? "" : rest.Substring(nl + 1);
            }
            n.Text = rest.TrimEnd();
            return n.Text.Length == 0 ? null : n;
        }

        /// <summary>Grava a nota sem mudar a data de modificação do arquivo. Devolve null ou o motivo do erro.</summary>
        public static string Write(string path, NoteData note)
        {
            bool dir = Directory.Exists(path);
            if (!dir && !File.Exists(path)) return "O arquivo não existe mais.";
            var text = note.Color + "\n" + note.Updated.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ") + "\n"
                + (note.Due is DateTime due ? DuePrefix + due.ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture) + "\n" : "")
                + (note.Text ?? "").Replace("\r\n", "\n");
            var bytes = Encoding.UTF8.GetBytes(text);
            return Keep(path, dir, () =>
            {
                using var h = CreateFileW(Long(path) + StreamName, GENERIC_WRITE, FILE_SHARE_READ, IntPtr.Zero, CREATE_ALWAYS, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                if (h.IsInvalid) return Error(Marshal.GetLastWin32Error());
                using var fs = new FileStream(h, FileAccess.Write);
                fs.Write(bytes, 0, bytes.Length);
                return null;
            });
        }

        public static string Delete(string path)
        {
            bool dir = Directory.Exists(path);
            if (!dir && !File.Exists(path)) return null;
            return Keep(path, dir, () =>
            {
                if (DeleteFileW(Long(path) + StreamName)) return null;
                int e = Marshal.GetLastWin32Error();
                return e == 2 ? null : Error(e);
            });
        }

        public static bool Has(string path) => Read(path) != null;

        // mexer no fluxo muda a data de modificação do arquivo: guarda e põe de volta (e tira o "somente leitura" por um instante)
        static string Keep(string path, bool dir, Func<string> action)
        {
            DateTime? write = null, access = null;
            FileAttributes attr = 0;
            bool ro = false;
            try
            {
                write = dir ? Directory.GetLastWriteTimeUtc(path) : File.GetLastWriteTimeUtc(path);
                access = dir ? Directory.GetLastAccessTimeUtc(path) : File.GetLastAccessTimeUtc(path);
                attr = File.GetAttributes(path);
                ro = !dir && attr.HasFlag(FileAttributes.ReadOnly);
                if (ro) File.SetAttributes(path, attr & ~FileAttributes.ReadOnly);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            string err;
            try { err = action(); }
            catch (Exception ex) { err = ex.Message; }
            try
            {
                if (write != null) { if (dir) Directory.SetLastWriteTimeUtc(path, write.Value); else File.SetLastWriteTimeUtc(path, write.Value); }
                if (access != null) { if (dir) Directory.SetLastAccessTimeUtc(path, access.Value); else File.SetLastAccessTimeUtc(path, access.Value); }
                if (ro) File.SetAttributes(path, attr);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            // avisa o Explorador para redesenhar o ícone (quadradinho da nota) na hora
            if (err == null) try { SHChangeNotify(dir ? 0x00001000 : 0x00002000, 0x0005 | 0x3000, path, IntPtr.Zero); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return err;
        }

        static string Error(int code) => code switch
        {
            5 => "Sem permissão para guardar a nota aqui.",
            32 or 33 => "O arquivo está aberto em outro programa. Feche e tente de novo.",
            2 or 3 => "O arquivo não existe mais.",
            87 or 123 or 1 => "Esse disco não aceita notas (só discos NTFS).",
            _ => "Não consegui guardar a nota (erro " + code + ")."
        };

        static string Long(string p) => p.StartsWith(@"\\") ? p : (p.Length >= 248 ? @"\\?\" + p : p);

        const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
        const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, FILE_SHARE_DELETE = 4;
        const uint OPEN_EXISTING = 3, CREATE_ALWAYS = 2, FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool DeleteFileW(string name);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern void SHChangeNotify(int eventId, uint flags, string item1, IntPtr item2);
    }
}
