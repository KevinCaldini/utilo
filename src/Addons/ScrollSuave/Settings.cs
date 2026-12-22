using System;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace Utilo.Addons.ScrollSuave
{
    /// <summary>Gravado em %APPDATA%\Utilo\ScrollSuave\scrollsuave.json.</summary>
    public sealed class Config
    {
        /// <summary>Versão do formato (para migrar opções de versões anteriores).</summary>
        public int Versao { get; set; }
        /// <summary>Rolagem suave ligada no Explorador.</summary>
        public bool Ligado { get; set; } = true;
        /// <summary>"sutil", "padrao" (o mesmo das telas do Utilo) ou "suave".</summary>
        public string Sensacao { get; set; } = "padrao";
        /// <summary>Quanto anda a cada clique da roda (0,5 a 2,0 vezes o do Windows).</summary>
        public double Distancia { get; set; } = 1.0;
        /// <summary>Tempo da freada (ms): quanto maior, mais longa a inércia. Vem da sensação escolhida.</summary>
        public double Inercia { get; set; } = 55;
        public bool Lista { get; set; } = true;
        public bool Navegacao { get; set; } = true;
        public bool Paineis { get; set; } = true;
        /// <summary>Antigo "Ignorar ao segurar Ctrl": hoje Ctrl + roda sempre fica com o Windows (zoom). Mantido para ler opções antigas.</summary>
        public bool IgnorarCtrl { get; set; } = true;
        /// <summary>Painel lateral desliza por uma foto por cima da árvore (experimental); desligado, vai linha a linha.</summary>
        public bool FotoLateral { get; set; } = true;
        /// <summary>Cliques rápidos seguidos andam mais (aceleração).</summary>
        public bool Acelerar { get; set; } = true;
        /// <summary>Intensidade da aceleração (0,5 a 1,5 vezes a da sensação escolhida).</summary>
        public double Intensidade { get; set; } = 1.0;

        /// <summary>Ganho máximo da aceleração: o da sensação (Sutil 2,5×, Padrão 3×, Muito suave 3,5×) pela intensidade, até 4×.</summary>
        public double GanhoMax()
        {
            double baseMax = Sensacao switch { "sutil" => 2.5, "suave" => 3.5, _ => 3.0 };
            return Math.Clamp(1 + (baseMax - 1) * Intensidade, 1, 4);
        }

        public static double InerciaDe(string sensacao) => sensacao switch { "sutil" => 38, "suave" => 95, _ => 55 };

        public void Clamp()
        {
            if (Sensacao is not ("sutil" or "suave")) Sensacao = "padrao";
            Distancia = double.IsFinite(Distancia) ? Math.Clamp(Distancia, 0.5, 2.0) : 1.0;
            Inercia = double.IsFinite(Inercia) ? Math.Clamp(Inercia, 25, 160) : 55;
            Intensidade = double.IsFinite(Intensidade) ? Math.Clamp(Intensidade, 0.5, 1.5) : 1.0;
            if (Versao < 1) Versao = 1;
            if (Versao < 2)
            {
                // v2: as opções foram para dentro do Utilo (Meus Apps) e o "Ligada" de lá é o interruptor geral;
                // o "Ativar" próprio da extensão saiu, então ela fica ligada aqui (pausar é pelo Utilo)
                Ligado = true;
                Acelerar = true;
                Versao = 2;
            }
        }
    }

    public static class Settings
    {
        static string FilePath => Path.Combine(Disk.AppData("ScrollSuave"), "scrollsuave.json");
        static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
        static DispatcherTimer _save;

        public static Config Current { get; private set; } = new();

        public static void Load()
        {
            try
            {
                var txt = Disk.ReadWithBackup(FilePath, t => { try { return JsonSerializer.Deserialize<Config>(t, Json) != null; } catch (JsonException) { return false; } });
                if (txt != null) Current = JsonSerializer.Deserialize<Config>(txt, Json) ?? new();
            }
            catch (IOException ex) { Shell.Log("ler opções: " + ex.Message); Current = new(); }
            catch (JsonException ex) { Shell.Log("ler opções: " + ex.Message); Current = new(); }
            catch (UnauthorizedAccessException ex) { Shell.Log("ler opções: " + ex.Message); Current = new(); }
            Current.Clamp();
        }

        /// <summary>Grava pouco depois (arrastar um controle deslizante vira uma gravação só).</summary>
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
            var txt = JsonSerializer.Serialize(Current, Json);
            System.Threading.Tasks.Task.Run(() =>
            {
                try { Disk.WriteAtomic(FilePath, txt); }
                catch (IOException ex) { Shell.Log("gravar opções: " + ex.Message); }
                catch (UnauthorizedAccessException ex) { Shell.Log("gravar opções: " + ex.Message); }
            });
        }
    }
}
