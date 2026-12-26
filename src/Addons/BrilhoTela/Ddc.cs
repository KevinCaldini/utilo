using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>
    /// A conversa com um monitor. Cada chamada leva de 20 a 100 ms no cabo: só na linha da <see cref="Fila"/>, nunca na da interface.
    /// </summary>
    interface IDdc : IDisposable
    {
        bool Ler(byte codigo, out uint atual, out uint maximo);
        bool Escrever(byte codigo, uint valor);
        /// <summary>O texto em que o monitor diz o que sabe fazer, ou null.</summary>
        string Capacidades();
    }

    /// <summary>Os códigos do padrão (MCCS) usados aqui.</summary>
    static class Vcp
    {
        public const byte Brilho = 0x10, Contraste = 0x12, Cor = 0x14, Entrada = 0x60, Volume = 0x62;
    }

    /// <summary>DDC/CI pelo Windows (dxva2). O identificador do monitor nasce e morre aqui, na mesma linha.</summary>
    sealed class Ddc : IDdc
    {
        readonly Native.PHYSICAL_MONITOR[] _todos;
        readonly IntPtr _h;

        Ddc(Native.PHYSICAL_MONITOR[] todos, int qual) { _todos = todos; _h = todos[qual].Handle; }

        /// <summary>null: a tela saiu, ou o Windows não chega até ela por DDC/CI.</summary>
        public static IDdc De(DadosDaTela t)
        {
            if (t.Interna) return TelaInterna.Abrir();
            if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(t.Monitor, out uint n) || n == 0) return null;
            var p = new Native.PHYSICAL_MONITOR[n];
            if (!Native.GetPhysicalMonitorsFromHMONITOR(t.Monitor, n, p)) return null;
            if (t.Indice < n) return new Ddc(p, t.Indice);
            Native.DestroyPhysicalMonitors(n, p);
            return null;
        }

        public bool Ler(byte codigo, out uint atual, out uint maximo)
        {
            // um monitor ocupado (trocando de entrada, menu aberto) erra uma resposta e acerta a próxima
            for (int vez = 0; ; vez++)
            {
                if (Native.GetVCPFeatureAndVCPFeatureReply(_h, codigo, IntPtr.Zero, out atual, out maximo)) return true;
                if (vez == 2) return false;
                Thread.Sleep(50);
            }
        }

        public bool Escrever(byte codigo, uint valor) => Native.SetVCPFeature(_h, codigo, valor);

        public string Capacidades()
        {
            for (int vez = 0; vez < 3; vez++)
            {
                if (Native.GetCapabilitiesStringLength(_h, out uint n) && n is > 1 and < 65536)
                {
                    var b = new byte[n];
                    if (Native.CapabilitiesRequestAndCapabilitiesReply(_h, b, n)) return Encoding.ASCII.GetString(b).TrimEnd('\0').Trim();
                }
                Thread.Sleep(80);
            }
            return null;
        }

        public void Dispose() => Native.DestroyPhysicalMonitors((uint)_todos.Length, _todos);
    }

    /// <summary>
    /// A tela do notebook não tem DDC/CI: o brilho dela é o do Windows (o mesmo do teclado). Só o brilho.
    /// </summary>
    sealed class TelaInterna : IDdc
    {
        const uint Niveis = 0x230494, Atual = 0x230498, Mudar = 0x23049C;   // IOCTL_VIDEO_QUERY_SUPPORTED / QUERY / SET_DISPLAY_BRIGHTNESS
        readonly Microsoft.Win32.SafeHandles.SafeFileHandle _h;
        readonly byte[] _niveis;

        TelaInterna(Microsoft.Win32.SafeHandles.SafeFileHandle h, byte[] niveis) { _h = h; _niveis = niveis; }

        public static IDdc Abrir()
        {
            var h = Native.CreateFile(@"\\.\LCD", 0x80000000 | 0x40000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid) { h.Dispose(); return null; }
            var b = new byte[256];
            if (!Native.DeviceIoControl(h, Niveis, null, 0, b, b.Length, out int n, IntPtr.Zero) || n < 2) { h.Dispose(); return null; }
            Array.Resize(ref b, n); Array.Sort(b);
            return new TelaInterna(h, b);
        }

        public bool Ler(byte codigo, out uint atual, out uint maximo)
        {
            atual = 0; maximo = 100;
            if (codigo != Vcp.Brilho) return false;
            var b = new byte[3];    // de onde vale (tomada, bateria), brilho na tomada, brilho na bateria
            if (!Native.DeviceIoControl(_h, Atual, null, 0, b, 3, out int n, IntPtr.Zero) || n < 3) return false;
            atual = b[0] == 2 ? b[2] : b[1];
            return true;
        }

        public bool Escrever(byte codigo, uint valor)
        {
            if (codigo != Vcp.Brilho) return false;
            // só os degraus que o aparelho tem: o mais próximo
            byte melhor = _niveis[0];
            foreach (var n in _niveis) if (Math.Abs(n - (int)valor) < Math.Abs(melhor - (int)valor)) melhor = n;
            return Native.DeviceIoControl(_h, Mudar, new byte[] { 3, melhor, melhor }, 3, null, 0, out _, IntPtr.Zero);
        }

        public string Capacidades() => null;
        public void Dispose() => _h.Dispose();
    }
}
