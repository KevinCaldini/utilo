using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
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
        /// <summary>Neve: intensidade, 1 a 100% (50% = a antiga "Muita").</summary>
        public int NeveQtd { get; set; }
        /// <summary>Antigo (Pouca/Média/Muita): lido só para migrar para NeveQtd.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? NeveDensidade { get; set; }
        /// <summary>Neve: forma um monte em cima da barra.</summary>
        public bool NeveAcumular { get; set; } = true;
        /// <summary>Neve: o monte cheio escorrega para trás da barra e recomeça (desligado: fica cheio).</summary>
        public bool NeveEsvaziar { get; set; } = true;
        /// <summary>Neve: altura do monte (px) em que ele escorrega para trás da barra.</summary>
        public int NeveAltura { get; set; } = 50;
        /// <summary>Neve: pontos por lado na forma de cada floco (16, 32 ou 64): mais pontos, contorno mais suave.</summary>
        public int NeveResolucao { get; set; } = 32;

        /// <summary>Chuva: acumula uma poça em cima da barra.</summary>
        public bool ChuvaPoca { get; set; } = true;
        /// <summary>Chuva: a poça cheia escorre para trás da barra e recomeça (desligado: fica cheia, com ondas).</summary>
        public bool ChuvaEsvaziar { get; set; } = true;
        /// <summary>Chuva: intensidade, 1 a 100% (50% = a antiga "Forte").</summary>
        public int ChuvaQtd { get; set; }
        /// <summary>Antigo (Leve/Média/Forte): lido só para migrar para ChuvaQtd.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? ChuvaIntensidade { get; set; }
        /// <summary>Chuva: velocidade da queda (0,5 a 2).</summary>
        public double ChuvaVelocidade { get; set; } = 1;
        /// <summary>Chuva: inclinação pelo vento, em graus (-30 a 30).</summary>
        public int ChuvaVento { get; set; } = 8;
        /// <summary>Chuva: altura máxima da poça (px).</summary>
        public int ChuvaAltura { get; set; } = 40;

        /// <summary>Folhas: intensidade, 1 a 100%.</summary>
        public int FolhasQtd { get; set; } = 32;
        /// <summary>Folhas: velocidade da queda (0,5 a 2).</summary>
        public double FolhasVelocidade { get; set; } = 1;
        /// <summary>Folhas: "outono", "verde" ou "secas".</summary>
        public string FolhasPaleta { get; set; } = "outono";
        /// <summary>Folhas: algumas ficam deitadas na beira da barra.</summary>
        public bool FolhasAcumular { get; set; } = true;
        /// <summary>Folhas: com o acúmulo cheio, as folhas deitadas escorregam para trás da barra e recomeça.</summary>
        public bool FolhasEsvaziar { get; set; } = true;
        /// <summary>Folhas: altura máxima do monte de folhas deitadas (px).</summary>
        public int FolhasAltura { get; set; } = 20;

        /// <summary>Vaga-lumes: intensidade (quantos), 1 a 100%.</summary>
        public int VagalumesQtd { get; set; } = 32;
        /// <summary>Vaga-lumes: velocidade do voo (0,5 a 2).</summary>
        public double VagalumesVelocidade { get; set; } = 1;
        /// <summary>Vaga-lumes: "verde" (padrão), "dourado", "windows" (cor de destaque do Windows) ou "gelo".</summary>
        public string VagalumesCor { get; set; } = "verde";

        /// <summary>Tamanho das partículas de cada efeito, 1 a 100% (70% = o tamanho original de cada uma).</summary>
        public int NeveTamanho { get; set; } = 70;
        public int ChuvaEspessura { get; set; } = 70;
        public int FolhasTamanho { get; set; } = 70;
        public int VagalumesTamanho { get; set; } = 70;

        /// <summary>Modo leve (GPUs integradas / bateria): "auto" (padrão), "ligado" ou "desligado".</summary>
        public string ModoLeve { get; set; } = "auto";

        /// <summary>Versão das opções gravadas (para migrar só uma vez).</summary>
        public int Versao { get; set; }

        /// <summary>Pouca/Média/Muita (e Leve/Média/Forte) antigas para a nova escala de 1 a 100%.</summary>
        static int Migrar(double? antigo, double media) =>
            antigo is not double v ? 32 : v < media * 0.8 ? 18 : v < media * 1.5 ? 32 : 50;

        public void Clamp()
        {
            if (!Efeitos.Registro.ContainsKey(Efeito ?? "")) Efeito = "neve";
            if (Visibilidade is not ("todas" or "desktop")) Visibilidade = "maximizadas";
            if (NeveQtd <= 0) NeveQtd = Migrar(NeveDensidade, 1);
            if (ChuvaQtd <= 0) ChuvaQtd = Migrar(ChuvaIntensidade, 1);
            NeveDensidade = null; ChuvaIntensidade = null;
            NeveQtd = Math.Clamp(NeveQtd, 1, 100);
            ChuvaQtd = Math.Clamp(ChuvaQtd, 1, 100);
            FolhasQtd = Math.Clamp(FolhasQtd, 1, 100);
            VagalumesQtd = Math.Clamp(VagalumesQtd, 1, 100);
            // velocidade: um controle deslizante de 0,25x a 2x (as antigas Lenta/Normal/Rápida eram 0,6/1/1,6 e
            // continuam valendo como estão)
            NeveVelocidade = Math.Clamp(NeveVelocidade, 0.25, 2);
            ChuvaVelocidade = Math.Clamp(ChuvaVelocidade, 0.25, 2);
            FolhasVelocidade = Math.Clamp(FolhasVelocidade, 0.25, 2);
            VagalumesVelocidade = Math.Clamp(VagalumesVelocidade, 0.25, 2);
            NeveAltura = Math.Clamp(NeveAltura, 20, 150);
            NeveResolucao = NeveResolucao <= 0 ? 32 : Math.Clamp(NeveResolucao, 1, 128);
            ChuvaVento = Math.Clamp(ChuvaVento, -30, 30);
            ChuvaAltura = Math.Clamp(ChuvaAltura, 10, 80);
            FolhasAltura = Math.Clamp(FolhasAltura, 10, 80);
            NeveTamanho = NeveTamanho <= 0 ? 70 : Math.Min(NeveTamanho, 100);
            ChuvaEspessura = ChuvaEspessura <= 0 ? 70 : Math.Min(ChuvaEspessura, 100);
            FolhasTamanho = FolhasTamanho <= 0 ? 70 : Math.Min(FolhasTamanho, 100);
            VagalumesTamanho = VagalumesTamanho <= 0 ? 70 : Math.Min(VagalumesTamanho, 100);
            if (ModoLeve is not ("ligado" or "desligado")) ModoLeve = "auto";
            if (FolhasPaleta is not ("verde" or "secas")) FolhasPaleta = "outono";
            // v2: os vaga-lumes passaram a ser verdes por padrão
            if (Versao < 2) { VagalumesCor = "verde"; Versao = 2; }
            if (VagalumesCor is not ("dourado" or "windows" or "gelo")) VagalumesCor = "verde";
        }

        /// <summary>
        /// Multiplicador da quantidade a partir do percentual: linear, 50% = a antiga "Muita" (neve 2,4; chuva 1,8)
        /// e 100% = o dobro dela. 1% ainda solta partículas (nunca zero).
        /// </summary>
        public static double Fator(int pct, double muita) => Math.Clamp(pct, 1, 100) / 50.0 * muita * Motor.Perfil.Particulas;

        /// <summary>
        /// Escala do tamanho a partir do percentual: 70% = 1 (os tamanhos de sempre), 100% = 100/70 (~1,43x), 1% =
        /// 1/70. Quem desenha garante pelo menos 1 px no tamanho final.
        /// </summary>
        public static float Escala(int pct) => Math.Clamp(pct, 1, 100) / 70f;
    }

    public static class Settings
    {
        static string FilePath => Path.Combine(Disk.AppData("Clima"), "clima.json");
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
