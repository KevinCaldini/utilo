using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Faixas
{
    /// <summary>As DLLs nativas do ONNX Runtime e a escolha da placa de vídeo.</summary>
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
            var pasta = Path.GetDirectoryName(typeof(Nativas).Assembly.Location) ?? "";
            foreach (var n in new[] { "DirectML.dll", "onnxruntime.dll" })
            {
                var c = Path.Combine(pasta, n);
                if (File.Exists(c) && !NativeLibrary.TryLoad(c, out _)) Shell.Log("não carregou " + n);
            }
            _prontas = true;
        }

        /// <summary>Notebooks costumam ter duas placas, e a primeira é a mais fraca: vale a que tem mais memória própria.</summary>
        public static int MelhorPlaca()
        {
            int melhor = 0; ulong mais = 0;
            var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");      // IDXGIFactory1
            if (CreateDXGIFactory1(ref iid, out var f) != 0 || f == null) return 0;
            try
            {
                for (uint i = 0; f.EnumAdapters1(i, out var a) == 0; i++)
                    try
                    {
                        if (a.GetDesc1(out var d) != 0 || (d.Flags & 2 /*SOFTWARE*/) != 0) continue;
                        ulong m = (ulong)d.DedicatedVideoMemory;
                        if (m > mais) { mais = m; melhor = (int)i; }
                    }
                    finally { Marshal.ReleaseComObject(a); }
            }
            finally { Marshal.ReleaseComObject(f); }
            return melhor;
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
