namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Extensão "Utilo Sound": mixer de áudio no espaço do usuário (WASAPI), sem driver próprio nem administrador.
    /// Microfones, programas e arquivos passam por efeitos e vão para as saídas e, pelo VB-CABLE (se instalado), para o
    /// microfone virtual. Parado de verdade: sem o painel aberto e sem nada roteado, não há linha nem aparelho aberto.
    /// </summary>
    public static class Entry
    {
        static UtiloSoundPopup _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "sound";
            Store.Load();
            NaBarraDeTarefas.Guardar();
            Motor.Mudou += FixarPadrao;
            Motor.Ligar();
            // o que estava indo para o microfone virtual ou sendo monitorado continua valendo depois de reiniciar o PC
            Motor.Visivel = false;
            Motor.Aplicar(Store.Mesa);
        }

        public static void Stop()
        {
            _janela?.Encerrar();
            _janela = null;
            Motor.Mudou -= FixarPadrao;
            Motor.Parar();
            Store.Flush();
        }

        /// <summary>Assim que o Windows diz quais aparelhos existem, os "Padrão do Windows" guardados viram o aparelho de verdade.</summary>
        static void FixarPadrao()
        {
            if (!Store.Mesa.FixarPadrao(Motor.Catalogo)) return;
            Motor.Aplicar(Store.Mesa);
            Store.Touch();
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho).</summary>
        public static void Launch() => (_janela ??= new UtiloSoundPopup()).Abrir();
    }
}
