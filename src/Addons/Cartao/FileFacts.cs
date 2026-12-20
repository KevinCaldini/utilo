using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Utilo.Addons.Cartao
{
    /// <summary>Tudo o que o cartão mostra sobre um arquivo ou pasta.</summary>
    public sealed class FileFacts
    {
        public static readonly CultureInfo PtBr = new("pt-BR");

        public string Path, Name, Where, TypeName, Size, Author, Modified, Created;
        public bool IsDir;
        public NoteData Note;
        public OriginInfo Origin;

        public static FileFacts Load(string path)
        {
            path = path.Length > 3 ? path.TrimEnd('\\') : path;
            bool dir = Directory.Exists(path);
            if (!dir && !File.Exists(path)) return null;
            var f = new FileFacts { Path = path, IsDir = dir };
            f.Name = System.IO.Path.GetFileName(path);
            if (string.IsNullOrEmpty(f.Name)) f.Name = path; // raiz de um disco
            var parent = System.IO.Path.GetDirectoryName(path);
            f.Where = parent == null ? "" : Utilo.Addons.Notas.Places.Short(parent);
            f.TypeName = TypeOf(path, dir);
            try
            {
                var t = dir ? Directory.GetLastWriteTime(path) : File.GetLastWriteTime(path);
                f.Modified = When(t);
                var c = dir ? Directory.GetCreationTime(path) : File.GetCreationTime(path);
                f.Created = c.ToString("d/M/yyyy");
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            if (!dir)
            {
                try { f.Size = FormatSize(new FileInfo(path).Length); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            f.Author = AuthorOf(path);
            if (NoteStream.Enabled) f.Note = NoteStream.Read(path);
            f.Origin = Cartao.Origin.Read(path, dir);
            return f;
        }

        // ---------------- textos ----------------

        public static string When(DateTime t)
        {
            var today = DateTime.Today;
            if (t.Date == today) return "Hoje, " + t.ToString("HH:mm");
            if (t.Date == today.AddDays(-1)) return "Ontem, " + t.ToString("HH:mm");
            if (t.Date > today.AddDays(-7) && t.Date < today) return Cap(t.ToString("dddd", PtBr).Replace("-feira", "")) + ", " + t.ToString("d 'de' MMM", PtBr).TrimEnd('.') + ".";
            return t.ToString(t.Year == today.Year ? "d 'de' MMM" : "d 'de' MMM 'de' yyyy", PtBr).Replace("..", ".");
        }

        public static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0], PtBr) + s.Substring(1);

        public static string FormatSize(long b)
        {
            if (b < 1024) return b == 1 ? "1 byte" : b.ToString("N0", PtBr) + " bytes";
            double kb = b / 1024.0;
            if (kb < 1024) return Math.Ceiling(kb).ToString("N0", PtBr) + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString(mb < 100 ? "0.#" : "0", PtBr) + " MB";
            double gb = mb / 1024.0;
            if (gb < 1024) return gb.ToString(gb < 100 ? "0.#" : "0", PtBr) + " GB";
            return (gb / 1024.0).ToString("0.#", PtBr) + " TB";
        }

        /// <summary>Pastas: quantos itens e quanto ocupam (para no meio se demorar demais).</summary>
        public static string FolderSize(string path, CancellationToken token)
        {
            long bytes = 0; int items = 0; bool cut = false;
            var until = DateTime.UtcNow.AddSeconds(3);
            try
            {
                var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };
                foreach (var fsi in new DirectoryInfo(path).EnumerateFileSystemInfos("*", opts))
                {
                    if (token.IsCancellationRequested) return null;
                    items++;
                    if (fsi is FileInfo fi) bytes += fi.Length;
                    if ((items & 255) == 0 && DateTime.UtcNow > until) { cut = true; break; }
                }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            if (items == 0) return "Pasta vazia";
            var count = items == 1 ? "1 item" : items.ToString("N0", PtBr) + (cut ? "+" : "") + " itens";
            return count + " · " + (cut ? "mais de " : "") + FormatSize(bytes);
        }

        // ---------------- Windows ----------------

        static string TypeOf(string path, bool dir)
        {
            var info = new SHFILEINFO();
            uint attr = dir ? 0x10u : 0x80u;
            // SHGFI_TYPENAME | SHGFI_USEFILEATTRIBUTES: rápido, não abre o arquivo
            if (SHGetFileInfo(path, attr, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x400 | 0x10) != IntPtr.Zero && !string.IsNullOrWhiteSpace(info.szTypeName))
                return info.szTypeName;
            if (dir) return "Pasta de arquivos";
            var ext = System.IO.Path.GetExtension(path);
            return string.IsNullOrEmpty(ext) ? "Arquivo" : "Arquivo " + ext.TrimStart('.').ToUpperInvariant();
        }

        static readonly Guid IID_IPropertyStore = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");

        /// <summary>System.Author (Word, Excel, PDF, fotos...). Vazio quando o arquivo não informa.</summary>
        static string AuthorOf(string path)
        {
            IPropertyStore store = null;
            try
            {
                var iid = IID_IPropertyStore;
                if (SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, 0x40 /*GPS_BESTEFFORT*/, ref iid, out store) != 0 || store == null) return null;
                var key = new PROPERTYKEY { fmtid = new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), pid = 4 };
                var pv = new PROPVARIANT();
                if (store.GetValue(ref key, ref pv) != 0) return null;
                try
                {
                    if (pv.vt == 0) return null;
                    if (PropVariantToStringAlloc(ref pv, out var s) != 0 || s == IntPtr.Zero) return null;
                    var text = Marshal.PtrToStringUni(s);
                    Marshal.FreeCoTaskMem(s);
                    text = text?.Trim().Trim(';').Trim();
                    return string.IsNullOrEmpty(text) ? null : text;
                }
                finally { PropVariantClear(ref pv); }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
            finally { if (store != null) Marshal.ReleaseComObject(store); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon; public int iIcon; public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt; public ushort r1, r2, r3; public IntPtr p1; public IntPtr p2; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint c);
            [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
            [PreserveSig] int GetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            [PreserveSig] int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            [PreserveSig] int Commit();
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint size, uint flags);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr bc, int flags, ref Guid iid, out IPropertyStore store);
        [DllImport("propsys.dll")] static extern int PropVariantToStringAlloc(ref PROPVARIANT pv, out IntPtr s);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT pv);
    }
}
