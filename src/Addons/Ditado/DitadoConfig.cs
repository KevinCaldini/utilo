using System;
using System.IO;

namespace Utilo.Addons.Ditado
{
    /// <summary>%APPDATA%\Utilo\Ditado\ditado.json. O atalho não fica aqui: quem o guarda é o Utilo, como o de toda extensão.</summary>
    public sealed class Config
    {
        public int Versao { get; set; } = 1;
        /// <summary>Segurar a tecla para falar, em vez de apertar para ligar e desligar.</summary>
        public bool Segurar { get; set; }
        /// <summary>Texto sem vírgulas, pontos e maiúsculas de começo de frase.</summary>
        public bool Direto { get; set; }
        /// <summary>Nulo: o microfone padrão do Windows.</summary>
        public string Microfone { get; set; }

        static string Arquivo => Path.Combine(Disk.AppData("Ditado"), "ditado.json");
        internal static Config Agora { get; private set; } = new();

        internal static void Ler() => Agora = Disk.Load<Config>(Arquivo) ?? new();

        internal static void Gravar()
        {
            try { Disk.WriteAtomic(Arquivo, System.Text.Json.JsonSerializer.Serialize(Agora)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        }
    }
}
