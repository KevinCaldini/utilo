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
    /// Extensão "Gaveteiros": gaveteiros de escritório na área de trabalho, com 1 a 3 gavetas cada.
    /// Cria-se pelo botão direito da área de trabalho, em Novo > Gaveteiro (o Windows cria um arquivo .gaveteiro vazio
    /// e a extensão troca esse arquivo por um gaveteiro no mesmo lugar). Cada gaveta guarda os atalhos numa pasta oculta
    /// dentro da própria Área de Trabalho, então cada camada (extensão Camadas) tem os seus gaveteiros.
    /// </summary>
    public static class Entry
    {
        static readonly List<CabinetWindow> _open = new();
        public const string Ext = ".gaveteiro";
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

        /// <summary>Novo > Gaveteiro criou um arquivo .gaveteiro: vira um gaveteiro onde o arquivo apareceu.
        /// O arquivo é apagado na hora (cancelando a renomeação que o Windows abre), e o Explorador é avisado para o ícone não ficar para trás.</summary>
        static void FromNewMenu()
        {
            if (_desk == null) return;
            string[] made;
            try { made = Directory.GetFiles(_desk, "*" + Ext); } catch { return; }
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
                Create("Gaveteiro" + (n > 1 ? " " + n : ""), left, top);
                Shell.Log("gaveteiro criado pelo menu Novo");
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
                var w = new CabinetWindow(b, _desk);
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
                    for (int i = 0; i < 3; i++)
                        foreach (var p in Store.Items(b, b.Desktop, i)) Files.MoveInto(p, b.Desktop);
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
        public string Name { get; set; } = "Gaveteiro";
        public double Left { get; set; }
        public double Top { get; set; }
        /// <summary>Quantas gavetas (1 a 3).</summary>
        public int Drawers { get; set; } = 3;
        /// <summary>Largura e altura do gaveteiro (altura 0: a padrão para o número de gavetas).</summary>
        public double Width { get; set; } = 200;
        public double Height { get; set; }
        /// <summary>Nome de cada gaveta (vazio: "Gaveta 1"...).</summary>
        public List<string> Labels { get; set; } = new();
        /// <summary>Como os atalhos saem da gaveta: "grade" ou "coluna".</summary>
        public string Mode { get; set; } = "grade";
        /// <summary>Por gaveta: vazio segue o do gaveteiro.</summary>
        public List<string> Modes { get; set; } = new();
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

        /// <summary>Pasta de cada gaveta: a primeira é a pasta do gaveteiro (as caixas antigas viram a gaveta 1), as outras ficam dentro dela.</summary>
        public static string DrawerFolder(Box b, string desk, int i)
        {
            var root = FolderOf(b, desk);
            return i == 0 ? root : Path.Combine(root, "gaveta" + (i + 1));
        }

        public static List<string> Items(Box b, string desk, int i) => Items(b, desk, DrawerFolder(b, desk, i));

        public static List<string> Items(Box b, string desk, string folder)
        {
            try
            {
                if (!Directory.Exists(folder)) return new List<string>();
                bool first = string.Equals(folder, FolderOf(b, desk), StringComparison.OrdinalIgnoreCase);
                return Directory.EnumerateFileSystemEntries(folder)
                    .Where(p => (File.GetAttributes(p) & FileAttributes.Hidden) == 0)
                    .Where(p => !first || !(Path.GetFileName(p) is "gaveta2" or "gaveta3"))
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

    /// <summary>"Gaveteiro" no menu Novo do botão direito do Windows (só para o usuário atual, sem pedir administrador).</summary>
    static class NewMenu
    {
        const string ProgId = "Utilo.Gaveteiro";

        public static void Register()
        {
            try
            {
                using var ext = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Entry.Ext);
                if (ext.GetValue("") as string != ProgId) ext.SetValue("", ProgId);
                using (var sn = ext.CreateSubKey("ShellNew")) if (sn.GetValue("NullFile") == null) sn.SetValue("NullFile", "");
                using var pid = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId);
                if (pid.GetValue("") as string != "Gaveteiro") pid.SetValue("", "Gaveteiro");
                using var icon = pid.CreateSubKey("DefaultIcon");
                if (icon.GetValue("") == null) icon.SetValue("", @"%SystemRoot%\System32\imageres.dll,-1023");
            }
            catch (Exception ex) { Shell.Log("menu Novo: " + ex.Message); }
        }
    }
}
