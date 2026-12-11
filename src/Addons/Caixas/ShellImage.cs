using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Caixas
{
    /// <summary>Ícone grande (ou miniatura, para imagens e vídeos) do jeito que o Explorador mostra.</summary>
    public static class ShellImage
    {
        public static BitmapSource Get(string path, int px)
        {
            try
            {
                var iid = typeof(IShellItemImageFactory).GUID;
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory) != 0 || factory == null) return null;
                try
                {
                    if (factory.GetImage(new SIZE { cx = px, cy = px }, 0x0 /*RESIZETOFIT*/, out var hbmp) != 0 || hbmp == IntPtr.Zero) return null;
                    try { return FromHBitmap(hbmp); }
                    finally { DeleteObject(hbmp); }
                }
                finally { Marshal.ReleaseComObject(factory); }
            }
            catch { return null; }
        }

        /// <summary>Converte mantendo a transparência (o caminho padrão perde o canal alfa e deixa fundo preto).</summary>
        static BitmapSource FromHBitmap(IntPtr h)
        {
            using var bmp = System.Drawing.Image.FromHbitmap(h);
            var rect = new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height);
            var data = bmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat);
            try
            {
                bool is32 = System.Drawing.Image.GetPixelFormatSize(bmp.PixelFormat) == 32;
                var fmt = !is32 ? System.Windows.Media.PixelFormats.Bgr24 : HasAlpha(data) ? System.Windows.Media.PixelFormats.Bgra32 : System.Windows.Media.PixelFormats.Bgr32;
                var src = BitmapSource.Create(bmp.Width, bmp.Height, 96, 96, fmt, null, data.Scan0, Math.Abs(data.Stride) * bmp.Height, data.Stride);
                src.Freeze();
                return src;
            }
            finally { bmp.UnlockBits(data); }
        }

        /// <summary>Miniaturas de fotos vêm sem alfa (tudo zero): nesse caso desenha opaco.</summary>
        static bool HasAlpha(System.Drawing.Imaging.BitmapData d)
        {
            int stride = Math.Abs(d.Stride);
            var row = new byte[stride];
            for (int y = 0; y < d.Height; y++)
            {
                Marshal.Copy(d.Scan0 + y * d.Stride, row, 0, stride);
                for (int x = 3; x < d.Width * 4; x += 4) if (row[x] != 0) return true;
            }
            return false;
        }

        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    }
}
