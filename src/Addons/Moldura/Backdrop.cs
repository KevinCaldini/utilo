using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Moldura
{
    /// <summary>
    /// O "Mica" da moldura: o papel de parede do monitor bem desfocado e tingido com a cor do tema, como o Windows 11 faz
    /// no fundo das janelas. A moldura nunca fica ativa (não pega foco), e o Mica de verdade do Windows vira uma cor lisa
    /// em janelas inativas; por isso o efeito é montado aqui, uma vez por papel de parede, numa imagem minúscula.
    /// </summary>
    sealed class Backdrop
    {
        const int Small = 48;           // largura da imagem desfocada (o desfoque do Mica é muito forte)
        readonly int _w, _h;
        readonly float[] _r, _g, _b;

        Backdrop(int w, int h) { _w = w; _h = h; _r = new float[w * h]; _g = new float[w * h]; _b = new float[w * h]; }

        /// <summary>Cor do papel de parede desfocado em (u, v), de 0 a 1 no monitor.</summary>
        public void Sample(double u, double v, out float r, out float g, out float b)
        {
            double x = Math.Clamp(u * _w - 0.5, 0, _w - 1), y = Math.Clamp(v * _h - 0.5, 0, _h - 1);
            int x0 = (int)x, y0 = (int)y, x1 = Math.Min(x0 + 1, _w - 1), y1 = Math.Min(y0 + 1, _h - 1);
            float fx = (float)(x - x0), fy = (float)(y - y0);
            int a = y0 * _w + x0, bb = y0 * _w + x1, c = y1 * _w + x0, d = y1 * _w + x1;
            r = Lerp(Lerp(_r[a], _r[bb], fx), Lerp(_r[c], _r[d], fx), fy);
            g = Lerp(Lerp(_g[a], _g[bb], fx), Lerp(_g[c], _g[d], fx), fy);
            b = Lerp(Lerp(_b[a], _b[bb], fx), Lerp(_b[c], _b[d], fx), fy);
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        /// <summary>Monta o fundo de um monitor (roda fora da tela do Utilo: abre o arquivo do papel de parede).</summary>
        public static Backdrop Build(Wallpaper.Info info, int monW, int monH)
        {
            int w = Small, h = Math.Max(8, (int)Math.Round(Small * (double)monH / Math.Max(1, monW)));
            var bd = new Backdrop(w, h);
            float br = info.Color.R, bg = info.Color.G, bbl = info.Color.B;
            for (int i = 0; i < w * h; i++) { bd._r[i] = br; bd._g[i] = bg; bd._b[i] = bbl; }

            var src = Decode(info.Path);
            if (src != null)
            {
                var (pix, sw, sh) = src.Value;
                // onde a imagem fica no monitor (em unidades do monitor), conforme o "ajuste" escolhido no Windows
                double dx, dy, dw, dh;
                double fill = Math.Max((double)monW / sw, (double)monH / sh), fit = Math.Min((double)monW / sw, (double)monH / sh);
                switch (info.Position)
                {
                    case 2: dx = 0; dy = 0; dw = monW; dh = monH; break;                         // ampliar
                    case 3: dw = sw * fit; dh = sh * fit; dx = (monW - dw) / 2; dy = (monH - dh) / 2; break; // ajustar
                    default: dw = sw * fill; dh = sh * fill; dx = (monW - dw) / 2; dy = (monH - dh) / 2; break; // preencher (e os outros, que no desfoque ficam iguais)
                }
                // cada pixel pequeno é a média do pedaço da imagem que cai nele
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        double mx0 = (double)x / w * monW, mx1 = (double)(x + 1) / w * monW;
                        double my0 = (double)y / h * monH, my1 = (double)(y + 1) / h * monH;
                        int sx0 = (int)Math.Floor((mx0 - dx) / dw * sw), sx1 = (int)Math.Ceiling((mx1 - dx) / dw * sw);
                        int sy0 = (int)Math.Floor((my0 - dy) / dh * sh), sy1 = (int)Math.Ceiling((my1 - dy) / dh * sh);
                        sx0 = Math.Max(sx0, 0); sy0 = Math.Max(sy0, 0); sx1 = Math.Min(sx1, sw); sy1 = Math.Min(sy1, sh);
                        if (sx1 <= sx0 || sy1 <= sy0) continue; // faixa vazia do "ajustar": fica a cor de fundo
                        double r = 0, g = 0, b = 0; int n = 0;
                        for (int yy = sy0; yy < sy1; yy++)
                            for (int xx = sx0; xx < sx1; xx++)
                            {
                                int p = (yy * sw + xx) * 4;
                                b += pix[p]; g += pix[p + 1]; r += pix[p + 2]; n++;
                            }
                        int i = y * w + x;
                        bd._r[i] = (float)(r / n); bd._g[i] = (float)(g / n); bd._b[i] = (float)(b / n);
                    }
            }
            for (int pass = 0; pass < 3; pass++) { bd.Blur(bd._r); bd.Blur(bd._g); bd.Blur(bd._b); }
            return bd;
        }

        /// <summary>Lê o papel de parede já reduzido (o decodificador do Windows reduz ao abrir, sem carregar a foto inteira).</summary>
        static (byte[] pix, int w, int h)? Decode(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                img.DecodePixelWidth = 320;
                img.StreamSource = fs;
                img.EndInit();
                img.Freeze();
                BitmapSource s = img.Format == PixelFormats.Bgra32 ? img : new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
                int w = s.PixelWidth, h = s.PixelHeight;
                if (w < 1 || h < 1) return null;
                var pix = new byte[w * h * 4];
                s.CopyPixels(pix, w * 4, 0);
                return (pix, w, h);
            }
            catch (Exception ex) { Shell.Log("papel de parede: " + ex.Message); return null; }
        }

        /// <summary>Desfoque de caixa (raio 2) nas duas direções; três passadas ficam bem perto de um gaussiano.</summary>
        void Blur(float[] c)
        {
            const int R = 2;
            var tmp = new float[c.Length];
            for (int y = 0; y < _h; y++)
                for (int x = 0; x < _w; x++)
                {
                    float s = 0;
                    for (int k = -R; k <= R; k++) s += c[y * _w + Math.Clamp(x + k, 0, _w - 1)];
                    tmp[y * _w + x] = s / (2 * R + 1);
                }
            for (int y = 0; y < _h; y++)
                for (int x = 0; x < _w; x++)
                {
                    float s = 0;
                    for (int k = -R; k <= R; k++) s += tmp[Math.Clamp(y + k, 0, _h - 1) * _w + x];
                    c[y * _w + x] = s / (2 * R + 1);
                }
        }
    }

    /// <summary>Qual papel de parede está em cada monitor (IDesktopWallpaper do Windows).</summary>
    static class Wallpaper
    {
        public struct Info
        {
            public string Path;
            public Color Color;     // cor de fundo (papel de parede de cor sólida ou faixas do "ajustar")
            public int Position;    // 0 centro, 1 lado a lado, 2 ampliar, 3 ajustar, 4 preencher, 5 estender
            public long Stamp;      // data do arquivo: troca quando a apresentação de slides muda a foto

            public string Key => $"{Path}|{Stamp}|{Color}|{Position}";
        }

        static string Transcoded => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");

        /// <summary>Papel de parede de cada monitor, pela área dele na tela.</summary>
        public static Dictionary<string, Info> Current()
        {
            var map = new Dictionary<string, Info>();
            IDesktopWallpaper dw = null;
            try
            {
                dw = (IDesktopWallpaper)new DesktopWallpaperClass();
                uint bg = 0; int pos = 4;
                try { bg = dw.GetBackgroundColor(); } catch { }
                try { pos = dw.GetPosition(); } catch { }
                var color = Color.FromRgb((byte)(bg & 0xFF), (byte)((bg >> 8) & 0xFF), (byte)((bg >> 16) & 0xFF));
                uint n = dw.GetMonitorDevicePathCount();
                for (uint i = 0; i < n; i++)
                {
                    try
                    {
                        var id = dw.GetMonitorDevicePathAt(i);
                        var r = dw.GetMonitorRECT(id);
                        string path = null;
                        try { path = dw.GetWallpaper(id); } catch { }
                        // Destaque do Windows, apresentação ou caminho que sumiu: o Windows guarda a imagem em uso aqui
                        if (string.IsNullOrEmpty(path) || !File.Exists(path)) path = File.Exists(Transcoded) && !string.IsNullOrEmpty(path) ? Transcoded : path;
                        map[r.ToString()] = Make(path, color, pos);
                    }
                    catch { } // monitor desligado: o Windows ainda lista, mas não tem área
                }
            }
            catch (Exception ex) { Shell.Log("papel de parede (lista): " + ex.Message); }
            finally { if (dw != null) Marshal.ReleaseComObject(dw); }
            return map;
        }

        /// <summary>Quando não dá para saber por monitor: o papel de parede em uso guardado pelo Windows.</summary>
        public static Info Fallback() => Make(File.Exists(Transcoded) ? Transcoded : null, Color.FromRgb(0, 0, 0), 4);

        static Info Make(string path, Color color, int pos)
        {
            long stamp = 0;
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) stamp = File.GetLastWriteTimeUtc(path).Ticks; } catch { }
            return new Info { Path = path, Color = color, Position = pos, Stamp = stamp };
        }

        [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaperClass { }

        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
            [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
            [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint monitorIndex);
            uint GetMonitorDevicePathCount();
            Native.RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
            void SetBackgroundColor(uint color);
            uint GetBackgroundColor();
            void SetPosition(int position);
            int GetPosition();
        }
    }
}
