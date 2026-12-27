using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// Extensão "Utilo PDF": desenha, anota, tarja, monta formulários, organiza páginas e exporta PDF. Tudo no próprio PC.
    /// Parado de verdade: sem a janela não há linha, timer, imagem nem a pdfium na memória.
    /// </summary>
    public static class Entry
    {
        static UtiloPdfWindow _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "pdf";
            Suspensa.Borda = Tokens.Respiro;
            UtiloPdfSettings.Load();
            NaBarraDeTarefas.Guardar();
        }

        public static void Stop()
        {
            _janela?.Encerrar();
            _janela = null;
            UtiloPdfSettings.Flush();
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho) e pelo ícone fixado na barra de tarefas.</summary>
        public static void Launch() => (_janela ??= new UtiloPdfWindow()).Abrir();
    }
}
