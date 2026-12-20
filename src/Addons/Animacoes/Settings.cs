using System;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace Utilo.Addons.Animacoes
{
    /// <summary>Gravado em %APPDATA%\Utilo\Animacoes\animacoes.json.</summary>
    public sealed class Config
    {
        /// <summary>Animação ao mover itens para a lixeira.</summary>
        public bool Trash { get; set; } = true;
        /// <summary>"gravidade" (lixeira que cai) ou "buraconegro".</summary>
        public string TrashPreset { get; set; } = "gravidade";
        /// <summary>Animação ao capturar a tela.</summary>
        public bool Shot { get; set; } = true;
        /// <summary>"iniciar" (voa até o botão Iniciar) ou "flash".</summary>
        public string ShotPreset { get; set; } = "iniciar";
        /// <summary>Animação ao minimizar e restaurar janelas.</summary>
        public bool MinRestore { get; set; }
        /// <summary>"papel" (papel amassado), "tecido" (pinça de tecido, só ao minimizar) ou "genio".</summary>
        public string MinPreset { get; set; } = "genio";
        /// <summary>Também por cima de jogos e janelas em tela cheia.</summary>
        public bool Fullscreen { get; set; }

        public void Clamp()
        {
            if (TrashPreset is not "buraconegro") TrashPreset = "gravidade";
            if (ShotPreset is not "flash") ShotPreset = "iniciar";
            if (MinPreset is not ("papel" or "tecido")) MinPreset = "genio";
        }
    }

    public static class Settings
    {
        static string FilePath => Path.Combine(Disk.AppData("Animacoes"), "animacoes.json");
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

        static void SaveNow()
        {
            try { Disk.WriteAtomic(FilePath, JsonSerializer.Serialize(Current, Json)); }
            catch (Exception ex) { Shell.Log("gravar opções: " + ex.Message); }
        }
    }
}
