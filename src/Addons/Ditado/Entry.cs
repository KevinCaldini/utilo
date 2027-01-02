using System;
using System.Windows;

namespace Utilo.Addons.Ditado
{
    /// <summary>
    /// Extensão "Ditado": fala e o texto aparece na caixa em que a pessoa está escrevendo. Não tem painel: o item do menu rápido e o atalho ligam e
    /// desligam o microfone, e as opções ficam na tela dela em Meus Apps (<see cref="Embed"/>).
    /// </summary>
    public static class Entry
    {
        static DitadoService _ditado;

        public static void Start(string dir)
        {
            Shell.LogName = "ditado";
            Config.Ler();
            _ditado = new DitadoService();
        }

        public static void Stop()
        {
            DitadoModelo.Cancelar();
            _ditado?.Dispose(); _ditado = null;
        }

        /// <summary>O clique no menu rápido, nos favoritos ou em Meus Apps.</summary>
        public static void Launch() => _ditado?.Clique();

        /// <summary>O atalho de teclado. "apertada" diz se a tecla ainda está apertada. Com este método, a caixa do atalho fica junto das opções, em <see cref="Embed"/>.</summary>
        public static void Atalho(Func<bool> apertada) => _ditado?.Atalho(apertada);

        public static FrameworkElement Embed() => new DitadoView();
    }
}
