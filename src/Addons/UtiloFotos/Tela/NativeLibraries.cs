using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Diz ao .NET onde está a libSkiaSharp.dll. A extensão é carregada de outra pasta, e o Windows só procura na do Utilo: sem isto nenhuma foto
    /// abre dentro dele.
    /// </summary>
    static class Nativas
    {
        const string Skia = "libSkiaSharp";
        static bool _pronto;

        /// <summary>Uma vez só, antes do primeiro uso. A DLL continua sendo carregada só quando uma foto precisa dela.</summary>
        public static void Preparar()
        {
            if (_pronto) return;
            _pronto = true;
            try
            {
                NativeLibrary.SetDllImportResolver(typeof(SkiaSharp.SKBitmap).Assembly, (nome, _, _) =>
                    nome.StartsWith(Skia, StringComparison.OrdinalIgnoreCase) && Path.Combine(Path.GetDirectoryName(typeof(Nativas).Assembly.Location) ?? "", Skia + ".dll") is var aqui && File.Exists(aqui)
                        ? NativeLibrary.Load(aqui) : IntPtr.Zero);
            }
            // o próprio SkiaSharp já pôs o dele
            catch (InvalidOperationException ex) { Falha.Registrar(ex); }
        }
    }
}
