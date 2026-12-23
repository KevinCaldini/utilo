using System;
using System.Runtime.InteropServices;

namespace Utilo.Addons
{
    /// <summary>
    /// O aparelho de som padrão do Windows: ler (interface documentada) e trocar (a que o próprio painel de Som usa, sem
    /// administrador). Sempre fora da linha da interface. Só muda a escolha do Windows: nunca o volume nem o mudo de ninguém.
    /// </summary>
    public static class AparelhoPadrao
    {
        // EDataFlow e ERole do Windows
        public const int Saida = 0, Microfone = 1;
        public const int Geral = 0, Midia = 1, Chamadas = 2;

        /// <summary>O id do aparelho padrão (nulo: nenhum).</summary>
        public static string Ler(int fluxo, int papel)
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            try
            {
                if (en.GetDefaultAudioEndpoint(fluxo, papel, out var d) != 0 || d == null) return null;
                try { return d.GetId(out var id) == 0 ? id : null; }
                finally { Marshal.ReleaseComObject(d); }
            }
            finally { Marshal.ReleaseComObject(en); }
        }

        /// <summary>Troca o padrão deste papel. Falso: o Windows não deixou (a interface não é documentada e pode mudar).</summary>
        public static bool Trocar(string id, int papel)
        {
            object cliente = null;
            try
            {
                cliente = new PolicyConfigClient();
                int r = ((IPolicyConfig)cliente).SetDefaultEndpoint(id, papel);
                if (r != 0) Falha.Registrar(new COMException("aparelho padrão: o Windows recusou a troca", r));
                return r == 0;
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException) { Falha.Registrar(ex); return false; }
            finally { if (cliente != null) Marshal.ReleaseComObject(cliente); }
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }
        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigClient { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints();
            [PreserveSig] int GetDefaultAudioEndpoint(int fluxo, int papel, out IMMDevice aparelho);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            void Activate();
            void OpenPropertyStore();
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        // a interface que o próprio painel de Som do Windows usa (só SetDefaultEndpoint é chamado)
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            void M1(); void M2(); void M3(); void M4(); void M5(); void M6(); void M7(); void M8(); void M9(); void M10();
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int papel);
        }
    }
}
