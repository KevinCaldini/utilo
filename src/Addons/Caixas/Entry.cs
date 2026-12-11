using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Threading;

namespace Utilo.Addons.Caixas
{
    /// <summary>
    /// Extensão "Caixas na área de trabalho": caixas presas à área de trabalho, com uma grade de L×A espaços para arquivos.
    /// Cada caixa guarda os arquivos numa pasta oculta dentro da própria Área de Trabalho, então cada camada
    /// (extensão Camadas) tem as suas caixas. Caixas viram gavetas (recolhem até o título), rolam ou passam páginas.
    /// </summary>
    public static class Entry
    {
        static readonly List<BoxWindow> _open = new();
        static DispatcherTimer _watch;
        static string _desk;
        static CaixasWindow _win;

        public static void Start(string dir)
        {
            Shell.LogName = "caixas";
            Store.Load();
            _watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _watch.Tick += (_, __) => Check();
            _watch.Start();
            Check();
        }

        public static void Stop()
        {
            _watch?.Stop();
            CloseAll();
            try { _win?.Close(); } catch { }
            _win = null;
            Store.Save();
        }

        public static void Launch() => Window().BringUp();
        public static void Options() => Window().BringUp();

        internal static CaixasWindow Window()
        {
            if (_win == null) { _win = new CaixasWindow(); _win.Closed += (_, __) => _win = null; }
            return _win;
        }

        public static string DesktopPath => _desk;

        /// <summary>A Área de Trabalho mudou (troca de camada)? Mostra as caixas dela.</summary>
        static void Check()
        {
            var d = DesktopFolder.Current();
            if (d == null || string.Equals(d, _desk, StringComparison.OrdinalIgnoreCase)) return;
            _desk = d;
            CloseAll();
            foreach (var b in Store.For(d)) OpenBox(b, animate: true);
            _win?.Rebuild();
        }

        static void CloseAll()
        {
            foreach (var w in _open.ToList()) { try { w.Close(); } catch { } }
            _open.Clear();
        }

        static void OpenBox(Box b, bool animate)
        {
            try
            {
                Directory.CreateDirectory(Store.FolderOf(b, _desk));
                var w = new BoxWindow(b, Store.FolderOf(b, _desk));
                w.Closed += (_, __) => _open.Remove(w);
                _open.Add(w);
                w.Appear(animate);
            }
            catch (Exception ex) { Shell.Log("abrir caixa: " + ex.Message); }
        }

        public static Box Create(string name)
        {
            if (_desk == null) return null;
            int n = Store.For(_desk).Count();
            var b = new Box { Id = Guid.NewGuid().ToString("N").Substring(0, 8), Desktop = _desk, Name = name, Left = 60 + 28 * n, Top = 80 + 28 * n };
            Store.D.Boxes.Add(b);
            Store.Save();
            OpenBox(b, true);
            return b;
        }

        /// <summary>Exclui a caixa; os arquivos dela voltam soltos para a Área de Trabalho.</summary>
        public static void Delete(Box b)
        {
            var w = _open.FirstOrDefault(x => x.Box == b);
            try { w?.Close(); } catch { }
            var folder = Store.FolderOf(b, b.Desktop);
            try
            {
                if (Directory.Exists(folder))
                {
                    foreach (var p in Directory.EnumerateFileSystemEntries(folder)) Files.MoveInto(p, b.Desktop);
                    Directory.Delete(folder, true);
                }
            }
            catch (Exception ex) { Shell.Log("excluir caixa: " + ex.Message); }
            Store.D.Boxes.Remove(b);
            Store.Save();
            _win?.Rebuild();
        }

        public static void Changed(Box b) { Store.Save(); _win?.Rebuild(); }
        /// <summary>As opções da caixa mudaram: redesenha a caixa aberta.</summary>
        public static void Apply(Box b) { Store.Save(); _open.FirstOrDefault(x => x.Box == b)?.Rebuild(); _win?.Rebuild(); }
        public static IEnumerable<Box> Current => _desk == null ? Enumerable.Empty<Box>() : Store.For(_desk);
        public static void Focus(Box b) => _open.FirstOrDefault(x => x.Box == b)?.Flash();
    }

