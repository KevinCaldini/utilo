using System;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace Utilo.Addons.Clima
{
    /// <summary>Gravado em %APPDATA%\Utilo\Clima\clima.json.</summary>
    public sealed class Config
    {
        /// <summary>O efeito na tela (sem precisar pausar a extensão).</summary>
        public bool Ligado { get; set; } = true;
        /// <summary>"neve" ou "chuva".</summary>
        public string Efeito { get; set; } = "neve";
        /// <summary>"todas" (inclusive tela cheia/F11), "maximizadas" (some na tela cheia) ou "desktop" (só a Área de Trabalho).</summary>
        public string Visibilidade { get; set; } = "maximizadas";

        /// <summary>Modo desempenho: pausa com jogo ou janela em tela cheia (não vale com "todas").</summary>
        public bool Desempenho { get; set; }
        /// <summary>Modo desempenho: pausa também com uma janela maximizada comum no monitor.</summary>
        public bool DesempenhoMaximizadas { get; set; }

        /// <summary>Neve: velocidade da queda (0,5 a 2).</summary>
        public double NeveVelocidade { get; set; } = 1;
        /// <summary>Neve: quantidade (0,5 a 2).</summary>
        public double NeveDensidade { get; set; } = 1;
        /// <summary>Neve: altura do monte (px) em que ele escorrega para trás da barra.</summary>
        public int NeveAltura { get; set; } = 50;
        /// <summary>Neve: pontos por lado na forma de cada floco (16, 32 ou 64): mais pontos, contorno mais suave.</summary>
        public int NeveResolucao { get; set; } = 32;

        /// <summary>Chuva: acumula uma poça em cima da barra.</summary>
        public bool ChuvaPoca { get; set; } = true;
        /// <summary>Chuva: intensidade (0,5 a 2).</summary>
        public double ChuvaIntensidade { get; set; } = 1;
        /// <summary>Chuva: inclinação pelo vento, em graus (-30 a 30).</summary>
        public int ChuvaVento { get; set; } = 8;
        /// <summary>Chuva: altura máxima da poça (px).</summary>
        public int ChuvaAltura { get; set; } = 40;

        public void Clamp()
        {
            if (!Efeitos.Registro.ContainsKey(Efeito ?? "")) Efeito = "neve";
            if (Visibilidade is not ("todas" or "desktop")) Visibilidade = "maximizadas";
            NeveVelocidade = Math.Clamp(NeveVelocidade, 0.5, 2);
            NeveDensidade = Math.Clamp(NeveDensidade, 0.5, 2.5);
            NeveAltura = Math.Clamp(NeveAltura, 20, 150);
            if (NeveResolucao is not (16 or 64)) NeveResolucao = 32;
            ChuvaIntensidade = Math.Clamp(ChuvaIntensidade, 0.5, 2);
            ChuvaVento = Math.Clamp(ChuvaVento, -30, 30);
            ChuvaAltura = Math.Clamp(ChuvaAltura, 10, 80);
        }
    }

    public static class Settings
    {
        static string FilePath => Path.Combine(Disk.AppData("Clima"), "clima.json");
        static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
        static DispatcherTimer _save;

        public static Config Current { get; private set; } = new();

        public static void Load()
        {
            try { if (File.Exists(FilePath)) Current = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath), Json) ?? new(); }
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
