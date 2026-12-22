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
        static Vigia _vigia;
        /// <summary>Vagas com ícone do Windows na última leitura.</summary>
        static IReadOnlySet<(int c, int r)> _icones = new HashSet<(int, int)>();
        static string _desk;
        static CaixasWindow _win;

        public static void Start(string dir)
        {
            Shell.LogName = "caixas";
            Store.Load();
            System.Threading.Tasks.Task.Run(NewMenu.Register);   // registro e disco fora da linha da interface
            _vigia = new Vigia(Dispatcher.CurrentDispatcher, Chegou, PastaNova); // as pastas aparecem quando a primeira leitura chega
        }

        public static void Stop()
        {
            _vigia?.Dispose(); _vigia = null;
            CloseAll();
            _desk = null; // ligar de novo abre as pastas outra vez
            try { _win?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _win = null;
            Store.Save();
        }

        public static void Launch() { _vigia?.Pedir(); Window().BringUp(); } // "Nova caixa" usa as vagas livres de agora
        public static void Options() => Launch();

        internal static CaixasWindow Window()
        {
            if (_win == null) { _win = new CaixasWindow(); _win.Closed += (_, __) => _win = null; }
            return _win;
        }

        public static string DesktopPath => _desk;

        /// <summary>A linha de fundo leu a Área de Trabalho: outra pasta (mostra as caixas dela) ou outra grade (tamanho de ícone, escala).</summary>
        static void Chegou(Descoberta d)
        {
            bool grade = d.Grade != DeskGrid.Atual;
            DeskGrid.Atual = d.Grade;
            _icones = d.Icones;
            if (string.Equals(d.Desk, _desk, StringComparison.OrdinalIgnoreCase))
            {
                if (grade) foreach (var w in _open) w.Place(false);
                return;
            }
            _desk = d.Desk;
            CloseAll();
            foreach (var b in Store.For(_desk).ToList()) { Spot(b); OpenBox(b, animate: true); }
            Evict();
            _win?.Rebuild();
        }

        /// <summary>"Pasta do Utilo" no menu Novo: a linha de fundo já apagou o arquivo e diz em que vaga ele estava.</summary>
        static void PastaNova(string desk, int c, int r)
        {
            if (!string.Equals(desk, _desk, StringComparison.OrdinalIgnoreCase)) return;
            int n = Store.For(_desk).Count() + 1;
            Create("Pasta" + (n > 1 ? " " + n : ""), c, r);
            Shell.Log("pasta criada pelo menu Novo");
        }

        /// <summary>Pastas antigas (posição livre) ganham uma vaga na grade.</summary>
        static void Spot(Box b)
        {
            if (b.Col >= 0 && b.Row >= 0) return;
            double k = Dpi();
            var (c, r) = DeskGrid.Atual.Nearest(b.Left * k, b.Top * k, b.Size);
            (b.Col, b.Row) = FreeSpot(b, c, r, b.Size);
            Store.Save();
        }

        static IEnumerable<(int c, int r)> Cells(Box b)
        {
            int n = Math.Clamp(b.Size, 1, 3);
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) yield return (b.Col + i, b.Row + j);
        }

        /// <summary>A vaga livre (sem outra pasta) mais perto de (c, r) onde cabe uma pasta n×n.</summary>
        public static (int c, int r) FreeSpot(Box self, int c, int r, int n)
        {
            var taken = new HashSet<(int, int)>(Current.Where(b => b != self && b.Col >= 0).SelectMany(Cells));
            int cols = DeskGrid.Atual.Cols, rows = DeskGrid.Atual.Rows;
            bool Fits(int x, int y)
            {
                if (x < 0 || y < 0 || x + n > cols || y + n > rows) return false;
                for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) if (taken.Contains((x + i, y + j))) return false;
                return true;
            }
            for (int d = 0; d < Math.Max(cols, rows); d++)
                for (int dx = -d; dx <= d; dx++)
                    for (int dy = -d; dy <= d; dy++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != d) continue;
                        if (Fits(c + dx, r + dy)) return (c + dx, r + dy);
                    }
            return (Math.Clamp(c, 0, Math.Max(0, cols - n)), Math.Clamp(r, 0, Math.Max(0, rows - n)));
        }

        /// <summary>As pastas mudaram de lugar ou de tamanho: a linha de fundo afasta os ícones que ficaram embaixo.</summary>
        public static void Evict()
        {
            Ocupar();
            _vigia?.Pedir();
        }

        static void Ocupar() => _vigia?.Ocupar(Current.Where(b => b.Col >= 0).SelectMany(Cells));

        static void CloseAll()
        {
            foreach (var w in _open.ToList()) { try { w.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
            _open.Clear();
        }

        static double Dpi()
        {
            try { using var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero); return g.DpiX / 96.0; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return 1; }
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

        public static Box Create(string name, int? col = null, int? row = null)
        {
            if (_desk == null) return null;
            var b = new Box { Id = Guid.NewGuid().ToString("N").Substring(0, 8), Desktop = _desk, Name = name, Size = 1 };
            if (col == null || row == null)
            {
                // sem lugar indicado: a primeira vaga vazia (sem ícone nem pasta), começando pelo canto de cima à direita
                var folders = new HashSet<(int, int)>(Current.Where(x => x.Col >= 0).SelectMany(Cells));
                col = DeskGrid.Atual.Cols - 1; row = 0;
                for (int c = DeskGrid.Atual.Cols - 1, found = 0; c >= 0 && found == 0; c--)
                    for (int r = 0; r < DeskGrid.Atual.Rows; r++)
                        if (!_icones.Contains((c, r)) && !folders.Contains((c, r))) { col = c; row = r; found = 1; break; }
            }
            (b.Col, b.Row) = FreeSpot(b, col.Value, row.Value, 1);
            Store.D.Boxes.Add(b);
            Store.Save();
            OpenBox(b, true);
            Evict();
            return b;
        }

        /// <summary>Exclui a caixa; os arquivos dela voltam soltos para a Área de Trabalho.</summary>
        public static void Delete(Box b)
        {
            var w = _open.FirstOrDefault(x => x.Box == b);
            try { w?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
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
            Evict();
            _win?.Rebuild();
        }

        public static void Changed(Box b) { Store.Save(); _win?.Rebuild(); }
        /// <summary>As opções da caixa mudaram: redesenha a caixa aberta.</summary>
        public static void Apply(Box b) { Store.Save(); _open.FirstOrDefault(x => x.Box == b)?.Rebuild(); _win?.Rebuild(); }
        public static IEnumerable<Box> Current => _desk == null ? Enumerable.Empty<Box>() : Store.For(_desk);
        public static void Resize(Box b, int n) => _open.FirstOrDefault(x => x.Box == b)?.Resize(n);
        public static void Focus(Box b) => _open.FirstOrDefault(x => x.Box == b)?.Flash();
    }

    public sealed class Box
    {
        public string Id { get; set; }
        public string Desktop { get; set; }
        public string Name { get; set; } = "Pasta";
        public double Left { get; set; }
        public double Top { get; set; }
        /// <summary>Quantas vagas de ícone a pasta ocupa: 1 (1×1), 2 (2×2) ou 3 (3×3).</summary>
        public int Size { get; set; } = 1;
        /// <summary>Vaga do canto de cima à esquerda na grade de ícones (-1: ainda sem vaga).</summary>
        public int Col { get; set; } = -1;
        public int Row { get; set; } = -1;
        public string Color { get; set; } = "#2B2B2B";
        /// <summary>Esconde o nome embaixo da pasta.</summary>
        public bool HideName { get; set; }
    }

    public sealed class Store
    {
        public List<Box> Boxes { get; set; } = new();
        public static Store D { get; private set; } = new();
        static string File_ => Path.Combine(Disk.AppData("Caixas"), "caixas.json");

        public static void Load()
        {
            D = Disk.Load<Store>(File_) ?? new();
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
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return new List<string>(); }
        }

        public static IEnumerable<Box> For(string desk) => D.Boxes.Where(b => string.Equals(b.Desktop, desk, StringComparison.OrdinalIgnoreCase));

        /// <summary>Pasta oculta da caixa, dentro da Área de Trabalho onde ela mora.</summary>
        /// <summary>Nome como a área de trabalho mostra (atalhos sem a extensão).</summary>
        public static string Display(string path)
        {
            var ext = Path.GetExtension(path);
            return ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);
        }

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
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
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
            try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\.gaveteiro", false); Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Utilo.Gaveteiro", false); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try
            {
                bool mudou = false;
                using var ext = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Entry.Ext);
                if (ext.GetValue("") as string != ProgId) { ext.SetValue("", ProgId); mudou = true; }
                using (var sn = ext.CreateSubKey("ShellNew")) if (sn.GetValue("NullFile") == null) { sn.SetValue("NullFile", ""); mudou = true; }
                using var pid = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId);
                if (pid.GetValue("") as string != "Pasta do Utilo") { pid.SetValue("", "Pasta do Utilo"); mudou = true; }
                // ícone próprio com todos os tamanhos (16 a 256): o imageres,-3 de antes era borrado no menu Novo
                string ico = Icone() ?? @"%SystemRoot%\System32\imageres.dll,-3";
                using var icon = pid.CreateSubKey("DefaultIcon");
                if (icon.GetValue("", null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames) as string != ico)
                {
                    icon.SetValue("", ico, Microsoft.Win32.RegistryValueKind.ExpandString);
                    mudou = true;
                }
                // avisa o Explorer só quando algo mudou (o aviso é um broadcast para o shell todo)
                if (mudou) SHChangeNotify(0x08000000 /*SHCNE_ASSOCCHANGED*/, 0x0000 /*SHCNF_IDLIST*/, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception ex) { Shell.Log("menu Novo: " + ex.Message); }
        }

        /// <summary>Grava o .ico embutido em %LocalAppData%\Utilo (só se faltar ou mudou) e devolve o caminho.</summary>
        static string Icone()
        {
            try
            {
                using var res = typeof(NewMenu).Assembly.GetManifestResourceStream("Utilo.Caixas.pasta-utilo.ico");
                if (res == null) return null;
                using var ms = new MemoryStream();
                res.CopyTo(ms);
                var bytes = ms.ToArray();
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo");
                Directory.CreateDirectory(dir);
                string f = Path.Combine(dir, "pasta-utilo.ico");
                if (!File.Exists(f) || !File.ReadAllBytes(f).AsSpan().SequenceEqual(bytes)) File.WriteAllBytes(f, bytes);
                return f;
            }
            catch (IOException ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            catch (UnauthorizedAccessException ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            return null;
        }

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
    }
}
