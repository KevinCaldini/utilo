using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Utilo.Addons.Prateleira
{
    public enum ItemKind { Files, Image, Link, Text }

    /// <summary>Uma coisa guardada na prateleira: arquivos (vários viram uma pilha), print, link ou texto.</summary>
    public sealed class ShelfItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public ItemKind Kind { get; set; }
        public List<string> Paths { get; set; } = new();
        public string Text { get; set; }
        public DateTime Added { get; set; } = DateTime.Now;
        /// <summary>Arquivos que a própria prateleira criou (prints colados, cópias): somem junto com o item.</summary>
        public bool Owned { get; set; }

        public bool HasFiles => (Kind == ItemKind.Files || Kind == ItemKind.Image) && Paths.Count > 0;
    }

    public sealed class ShelfSettings
    {
        public bool Shake { get; set; } = true;
        /// <summary>0 = leve (abre fácil), 1 = média, 2 = forte.</summary>
        public int Strength { get; set; } = 1;
        public bool AutoPrints { get; set; }
        /// <summary>false = guarda só o caminho; true = guarda uma cópia do arquivo.</summary>
        public bool CopyFiles { get; set; }
        /// <summary>Em quantos dias o que ficou esquecido some (0 = nunca).</summary>
        public int ForgetDays { get; set; } = 3;
        /// <summary>barra, direita, esquerda, cima, baixo.</summary>
        public string MinimizeTo { get; set; } = "barra";
        public bool Pinned { get; set; }
        public double Left { get; set; } = double.NaN;
        public double Top { get; set; } = double.NaN;

        static string FilePath => Path.Combine(Store.Dir, "config.json");

        public static ShelfSettings Load()
        {
            try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<ShelfSettings>(File.ReadAllText(FilePath)) ?? new ShelfSettings(); }
            catch (Exception ex) { Shell.Log("config: " + ex.Message); }
            return new ShelfSettings();
        }

        public void Save()
        {
            try
            {
                var o = new JsonSerializerOptions { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
                Disk.WriteAtomic(FilePath, JsonSerializer.Serialize(this, o));
            }
            catch (Exception ex) { Shell.Log("config: " + ex.Message); }
        }
    }

    public static class Store
    {
        public static readonly List<ShelfItem> Items = new();
        public static event Action Changed;

        public static string Dir => Disk.AppData("Prateleira");
        public static string FilesDir { get { var d = Path.Combine(Dir, "arquivos"); Directory.CreateDirectory(d); return d; } }
        static string ListPath => Path.Combine(Dir, "itens.json");

        public static void Load()
        {
            Items.Clear();
            try
            {
                if (File.Exists(ListPath))
                    Items.AddRange(JsonSerializer.Deserialize<List<ShelfItem>>(File.ReadAllText(ListPath)) ?? new());
            }
            catch (Exception ex) { Shell.Log("itens: " + ex.Message); }
            // o que não existe mais no disco sai da lista
            Items.RemoveAll(i => i.HasFiles && !i.Paths.Any(p => File.Exists(p) || Directory.Exists(p)));
        }

        public static void Save()
        {
            try { Disk.WriteAtomic(ListPath, JsonSerializer.Serialize(Items)); }
            catch (Exception ex) { Shell.Log("itens: " + ex.Message); }
        }

        public static void Add(ShelfItem it)
        {
            Items.Insert(0, it);
            Save();
            Changed?.Invoke();
        }

        public static void Remove(ShelfItem it)
        {
            if (!Items.Remove(it)) return;
            Cleanup(it);
            Save();
            Changed?.Invoke();
        }

        public static void Clear()
        {
            foreach (var it in Items) Cleanup(it);
            Items.Clear();
            Save();
            Changed?.Invoke();
        }

        static void Cleanup(ShelfItem it)
        {
            if (!it.Owned) return;
            foreach (var p in it.Paths)
            {
                try
                {
                    // só mexe no que está dentro da pasta da prateleira
                    if (!p.StartsWith(FilesDir, StringComparison.OrdinalIgnoreCase)) continue;
                    var top = Path.Combine(FilesDir, it.Id);
                    if (Directory.Exists(top)) Directory.Delete(top, true);
                    else if (File.Exists(p)) File.Delete(p);
                }
                catch (Exception ex) { Shell.Log("apagar " + p + ": " + ex.Message); }
            }
        }

        public static DateTime? ExpiresAt(ShelfItem it, int days) => days <= 0 ? null : it.Added.AddDays(days);

        /// <summary>Tira o que ficou esquecido por mais dias que o combinado.</summary>
        public static void Purge(int days)
        {
            if (days <= 0) return;
            var old = Items.Where(i => DateTime.Now >= i.Added.AddDays(days)).ToList();
            if (old.Count == 0) return;
            foreach (var it in old) { Items.Remove(it); Cleanup(it); }
            Shell.Log($"{old.Count} itens esquecidos saíram da prateleira");
            Save();
            Changed?.Invoke();
        }
    }
}
