using System;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// Tira uma janela de toda captura de tela: OBS, Discord, Zoom, Meet, Ferramenta de Captura e gravações. Ela continua no monitor, e quem captura recebe o que está atrás
    /// dela. Vale por janela: nada do teleprompter pode abrir outra (lista suspensa, dica, menu), porque essa apareceria.
    /// </summary>
    static class CaptureShield
    {
        const uint WDA_MONITOR = 1, WDA_EXCLUDEFROMCAPTURE = 0x11;      // a segunda é do Windows 10 2004 em diante; a primeira deixa um retângulo preto no lugar

        /// <summary>Verdadeiro só se o próprio Windows confirmar.</summary>
        public static bool Esconder(IntPtr h) => Vale(h) || Por(h, WDA_EXCLUDEFROMCAPTURE) || Por(h, WDA_MONITOR);
        public static bool Vale(IntPtr h) => GetWindowDisplayAffinity(h, out uint a) && a is WDA_EXCLUDEFROMCAPTURE or WDA_MONITOR;
        static bool Por(IntPtr h, uint como) => SetWindowDisplayAffinity(h, como) && GetWindowDisplayAffinity(h, out uint a) && a == como;

        [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowDisplayAffinity(IntPtr h, uint como);
        [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr h, out uint como);
    }
}
