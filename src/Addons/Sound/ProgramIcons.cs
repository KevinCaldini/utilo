using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Os ícones dos programas, lidos do .exe fora da linha da interface. O dos escolhidos fica guardado em
    /// %AppData%\Utilo\Sound\icones: aparece mesmo se o programa for movido ou desinstalado.
    /// </summary>
    static class IconesDePrograma
    {
        const int MaxGuardados = 24;
        static readonly ConcurrentDictionary<string, BitmapSource> _prontos = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>O desenho de 16 px, se já foi lido; senão, o ícone genérico.</summary>
        public static FrameworkElement Desenho(string caminho)
        {
            if (caminho == null || !_prontos.TryGetValue(caminho, out var b) || b == null) return Kit.Glifo(Icone.Programas, 15);
            var x = new Image { Source = b, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
            // de 32 para 16 px é a média exata de quatro pontos: não precisa do filtro lento, que o processador refaria ao rolar
            RenderOptions.SetBitmapScalingMode(x, BitmapScalingMode.Linear);
            return x;
        }

        public static bool Lido(string caminho) => caminho == null || _prontos.ContainsKey(caminho);

        /// <summary>Lê os que faltam. Numa tarefa de fundo.</summary>
        public static void Ler(string caminho, bool guardar = false)
        {
            if (caminho == null) return;
            var b = _prontos.TryGetValue(caminho, out var ja) ? ja : _prontos[caminho] = DoPrograma(caminho) ?? Guardado(caminho);
            if (guardar && b != null) Guardar(caminho, b);
        }

        static BitmapSource DoPrograma(string caminho)
        {
            try
            {
                if (!File.Exists(caminho)) return null;
                using var i = System.Drawing.Icon.ExtractAssociatedIcon(caminho);
                if (i == null) return null;
                var img = Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                img.Freeze();
                return img;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException) { Falha.Registrar(ex); return null; }
        }

        static string Pasta => Path.Combine(Disk.AppData("Sound"), "icones");
        static string Arquivo(string caminho) => Path.Combine(Pasta, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(caminho.ToLowerInvariant())), 0, 8) + ".png");

        static BitmapSource Guardado(string caminho)
        {
            try
            {
                var a = Arquivo(caminho);
                if (!File.Exists(a)) return null;
                using var f = File.OpenRead(a);
                var b = BitmapFrame.Create(f, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                b.Freeze();
                return b;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { Falha.Registrar(ex); return null; }
        }

        static void Guardar(string caminho, BitmapSource b)
        {
            try
            {
                var a = Arquivo(caminho);
                if (File.Exists(a)) return;
                var pasta = Directory.CreateDirectory(Pasta);
                var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b));
                using (var f = File.Create(a)) e.Save(f);
                foreach (var velho in pasta.GetFiles("*.png").OrderByDescending(x => x.LastWriteTimeUtc).Skip(MaxGuardados)) velho.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        }
    }
}
