using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace Utilo.Addons.Moldura
{
    /// <summary>Como a moldura aparece. Gravado em %APPDATA%\Utilo\Moldura\moldura.json.</summary>
    public sealed class Config
    {
        public const int MaxThickness = 40, MaxRadius = 48;
        public const int DefThickness = 6, DefRadius = 14;

        /// <summary>Largura da barra em volta da tela (px). 0 deixa só os cantos arredondados.</summary>
        public int Thickness { get; set; } = DefThickness;
        /// <summary>Raio de cada canto de dentro (px): superior esquerdo, superior direito, inferior esquerdo, inferior direito.</summary>
        public int RadiusTL { get; set; } = DefRadius;
        public int RadiusTR { get; set; } = DefRadius;
        public int RadiusBL { get; set; } = DefRadius;
        public int RadiusBR { get; set; } = DefRadius;
        /// <summary>Os 4 cantos andam juntos.</summary>
        public bool LinkCorners { get; set; } = true;
        /// <summary>"mica", "preto" ou "branco".</summary>
        public string Style { get; set; } = "mica";
        /// <summary>"desktop" (só na área de trabalho, atrás das janelas) ou "janelas" (também por cima das maximizadas).</summary>
        public string Scope { get; set; } = "desktop";
        /// <summary>Bordas ligadas: em cima, embaixo, à esquerda e à direita (os cantos arredondados ficam sempre).</summary>
        public bool EdgeTop { get; set; } = true;
        public bool EdgeBottom { get; set; } = true;
        public bool EdgeLeft { get; set; } = true;
        public bool EdgeRight { get; set; } = true;
        /// <summary>Encolhe as janelas maximizadas para caberem dentro da moldura (só com "janelas").</summary>
        public bool FitMaximized { get; set; }

        /// <summary>Versão 1.0.0 da extensão: um raio só para os 4 cantos.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Radius { get; set; }

        [JsonIgnore] public bool OverWindows => Scope == "janelas";
        [JsonIgnore] public bool AnyEdge => EdgeTop || EdgeBottom || EdgeLeft || EdgeRight;
        [JsonIgnore] public bool Fits => OverWindows && FitMaximized && Thickness > 0 && AnyEdge;
        /// <summary>Espessura de cada borda (0 nas desligadas): em cima, embaixo, esquerda, direita.</summary>
        public (int top, int bottom, int left, int right) Edges(int t) =>
            (EdgeTop ? t : 0, EdgeBottom ? t : 0, EdgeLeft ? t : 0, EdgeRight ? t : 0);
        [JsonIgnore] public int MaxCorner => new[] { RadiusTL, RadiusTR, RadiusBL, RadiusBR }.Max();

        public void Clamp()
        {
            if (Radius is int old) { RadiusTL = RadiusTR = RadiusBL = RadiusBR = old; Radius = null; }
            Thickness = Math.Clamp(Thickness, 0, MaxThickness);
            RadiusTL = Math.Clamp(RadiusTL, 0, MaxRadius);
            RadiusTR = Math.Clamp(RadiusTR, 0, MaxRadius);
            RadiusBL = Math.Clamp(RadiusBL, 0, MaxRadius);
            RadiusBR = Math.Clamp(RadiusBR, 0, MaxRadius);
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

        /// <summary>Volta tudo ao padrão (botão "Restaurar padrão").</summary>
        public static void Reset()
        {
            Current = new Config();
            SaveSoon();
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
