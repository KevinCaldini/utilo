using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Threading;

namespace Utilo.Addons.Camadas
{
    /// <summary>
    /// Extensão "Camadas da área de trabalho": cada camada é um conjunto próprio de atalhos, arquivos e caixas.
    /// Por baixo, cada camada é uma pasta; trocar de camada aponta a Área de Trabalho do Windows para a pasta dela.
    /// A camada principal é a Área de Trabalho original e não pode ser excluída. A barra de tarefas não muda.
    /// Ao fechar o Utilo (ou excluir a extensão) a Área de Trabalho original volta; ao abrir, a última camada volta.
    /// </summary>
    public static class Entry
    {
        static Island _island;
        static CamadasWindow _win;
        static Dispatcher _ui;

        public static void Start(string dir)
        {
            Shell.LogName = "camadas";
            MicaWindow.SupportsLight = true;
            _ui = Dispatcher.CurrentDispatcher;
            Store.Load();
            Layers.Reconcile();
            _island = new Island();
            _island.Show();
            var last = Store.D.Active;
            if (last != Layer.MainId && Store.D.Layers.Any(l => l.Id == last))
                Layers.Switch(last, animate: false);
        }

        public static void Stop()
        {
            DesktopIcons.Show(true);
            try { _island?.Close(); } catch { }
            try { _win?.Close(); } catch { }
            _island = null; _win = null;
            // segurança: a Área de Trabalho original sempre volta quando o Utilo sai ou a extensão é desligada
            Layers.RestoreMain();
        }

        public static void Launch() => Window().BringUp();
        public static void Options() => Window().BringUp();

        internal static CamadasWindow Window()
        {
            if (_win == null) { _win = new CamadasWindow(); _win.Closed += (_, __) => _win = null; }
            return _win;
        }

        internal static void IslandMode() => _island?.ApplyMode(true);

        internal static void Refresh() { _island?.Rebuild(); _win?.Rebuild(); }
    }

    public sealed class Layer
    {
        public const string MainId = "principal";
        public string Id { get; set; }
        public string Name { get; set; }
        public string Icon { get; set; }
        public string Color { get; set; }
        public string Folder { get; set; }
        /// <summary>Posição de cada ícone desta camada, pelo nome.</summary>
        public Dictionary<string, int[]> Positions { get; set; }
        public bool IsMain => Id == MainId;
    }

    public sealed class Store
    {
        public string OriginalDesktop { get; set; }
        public string Active { get; set; } = Layer.MainId;
        public List<Layer> Layers { get; set; } = new();
        /// <summary>"z" (profundidade), "v" (vertical) ou "h" (horizontal).</summary>
        public string Animation { get; set; } = "z";
        /// <summary>"aberta" (sempre à mostra) ou "escondida" (aparece com o mouse parado na borda de cima).</summary>
        public string IslandMode { get; set; } = "aberta";

        public static Store D { get; private set; } = new();
        static string File_ => Path.Combine(Disk.AppData("Camadas"), "camadas.json");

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

        public static Layer Find(string id) => D.Layers.FirstOrDefault(l => l.Id == id);
        public static Layer Current => Find(D.Active) ?? D.Layers.FirstOrDefault();
    }

    public static class Layers
    {
        public static readonly string[] Icons =
        {
            "", "", "", "", "", "", "", "",
            "", "", "", "", "", "", "", ""
        };
        public static readonly string[] Colors = { "#4CC2FF", "#5ED47A", "#FFB04C", "#FF6B6B", "#C792EA", "#FCD34D", "#5EEAD4", "#FF8CC6" };
        public static event Action Switched;

        static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Camadas");

        /// <summary>Confere a camada principal e descobre em que camada o Windows está agora (o Utilo pode ter sido fechado à força).</summary>
        public static void Reconcile()
        {
            var cur = Desktop.Current();
            bool inLayer = cur != null && Store.D.Layers.Any(l => !l.IsMain && Same(l.Folder, cur));
            if (string.IsNullOrEmpty(Store.D.OriginalDesktop) || (!inLayer && cur != null && !Same(cur, Store.D.OriginalDesktop) && !IsUnderRoot(cur)))
                Store.D.OriginalDesktop = cur ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var main = Store.Find(Layer.MainId);
            if (main == null) { main = new Layer { Id = Layer.MainId, Name = "Principal", Color = "#4CC2FF" }; Store.D.Layers.Insert(0, main); }
            main.Folder = Store.D.OriginalDesktop;
            var now = Store.D.Layers.FirstOrDefault(l => Same(l.Folder, cur));
            if (now != null && !now.IsMain) Store.D.Active = now.Id;
            Store.Save();
        }

        public static Layer Create(string name, string icon, string color)
        {
            var id = Guid.NewGuid().ToString("N").Substring(0, 8);
            var folder = Path.Combine(Root, Safe(name));
            if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()) folder += " " + id.Substring(0, 4);
            Directory.CreateDirectory(folder);
            var l = new Layer { Id = id, Name = name, Icon = icon, Color = color, Folder = folder };
            Store.D.Layers.Add(l);
            Store.Save();
            Entry.Refresh();
            return l;
        }

