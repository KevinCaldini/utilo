using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>
    /// Extensão "Utilo Gamepad": ver, testar e mapear controles de videogame. Só usa APIs comuns do Windows (XInput e HID), sem driver. Com a janela
    /// fechada e nenhum perfil que remapeie ou acenda a luz, não sobra linha, timer nem aparelho aberto.
    /// </summary>
    public static class Entry
    {
        static GamepadViewModel _modelo;
        static UtiloGamepadWindow _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "gamepad";
            GamepadProfileStore.Load();
            NaBarraDeTarefas.Guardar();
            Suspensa.Borda = Tokens.Respiro;
            _modelo = new GamepadViewModel();
            _modelo.Acertar();
        }

        public static void Stop()
        {
            _janela?.Encerrar(); _janela = null;
            _modelo?.Parar(); _modelo = null;
            GamepadProfileStore.Flush();
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho) e pelo ícone fixado na barra de tarefas.</summary>
        public static void Launch() => (_janela ??= new UtiloGamepadWindow(_modelo)).Abrir();
    }
}
