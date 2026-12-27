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
}