    public sealed class Box
    {
        public string Id { get; set; }
        public string Desktop { get; set; }
        public string Name { get; set; } = "Caixa";
        public double Left { get; set; }
        public double Top { get; set; }
        public int Cols { get; set; } = 4;
        public int Rows { get; set; } = 2;
        public bool Collapsed { get; set; }
        /// <summary>"rolar" ou "paginas".</summary>
        public string Scroll { get; set; } = "rolar";
        /// <summary>"deslizar", "desdobrar" ou "aparecer".</summary>
        public string Opening { get; set; } = "deslizar";
        public string Color { get; set; } = "#4CC2FF";
    }

    public sealed class Store
    {
        public List<Box> Boxes { get; set; } = new();
        public static Store D { get; private set; } = new();
        static string File_ => Path.Combine(Disk.AppData("Caixas"), "caixas.json");

        public static void Load()
        {
            try { if (File.Exists(File_)) D = JsonSerializer.Deserialize<Store>(File.ReadAllText(File_)) ?? new(); }
            catch (Exception ex) { Shell.Log("ler: " + ex.Message); D = new(); }
        }

        public static void Save()
        {
            try { Disk.WriteAtomic(File_, JsonSerializer.Serialize(D, new JsonSerializerOptions { WriteIndented = true })); }
            catch (Exception ex) { Shell.Log("gravar: " + ex.Message); }
        }

        public static IEnumerable<Box> For(string desk) => D.Boxes.Where(b => string.Equals(b.Desktop, desk, StringComparison.OrdinalIgnoreCase));

        /// <summary>Pasta oculta da caixa, dentro da Área de Trabalho onde ela mora.</summary>
        public static string FolderOf(Box b, string desk)
        {
            var root = Path.Combine(desk, ".caixas");
            if (!Directory.Exists(root))
            {
                var di = Directory.CreateDirectory(root);
                di.Attributes |= FileAttributes.Hidden;
            }
            return Path.Combine(root, b.Id);
        }
    }

    public static class Files
    {
        /// <summary>Move arquivo ou pasta para dentro de uma pasta, sem sobrescrever (ganha " (2)").</summary>
        public static string MoveInto(string src, string folder)
        {
            var name = Path.GetFileName(src.TrimEnd('\\'));
            var dest = Unique(Path.Combine(folder, name));
            if (Directory.Exists(src)) Directory.Move(src, dest); else File.Move(src, dest);
            return dest;
        }

        public static string CopyInto(string src, string folder)
        {
            var dest = Unique(Path.Combine(folder, Path.GetFileName(src.TrimEnd('\\'))));
            if (Directory.Exists(src)) CopyDir(src, dest); else File.Copy(src, dest);
            return dest;
        }

        static void CopyDir(string a, string b)
        {
            Directory.CreateDirectory(b);
            foreach (var f in Directory.GetFiles(a)) File.Copy(f, Path.Combine(b, Path.GetFileName(f)));
            foreach (var d in Directory.GetDirectories(a)) CopyDir(d, Path.Combine(b, Path.GetFileName(d)));
        }

        static string Unique(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), stem = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            if (Directory.Exists(path)) { stem = Path.GetFileName(path); ext = ""; }
            for (int i = 2; ; i++)
            {
                var p = Path.Combine(dir, $"{stem} ({i}){ext}");
                if (!File.Exists(p) && !Directory.Exists(p)) return p;
            }
        }

        /// <summary>Manda para a Lixeira (dá para recuperar).</summary>
        public static void Recycle(string path)
        {
            var op = new SHFILEOPSTRUCT { wFunc = 3, pFrom = path + "\0\0", fFlags = 0x40 | 0x10 | 0x0400 };
            SHFileOperation(ref op);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd; public uint wFunc; public string pFrom; public string pTo; public ushort fFlags;
            public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);
    }

    public static class DesktopFolder
    {
        static readonly Guid FolderId = new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");

        public static string Current()
        {
            try
            {
                if (SHGetKnownFolderPath(FolderId, 0x00008000, IntPtr.Zero, out var p) == 0)
                {
                    var s = Marshal.PtrToStringUni(p);
                    Marshal.FreeCoTaskMem(p);
                    return s;
                }
            }
            catch { }
            return null;
        }

        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
    }
}
