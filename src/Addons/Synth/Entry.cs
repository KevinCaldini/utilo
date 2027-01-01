using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Extensão "Utilo Synth": liga um teclado MIDI (ou o mouse) a um piano que já vem pronto, a um SoundFont ou a um plugin VST3, e grava o
    /// que foi tocado. Parado de verdade: sem a janela, e sem gravar, não há teclado aberto, saída de som, linha nem programa de plugin.
    /// </summary>
    public static class Entry
    {
        static UtiloSynthWindow _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "synth";
            SynthSettings.Load();
            Suspensa.Borda = Tokens.Respiro;
            NaBarraDeTarefas.Guardar();
        }

        public static void Stop()
        {
            LessonVideo.Encerrar();
            _janela?.Encerrar();
            _janela = null;
            SynthSettings.Flush();
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho) e pelo ícone fixado na barra de tarefas.</summary>
        public static void Launch() => (_janela ??= new UtiloSynthWindow()).Abrir();
    }
}
