using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Utilo.Addons
{
    /// <summary>
    /// As portas do som do Windows que o Utilo usa por fora do NAudio: nome, padrão, visibilidade e formato dos aparelhos.
    ///
    /// Os objetos nascem por <see cref="Activator"/>, nunca por "new" de uma classe [ComImport]: o enumerador do Windows é um só
    /// por processo, e o .NET o devolve com o tipo da primeira classe que o criou. Com duas classes diferentes, o segundo "new"
    /// estoura (InvalidCastException), e foi isso que impediu a "CABLE In 16ch" de ser desativada.
    /// </summary>
    static class SomDoWindows
    {
        public const uint ATIVO = 1, DESATIVADO = 2;   // DEVICE_STATE_*
        public const int E_ACCESSDENIED = unchecked((int)0x80070005), E_UNEXPECTED = unchecked((int)0x8000FFFF);

        public static IMMDeviceEnumerator Enumerador() => (IMMDeviceEnumerator)Criar("BCDE0395-E52F-467C-8E3D-C4579291692E");
        /// <summary>A interface que o próprio painel de Som usa. Não é documentada: só fora do processo do Utilo, ou conferindo depois.</summary>
        public static IPolicyConfig Politica() => (IPolicyConfig)Criar("870af99c-171d-4f9e-af0d-e63df40c2bc9");
        static object Criar(string clsid) => Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(clsid), true));

        // ---------------- a identidade de um aparelho ----------------

        /// <summary>PKEY_Device_DeviceDesc: o nome que "Renomear" muda. Nunca serve para reconhecer um aparelho.</summary>
        public static readonly PROPERTYKEY Nome = new() { fmtid = new("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 2 };
        /// <summary>PKEY_DeviceInterface_FriendlyName: o nome da placa, posto pelo driver ("VB-Audio Virtual Cable"). Não muda com "Renomear".</summary>
        public static readonly PROPERTYKEY Placa = new() { fmtid = new("026e516e-b814-414b-83cd-856d6fef4822"), pid = 2 };
        /// <summary>PKEY_AudioEndpoint_JackSubType: o tipo da ponta, gravado no driver.</summary>
        public static readonly PROPERTYKEY Tipo = new() { fmtid = new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), pid = 8 };
        /// <summary>PKEY_AudioEngine_DeviceFormat: o "Formato padrão" da aba Avançado.</summary>
        public static readonly PROPERTYKEY Formato = new() { fmtid = new("f19f064d-082c-4e27-bc73-6882a1bb8e4c"), pid = 0 };

        /// <summary>Os aparelhos ativos deste fluxo (0 = reprodução, 1 = captura). Quem recebe solta cada um.</summary>
        public static List<(IMMDevice Aparelho, string Id)> Ativos(IMMDeviceEnumerator en, int fluxo)
        {
            var r = new List<(IMMDevice, string)>();
            if (en.EnumAudioEndpoints(fluxo, ATIVO, out var lista) < 0) return r;
            try
            {
                Marshal.ThrowExceptionForHR(lista.GetCount(out uint n));
                for (uint i = 0; i < n; i++)
                    if (lista.Item(i, out var d) >= 0) { if (d.GetId(out var id) >= 0) r.Add((d, id)); else Marshal.ReleaseComObject(d); }
            }
            finally { Marshal.ReleaseComObject(lista); }
            return r;
        }

        public static string Texto(IMMDevice d, PROPERTYKEY k) => Ler(d, k, v => v.Texto);
        public static byte[] Bytes(IMMDevice d, PROPERTYKEY k) => Ler(d, k, v => v.Bytes);

        static T Ler<T>(IMMDevice d, PROPERTYKEY k, Func<PROPVARIANT, T> qual) where T : class
        {
            if (d.OpenPropertyStore(0 /*STGM_READ*/, out var s) < 0) return null;
            try
            {
                if (s.GetValue(ref k, out var v) < 0) return null;
                try { return qual(v); }
                finally { PropVariantClear(ref v); }
            }
            finally { Marshal.ReleaseComObject(s); }
        }

        public static uint? Estado(IMMDeviceEnumerator en, string id)
        {
            if (en.GetDevice(id, out var d) < 0 || d == null) return null;
            try { return d.GetState(out uint e) < 0 ? null : e; }
            finally { Marshal.ReleaseComObject(d); }
        }

        // ---------------- interfaces ----------------

        [StructLayout(LayoutKind.Sequential, Pack = 4)] public struct PROPERTYKEY { public Guid fmtid; public uint pid; }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROPVARIANT
        {
            public ushort vt, r1, r2, r3; public IntPtr p, q;
            const ushort VT_LPWSTR = 31, VT_BLOB = 65;
            public readonly string Texto => vt == VT_LPWSTR ? Marshal.PtrToStringUni(p) : null;
            /// <summary>Um BLOB: o tamanho e, no endereço seguinte, onde estão os bytes.</summary>
            public readonly byte[] Bytes
            {
                get
                {
                    long n = (uint)p.ToInt64();
                    if (vt != VT_BLOB || q == IntPtr.Zero || n is <= 0 or > 4096) return null;
                    var b = new byte[n];
                    Marshal.Copy(q, b, 0, b.Length);
                    return b;
                }
            }
            public static PROPVARIANT De(string t) => new() { vt = VT_LPWSTR, p = Marshal.StringToCoTaskMemUni(t) };
        }

        [DllImport("ole32.dll", ExactSpelling = true)] public static extern int PropVariantClear(ref PROPVARIANT v);

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int fluxo, uint estados, out IMMDeviceCollection lista);
            [PreserveSig] int GetDefaultAudioEndpoint(int fluxo, int papel, out IMMDevice d);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint n);
            [PreserveSig] int Item(uint i, out IMMDevice d);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDevice
        {
            void Activate();
            [PreserveSig] int OpenPropertyStore(uint modo, out IPropertyStore s);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out uint estado);
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPropertyStore
        {
            void GetCount();
            void GetAt();
            [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
            [PreserveSig] int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            [PreserveSig] int Commit();
        }

        /// <summary>
        /// IPolicyConfig (Windows 7 ao 11). A ordem dos métodos É a interface: chamar o lugar errado derruba o processo. Conferida em
        /// duas fontes públicas (Sunshine, PolicyConfig.h, e o pacote com-policy-config 0.6.0 do Rust). Depois dos três de IUnknown:
        ///   1 GetMixFormat  2 GetDeviceFormat  3 ResetDeviceFormat  4 SetDeviceFormat  5 GetProcessingPeriod  6 SetProcessingPeriod
        ///   7 GetShareMode  8 SetShareMode  9 GetPropertyValue  10 SetPropertyValue  11 SetDefaultEndpoint  12 SetEndpointVisibility
        /// </summary>
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPolicyConfig
        {
            /// <summary>1. Quem chama solta o formato com CoTaskMemFree.</summary>
            [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, out IntPtr formato);
            void M2(); void M3();
            /// <summary>4. O formato do aparelho e o da mistura (nulo: o Windows escolhe).</summary>
            [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr formato, IntPtr mistura);
            void M5(); void M6(); void M7(); void M8();
            /// <summary>9 e 10. "Efeitos": 0 = propriedades do aparelho, 1 = as dos efeitos.</summary>
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int efeitos, ref PROPERTYKEY k, out PROPVARIANT v);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int efeitos, ref PROPERTYKEY k, ref PROPVARIANT v);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int papel);
            [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visivel);
        }
    }
}
