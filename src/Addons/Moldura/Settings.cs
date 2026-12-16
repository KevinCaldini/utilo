using System;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace Utilo.Addons.Moldura
{
    /// <summary>Como a moldura aparece. Gravado em %APPDATA%\Utilo\Moldura\moldura.json.</summary>
    public sealed class Config
    {
        public const int MaxThickness = 40, MaxRadius = 48;

        /// <summary>Largura da barra em volta da tela (px). 0 deixa só os cantos arredondados.</summary>
        public int Thickness { get; set; } = 6;
        /// <summary>Raio dos 4 cantos de dentro (px). 0 deixa os cantos retos.</summary>
        public int Radius { get; set; } = 14;
        /// <summary>"mica", "preto" ou "branco".</summary>
        public string Style { get; set; } = "mica";
        /// <summary>"desktop" (só na área de trabalho, atrás das janelas) ou "janelas" (também por cima das maximizadas).</summary>
        public string Scope { get; set; } = "desktop";

        public bool OverWindows => Scope == "janelas";

        public void Clamp()
        {
            Thickness = Math.Clamp(Thickness, 0, MaxThickness);
            Radius = Math.Clamp(Radius, 0, MaxRadius);
            if (Style != "preto" && Style != "branco") Style = "mica";
            if (Scope != "janelas") Scope = "desktop";
        }
    }

    public static class Settings
    {
        static string FilePath => Path.Combine(Disk.AppData("Moldura"), "moldura.json");
        static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
        static DispatcherTimer _save;

        public static Config Current { get; private set; } = new();

        public static void Load()
        {
            try { if (File.Exists(FilePath)) Current = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath), Json) ?? new(); }
            catch (Exception ex) { Shell.Log("ler opções: " + ex.Message); Current = new(); }
            Current.Clamp();
        }

        /// <summary>Grava pouco depois da última mudança (arrastar o controle não escreve no disco a cada passo).</summary>
        public static void SaveSoon()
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

        static void SaveNow()
        {
            try { Disk.WriteAtomic(FilePath, JsonSerializer.Serialize(Current, Json)); }
            catch (Exception ex) { Shell.Log("gravar opções: " + ex.Message); }
        }
    }
}
