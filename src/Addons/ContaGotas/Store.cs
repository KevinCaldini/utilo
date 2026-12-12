using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Utilo.Addons.ContaGotas
{
    public sealed class SavedColor
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Hex { get; set; }
        public string Title { get; set; }
        /// <summary>null: cor avulsa (fica na raiz).</summary>
        public string FolderId { get; set; }
        public DateTime Date { get; set; } = DateTime.Now;
    }

    public sealed class Folder
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; }
        /// <summary>null: pasta na raiz. Pastas dentro de pastas apontam para a de cima.</summary>
        public string ParentId { get; set; }
    }

    public sealed class Recent
    {
        public string Hex { get; set; }
        public DateTime Date { get; set; } = DateTime.Now;
    }

    public sealed class Data
    {
        public List<Recent> Recents { get; set; } = new();
        public List<Folder> Folders { get; set; } = new();
        public List<SavedColor> Colors { get; set; } = new();
        /// <summary>Formato copiado ao clicar na miniatura e ao capturar.</summary>
        public string DefaultFormat { get; set; } = "hex";
        /// <summary>Raio da cor inteligente, em pixels.</summary>
        public int Radius { get; set; } = 4;
        public bool Topmost { get; set; }
        public double Left { get; set; } = double.NaN;
        public double Top { get; set; } = double.NaN;
    }

    /// <summary>Cores, pastas e o histórico em %APPDATA%\Utilo\ContaGotas\cores.json.</summary>
    public static class Store
    {
        public static Data D { get; private set; } = new();
        public static event Action Changed;
        static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", "ContaGotas");
        static string FilePath => Path.Combine(Dir, "cores.json");
        static readonly JsonSerializerOptions Opts = new() { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

        public static void Load()
        {
            try { if (File.Exists(FilePath)) D = JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath), Opts) ?? new Data(); }
            catch (Exception ex) { Shell.Log("ler cores: " + ex.Message); D = new Data(); }
        }

        public static void Save(bool notify = true)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(D, Opts));
                File.Move(tmp, FilePath, true);
            }
            catch (Exception ex) { Shell.Log("salvar cores: " + ex.Message); }
            if (notify) Changed?.Invoke();
        }

        public static void AddRecent(Rgb c)
        {
            D.Recents.RemoveAll(r => string.Equals(r.Hex, c.Hex, StringComparison.OrdinalIgnoreCase));
            D.Recents.Insert(0, new Recent { Hex = c.Hex });
            if (D.Recents.Count > 9) D.Recents.RemoveRange(9, D.Recents.Count - 9);
            Save();
        }

        public static IEnumerable<Folder> Subfolders(string parentId) => D.Folders.Where(f => f.ParentId == parentId).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);
        public static IEnumerable<SavedColor> ColorsIn(string folderId) => D.Colors.Where(c => c.FolderId == folderId).OrderByDescending(c => c.Date);
        public static Folder FolderById(string id) => id == null ? null : D.Folders.FirstOrDefault(f => f.Id == id);

        /// <summary>Quantas cores tem dentro (contando as subpastas).</summary>
        public static int CountDeep(string folderId) =>
            D.Colors.Count(c => c.FolderId == folderId) + D.Folders.Where(f => f.ParentId == folderId).Sum(f => CountDeep(f.Id));

        public static List<Folder> Path_(string folderId)
        {
            var list = new List<Folder>();
            var f = FolderById(folderId);
            while (f != null) { list.Insert(0, f); f = FolderById(f.ParentId); }
            return list;
        }

        /// <summary>Apaga a pasta, as subpastas e as cores de dentro.</summary>
        public static void DeleteFolder(string id)
        {
            foreach (var sub in D.Folders.Where(f => f.ParentId == id).ToList()) DeleteFolder(sub.Id);
            D.Colors.RemoveAll(c => c.FolderId == id);
            D.Folders.RemoveAll(f => f.Id == id);
        }
    }
}
