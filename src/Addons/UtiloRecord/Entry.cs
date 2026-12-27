using System.IO;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Extensão "Utilo Record": grava a tela, uma janela ou uma região. Quem grava é o Utilo.Record.Motor.exe, que só existe com a janela aberta,
    /// gravando ou com o replay ligado. Fora disso sobram os atalhos globais, que não custam nada parados.
    /// </summary>
    public static class Entry
    {
        static UtiloRecordWindow _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "record";
            Escolhas.Load();
            NaBarraDeTarefas.Guardar();
            Suspensa.Borda = Tokens.Respiro;
            Atalhos.Start();
        }

        public static void Stop()
        {
            Atalhos.Stop();
            _janela?.Encerrar();
            _janela = null;
            Motor.Encerrar();
            Escolhas.Flush();
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho) e pelo ícone fixado na barra de tarefas.</summary>
        public static void Launch() => (_janela ??= new UtiloRecordWindow()).Abrir();
    }
}