        /// <summary>Exclui a camada. Os arquivos dela voltam para a camada principal numa pasta com o nome da camada.</summary>
        public static void Delete(Layer l)
        {
            if (l == null || l.IsMain) return;
            if (Store.D.Active == l.Id) Switch(Layer.MainId, false);
            try
            {
                if (Directory.Exists(l.Folder))
                {
                    if (Directory.EnumerateFileSystemEntries(l.Folder).Any())
                    {
                        var dest = Path.Combine(Store.D.OriginalDesktop, "Camada " + Safe(l.Name));
                        int n = 2; var baseDest = dest;
                        while (Directory.Exists(dest) || File.Exists(dest)) dest = baseDest + " (" + n++ + ")";
                        Directory.Move(l.Folder, dest);
                    }
                    else Directory.Delete(l.Folder);
                }
            }
            catch (Exception ex) { Shell.Log("excluir camada: " + ex.Message); }
            Store.D.Layers.Remove(l);
            Store.Save();
            Entry.Refresh();
        }

        public static void Switch(string id, bool animate = true)
        {
            var l = Store.Find(id);
            if (l == null) return;
            if (!l.IsMain) Directory.CreateDirectory(l.Folder);
            int from = Store.D.Layers.FindIndex(x => x.Id == Store.D.Active), to = Store.D.Layers.IndexOf(l);
            SavePositions();
            Action apply = () =>
            {
                if (!Desktop.Set(l.Folder)) return;
                Store.D.Active = l.Id;
                Store.Save();
                Switched?.Invoke();
                Entry.Refresh();
            };
            Action<Action> settle = done => DesktopIcons.RestoreWhenReady(l.Positions, done);
            if (animate && Desktop.IsVisible()) Transition.Run(apply, settle, Store.D.Animation, to >= from);
            else { apply(); settle(null); }
        }

        /// <summary>Guarda onde está cada ícone da camada atual.</summary>
        public static void SavePositions()
        {
            try
            {
                var cur = Store.Current;
                var pos = DesktopIcons.Read();
                if (cur == null || pos == null || !Same(cur.Folder, Desktop.Current())) return;
                cur.Positions = pos;
                Store.Save();
            }
            catch (Exception ex) { Shell.Log("guardar posições: " + ex.Message); }
        }

        /// <summary>Volta a Área de Trabalho original sem esquecer qual camada estava aberta.</summary>
        public static void RestoreMain()
        {
            var main = Store.D.OriginalDesktop;
            if (string.IsNullOrEmpty(main)) return;
            var cur = Desktop.Current();
            if (cur != null && !Same(cur, main)) { SavePositions(); Desktop.Set(main); }
        }

        static bool IsUnderRoot(string p) => p != null && p.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        static bool Same(string a, string b) => a != null && b != null && string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        static string Safe(string name)
        {
            var s = new string((name ?? "Camada").Where(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) < 0).ToArray()).Trim().TrimEnd('.');
            return s.Length == 0 ? "Camada" : s;
        }
    }

    /// <summary>A pasta da Área de Trabalho do usuário (pasta conhecida do Windows).</summary>
    public static class Desktop
    {
        static readonly Guid FolderId = new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");

        public static string Current()
        {
            try
            {
                if (SHGetKnownFolderPath(FolderId, 0x00008000 /*DONT_VERIFY*/, IntPtr.Zero, out var p) == 0)
                {
                    var s = Marshal.PtrToStringUni(p);
                    Marshal.FreeCoTaskMem(p);
                    return s;
                }
            }
            catch { }
            return null;
        }

        public static bool Set(string path)
        {
            int hr = SHSetKnownFolderPath(FolderId, 0, IntPtr.Zero, path);
            if (hr != 0) { Shell.Log("trocar pasta: 0x" + hr.ToString("X8")); return false; }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED
            var view = DefView();
            if (view != IntPtr.Zero) PostMessage(view, 0x0111, new IntPtr(0x7103), IntPtr.Zero); // atualizar (F5) da área de trabalho
            return true;
        }

        /// <summary>A área de trabalho está à mostra (nada maximizado ou cobrindo o centro da tela)?</summary>
        public static bool IsVisible()
        {
            var fg = Shell.GetForegroundWindow();
            var cls = Shell.ClassOf(fg);
            if (cls is "Progman" or "WorkerW") return true;
            var wa = System.Windows.SystemParameters.WorkArea;
            var pt = new POINT { X = (int)(wa.Left + wa.Width / 2), Y = (int)(wa.Top + wa.Height / 2) };
            var h = GetAncestor(WindowFromPoint(pt), 2);
            var c = Shell.ClassOf(h);
            return c is "Progman" or "WorkerW";
        }

        public static IntPtr DefView()
        {
            var progman = FindWindow("Progman", null);
            var v = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (v != IntPtr.Zero) return v;
            IntPtr w = IntPtr.Zero;
            while ((w = FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
            {
                v = FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (v != IntPtr.Zero) return v;
            }
            return IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHSetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, string path);
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int e, uint f, IntPtr a, IntPtr b);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    }
}
