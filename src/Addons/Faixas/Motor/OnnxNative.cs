using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Faixas
{
    /// <summary>As DLLs nativas do ONNX Runtime.</summary>
    static class Nativas
    {
        static bool _prontas;

        /// <summary>
        /// Carrega a DirectML.dll e a onnxruntime.dll da pasta da extensão pelo caminho inteiro. Pelo nome, o Windows poderia achar antes as
        /// dele, em System32, que são mais antigas e não têm as funções usadas aqui.
        /// </summary>
        public static void Preparar()
        {
            if (_prontas) return;
            var pasta = AppContext.BaseDirectory;
            foreach (var n in new[] { "DirectML.dll", "onnxruntime.dll" })
            {
                var c = Path.Combine(pasta, n);
                if (File.Exists(c) && !NativeLibrary.TryLoad(c, out _)) Registro.Log("não carregou " + n);
            }
            _prontas = true;
        }
    }

    /// <summary>A placa de vídeo da separação e quanto da memória dela este processo usa.</summary>
    sealed class Placa
    {
        public int Numero { get; private init; }
        public string Nome { get; private init; }
        public long MegaBytes { get; private init; }

        /// <summary>Notebooks costumam ter duas placas, e a primeira é a mais fraca: vale a que tem mais memória própria. Nulo: nenhuma.</summary>
        public static Placa Melhor()
        {
            Placa melhor = null;
            Cada((i, a, d) => { if (melhor == null || (long)(d.DedicatedVideoMemory >> 20) > melhor.MegaBytes) melhor = new Placa { Numero = i, Nome = d.Nome, MegaBytes = (long)(d.DedicatedVideoMemory >> 20) }; });
            return melhor;
        }

        /// <summary>Em MB, a memória própria da placa em uso por este processo (-1: o Windows não disse).</summary>
        public long EmUso()
        {
            long r = -1;
            Cada((i, a, d) => { if (i == Numero && a is IDXGIAdapter3 x && x.QueryVideoMemoryInfo(0, 0, out var m) == 0) r = (long)(m.CurrentUsage >> 20); });
            return r;
        }

        static void Cada(Action<int, IDXGIAdapter1, DESC1> ver)
        {
            var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");      // IDXGIFactory1
            if (CreateDXGIFactory1(ref iid, out var f) != 0 || f == null) return;
            try
            {
                for (uint i = 0; f.EnumAdapters1(i, out var a) == 0; i++)
                    try { if (a.GetDesc1(out var d) == 0 && (d.Flags & 2 /*SOFTWARE*/) == 0) ver((int)i, a, d); }
                    finally { Marshal.ReleaseComObject(a); }
            }
            finally { Marshal.ReleaseComObject(f); }
        }

        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IDXGIFactory1 f);

        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXGIFactory1
        {
            void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
            void EnumAdapters(); void MakeWindowAssociation(); void GetWindowAssociation(); void CreateSwapChain(); void CreateSoftwareAdapter();
            [PreserveSig] int EnumAdapters1(uint i, [MarshalAs(UnmanagedType.Interface)] out IDXGIAdapter1 a);
        }

        [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXGIAdapter1
        {
            void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
            void EnumOutputs(); void GetDesc(); void CheckInterfaceSupport();
            [PreserveSig] int GetDesc1(out DESC1 d);
        }

        [ComImport, Guid("645967a4-1392-4310-a798-8053ce3e93fd"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXGIAdapter3
        {
            void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
            void EnumOutputs(); void GetDesc(); void CheckInterfaceSupport(); void GetDesc1(); void GetDesc2();
            void RegisterHardwareContentProtectionTeardownStatusEvent(); void UnregisterHardwareContentProtectionTeardownStatus();
            [PreserveSig] int QueryVideoMemoryInfo(uint no, int grupo, out MEMORIA m);
        }

        [StructLayout(LayoutKind.Sequential)] struct MEMORIA { public ulong Budget, CurrentUsage, AvailableForReservation, CurrentReservation; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Nome;
            public uint VendorId, DeviceId, SubSysId, Revision;
            public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
            public long Luid; public uint Flags;
        }
    }
}
