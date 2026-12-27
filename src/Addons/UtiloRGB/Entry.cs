using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// Extensão "Utilo RGB": as luzes da placa-mãe, das memórias, das saídas RGB e da placa de vídeo, pelo servidor do OpenRGB (localhost:6742).
    /// Nenhum driver próprio. Com um efeito animado em uso, uma linha só manda os quadros; com uma cor que a própria peça guardou, ou sem nada
    /// escolhido, não sobra linha, timer nem conexão.
    /// </summary>
    public static class Entry
    {
        static UtiloRgbWindow _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "rgb";
            RgbProfileStorage.Load();
            NaBarraDeTarefas.Guardar();
            Suspensa.Borda = Tokens.Respiro;
            RgbEffectEngine.Iniciar();
        }

        public static void Stop()
        {
            _janela?.Encerrar();
            _janela = null;
            RgbEffectEngine.Parar();
            RgbProfileStorage.Flush();
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho) e pelo ícone fixado na barra de tarefas.</summary>
        public static void Launch() => (_janela ??= new UtiloRgbWindow()).Abrir();
    }
}
