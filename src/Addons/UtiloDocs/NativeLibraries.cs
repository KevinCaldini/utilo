using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// Diz ao .NET onde está a OpenCvSharpExtern.dll. O OpenCvSharp só manda procurar na pasta do programa (a do Utilo) e no System32, e a
    /// extensão mora em outra pasta: sem isto nenhuma foto abre dentro do Utilo.
    /// </summary>
    static class Nativas
    {
        const string OpenCv = "OpenCvSharpExtern";
        static bool _pronto;

        /// <summary>Uma vez só, antes do primeiro uso. A DLL (56 MB) continua sendo carregada só quando uma foto precisa dela.</summary>
        public static void Preparar()
        {
            if (_pronto) return;
            _pronto = true;
            NativeLibrary.SetDllImportResolver(typeof(OpenCvSharp.Mat).Assembly, (nome, _, _) =>
                nome.StartsWith(OpenCv, StringComparison.OrdinalIgnoreCase) && Path.Combine(Path.GetDirectoryName(typeof(Nativas).Assembly.Location) ?? "", OpenCv + ".dll") is var aqui && File.Exists(aqui)
                    ? NativeLibrary.Load(aqui) : IntPtr.Zero);
        }
    }
}
