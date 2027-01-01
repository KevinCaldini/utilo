using System;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Moldura
{
    /// <summary>
    /// Quando não vale a pena fotografar o papel de parede animado: Windows bloqueado, tela apagada ou PC na bateria (ou com a
    /// economia de energia ligada). Os avisos chegam na janela escondida da moldura; nada é consultado de tempos em tempos.
    /// </summary>
    static class Pausa
    {
        static readonly Guid TelaDoConsole = new("6fe69556-704a-47a0-8f24-c28d936fda47"); // GUID_CONSOLE_DISPLAY_STATE
        static IntPtr _janela, _avisoTela;
        static bool _sessao, _bloqueado, _telaApagada;

        /// <summary>Ninguém está vendo a tela.</summary>
        public static bool Escuro => _bloqueado || _telaApagada;
        public static bool Economia { get; private set; }
        /// <summary>O PC está indo dormir (até o aviso de que acordou).</summary>
        public static bool Dormindo { get; private set; }
        public static bool Ativa => Escuro || Economia;

        public static void Ligar(IntPtr janela)
        {
            _janela = janela;
            _bloqueado = _telaApagada = Dormindo = false;
            Economia = NaBateria();
            _sessao = WTSRegisterSessionNotification(janela, 0 /*NOTIFY_FOR_THIS_SESSION*/);
            if (!_sessao) Shell.Log("aviso de bloqueio: " + Marshal.GetLastWin32Error());
            var tela = TelaDoConsole;
            _avisoTela = RegisterPowerSettingNotification(janela, ref tela, 0 /*DEVICE_NOTIFY_WINDOW_HANDLE*/);
            if (_avisoTela == IntPtr.Zero) Shell.Log("aviso de tela apagada: " + Marshal.GetLastWin32Error());
        }

        /// <summary>Antes de a janela ser destruída.</summary>
        public static void Desligar()
        {
            if (_avisoTela != IntPtr.Zero) { UnregisterPowerSettingNotification(_avisoTela); _avisoTela = IntPtr.Zero; }
            if (_sessao) { WTSUnRegisterSessionNotification(_janela); _sessao = false; }
            _janela = IntPtr.Zero;
            _bloqueado = _telaApagada = Economia = Dormindo = false;
        }

        /// <summary>Olha uma mensagem da janela escondida. Devolve se o estado mudou.</summary>
        public static bool Mensagem(int msg, IntPtr w, IntPtr l)
        {
            var antes = (_bloqueado, _telaApagada, Economia);
            if (msg == 0x02B1 /*WM_WTSSESSION_CHANGE*/)
            {
                int ev = (int)(long)w;
                if (ev == 7 /*WTS_SESSION_LOCK*/) _bloqueado = true;
                else if (ev is 8 /*UNLOCK*/ or 1 /*CONSOLE_CONNECT*/ or 3 /*REMOTE_CONNECT*/) _bloqueado = false;
            }
            else if (msg == 0x0218 /*WM_POWERBROADCAST*/)
            {
                int ev = (int)(long)w;
                if (ev == 0x04 /*PBT_APMSUSPEND*/) Dormindo = true;
                else if (ev is 0x07 /*PBT_APMRESUMESUSPEND*/ or 0x12 /*PBT_APMRESUMEAUTOMATIC*/) Dormindo = false;
                if (ev == 0x8013 /*PBT_POWERSETTINGCHANGE*/ && l != IntPtr.Zero)
                {
                    // POWERBROADCAST_SETTING: Guid (16), DataLength (4), Data (0 = apagada, 1 = acesa, 2 = esmaecida)
                    if (Marshal.PtrToStructure<Guid>(l) == TelaDoConsole) _telaApagada = Marshal.ReadInt32(l, 20) == 0;
                }
                else if (ev is 0x0A /*PBT_APMPOWERSTATUSCHANGE*/ or 0x12 /*PBT_APMRESUMEAUTOMATIC*/) Economia = NaBateria();
            }
            return antes != (_bloqueado, _telaApagada, Economia);
        }

        static bool NaBateria() => GetSystemPowerStatus(out var s) && (s.ACLineStatus == 0 || s.SystemStatusFlag == 1 /*economia de energia*/);

        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
        [DllImport("wtsapi32.dll", SetLastError = true)] static extern bool WTSRegisterSessionNotification(IntPtr h, int flags);
        [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(IntPtr h);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid setting, int flags);
        [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr h);
    }
}
