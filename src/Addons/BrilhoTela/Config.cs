using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>O que se guarda de cada tela, pela identidade dela: continua valendo quando ela sai e volta.</summary>
    public sealed class ConfigDaTela
    {
        public string Nome { get; set; }
        /// <summary>"auto" ou um <see cref="BrilhoTela.Tipo"/> escolhido pela pessoa.</summary>
        public string Tipo { get; set; } = "auto";
        /// <summary>O brilho feito pelo Windows (tela sem DDC/CI). O da tela que aceita fica nela mesma.</summary>
        public int BrilhoPeloWindows { get; set; } = 100;
        public string Temperatura { get; set; } = "neutro";
        /// <summary>A temperatura é feita pelo Windows: precisa ser posta de novo a cada abertura.</summary>
        public bool CorPeloWindows { get; set; }
        /// <summary>O brilho e a temperatura desta tela valem para as outras.</summary>
        public bool Vinculada { get; set; }
        /// <summary>Entrada (o código dela, "proxima" ou "anterior") e o atalho ("mods:tecla").</summary>
        public Dictionary<string, string> Atalhos { get; set; } = new();
        /// <summary>O que o monitor disse que sabe fazer: a pergunta leva segundos, a resposta não muda.</summary>
        public string Capacidades { get; set; }
        /// <summary>Como a tela estava antes do Utilo mexer: é para onde o "Restaurar padrões" volta.</summary>
        public int? BrilhoDeAntes { get; set; }
        public int? ContrasteDeAntes { get; set; }
        public int? CorDeAntes { get; set; }
    }

    /// <summary>Gravado em %APPDATA%\Utilo\BrilhoTela\config.json.</summary>
    public sealed class Config
    {
        public int Versao { get; set; } = 1;
        /// <summary>"auto" (segue o Windows), "claro" ou "escuro".</summary>
        public string Tema { get; set; } = "auto";
        /// <summary>A cor da tela está mudada pelo Windows agora. Se o Utilo cair assim, a próxima abertura sabe que a rampa não é a da pessoa.</summary>
        public bool RampaMudada { get; set; }
        public Dictionary<string, ConfigDaTela> Telas { get; set; } = new();

        public ConfigDaTela De(string id)
        {
            if (!Telas.TryGetValue(id, out var t)) Telas[id] = t = new();
            return t;
        }

        public void Acertar()
        {
            Versao = 1;
            if (Tema is not ("claro" or "escuro")) Tema = "auto";
            Telas ??= new();
            var usados = new HashSet<string>();
            foreach (var id in new List<string>(Telas.Keys))
            {
                var t = Telas[id] ??= new();
                if (t.Tipo != "auto" && !Enum.TryParse<Tipo>(t.Tipo, out _)) t.Tipo = "auto";
                t.BrilhoPeloWindows = Math.Clamp(t.BrilhoPeloWindows, 0, 100);
                t.Temperatura = BrilhoTela.Temperatura.De(t.Temperatura).Id;
                t.Atalhos ??= new();
                // até dezembro de 2026 duas telas podiam ter o mesmo atalho: fica o da primeira
                foreach (var (acao, teclas) in new List<KeyValuePair<string, string>>(t.Atalhos)) if (!usados.Add(teclas)) t.Atalhos.Remove(acao);
            }
        }
    }

    static class Settings
    {
        static string Arquivo => Path.Combine(Disk.AppData("BrilhoTela"), "config.json");
        static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
        static DispatcherTimer _depois;

        public static Config Atual { get; private set; } = new();

        public static void Ler()
        {
            Atual = Disk.Load<Config>(Arquivo, Json) ?? new();
            Atual.Acertar();
        }

        /// <summary>Grava pouco depois: arrastar a régua vira uma gravação só.</summary>
        public static void Mudou()
        {
            if (_depois == null)
            {
                _depois = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                _depois.Tick += (_, __) => Gravar();
            }
            _depois.Stop(); _depois.Start();
        }

        public static void Gravar()
        {
            if (_depois is not { IsEnabled: true }) return;
            _depois.Stop();
            try { Disk.WriteAtomic(Arquivo, JsonSerializer.Serialize(Atual, Json)); }
            catch (Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }
    }
}
