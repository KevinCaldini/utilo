using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Utilo.Addons.Gamepad
{
    /// <summary>O que o Utilo Gamepad usa do Windows: XInput, HID, aviso de aparelhos, relógio e envio de teclas. Nada disso precisa de driver ou de administrador.</summary>
    static unsafe class GamepadNative
    {
        // ---------------- XInput ----------------

        [StructLayout(LayoutKind.Sequential)] public struct XEstado { public uint Pacote; public ushort Botoes; public byte Lt, Rt; public short Lx, Ly, Rx, Ry; }
        [StructLayout(LayoutKind.Sequential)] public struct XVibracao { public ushort Forte, Fraco; }
        [StructLayout(LayoutKind.Sequential)] public struct XBateria { public byte Tipo, Nivel; }
        [StructLayout(LayoutKind.Sequential)] public struct XCapacidades { public byte Tipo, Subtipo; public ushort Opcoes; public fixed byte Resto[16]; public ushort Vid, Pid, Versao, R1; public uint R2; }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XEstado e);
        // a mesma leitura, com o botão Xbox; sai por número, sem nome, e é a que o Steam e a SDL usam
        [DllImport("xinput1_4.dll", EntryPoint = "#100")] static extern int XInputGetStateEx(int i, out XEstado e);
        [DllImport("xinput1_4.dll", EntryPoint = "#108")] static extern int XInputGetCapabilitiesEx(int um, int i, int opcoes, out XCapacidades c);
        [DllImport("xinput1_4.dll")] static extern int XInputSetState(int i, ref XVibracao v);
        [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(int i, byte tipo, out XBateria b);

        static bool _semGuia, _semModelo;
        /// <summary>Falso: não há controle neste lugar (0 a 3).</summary>
        public static bool XLer(int i, out XEstado e)
        {
            if (!_semGuia)
                try { return XInputGetStateEx(i, out e) == 0; }
                catch (EntryPointNotFoundException) { _semGuia = true; }
            return XInputGetState(i, out e) == 0;
        }
        public static bool XModelo(int i, out XCapacidades c)
        {
            c = default;
            if (_semModelo) return false;
            try { return XInputGetCapabilitiesEx(1, i, 0, out c) == 0; }
            catch (EntryPointNotFoundException) { _semModelo = true; return false; }
        }
        public static bool XVibrar(int i, double forte, double fraco) { var v = new XVibracao { Forte = (ushort)(Math.Clamp(forte, 0, 1) * 65535), Fraco = (ushort)(Math.Clamp(fraco, 0, 1) * 65535) }; return XInputSetState(i, ref v) == 0; }
        public static bool XEnergia(int i, out XBateria b) => XInputGetBatteryInformation(i, 0, out b) == 0;

        // ---------------- HID ----------------

        [StructLayout(LayoutKind.Sequential)] public struct HidAtributos { public int Tamanho; public ushort Vid, Pid, Versao; }
        [StructLayout(LayoutKind.Sequential)]
        public struct HidCaps
        {
            public ushort Uso, Pagina, Entrada, Saida, Recurso;
            public fixed ushort Reservado[17];
            public ushort Nos, BotoesEntrada, ValoresEntrada, DadosEntrada, BotoesSaida, ValoresSaida, DadosSaida, BotoesRecurso, ValoresRecurso, DadosRecurso;
        }
        /// <summary>HIDP_VALUE_CAPS: 72 bytes. "De" e "Ate" são a faixa de usos (ou o mesmo uso duas vezes).</summary>
        [StructLayout(LayoutKind.Explicit, Size = 72)]
        public struct HidValor
        {
            [FieldOffset(0)] public ushort Pagina;
            [FieldOffset(2)] public byte Relatorio;
            [FieldOffset(12)] public byte EhFaixa;
            [FieldOffset(18)] public ushort Bits;
            [FieldOffset(40)] public int Min;
            [FieldOffset(44)] public int Max;
            [FieldOffset(56)] public ushort De;
            [FieldOffset(58)] public ushort Ate;
        }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_GetAttributes(SafeFileHandle h, ref HidAtributos a);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetProductString(SafeFileHandle h, char* t, int bytes);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_GetFeature(SafeFileHandle h, byte[] r, int n);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_SetNumInputBuffers(SafeFileHandle h, int n);
        public const int HidOk = 0x00110000;
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr p, out HidCaps c);
        [DllImport("hid.dll")] public static extern int HidP_GetValueCaps(int tipo, [Out] HidValor[] v, ref ushort n, IntPtr p);
        [DllImport("hid.dll")] public static extern int HidP_GetUsages(int tipo, ushort pagina, ushort no, ushort* usos, ref int n, IntPtr p, byte* r, int tam);
        [DllImport("hid.dll")] public static extern int HidP_GetUsageValue(int tipo, ushort pagina, ushort no, ushort uso, out int valor, IntPtr p, byte* r, int tam);

        public static string Produto(SafeFileHandle h)
        {
            var t = stackalloc char[128];
            return HidD_GetProductString(h, t, 254) ? new string(t).Trim() : null;
        }

        // ---------------- lista e aviso de aparelhos ----------------

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out int n, ref Guid g, string id, int opcoes);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid g, string id, [Out] char[] t, int n, int opcoes);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate int Aviso(IntPtr aviso, IntPtr contexto, int acao, IntPtr dados, int tam);
        [StructLayout(LayoutKind.Explicit, Size = 416)] struct Filtro { [FieldOffset(0)] public int Tamanho; [FieldOffset(4)] public int Opcoes; [FieldOffset(8)] public int Tipo; [FieldOffset(12)] public int R; [FieldOffset(16)] public Guid Classe; }
        [DllImport("cfgmgr32.dll")] static extern int CM_Register_Notification(ref Filtro f, IntPtr contexto, Aviso a, out IntPtr h);
        [DllImport("cfgmgr32.dll")] public static extern int CM_Unregister_Notification(IntPtr h);

        /// <summary>Os caminhos de todos os aparelhos HID ligados agora.</summary>
        public static string[] Aparelhos()
        {
            HidD_GetHidGuid(out var g);
            for (int vez = 0; vez < 4; vez++)
            {
                if (CM_Get_Device_Interface_List_SizeW(out int n, ref g, null, 0) != 0 || n < 2) return [];
                var t = new char[n];
                int r = CM_Get_Device_Interface_ListW(ref g, null, t, n, 0);
                if (r == 0) return new string(t).Split('\0', StringSplitOptions.RemoveEmptyEntries);
                if (r != 0x1A /*CR_BUFFER_SMALL: entrou outro no meio*/) return [];
            }
            return [];
        }

        /// <summary>O Windows avisa quando um HID entra ou sai, também sem janela. Zero: não deu para registrar.</summary>
        public static IntPtr Avisar(Aviso a)
        {
            var f = new Filtro { Tamanho = 416 };
            HidD_GetHidGuid(out f.Classe);
            try { return CM_Register_Notification(ref f, IntPtr.Zero, a, out var h) == 0 ? h : IntPtr.Zero; }
            catch (EntryPointNotFoundException) { return IntPtr.Zero; }
        }

        // ---------------- arquivo, espera e relógio ----------------

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string nome, uint acesso, int partilha, IntPtr s, int criar, int opcoes, IntPtr m);
        public static SafeFileHandle Abrir(string caminho, bool escrever) => CreateFileW(caminho, escrever ? 0xC0000000u : 0x80000000u, 3, IntPtr.Zero, 3, 0x40000000 /*FILE_FLAG_OVERLAPPED*/, IntPtr.Zero);
        /// <summary>Só para perguntar quem é: funciona também com o aparelho preso por outro programa.</summary>
        public static SafeFileHandle Espiar(string caminho) => CreateFileW(caminho, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);

        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool ReadFile(SafeFileHandle h, byte* b, int n, int* lidos, NativeOverlapped2* o);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool WriteFile(SafeFileHandle h, byte* b, int n, int* escritos, NativeOverlapped2* o);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GetOverlappedResult(SafeFileHandle h, NativeOverlapped2* o, out int n, bool espera);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool CancelIoEx(SafeFileHandle h, NativeOverlapped2* o);
        [StructLayout(LayoutKind.Sequential)] public struct NativeOverlapped2 { public IntPtr Interno, InternoAlto; public long Lugar; public IntPtr Evento; }
        [DllImport("kernel32.dll")] public static extern int WaitForMultipleObjects(int n, IntPtr* h, bool todos, int ms);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerExW(IntPtr s, string nome, int opcoes, int acesso);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr h, ref long quando, int periodo, IntPtr f, IntPtr a, bool acorda);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);

        /// <summary>Um relógio que bate a cada "ms". O de alta resolução existe desde o Windows 10 1803; sem ele, vale o comum.</summary>
        public static IntPtr Relogio(int ms)
        {
            var h = CreateWaitableTimerExW(IntPtr.Zero, null, 2, 0x1F0003);
            if (h == IntPtr.Zero) h = CreateWaitableTimerExW(IntPtr.Zero, null, 0, 0x1F0003);
            long ja = -ms * 10000L;
            if (h != IntPtr.Zero) SetWaitableTimer(h, ref ja, ms, IntPtr.Zero, IntPtr.Zero, false);
            return h;
        }

        // ---------------- enviar teclas e mouse ----------------

        [StructLayout(LayoutKind.Explicit, Size = 40)]
        public struct Entrada
        {
            [FieldOffset(0)] public int Tipo;       // 0 mouse, 1 teclado
            [FieldOffset(8)] public ushort Vk; [FieldOffset(10)] public ushort Scan; [FieldOffset(12)] public int OpcoesDoTeclado;
            [FieldOffset(8)] public int Dx; [FieldOffset(12)] public int Dy; [FieldOffset(16)] public int Dado; [FieldOffset(20)] public int OpcoesDoMouse;
        }
        [DllImport("user32.dll", SetLastError = true)] public static extern int SendInput(int n, Entrada* e, int tam);
        [DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint c, uint tipo);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetKeyNameTextW(int l, [Out] char[] t, int n);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();

        /// <summary>O código físico da tecla (nos 8 bits de baixo) e se ela é das estendidas. Jogos costumam ler só este.</summary>
        public static (ushort Scan, bool Estendida) Fisica(int vk)
        {
            uint s = MapVirtualKeyW((uint)vk, 4 /*MAPVK_VK_TO_VSC_EX*/);
            return ((ushort)(s & 0xFF), (s >> 8) is 0xE0 or 0xE1 || vk is >= 0x21 and <= 0x28 or 0x2D or 0x2E or 0x5B or 0x5C or 0x5D or 0x6F or 0x90 or 0xA3 or 0xA5 or (>= 0xA6 and <= 0xB7));
        }

        /// <summary>O nome da tecla no teclado do Windows, quando ele dá um.</summary>
        public static string NomeDaTecla(int vk)
        {
            var (s, e) = Fisica(vk);
            if (s == 0) return null;
            var t = new char[64];
            int n = GetKeyNameTextW(s << 16 | (e ? 1 << 24 : 0), t, t.Length);
            return n > 0 ? new string(t, 0, n) : null;
        }
    }
}
