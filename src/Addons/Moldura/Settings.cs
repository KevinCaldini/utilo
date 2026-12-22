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
        /// <summary>"mica", "preto", "branco" ou "transparente".</summary>
        public string Style { get; set; } = "mica";
        /// <summary>"desktop" (só na área de trabalho, atrás das janelas) ou "janelas" (também por cima das maximizadas).</summary>
        public string Scope { get; set; } = "desktop";
        /// <summary>Espessura de cada lado (px): em cima, embaixo, à esquerda e à direita. 0 tira a moldura daquele lado
        /// (os cantos arredondados ficam). Com os lados juntos, os 4 seguem a espessura acima.</summary>
        public int? ThickTop { get; set; }
        public int? ThickBottom { get; set; }
        public int? ThickLeft { get; set; }
        public int? ThickRight { get; set; }
        /// <summary>Os 4 lados andam juntos.</summary>
        public bool LinkSides { get; set; } = true;
        /// <summary>Teste anterior: lados ligados ou desligados.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? EdgeTop { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? EdgeBottom { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? EdgeLeft { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? EdgeRight { get; set; }
        /// <summary>Encolhe as janelas maximizadas para caberem dentro da moldura (só com "janelas").</summary>
        public bool FitMaximized { get; set; }
        /// <summary>O mouse para na borda de dentro da moldura (TravaMouse).</summary>
        public bool LockMouse { get; set; }

        /// <summary>Versão 1.0.0 da extensão: um raio só para os 4 cantos.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Radius { get; set; }

        [JsonIgnore] public bool OverWindows => Scope == "janelas";
        [JsonIgnore] public int Top => ThickTop ?? Thickness;
        [JsonIgnore] public int Bottom => ThickBottom ?? Thickness;
        [JsonIgnore] public int Left => ThickLeft ?? Thickness;
        [JsonIgnore] public int Right => ThickRight ?? Thickness;
        [JsonIgnore] public bool AnyEdge => Top > 0 || Bottom > 0 || Left > 0 || Right > 0;
        [JsonIgnore] public bool Fits => OverWindows && FitMaximized && AnyEdge;
        /// <summary>Espessura de cada lado em pixels do monitor: em cima, embaixo, esquerda, direita.</summary>
        public (int top, int bottom, int left, int right) Edges(double scale)
        {
            int S(int v) => (int)Math.Round(v * scale);
            return (S(Top), S(Bottom), S(Left), S(Right));
        }
        [JsonIgnore] public int MaxCorner => new[] { RadiusTL, RadiusTR, RadiusBL, RadiusBR }.Max();

        public void Clamp()
        {
            if (Radius is int old) { RadiusTL = RadiusTR = RadiusBL = RadiusBR = old; Radius = null; }
            Thickness = Math.Clamp(Thickness, 0, MaxThickness);
            // teste anterior (lados ligados/desligados): lado desligado vira espessura 0
            if (EdgeTop != null || EdgeBottom != null || EdgeLeft != null || EdgeRight != null)
            {
                bool off = EdgeTop == false || EdgeBottom == false || EdgeLeft == false || EdgeRight == false;
                if (off)
                {
                    ThickTop = EdgeTop == false ? 0 : Thickness; ThickBottom = EdgeBottom == false ? 0 : Thickness;
                    ThickLeft = EdgeLeft == false ? 0 : Thickness; ThickRight = EdgeRight == false ? 0 : Thickness;
                    LinkSides = false;
                }
                EdgeTop = EdgeBottom = EdgeLeft = EdgeRight = null;
            }
            if (LinkSides) ThickTop = ThickBottom = ThickLeft = ThickRight = Thickness;
            ThickTop = Math.Clamp(Top, 0, MaxThickness); ThickBottom = Math.Clamp(Bottom, 0, MaxThickness);
            ThickLeft = Math.Clamp(Left, 0, MaxThickness); ThickRight = Math.Clamp(Right, 0, MaxThickness);
            RadiusTL = Math.Clamp(RadiusTL, 0, MaxRadius);
            RadiusTR = Math.Clamp(RadiusTR, 0, MaxRadius);
            RadiusBL = Math.Clamp(RadiusBL, 0, MaxRadius);
            RadiusBR = Math.Clamp(RadiusBR, 0, MaxRadius);
            if (Style is not ("preto" or "branco" or "transparente")) Style = "mica";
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
            try { var txt = Disk.ReadWithBackup(FilePath, t => { try { return JsonSerializer.Deserialize<Config>(t, Json) != null; } catch (JsonException) { return false; } });
                if (txt != null) Current = JsonSerializer.Deserialize<Config>(txt, Json) ?? new(); /* gravação interrompida: usa a cópia .bak */ }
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
