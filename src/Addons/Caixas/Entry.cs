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
    /// Extensão "Pastas": pastas no visual do Windows 11 presas à área de trabalho, com a grade dos arquivos à mostra.
    /// Cria-se pelo botão direito da área de trabalho, em Novo > Pasta do Utilo (o Windows cria um arquivo .pastautilo vazio
    /// e a extensão troca esse arquivo por uma pasta no mesmo lugar). Os arquivos ficam numa pasta oculta dentro da própria
    /// Área de Trabalho, então cada camada (extensão Camadas) tem as suas pastas.
    /// </summary>
    public static class Entry
    {
        static readonly List<FolderWindow> _open = new();
        public const string Ext = ".pastautilo";
        static DispatcherTimer _watch;
        static string _desk;
        static CaixasWindow _win;

        public static void Start(string dir)
        {
            Shell.LogName = "caixas";
            Store.Load();
            NewMenu.Register();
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
            if (d != null && string.Equals(d, _desk, StringComparison.OrdinalIgnoreCase)) { FromNewMenu(); return; }
            if (d == null) return;
            _desk = d;
            DesktopIcons.NotifyDeleted(Path.Combine(d, "~"), d);
            CloseAll();
            foreach (var b in Store.For(d)) OpenBox(b, animate: true);
            _win?.Rebuild();
        }

        static void CloseAll()
        {
            foreach (var w in _open.ToList()) { try { w.Close(); } catch { } }
            _open.Clear();
        }

        /// <summary>Novo > Pasta do Utilo criou um arquivo .pastautilo: vira uma pasta onde o arquivo apareceu.
        /// O arquivo é apagado na hora (cancelando a renomeação que o Windows abre), e o Explorador é avisado para o ícone não ficar para trás.</summary>
        static void FromNewMenu()
        {
            if (_desk == null) return;
            string[] made;
            try { made = Directory.GetFiles(_desk, "*" + Ext).Concat(Directory.GetFiles(_desk, "*.gaveteiro")).ToArray(); } catch { return; }
            foreach (var f in made)
            {
                if (_handled.Contains(f)) { TryDelete(f); continue; }
                _handled.Add(f);
                System.Drawing.Rectangle? at = null;
                try { at = DesktopIcons.Find(Path.GetFileNameWithoutExtension(f), Path.GetFileName(f)); } catch { }
                try { DesktopIcons.CancelRename(); } catch { }
                TryDelete(f);
                double k = Dpi();
                double left, top;
                if (at is System.Drawing.Rectangle r) { left = r.Left / k; top = r.Top / k; }
                else { var p = System.Windows.Forms.Cursor.Position; left = p.X / k - 40; top = p.Y / k - 20; }
                var wa = System.Windows.SystemParameters.WorkArea;
                left = Math.Max(wa.Left + 8, Math.Min(left, wa.Right - 220)); top = Math.Max(wa.Top + 8, Math.Min(top, wa.Bottom - 300));
                int n = Store.For(_desk).Count() + 1;
                Create("Pasta" + (n > 1 ? " " + n : ""), left, top);
                Shell.Log("pasta criada pelo menu Novo");
            }
            _handled.RemoveWhere(x => !File.Exists(x));
        }

        static readonly HashSet<string> _handled = new(StringComparer.OrdinalIgnoreCase);

        static void TryDelete(string f)
        {
            try
            {
                if (File.Exists(f))
                {
                    File.SetAttributes(f, FileAttributes.Normal);
                    File.Delete(f);
                }
            }
            catch (Exception ex) { Shell.Log("apagar " + f + ": " + ex.Message); }
            DesktopIcons.NotifyDeleted(f, Path.GetDirectoryName(f));
        }

        static double Dpi()
        {
            try { using var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero); return g.DpiX / 96.0; } catch { return 1; }
        }

        static void OpenBox(Box b, bool animate)
        {
            try
            {
                Directory.CreateDirectory(Store.FolderOf(b, _desk));
                Store.Migrate(b, _desk);
                var w = new FolderWindow(b, _desk);
                w.Closed += (_, __) => _open.Remove(w);
                _open.Add(w);
                w.Appear(animate);
            }
            catch (Exception ex) { Shell.Log("abrir caixa: " + ex.Message); }
        }

        public static Box Create(string name, double? left = null, double? top = null)
        {
            if (_desk == null) return null;
            int n = Store.For(_desk).Count();
            var b = new Box { Id = Guid.NewGuid().ToString("N").Substring(0, 8), Desktop = _desk, Name = name, Left = left ?? 60 + 28 * n, Top = top ?? 80 + 28 * n };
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
                    Store.Migrate(b, b.Desktop);
                    foreach (var p in Store.Items(b, b.Desktop)) Files.MoveInto(p, b.Desktop);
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
        public string Name { get; set; } = "Pasta";
        public double Left { get; set; }
        public double Top { get; set; }
        /// <summary>Máximo de colunas e de linhas visíveis; passando das linhas, a pasta rola.</summary>
        public int Cols { get; set; } = 4;
        public int Rows { get; set; } = 3;
        public bool Collapsed { get; set; }
        public string Color { get; set; } = "#FFC83D";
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

        /// <summary>Os gaveteiros da versão de teste tinham subpastas gaveta2 e gaveta3: o conteúdo delas volta para a pasta.</summary>
        public static void Migrate(Box b, string desk)
        {
            var root = FolderOf(b, desk);
            foreach (var sub in new[] { "gaveta2", "gaveta3" })
            {
                var d = Path.Combine(root, sub);
                if (!Directory.Exists(d)) continue;
                try
                {
                    foreach (var p in Directory.EnumerateFileSystemEntries(d).ToList()) Files.MoveInto(p, root);
                    Directory.Delete(d, false);
                }
                catch (Exception ex) { Shell.Log("migrar: " + ex.Message); }
            }
        }

        public static List<string> Items(Box b, string desk)
        {
            try
            {
                var folder = FolderOf(b, desk);
                if (!Directory.Exists(folder)) return new List<string>();
                return Directory.EnumerateFileSystemEntries(folder)
                    .Where(p => (File.GetAttributes(p) & FileAttributes.Hidden) == 0)
                    .OrderBy(p => Directory.Exists(p) ? 0 : 1).ThenBy(p => Path.GetFileName(p), StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            catch { return new List<string>(); }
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

    /// <summary>"Pasta do Utilo" no menu Novo do botão direito do Windows (só para o usuário atual, sem pedir administrador).</summary>
    static class NewMenu
    {
        const string ProgId = "Utilo.Pasta";

        public static void Register()
        {
            // tira o "Gaveteiro" da versão de teste
            try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\.gaveteiro", false); Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Utilo.Gaveteiro", false); } catch { }
            try
            {
                using var ext = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Entry.Ext);
                if (ext.GetValue("") as string != ProgId) ext.SetValue("", ProgId);
                using (var sn = ext.CreateSubKey("ShellNew")) if (sn.GetValue("NullFile") == null) sn.SetValue("NullFile", "");
                using var pid = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId);
                if (pid.GetValue("") as string != "Pasta do Utilo") pid.SetValue("", "Pasta do Utilo");
                using var icon = pid.CreateSubKey("DefaultIcon");
                if (icon.GetValue("") == null) icon.SetValue("", @"%SystemRoot%\System32\imageres.dll,-3");
            }
            catch (Exception ex) { Shell.Log("menu Novo: " + ex.Message); }
        }
    }
}
