using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Threading;

namespace Utilo.Addons.PastasBarra
{
    /// <summary>Um app dentro de uma pasta: o executável ou o atalho (.lnk) dele.</summary>
    public sealed class AppRef
    {
        public string Path { get; set; }
        public string Name { get; set; }
    }

    public sealed class Folder
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
        public string Name { get; set; } = "Pasta";
        public List<AppRef> Apps { get; set; } = new();
        /// <summary>Fechada pela setinha (as pastas ficam abertas na barra até a pessoa fechar).</summary>
        public bool Collapsed { get; set; }
    }

    /// <summary>Gravado em %APPDATA%\Utilo\PastasBarra\pastas.json.</summary>
    public sealed class Config
    {
        public List<Folder> Folders { get; set; } = new();
        /// <summary>"nativo", "escuro", "claro" ou "cor".</summary>
        public string Style { get; set; } = "nativo";
        public string Color { get; set; } = "#5B6CF0";
        /// <summary>Opacidade da cor personalizada (20 a 100).</summary>
        public int Opacity { get; set; } = 70;
        /// <summary>Tira da barra os botões das janelas que estão numa pasta.</summary>
        public bool HideButtons { get; set; } = true;
        /// <summary>Desligada pela proteção (o Explorer reiniciou duas vezes seguidas).</summary>
        public bool Tripped { get; set; }

        public void Clamp()
        {
            if (Style is not ("escuro" or "claro" or "cor")) Style = "nativo";
            Opacity = Math.Clamp(Opacity, 20, 100);
            if (string.IsNullOrWhiteSpace(Color) || Color.Length != 7 || Color[0] != '#') Color = "#5B6CF0";
            Folders ??= new();
            foreach (var f in Folders)
            {
                f.Apps ??= new();
                f.Apps.RemoveAll(a => a == null || string.IsNullOrWhiteSpace(a.Path));
                if (string.IsNullOrWhiteSpace(f.Name)) f.Name = "Pasta";
                if (string.IsNullOrWhiteSpace(f.Id)) f.Id = Guid.NewGuid().ToString("N")[..8];
            }
        }
    }

    public static class Settings
    {
        static string FilePath => Path.Combine(Disk.AppData("PastasBarra"), "pastas.json");
        static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
        static DispatcherTimer _save;

        public static Config Current { get; private set; } = new();
        public static event Action Changed;

        public static void Load()
        {
            try { if (File.Exists(FilePath)) Current = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath), Json) ?? new(); }
            catch (Exception ex) { Shell.Log("ler opções: " + ex.Message); Current = new(); }
            Current.Clamp();
        }

        /// <summary>Avisa a barra e grava pouco depois.</summary>
        public static void Touch()
        {
            Current.Clamp();
            Changed?.Invoke();
            if (_save == null)
            {
                _save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _save.Tick += (_, __) => { _save.Stop(); SaveNow(); };
            }
            _save.Stop();
            _save.Start();
        }

        /// <summary>Grava pouco depois sem redesenhar a barra (abrir ou fechar uma pasta).</summary>
        public static void Persist()
        {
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

        public static Folder Find(string id) => Current.Folders.FirstOrDefault(f => f.Id == id);
    }
}
