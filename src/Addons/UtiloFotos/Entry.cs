using System;
using System.IO;
using System.Threading.Tasks;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Extensão "Utilo Fotos": edita fotos em camadas, sem mexer no arquivo original. Tudo no próprio PC.
    /// Parado de verdade: sem a janela não há linha, timer, foto nem IA na memória.
    /// </summary>
    public static class Entry
    {
        static UtiloFotosWindow _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "fotos";
            Suspensa.Borda = Tokens.Respiro;
            UtiloFotosSettings.Load();
            NaBarraDeTarefas.Guardar();
            LutStore.Ligar(Path.Combine(Disk.AppData("UtiloFotos"), "luts"));
            ImageCodecs.PeloWindows = WindowsCodecs.Abrir;
            // cópias das fotos de um projeto que não terminou (queda de energia, Utilo encerrado à força)
            Task.Run(UtiloFotosSettings.LimparSessoes);
        }

        public static void Stop()
        {
            _janela?.Encerrar();
            _janela = null;
            UtiloFotosSettings.Flush();
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho) e pelo ícone fixado na barra de tarefas.</summary>
        public static void Launch() { Nativas.Preparar(); (_janela ??= new UtiloFotosWindow()).Abrir(); }
    }
}
