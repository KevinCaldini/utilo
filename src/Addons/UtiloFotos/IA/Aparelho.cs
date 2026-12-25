using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Utilo.Addons.Faixas;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// O que este PC tem para a IA: placa de vídeo dedicada, integrada ou só o processador. Perguntado uma vez, fora da linha da interface; a
    /// resposta escolhe o modo do recorte de quem ainda não escolheu e aparece na gaveta da IA e em Configurações.
    /// </summary>
    static class Aparelho
    {
        public enum Forca { Processador, Integrada, Dedicada }
        static Task _procura; static Forca _forca; static string _nome; static long _mega;
        public static event Action Soube;
        /// <summary>A resposta já chegou.</summary>
        public static bool Pronto => _procura?.IsCompleted == true;

        public static void Procurar() => _procura ??= Task.Run(() =>
        {
            try { if (Placa.Melhor() is { } p && p.Serve()) { _nome = p.Nome; _mega = p.MegaBytes; _forca = p.MegaBytes >= 1800 ? Forca.Dedicada : Forca.Integrada; } }
            catch (Exception ex) when (ex is COMException or DllNotFoundException or EntryPointNotFoundException or InvalidCastException) { Falha.Registrar(ex); }
            Shell.Log($"IA: {(_nome == null ? "sem placa de vídeo com Direct3D 12" : $"{_nome}, {_mega} MB")}");
        }).ContinueWith(_ => Soube?.Invoke(), TaskScheduler.Default);

        static bool SoProcessador => UtiloFotosSettings.Valor.IA == OndeAIA.Processador;
        /// <summary>O recorte preciso pede uma placa dedicada: no processador ele demora e usa muita memória.</summary>
        public static bool Leve => UtiloFotosSettings.Valor.FundoLeve ?? (_forca != Forca.Dedicada || SoProcessador);
        public static bool Bom => _forca == Forca.Dedicada && !SoProcessador;
        public static string Nome => _nome;
        public static string Aviso =>
            !Pronto ? "Conferindo a placa de vídeo..." :
            _forca != Forca.Processador && SoProcessador ? "A IA está usando só o processador, como escolhido em Configurações. Com a placa de vídeo ela é bem mais rápida." :
            _forca == Forca.Dedicada ? "Aceleração por placa de vídeo (GPU) ativa — melhor qualidade e velocidade." :
            _forca == Forca.Integrada ? "Placa de vídeo integrada detectada — as ferramentas de fundo e apagador podem demorar mais. Uma placa de vídeo dedicada melhora muito o resultado." :
            "Apenas processador (CPU) detectado — as ferramentas de fundo e apagador podem demorar mais e o modo leve pode ter menos precisão. Uma placa de vídeo recomendada melhora muito o resultado.";
    }
}
