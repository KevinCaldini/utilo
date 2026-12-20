using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>
    /// Os aparelhos na barra de tarefas como um app de verdade: um botão só com o ícone da extensão (todos agrupados),
    /// e ao passar o mouse aparece a prévia de cada aparelho (moldura + página), igual às janelas do Windows.
    /// </summary>
    static class Barra
    {
        public const string AppId = "Utilo.PreviaDeDispositivos";
        public const int WM_DWMSENDICONICTHUMBNAIL = 0x0323, WM_DWMSENDICONICLIVEPREVIEWBITMAP = 0x0326;

        static ImageSource _icon;

        /// <summary>O ícone da extensão (tablet atrás, celular na frente), igual ao do Utilo.</summary>
        public static ImageSource Icone => _icon ??= Desenhar(32);

        static readonly (string path, string fill)[] Layers =
        {
            ("M3.8,2.2 H12.2 A1.9,1.9 0 0 1 14.1,4.1 V15.4 A1.9,1.9 0 0 1 12.2,17.3 H3.8 A1.9,1.9 0 0 1 1.9,15.4 V4.1 A1.9,1.9 0 0 1 3.8,2.2 Z", "d"),
            ("M4,3.6 H12 A0.7,0.7 0 0 1 12.7,4.3 V15.2 A0.7,0.7 0 0 1 12,15.9 H4 A0.7,0.7 0 0 1 3.3,15.2 V4.3 A0.7,0.7 0 0 1 4,3.6 Z", "w5"),
            ("M11.4,6.2 H16.4 A1.7,1.7 0 0 1 18.1,7.9 V16.6 A1.7,1.7 0 0 1 16.4,18.3 H11.4 A1.7,1.7 0 0 1 9.7,16.6 V7.9 A1.7,1.7 0 0 1 11.4,6.2 Z", "g"),
            ("M11.8,7.4 H16 A0.7,0.7 0 0 1 16.7,8.1 V16.4 A0.7,0.7 0 0 1 16,17.1 H11.8 A0.7,0.7 0 0 1 11.1,16.4 V8.1 A0.7,0.7 0 0 1 11.8,7.4 Z", "w"),
            ("M13.1,8.1 H14.7 A0.45,0.45 0 0 1 14.7,9 H13.1 A0.45,0.45 0 0 1 13.1,8.1 Z", "dd"),
        };

        static BitmapSource Desenhar(int size)
        {
            var c = Color.FromRgb(0x22, 0xB8, 0xCF);
            Color Mix(Color x, Color y, double t) => Color.FromRgb((byte)(x.R + (y.R - x.R) * t), (byte)(x.G + (y.G - x.G) * t), (byte)(x.B + (y.B - x.B) * t));
            Brush Fill(string f) => f switch
            {
                "g" => new LinearGradientBrush(Mix(c, Colors.White, 0.32), c, 90),
                "d" => new SolidColorBrush(Mix(c, Colors.Black, 0.22)),
                "dd" => new SolidColorBrush(Mix(c, Colors.Black, 0.45)),
                "w5" => new SolidColorBrush(Color.FromArgb(0x8C, 255, 255, 255)),
                _ => Brushes.White,
            };
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                double k = size / 20.0;
                dc.PushTransform(new ScaleTransform(k, k));
                foreach (var (path, fill) in Layers) dc.DrawGeometry(Fill(fill), null, Geometry.Parse(path));
                dc.Pop();
            }
            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        /// <summary>Junta as janelas dos aparelhos num botão só da barra, separado do Utilo.</summary>
        public static void Agrupar(IntPtr hwnd)
        {
            try
            {
                var iid = typeof(IPropertyStore).GUID;
                if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0 || store == null) return;
                var key = new PROPERTYKEY { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
                var pv = new PROPVARIANT { vt = 31, p = Marshal.StringToCoTaskMemUni(AppId) };
                try { store.SetValue(ref key, ref pv); store.Commit(); }
                finally { Marshal.FreeCoTaskMem(pv.p); Marshal.ReleaseComObject(store); }
            }
            catch (Exception ex) { Shell.Log("barra: " + ex.Message); }
        }

        /// <summary>Prévia desenhada por nós (a página fica numa janela separada, então a do Windows sairia vazia).</summary>
        public static void PreviaPropria(IntPtr hwnd)
        {
            Native.Dwm(hwnd, 7, 1);  // DWMWA_FORCE_ICONIC_REPRESENTATION
            Native.Dwm(hwnd, 10, 1); // DWMWA_HAS_ICONIC_BITMAP
        }

        public static void Invalidar(IntPtr hwnd) { try { DwmInvalidateIconicBitmaps(hwnd); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }

        /// <summary>Miniatura da barra: a imagem cabendo em maxW x maxH.</summary>
        public static void Miniatura(IntPtr hwnd, BitmapSource img, int maxW, int maxH)
        {
            if (img == null || maxW < 8 || maxH < 8) return;
            double k = Math.Min(maxW / (double)img.PixelWidth, maxH / (double)img.PixelHeight);
            k = Math.Min(k, 1);
            BitmapSource s = img;
            if (k < 0.999) { s = new TransformedBitmap(img, new ScaleTransform(k, k)); }
            var hb = Hbitmap(s);
            if (hb == IntPtr.Zero) return;
            try { DwmSetIconicThumbnail(hwnd, hb, 0); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            DeleteObject(hb);
        }

        /// <summary>Prévia grande (ao parar o mouse na miniatura): a janela inteira, do tamanho real.</summary>
        public static void Ao_Vivo(IntPtr hwnd, BitmapSource img)
        {
            if (img == null) return;
            var hb = Hbitmap(img);
            if (hb == IntPtr.Zero) return;
            try { DwmSetIconicLivePreviewBitmap(hwnd, hb, IntPtr.Zero, 0); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            DeleteObject(hb);
        }

        static IntPtr Hbitmap(BitmapSource src)
        {
            var b = src.Format == PixelFormats.Pbgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
            int w = b.PixelWidth, h = b.PixelHeight;
            var bi = new BITMAPINFO { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            var hb = CreateDIBSection(IntPtr.Zero, ref bi, 0, out var bits, IntPtr.Zero, 0);
            if (hb == IntPtr.Zero) return IntPtr.Zero;
            b.CopyPixels(new Int32Rect(0, 0, w, h), bits, w * h * 4, w * 4);
            return hb;
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            int GetCount(out uint c);
            int GetAt(uint i, out PROPERTYKEY k);
            int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
            int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            int Commit();
        }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p; public IntPtr p2; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFO { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; public int colors; }

        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
        [DllImport("dwmapi.dll")] static extern int DwmSetIconicThumbnail(IntPtr h, IntPtr hbmp, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmSetIconicLivePreviewBitmap(IntPtr h, IntPtr hbmp, IntPtr ptClient, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmInvalidateIconicBitmaps(IntPtr h);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    }
}
