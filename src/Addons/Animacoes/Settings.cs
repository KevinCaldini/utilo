using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace Utilo.Addons.Animacoes
{
    /// <summary>Gravado em %APPDATA%\Utilo\Animacoes\animacoes.json.</summary>
    public sealed class Config
    {
        public const int VersaoAtual = 1;
        /// <summary>Formato do arquivo; os gravados até a extensão 1.0.2 não têm este campo (0).</summary>
        public int Versao { get; set; }

        /// <summary>Animação ao mover itens para a lixeira.</summary>
        public bool Trash { get; set; } = true;
        /// <summary>"gravidade" (lixeira que cai) ou "buraconegro".</summary>
        public string TrashPreset { get; set; } = "gravidade";
        /// <summary>Tempo total da animação da lixeira ou do buraco negro, do começo ao fim (segundos).</summary>
        public double TrashDur { get; set; } = 2;
        /// <summary>Animação ao capturar a tela.</summary>
        public bool Shot { get; set; } = true;
        /// <summary>"iniciar" (voa até o botão Iniciar) ou "flash".</summary>
        public string ShotPreset { get; set; } = "iniciar";
        /// <summary>Animação ao minimizar e restaurar janelas.</summary>
        public bool MinRestore { get; set; }
        /// <summary>"papel" (papel amassado), "tecido" (pinça de tecido), "beelzebub" ou "genio".</summary>
        public string MinPreset { get; set; } = "genio";
        /// <summary>Quando a nossa animação toca: "abrir" (Fade In), "fechar" (Fade Out) ou "ambos" (Fade In Out).
        /// No outro sentido fica a animação do Windows.</summary>
        public string MinModo { get; set; } = "ambos";
        /// <summary>A mesma duração para abrir e fechar (as duas abaixo andam juntas).</summary>
        public bool MinIgual { get; set; } = true;
        /// <summary>Duração ao abrir/restaurar e ao fechar/minimizar (segundos).</summary>
        public double MinAbrir { get; set; } = 0.5;
        public double MinFechar { get; set; } = 0.5;

        /// <summary>O Beelzebub tem três tempos (o portal abre, engole e fecha) e guarda as durações dele, mais longas.</summary>
        public double BeelAbrir { get; set; } = 1.2;
        public double BeelFechar { get; set; } = 1.2;

        /// <summary>As durações da animação escolhida agora.</summary>
        [JsonIgnore] public double DurAbrir
        {
            get => MinPreset == "beelzebub" ? BeelAbrir : MinAbrir;
            set { if (MinPreset == "beelzebub") BeelAbrir = value; else MinAbrir = value; }
        }
        [JsonIgnore] public double DurFechar
        {
            get => MinPreset == "beelzebub" ? BeelFechar : MinFechar;
            set { if (MinPreset == "beelzebub") BeelFechar = value; else MinFechar = value; }
        }

        [JsonIgnore] public bool AnimaAbrir => MinModo != "fechar";
        [JsonIgnore] public bool AnimaFechar => MinModo != "abrir";

        /// <summary>Também por cima de jogos e janelas em tela cheia.</summary>
        public bool Fullscreen { get; set; }

        public const double TrashMin = 1, TrashMax = 15, MinMin = 0.2, MinMax = 3;

        /// <summary>Arquivo de uma versão anterior: a pinça de tecido só existia ao minimizar e continua assim.</summary>
        public void Migrar()
        {
            if (Versao < 1 && MinPreset == "tecido") MinModo = "fechar";
            Versao = VersaoAtual;
        }

        public void Clamp()
        {
            if (TrashPreset is not "buraconegro") TrashPreset = "gravidade";
            if (ShotPreset is not "flash") ShotPreset = "iniciar";
            if (MinPreset is not ("papel" or "tecido" or "beelzebub")) MinPreset = "genio";
            if (MinModo is not ("abrir" or "fechar")) MinModo = "ambos";
            TrashDur = Math.Clamp(TrashDur, TrashMin, TrashMax);
            MinAbrir = Math.Clamp(MinAbrir, MinMin, MinMax);
            MinFechar = Math.Clamp(MinFechar, MinMin, MinMax);
            BeelAbrir = Math.Clamp(BeelAbrir, MinMin, MinMax);
            BeelFechar = Math.Clamp(BeelFechar, MinMin, MinMax);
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
            Current.Migrar();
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
