using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace Utilo.Addons.Cursores
{
    /// <summary>Uma cor favorita (preenchimento e borda juntos).</summary>
    public sealed class Favorite
    {
        public string Fill { get; set; }
        public string Border { get; set; }
    }

    /// <summary>Gravado em %APPDATA%\Utilo\Cursores\cursores.json.</summary>
    public sealed class Config
    {
        /// <summary>Os cursores do Utilo estão no Windows.</summary>
        public bool Enabled { get; set; }
        public string Style { get; set; } = "conceito";
        /// <summary>"auto" (segue o Windows), "claro", "escuro" ou "cor".</summary>
        public string Mode { get; set; } = "auto";
        /// <summary>"pequeno", "medio" ou "grande" (o desenho encolhe em volta do ponto do clique).</summary>
        public string Size { get; set; } = "medio";
        [System.Text.Json.Serialization.JsonIgnore] public double Shrink => Size switch { "pequeno" => 0.76, "grande" => 1.0, _ => 0.88 };
        /// <summary>Contorno escuro em volta do cursor: "nenhum", "fino", "medio" ou "grosso".</summary>
        public string Outline { get; set; } = "fino";
        [System.Text.Json.Serialization.JsonIgnore] public double OutlineWidth => OutlineOf(Outline);
        public static double OutlineOf(string id) => id switch { "nenhum" => 0, "medio" => 1.1, "grosso" => 1.6, _ => 0.7 };
        public string Fill { get; set; } = "#4CC2FF";
        public string Border { get; set; } = "#2B6F99";
        /// <summary>O que está no Windows agora (estilo e cores), para saber se precisa gerar de novo.</summary>
        public string Applied { get; set; }
        /// <summary>5 lugares; nulo é lugar vazio.</summary>
        public List<Favorite> Favorites { get; set; } = new();

        public void Clamp()
        {
            if (Mode is not ("claro" or "escuro" or "cor")) Mode = "auto";
            if (Size is not ("pequeno" or "grande")) Size = "medio";
            if (Outline is not ("nenhum" or "medio" or "grosso")) Outline = "fino";
            if (Styles.Find(Style) == null) Style = "conceito";
            if (!Tint.Valid(Fill)) Fill = "#4CC2FF";
            if (!Tint.Valid(Border)) Border = "#2B6F99";
            Favorites ??= new();
            while (Favorites.Count < 5) Favorites.Add(null);
            if (Favorites.Count > 5) Favorites.RemoveRange(5, Favorites.Count - 5);
            for (int i = 0; i < Favorites.Count; i++)
                if (Favorites[i] != null && (!Tint.Valid(Favorites[i].Fill) || !Tint.Valid(Favorites[i].Border))) Favorites[i] = null;
        }
    }

    public static class Settings
    {
        static string FilePath => Path.Combine(Disk.AppData("Cursores"), "cursores.json");
        static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
        static DispatcherTimer _save;

        public static Config Current { get; private set; } = new();

        public static void Load()
        {
            try { var txt = Disk.ReadWithBackup(FilePath, t => { try { return JsonSerializer.Deserialize<Config>(t, Json) != null; } catch (JsonException) { return false; } });
                if (txt != null) Current = JsonSerializer.Deserialize<Config>(txt, Json) ?? new(); /* gravação interrompida: usa a cópia .bak */ }
            catch (Exception ex) { Shell.Log("ler opções: " + ex.Message); Current = new(); }
            Current.Clamp();
        }

        /// <summary>Grava pouco depois (várias mudanças seguidas viram uma gravação só).</summary>
        public static void Touch()
        {
            Current.Clamp();
            if (_save == null)
            {
                _save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _save.Tick += (_, __) => { _save.Stop(); SaveNow(); };
            }
            _save.Stop();
            _save.Start();
        }

        public static void Flush()
        {
            if (_save == null || !_save.IsEnabled) return;
            _save.Stop();
            SaveNow();
        }

        public static void SaveNow()
        {
            try { Disk.WriteAtomic(FilePath, JsonSerializer.Serialize(Current, Json)); }
            catch (Exception ex) { Shell.Log("gravar opções: " + ex.Message); }
        }
    }
}
