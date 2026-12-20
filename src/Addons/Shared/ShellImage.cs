using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Utilo.Addons
{
    /// <summary>Ícone grande (ou miniatura, para imagens e vídeos) do jeito que o Explorador mostra.</summary>
    public static class ShellImage
    {
        static bool _logged;

        /// <summary>Tenta a miniatura do Explorador; se falhar, o ícone grande da lista do sistema; por último, o ícone associado.</summary>
        public static BitmapSource Get(string path, int px)
        {
            // imagens: a miniatura da própria foto, como a Área de Trabalho mostra (a não ser que o Windows esteja em "sempre mostrar ícones")
            var r = IsImage(path) && !IconsOnly() ? Picture(path, px) : null;
            if (r != null) return r;
            r = Factory(path, px);
            if (r != null) return r;
            r = SystemIcon(path, px);
            if (r != null) return r;
            try
            {
                if (System.IO.File.Exists(path))
                {
                    using var ic = System.Drawing.Icon.ExtractAssociatedIcon(path);
                    if (ic != null)
                    {
                        var b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        b.Freeze();
                        return b;
                    }
                }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return null;
        }

        static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".jfif", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".ico", ".heic", ".heif", ".avif", ".jxr", ".wdp", ".dds" };
        static bool IsImage(string path) => Array.IndexOf(ImageExt, System.IO.Path.GetExtension(path).ToLowerInvariant()) >= 0;

        static bool? _iconsOnly; static DateTime _iconsOnlyAt;
        static bool IconsOnly()
        {
            if (_iconsOnly == null || (DateTime.Now - _iconsOnlyAt).TotalSeconds > 30)
            {
                _iconsOnlyAt = DateTime.Now;
                try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"); _iconsOnly = k?.GetValue("IconsOnly") is int v && v != 0; }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); _iconsOnly = false; }
            }
            return _iconsOnly.Value;
        }

        /// <summary>Lê a própria imagem já no tamanho pedido (sem travar o arquivo).</summary>
        static BitmapSource Picture(string path, int px)
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bi.UriSource = new Uri(path);
                bi.DecodePixelWidth = px * 2;
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        static BitmapSource Factory(string path, int px)
        {
            try
            {
                var iid = typeof(IShellItemImageFactory).GUID;
                int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory);
                if (hr != 0 || factory == null) { Note("item", hr, path); return null; }
                try
                {
                    hr = factory.GetImage(new SIZE { cx = px, cy = px }, 0x0 /*RESIZETOFIT*/, out var hbmp);
                    if (hr != 0 || hbmp == IntPtr.Zero) { Note("imagem", hr, path); return null; }
                    try { return FromHBitmap(hbmp); }
                    finally { DeleteObject(hbmp); }
                }
                finally { Marshal.ReleaseComObject(factory); }
            }
            catch (Exception ex)
            {
                if (!_logged) { _logged = true; try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "utilo-shellimage.log"), DateTime.Now + " " + ex + "\n"); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
                return null;
            }
        }

        static int _notes;
        static void Note(string what, int hr, string path)
        {
            if (_notes++ > 20) return;
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "utilo-shellimage.log"), $"{DateTime.Now} {what} 0x{hr:X8} {System.IO.Path.GetExtension(path)}\n"); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        /// <summary>Ícone da lista de imagens do sistema (a mesma que a Área de Trabalho usa): 256 px ou 48 px.</summary>
        static BitmapSource SystemIcon(string path, int px)
        {
            try
            {
                var info = new SHFILEINFO();
                if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x4000 /*SHGFI_SYSICONINDEX*/) == IntPtr.Zero) return null;
                var iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                if (SHGetImageList(px > 48 ? 4 /*JUMBO*/ : 2 /*EXTRALARGE*/, ref iid, out var list) != 0 || list == IntPtr.Zero)
                    if (SHGetImageList(2, ref iid, out list) != 0 || list == IntPtr.Zero) return null;
                try
                {
                    var vtbl = Marshal.ReadIntPtr(list);
                    var getIcon = Marshal.GetDelegateForFunctionPointer<GetIconFn>(Marshal.ReadIntPtr(vtbl, 10 * IntPtr.Size));
                    if (getIcon(list, info.iIcon, 0x1 /*ILD_TRANSPARENT*/, out var hIcon) != 0 || hIcon == IntPtr.Zero) return null;
                    try
                    {
                        var b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        b.Freeze();
                        return b;
                    }
                    finally { DestroyIcon(hIcon); }
                }
                finally { Marshal.Release(list); }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetIconFn(IntPtr self, int i, int flags, out IntPtr icon);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon; public int iIcon; public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint size, uint flags);
        [DllImport("shell32.dll", EntryPoint = "#727")] static extern int SHGetImageList(int list, ref Guid riid, out IntPtr ppv);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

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
