using System;
using System.Runtime;
using System.Runtime.InteropServices;

namespace Utilo
{
    /// <summary>
    /// Devolve memória ao Windows quando nada está na tela: junta o lixo (compactando as imagens grandes) e tira
    /// da memória física as páginas que ninguém está usando. Chamado quando a janela principal dorme e quando uma
    /// tela cheia de uma extensão (Tela de Descanso) some. Nunca durante uma animação.
    /// </summary>
    static class Memoria
    {
        static DateTime _ultima;

        public static void Aliviar()
        {
            if ((DateTime.UtcNow - _ultima).TotalSeconds < 10) return;
            _ultima = DateTime.UtcNow;
            try
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Forced, true, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(2, GCCollectionMode.Forced, true, true);
                using var p = System.Diagnostics.Process.GetCurrentProcess();
                SetProcessWorkingSetSize(p.Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch (Exception ex) { Log.Write("memória: " + ex.Message); }
        }

        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr h, IntPtr min, IntPtr max);
    }
}
