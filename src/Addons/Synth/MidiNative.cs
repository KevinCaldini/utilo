using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// As entradas MIDI do Windows (winmm). É uma lista à parte da de som: só entra nela quem tem porta MIDI, então microfone, webcam e fone
    /// nunca aparecem aqui.
    /// </summary>
    static unsafe class MidiNative
    {
        public const uint EmUso = 4 /*MMSYSERR_ALLOCATED*/;

        /// <summary>Quem recebe cada mensagem, na linha do driver. Não pode demorar nem criar nada.</summary>
        public static Action<uint> Chegou;

        /// <summary>
        /// Tem de ser a primeira chamada: com os Serviços MIDI do Windows 11 (24H2 em diante), abrir uma porta antes de contar devolve
        /// "aparelho inexistente". Contar também refaz a lista depois de ligar ou tirar um teclado.
        /// </summary>
        public static uint Quantos() => midiInGetNumDevs();

        public static string Nome(uint i)
        {
            MIDIINCAPSW c = default;
            return midiInGetDevCapsW((nint)i, &c, (uint)sizeof(MIDIINCAPSW)) == 0 ? new string(c.szPname).Trim() : null;
        }

        /// <summary>O endereço do aparelho no Windows, que continua o mesmo entre uma ligação e outra (nulo: a porta não diz).</summary>
        public static string Endereco(uint i)
        {
            uint bytes = 0;
            if (midiInMessage((nint)i, 0x80D /*DRV_QUERYDEVICEINTERFACESIZE*/, (nint)(&bytes), 0) != 0 || bytes < 4 || bytes > 4096) return null;
            var b = new char[bytes / 2 + 1];
            fixed (char* p = b) return midiInMessage((nint)i, 0x80C /*DRV_QUERYDEVICEINTERFACE*/, (nint)p, (nint)bytes) == 0 ? new string(p) : null;
        }

        public static uint Abrir(uint i, out nint h)
        {
            nint x = 0;
            uint r = midiInOpen(&x, i, (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint, void>)&Aviso, 0, 0x30000 /*CALLBACK_FUNCTION*/);
            if (r == 0 && (r = midiInStart(x)) != 0) { midiInClose(x); x = 0; }
            h = x;
            return r;
        }

        public static void Fechar(nint h) { midiInStop(h); midiInReset(h); midiInClose(h); }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static void Aviso(nint h, uint oque, nint dono, nint p1, nint p2)
        {
            if (oque is 0x3C3 /*MIM_DATA*/ or 0x3CC /*MIM_MOREDATA*/) Chegou?.Invoke((uint)p1);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct MIDIINCAPSW { public ushort wMid, wPid; public uint vDriverVersion; public fixed char szPname[32]; public uint dwSupport; }

        [DllImport("winmm.dll")] static extern uint midiInGetNumDevs();
        [DllImport("winmm.dll")] static extern uint midiInGetDevCapsW(nint i, MIDIINCAPSW* c, uint n);
        [DllImport("winmm.dll")] static extern uint midiInMessage(nint h, uint m, nint a, nint b);
        [DllImport("winmm.dll")] static extern uint midiInOpen(nint* h, uint i, nint aviso, nint dono, uint opcoes);
        [DllImport("winmm.dll")] static extern uint midiInStart(nint h);
        [DllImport("winmm.dll")] static extern uint midiInStop(nint h);
        [DllImport("winmm.dll")] static extern uint midiInReset(nint h);
        [DllImport("winmm.dll")] static extern uint midiInClose(nint h);
    }
}
