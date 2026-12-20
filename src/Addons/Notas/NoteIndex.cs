using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Utilo.Addons.Notas
{
    /// <summary>Uma nota da lista. A nota de verdade fica no próprio arquivo; aqui é só o índice para listar e pesquisar.</summary>
    public sealed class NoteEntry
    {
        public string Path { get; set; }
        public bool IsDir { get; set; }
        public string Text { get; set; }
        public string Color { get; set; }
        public DateTime Updated { get; set; }
        /// <summary>Prazo (hora local) ou null.</summary>
        public DateTime? Due { get; set; }
        /// <summary>Prazo que já foi avisado (para não avisar duas vezes).</summary>
        public DateTime? Warned { get; set; }
        /// <summary>Número de série do disco e número do arquivo no NTFS: acham o item de novo se ele for movido ou renomeado.</summary>
        public uint Volume { get; set; }
        public ulong FileId { get; set; }
        public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\')) is { Length: > 0 } n ? n : Path;
    }

    /// <summary>Lista das notas, em %LOCALAPPDATA%\Utilo\notas.json.</summary>
    public static class NoteIndex
    {
        static readonly object _lock = new();
        static List<NoteEntry> _items = new();
        public static event Action Changed;

        static string FilePath => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "notas.json");

        public static List<NoteEntry> Items { get { lock (_lock) return _items.ToList(); } }

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    lock (_lock) _items = JsonSerializer.Deserialize<List<NoteEntry>>(File.ReadAllText(FilePath)) ?? new();
            }
            catch (Exception ex) { Shell.Log("ler notas: " + ex.Message); }
        }

        static void Save()
        {
            try
            {
                List<NoteEntry> copy;
                lock (_lock) copy = _items.ToList();
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath));
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(copy, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(tmp, FilePath, true);
            }
            catch (Exception ex) { Shell.Log("salvar notas: " + ex.Message); }
        }

        /// <summary>Grava a nota no arquivo e atualiza a lista. Texto vazio apaga.</summary>
        public static string Set(string path, string text, string color, DateTime? due)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return Remove(path);
            var note = new NoteData { Text = text, Color = color, Updated = DateTime.UtcNow, Due = due };
            var err = NoteStream.Write(path, note);
            if (err != null) return err;
            Track(path, note);
            return null;
        }

        public static string Remove(string path)
        {
            var err = NoteStream.Delete(path);
            if (err != null) return err;
            lock (_lock) _items.RemoveAll(i => Same(i.Path, path));
            Save();
            Changed?.Invoke();
            return null;
        }

        static void Track(string path, NoteData note)
        {
            Identify(path, out uint vol, out ulong id);
            lock (_lock)
            {
                _items.RemoveAll(i => Same(i.Path, path) || (id != 0 && i.Volume == vol && i.FileId == id));
                _items.Add(new NoteEntry
                {
                    Path = path, IsDir = Directory.Exists(path), Text = note.Text, Color = note.Color, Updated = note.Updated,
                    Due = note.Due, Volume = vol, FileId = id
                });
            }
            Save();
            Changed?.Invoke();
        }

        /// <summary>
        /// Confere cada nota: lê o texto de novo do arquivo e, se o item mudou de nome ou de pasta, acha o lugar novo pelo número do arquivo.
        /// Notas de itens apagados saem da lista. Discos desconectados ficam como estão.
        /// </summary>
        public static void Refresh()
        {
            var list = Items;
            bool changed = false;
            var keep = new List<NoteEntry>();
            foreach (var e in list)
            {
                var path = e.Path;
                var n = NoteStream.Read(path);
                if (n != null && e.FileId != 0)
                {
                    // o mesmo nome pode ser outro arquivo agora (apagou e criou de novo): confere o número
                    Identify(path, out uint v, out ulong id);
                    if (id != 0 && (v != e.Volume || id != e.FileId)) n = null;
                }
                if (n == null)
                {
                    var moved = Resolve(e);
                    if (moved != null) { path = moved; n = NoteStream.Read(path); }
                }
                if (n == null)
                {
                    var root = System.IO.Path.GetPathRoot(e.Path);
                    if (!string.IsNullOrEmpty(root) && !Directory.Exists(root)) { keep.Add(e); continue; } // disco fora
                    changed = true; // apagado ou a nota foi tirada por fora
                    continue;
                }
                if (!Same(path, e.Path) || n.Text != e.Text || n.Color != e.Color || n.Due != e.Due)
                {
                    changed = true;
                    e.Path = path; e.Text = n.Text; e.Color = n.Color; e.Updated = n.Updated; e.Due = n.Due;
                    e.IsDir = Directory.Exists(path);
                }
                keep.Add(e);
            }
            if (!changed) return;
            lock (_lock) _items = keep;
            Save();
            Changed?.Invoke();
        }

        /// <summary>Nota aberta pelo botão direito: se veio de fora (cópia de outro PC), entra na lista também.</summary>
        public static void Notice(string path)
        {
            var n = NoteStream.Read(path);
            if (n == null) return;
            bool known;
            lock (_lock) known = _items.Any(i => Same(i.Path, path));
            if (!known) Track(path, n);
        }

        /// <summary>Prazos que chegaram e ainda não foram avisados (se o PC estava desligado, avisa ao ligar).</summary>
        public static List<NoteEntry> DueNow()
        {
            var now = DateTime.Now;
            lock (_lock) return _items.Where(i => i.Due is DateTime d && d <= now && i.Warned != d && !InRecycleBin(i.Path)).ToList();
        }

        public static void MarkWarned(NoteEntry e)
        {
            lock (_lock) foreach (var i in _items) if (Same(i.Path, e.Path)) i.Warned = i.Due;
            Save();
        }

        /// <summary>Troca só o prazo (aviso: "Amanhã" adia, "Concluído" tira), mantendo a nota.</summary>
        public static string SetDue(string path, DateTime? due)
        {
            var n = NoteStream.Read(path);
            if (n == null) return "A nota não existe mais.";
            n.Due = due;
            var err = NoteStream.Write(path, n);
            if (err != null) return err;
            lock (_lock) foreach (var i in _items) if (Same(i.Path, path)) { i.Due = due; i.Warned = null; }
            Save();
            Changed?.Invoke();
            return null;
        }

        public static bool Same(string a, string b) => string.Equals(a?.TrimEnd('\\'), b?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        public static bool InRecycleBin(string p) => p.IndexOf(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase) >= 0;

        // ---------------- número do arquivo no NTFS ----------------

        static void Identify(string path, out uint vol, out ulong id)
        {
            vol = 0; id = 0;
            try
            {
                using var h = CreateFileW(path, 0, 7, IntPtr.Zero, 3, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                if (h.IsInvalid) return;
                if (!GetFileInformationByHandle(h, out var info)) return;
                vol = info.VolumeSerialNumber;
                id = ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        static string Resolve(NoteEntry e)
        {
            if (e.FileId == 0) return null;
            try
            {
                var root = System.IO.Path.GetPathRoot(e.Path);
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return null;
                using var hint = CreateFileW(root, 0, 7, IntPtr.Zero, 3, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                if (hint.IsInvalid) return null;
                if (!GetFileInformationByHandle(hint, out var ri) || ri.VolumeSerialNumber != e.Volume) return null;
                var desc = new FILE_ID_DESCRIPTOR { dwSize = (uint)Marshal.SizeOf<FILE_ID_DESCRIPTOR>(), Type = 0, FileId = (long)e.FileId };
                using var h = OpenFileById(hint, ref desc, 0, 7, IntPtr.Zero, FILE_FLAG_BACKUP_SEMANTICS);
                if (h.IsInvalid) return null;
                var sb = new System.Text.StringBuilder(1024);
                uint n = GetFinalPathNameByHandleW(h, sb, (uint)sb.Capacity, 0);
                if (n == 0 || n >= sb.Capacity) return null;
                var p = sb.ToString();
                if (p.StartsWith(@"\\?\UNC\")) p = @"\\" + p.Substring(8);
                else if (p.StartsWith(@"\\?\")) p = p.Substring(4);
                if (InRecycleBin(p)) return null;
                return p;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
        [StructLayout(LayoutKind.Sequential)]
        struct BY_HANDLE_FILE_INFORMATION
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime, LastAccessTime, LastWriteTime;
            public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct FILE_ID_DESCRIPTOR { public uint dwSize; public int Type; public long FileId; public long Pad; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern SafeFileHandle OpenFileById(SafeFileHandle hint, ref FILE_ID_DESCRIPTOR id, uint access, uint share, IntPtr sa, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle h, System.Text.StringBuilder path, uint len, uint flags);
    }
}
