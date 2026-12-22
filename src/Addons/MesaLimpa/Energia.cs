using System;
using System.Runtime.InteropServices;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// Energia e bloqueio do Windows para a Tela de Descanso: lê o tempo do Windows para desligar a tela (como
    /// referência do bloqueio), segura a tela acordada só enquanto a Tela de Descanso espera o bloqueio e chama o
    /// bloqueio de verdade do Windows (LockWorkStation). Nada de tela de senha própria nem de desenhar sobre o bloqueio.
    /// </summary>
    static class Energia
    {
        const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x1, ES_DISPLAY_REQUIRED = 0x2;
        static readonly Guid VideoSubgrupo = new("7516b95f-f776-4464-8c53-06167f40cc99");
        static readonly Guid VideoDesligar = new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
        public const int Padrao = 20 * 60;

        static bool _acordado;

        /// <summary>
        /// Em quanto tempo o Windows desliga a tela no plano de energia atual (na tomada ou na bateria, conforme agora),
        /// em segundos. Sem leitura (ou "nunca"): 20 min.
        /// </summary>
        public static int TempoDoWindows()
        {
            try
            {
                if (PowerGetActiveScheme(IntPtr.Zero, out var p) != 0 || p == IntPtr.Zero) return Padrao;
                try
                {
                    var plano = Marshal.PtrToStructure<Guid>(p);
                    var sub = VideoSubgrupo; var set = VideoDesligar;
                    bool bateria = System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline;
                    uint v;
                    uint r = bateria ? PowerReadDCValueIndex(IntPtr.Zero, ref plano, ref sub, ref set, out v)
                                     : PowerReadACValueIndex(IntPtr.Zero, ref plano, ref sub, ref set, out v);
                    if (r != 0 || v == 0) return Padrao;
                    return (int)Math.Clamp(v, 60u, 120u * 60);
                }
                finally { LocalFree(p); }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
            {
                global::Utilo.Addons.Falha.Registrar(ex);
                return Padrao;
            }
        }

        /// <summary>Enquanto a Tela de Descanso espera o bloqueio: o PC não dorme antes da hora. tela: segura também a
        /// tela acesa (só sem o protetor de tela, porque segurar a tela impede o Windows de abrir o protetor).</summary>
        public static void ManterAcordado(bool tela)
        {
            if (_acordado) return;
            _acordado = SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | (tela ? ES_DISPLAY_REQUIRED : 0)) != 0;
        }

        /// <summary>Devolve ao normal (saiu, desligou, bloqueou ou o Utilo está fechando).</summary>
        public static void Liberar()
        {
            if (!_acordado) return;
            _acordado = false;
            SetThreadExecutionState(ES_CONTINUOUS);
        }

        /// <summary>O bloqueio de verdade do Windows (a tela de senha é a do próprio Windows).</summary>
        public static bool Bloquear()
        {
            Liberar();
            if (LockWorkStation()) return true;
            Shell.Log("bloquear o Windows: " + Marshal.GetLastWin32Error());
            return false;
        }

        public static void AbrirConfiguracoes()
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:powersleep") { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
        }

        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        [DllImport("user32.dll", SetLastError = true)] static extern bool LockWorkStation();
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    }
}
