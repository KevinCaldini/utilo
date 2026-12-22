using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Utilo.Addons.Animacoes.Native;

namespace Utilo.Addons.Animacoes
{
    /// <summary>A imagem de uma janela: pela miniatura do DWM (vale para a janela já minimizada) ou pelo PrintWindow.</summary>
    sealed class Captura : IDisposable
    {
        HwndSource _host;
        IntPtr _thumb;
        public BitmapSource Imagem { get; private set; }

        /// <summary>
        /// Mostra a miniatura da janela exatamente onde ela estava (por cima de tudo, sem foco e sem clique) e fotografa
        /// a tela ali. A miniatura fica até a animação aparecer, para não piscar o fundo no meio.
        /// </summary>
        public static Captura Segurar(IntPtr src, Lugar pl)
        {
            var f = new Captura();
            try
            {
                var fr = pl.Frame;
                var p = new HwndSourceParameters("UtiloMinimizar")
                {
                    WindowStyle = unchecked((int)0x80000000) /*WS_POPUP*/,
                    ExtendedWindowStyle = 0x80 | 0x08000000 | 0x20 | 0x8 /*TOOLWINDOW|NOACTIVATE|TRANSPARENT|TOPMOST*/,
                    PositionX = fr.L, PositionY = fr.T, Width = fr.W, Height = fr.H,
                };
                f._host = new HwndSource(p);
                var hh = f._host.Handle;
                if (DwmRegisterThumbnail(hh, src, out f._thumb) != 0) { f.Dispose(); return null; }
                // só a parte visível da janela (sem as bordas invisíveis de redimensionar)
                int l = fr.L - pl.Win.L, t = fr.T - pl.Win.T;
                var props = new DWM_THUMBNAIL_PROPERTIES
                {
                    dwFlags = 0x1 | 0x2 | 0x4 | 0x8 | 0x10 /*DEST|SOURCE|OPACITY|VISIBLE|CLIENTONLY*/,
                    rcDestination = new RECT(0, 0, fr.W, fr.H),
                    rcSource = new RECT(l, t, l + fr.W, t + fr.H),
                    opacity = 255, fVisible = true, fSourceClientAreaOnly = false,
                };
                DwmUpdateThumbnailProperties(f._thumb, ref props);
                SetWindowPos(hh, new IntPtr(-1), fr.L, fr.T, fr.W, fr.H, 0x0010 | 0x0040 /*NOACTIVATE|SHOWWINDOW*/);
                DwmFlush(); DwmFlush();
                f.Imagem = Tela(fr, !pl.Max);
                return f;
            }
            catch (Exception ex) { Shell.Log("minimizar (foto): " + ex.Message); f.Dispose(); return null; }
        }

        /// <summary>A janela já aberta, desenhada por ela mesma (para a volta quando não guardamos a imagem).</summary>
        public static BitmapSource Imprimir(IntPtr h, RECT wr, RECT fr)
        {
            IntPtr screen = IntPtr.Zero, dc = IntPtr.Zero, bmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                screen = GetDC(IntPtr.Zero);
                dc = CreateCompatibleDC(screen);
                bmp = CreateCompatibleBitmap(screen, wr.W, wr.H);
                old = SelectObject(dc, bmp);
                if (!PrintWindow(h, dc, 2 /*PW_RENDERFULLCONTENT*/)) return null;
                SelectObject(dc, old); old = IntPtr.Zero;
                var full = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, new Int32Rect(fr.L - wr.L, fr.T - wr.T, Math.Min(fr.W, wr.W - (fr.L - wr.L)), Math.Min(fr.H, wr.H - (fr.T - wr.T))), BitmapSizeOptions.FromEmptyOptions());
                return Ajustar(full, true);
            }
            catch (Exception ex) { Shell.Log("minimizar (imprimir): " + ex.Message); return null; }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(dc, old);
                if (bmp != IntPtr.Zero) DeleteObject(bmp);
                if (dc != IntPtr.Zero) DeleteDC(dc);
                if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen);
            }
        }

        /// <summary>A foto saiu de uma cor só (a janela ainda não se desenhou depois de voltar)?</summary>
        public static bool EmBranco(BitmapSource img)
        {
            int w = img.PixelWidth, h = img.PixelHeight, passo = w * 4;
            var linha = new int[w];
            int? cor = null;
            for (int j = 1; j < 24; j++)
            {
                img.CopyPixels(new Int32Rect(0, h * j / 24, w, 1), linha, passo, 0);
                for (int i = 1; i < 24; i++)
                {
                    int c = linha[w * i / 24];
                    if (cor == null) cor = c;
                    else if (cor != c) return false;
                }
            }
            return true;
        }

        static BitmapSource Tela(RECT r, bool round)
        {
            IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, r.W, r.H);
            var old = SelectObject(dc, bmp);
            try
            {
                BitBlt(dc, 0, 0, r.W, r.H, screen, r.L, r.T, 0x00CC0020 | 0x40000000 /*SRCCOPY|CAPTUREBLT*/);
                SelectObject(dc, old); old = IntPtr.Zero;
                var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                return Ajustar(src, round);
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(dc, old);
                DeleteObject(bmp); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen);
            }
        }

        /// <summary>Reduz janelas muito grandes e apaga os cantos fora do arredondado do Windows 11.</summary>
        static BitmapSource Ajustar(BitmapSource src, bool round)
        {
            BitmapSource b = src;
            double k = Math.Min(1, 1600.0 / Math.Max(src.PixelWidth, src.PixelHeight));
            if (k < 0.999) b = new TransformedBitmap(src, new ScaleTransform(k, k));
            var wb = new WriteableBitmap(new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0));
            int w = wb.PixelWidth, h = wb.PixelHeight;
            var px = new int[w * h];
            wb.CopyPixels(px, w * 4, 0);
            for (int i = 0; i < px.Length; i++) px[i] |= unchecked((int)0xFF000000);
            if (round)
            {
                int rad = (int)Math.Round(8 * k * Math.Max(1, src.PixelWidth / Math.Max(1.0, src.Width)));
                rad = Math.Max(4, Math.Min(rad, Math.Min(w, h) / 4));
                for (int y = 0; y < rad; y++)
                    for (int x = 0; x < rad; x++)
                    {
                        double dx = rad - x - 0.5, dy = rad - y - 0.5, d = Math.Sqrt(dx * dx + dy * dy);
                        if (d <= rad - 1) continue;
                        double a = Math.Clamp(rad - d, 0, 1);
                        foreach (var (xx, yy) in new[] { (x, y), (w - 1 - x, y), (x, h - 1 - y), (w - 1 - x, h - 1 - y) })
                        {
                            int i = yy * w + xx, c = px[i];
                            byte A = (byte)(255 * a);
                            int r = (int)(((c >> 16) & 255) * a), g = (int)(((c >> 8) & 255) * a), bl = (int)((c & 255) * a);
                            px[i] = (A << 24) | (r << 16) | (g << 8) | bl;
                        }
                    }
            }
            wb.WritePixels(new Int32Rect(0, 0, w, h), px, w * 4, 0);
            wb.Freeze();
            return wb;
        }

        public void Dispose()
        {
            if (_thumb != IntPtr.Zero) { try { DwmUnregisterThumbnail(_thumb); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } _thumb = IntPtr.Zero; }
            try { _host?.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _host = null;
            Imagem = null;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DWM_THUMBNAIL_PROPERTIES
        {
            public uint dwFlags;
            public RECT rcDestination, rcSource;
            public byte opacity;
            [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
            [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
        }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES props);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    }
}
