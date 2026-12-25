using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// Extensão "Utilo Docs": abre fotos de documentos e PDFs escaneados, endireita, limpa, lê o texto, assina e exporta. Tudo no próprio PC.
    /// Parado de verdade: sem a janela não há linha, timer nem imagem na memória.
    /// </summary>
    public static class Entry
    {
        static UtiloDocsWindow _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "docs";
            // a regra dos 8 px (CLAUDE.md) também vale para as listas suspensas desta extensão
            Suspensa.Borda = Tokens.Respiro;
            UtiloDocsSettings.Load();
            NaBarraDeTarefas.Guardar();
        }

        public static void Stop()
        {
            _janela?.Encerrar();
            _janela = null;
            UtiloDocsSettings.Flush();
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho) e pelo ícone fixado na barra de tarefas.</summary>
        public static void Launch()
        {
            Nativas.Preparar();
            (_janela ??= new UtiloDocsWindow()).Abrir();
        }
    }
}
