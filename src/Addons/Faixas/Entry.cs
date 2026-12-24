using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Extensão "Utilo Faixas": separa uma música em faixas (voz, bateria, baixo e o resto) no próprio PC e deixa ouvir, cortar, mover e
    /// baixar cada uma. Não usa nada do Utilo Sound além das peças de tela. Parado de verdade: sem a janela não há linha, timer, modelo
    /// carregado nem aparelho de som aberto.
    /// </summary>
    public static class Entry
    {
        static UtiloFaixasWindow _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "faixas";
            FaixasSettings.Load();
            NaBarraDeTarefas.Guardar();
        }

        public static void Stop()
        {
            _janela?.Encerrar();
            _janela = null;
            FaixasSettings.Flush();
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho) e pelo ícone fixado na barra de tarefas.</summary>
        public static void Launch() => (_janela ??= new UtiloFaixasWindow()).Abrir();
    }
}
