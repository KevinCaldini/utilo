using Utilo.Addons.Sound;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// Extensão "Teletexto": roteiros em pastas, um editor por linhas e o teleprompter que flutua embaixo da webcam sem aparecer em gravações e transmissões.
    /// Parada de verdade: sem a janela e sem o teleprompter não há relógio, linha nem microfone aberto.
    /// </summary>
    public static class Entry
    {
        static TeletextoWindow _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "teletexto";
            TeletextoStore.Load();
            NaBarraDeTarefas.Guardar();
        }

        public static void Stop()
        {
            _janela?.Encerrar();
            _janela = null;
            TeletextoStore.Descarregar();
        }

        /// <summary>Acionado pela janela do Utilo (menu rápido, Meus Apps ou favorito) e pelo ícone fixado na barra de tarefas.</summary>
        public static void Launch() => (_janela ??= new TeletextoWindow()).Abrir();
    }
}
