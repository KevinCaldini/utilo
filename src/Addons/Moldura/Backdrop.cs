using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    /// <summary>
    /// Estilo Transparente: o papel de parede nítido só nos 4 cantos do monitor. A faixa fica vazia e o pedacinho de
    /// fora da curva é pintado com o próprio papel de parede, então o que está dentro da moldura (as janelas
    /// maximizadas) ganha os cantos arredondados sem cor nenhuma em volta.
    /// </summary>
    sealed class Photo
    {
        const int Patch = 360;          // lado de cada canto guardado (px do monitor): barra de tarefas + espessura + raio
        readonly int _monW, _monH, _p;
        readonly byte[][] _corners = new byte[4][]; // BGRA: superior esquerdo, superior direito, inferior esquerdo, inferior direito
        readonly Color _bg;
        /// <summary>Conseguiu ler o papel de parede (senão os cantos ficam sem pintura, nunca pretos).</summary>
        public bool HasImage => _corners[0] != null;
        /// <summary>Resumo dos pixels (para só redesenhar quando o papel de parede animado mudou nos cantos).</summary>
        public long Hash { get; private set; }
        /// <summary>Veio da tela (papel de parede animado), não do arquivo.</summary>
        public bool Live { get; private set; }

        Photo(int monW, int monH, Color bg) { _monW = monW; _monH = monH; _bg = bg; _p = Math.Min(Patch, Math.Min(monW, monH) / 2); }

        /// <summary>Cor do papel de parede no pixel (x, y) do monitor (0..1 cada).</summary>
        public void Sample(int x, int y, out float r, out float g, out float b)
        {
            int ci = -1, px = 0, py = 0;
            if (x < _p) { px = x; ci = 0; } else if (x >= _monW - _p) { px = x - (_monW - _p); ci = 1; }
            if (ci >= 0)
            {
                if (y < _p) py = y;
                else if (y >= _monH - _p) { py = y - (_monH - _p); ci += 2; }
                else ci = -1;
            }
            var a = ci >= 0 ? _corners[ci] : null;
            if (a == null) { r = _bg.R; g = _bg.G; b = _bg.B; return; }
            int i = (Math.Clamp(py, 0, _p - 1) * _p + Math.Clamp(px, 0, _p - 1)) * 4;
            b = a[i]; g = a[i + 1]; r = a[i + 2];
        }

        /// <summary>O pedaço da camada (coordenadas da tela) que é o canto c deste monitor.</summary>
        (int x, int y) Canto(int c, Native.RECT mon, Native.RECT camada) =>
            (mon.Left + ((c & 1) == 0 ? 0 : mon.Width - _p) - camada.Left, mon.Top + (c < 2 ? 0 : mon.Height - _p) - camada.Top);

        /// <summary>Zera só o que será lido depois (os cantos deste monitor).</summary>
        public static unsafe void LimparCantos(IntPtr bits, Native.RECT camada, Native.RECT mon)
        {
            var ph = new Photo(mon.Width, mon.Height, default);
            for (int c = 0; c < 4; c++)
            {
                var (ox, oy) = ph.Canto(c, mon, camada);
                int x0 = Math.Max(ox, 0), x1 = Math.Min(ox + ph._p, camada.Width);
                if (x1 <= x0) continue;
                for (int sy = Math.Max(oy, 0); sy < Math.Min(oy + ph._p, camada.Height); sy++)
                    new Span<int>((int*)bits + (long)sy * camada.Width + x0, x1 - x0).Clear();
            }
        }

        /// <summary>
        /// Papel de parede animado (Wallpaper Engine, Lively e parecidos): eles desenham numa janela atrás dos ícones e o
        /// arquivo do Windows fica com a imagem antiga. A camada do papel de parede é fotografada pelo DWM (inclusive a parte
        /// que está atrás das janelas, ver Captura) e daqui saem só os 4 cantos do monitor. Se nada mudou desde "antes",
        /// devolve a mesma foto, sem copiar nada. Nulo se a captura veio vazia (fica o arquivo do papel de parede).
        /// </summary>
        public static unsafe Photo DaCamada(IntPtr bits, Native.RECT camada, Native.RECT mon, Photo antes)
        {
            var ph = new Photo(mon.Width, mon.Height, Color.FromRgb(0, 0, 0));
            int p = ph._p;
            if (p <= 0) return null;
            var px = (int*)bits;
            long hash = 17;
            for (int c = 0; c < 4; c++)
            {
                var (ox, oy) = ph.Canto(c, mon, camada);
                for (int y = 0; y < p; y += 8)
                {
                    int sy = oy + y;
                    if (sy < 0 || sy >= camada.Height) continue;
                    for (int x = 0; x < p; x += 8)
                    {
                        int sx = ox + x;
                        if (sx >= 0 && sx < camada.Width) hash = hash * 31 + (px[(long)sy * camada.Width + sx] & 0xF0F0F0);
                    }
                }
            }
            if (antes != null && antes.Live && antes.Hash == hash && antes._monW == mon.Width && antes._monH == mon.Height) return antes;
            bool any = false;
            for (int c = 0; c < 4; c++)
            {
                var (ox, oy) = ph.Canto(c, mon, camada);
                var buf = new byte[p * p * 4];
                for (int y = 0; y < p; y++)
                {
                    int sy = oy + y;
                    for (int x = 0; x < p; x++)
                    {
                        int sx = ox + x, o = (y * p + x) * 4;
                        buf[o + 3] = 255;
                        if (sx < 0 || sy < 0 || sx >= camada.Width || sy >= camada.Height) continue;
                        int v = px[(long)sy * camada.Width + sx];
                        buf[o] = (byte)v; buf[o + 1] = (byte)(v >> 8); buf[o + 2] = (byte)(v >> 16);
                        if ((v & 0xFFFFFF) != 0) any = true;
                    }
                }
                ph._corners[c] = buf;
            }
            if (!any) return null; // a captura veio vazia: fica com o arquivo do papel de parede
            ph.Hash = hash; ph.Live = true;
            return ph;
        }

        /// <summary>A janela da camada do papel de parede, só quando um programa desenha dentro dela (papel animado).</summary>
        public static IntPtr LiveLayer()
        {
            var progman = Native.FindWindow("Progman", null);
            // Windows 11 24H2 em diante: a camada é filha do Progman
            var w = progman != IntPtr.Zero ? Native.FindWindowEx(progman, IntPtr.Zero, "WorkerW", null) : IntPtr.Zero;
            if (w != IntPtr.Zero && Native.GetWindow(w, 5 /*GW_CHILD*/) != IntPtr.Zero) return w;
            // versões anteriores: uma WorkerW solta, sem os ícones
            w = IntPtr.Zero;
            while ((w = Native.FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
                if (Native.FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero && Native.GetWindow(w, 5) != IntPtr.Zero) return w;
            // programas que se penduram direto no Progman (atrás dos ícones)
            if (progman != IntPtr.Zero)
            {
                var c = Native.GetWindow(progman, 5);
                while (c != IntPtr.Zero)
                {
                    var cls = new System.Text.StringBuilder(64);
                    GetClassName(c, cls, 64);
                    if (cls.ToString() is not ("SHELLDLL_DefView" or "WorkerW")) return progman;
                    c = Native.GetWindow(c, 2 /*GW_HWNDNEXT*/);
                }
            }
            return IntPtr.Zero;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);

        public static Photo Build(Wallpaper.Info info, int monW, int monH)
        {
            var ph = new Photo(monW, monH, info.Color);
            if (ph._p <= 0) return ph;
            if (string.IsNullOrEmpty(info.Path) || !File.Exists(info.Path))
            {
                Shell.Log("papel de parede (cantos): arquivo não encontrado (" + (info.Path ?? "sem caminho") + ")");
                return ph;
            }
            try
            {
                using var fs = new FileStream(info.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
                int ow = frame.PixelWidth, oh = frame.PixelHeight;
                if (ow < 1 || oh < 1) return ph;
                double fill = Math.Max((double)monW / ow, (double)monH / oh), fit = Math.Min((double)monW / ow, (double)monH / oh);
                double scale = info.Position switch { 2 => Math.Max((double)monW / ow, (double)monH / oh), 3 => fit, _ => fill };
                // decodifica já no tamanho em que aparece na tela (nunca maior que o original)
                int dwid = Math.Max(1, Math.Min(ow, (int)Math.Ceiling(ow * scale)));
                fs.Position = 0;
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                img.DecodePixelWidth = dwid;
                if (info.Position == 2) img.DecodePixelHeight = Math.Max(1, Math.Min(oh, (int)Math.Ceiling(oh * (double)monH / oh)));
                img.StreamSource = fs;
                img.EndInit();
                img.Freeze();
                BitmapSource src = img.Format == PixelFormats.Bgra32 ? img : new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
                int sw = src.PixelWidth, sh = src.PixelHeight;
                // onde a imagem fica no monitor, conforme o "ajuste" escolhido no Windows
                double dw, dh, dx, dy;
                switch (info.Position)
                {
                    case 2: dw = monW; dh = monH; dx = 0; dy = 0; break;
                    case 3: dw = ow * fit; dh = oh * fit; dx = (monW - dw) / 2; dy = (monH - dh) / 2; break;
                    default: dw = ow * fill; dh = oh * fill; dx = (monW - dw) / 2; dy = (monH - dh) / 2; break;
                }
                int p = ph._p;
                var row = new byte[sw * 4];
                for (int c = 0; c < 4; c++)
                {
                    int ox = (c & 1) == 0 ? 0 : monW - p, oy = c < 2 ? 0 : monH - p;
                    var buf = new byte[p * p * 4];
                    for (int y = 0; y < p; y++)
                    {
                        int sy = (int)Math.Floor((oy + y + 0.5 - dy) / dh * sh);
                        bool rowOk = sy >= 0 && sy < sh;
                        if (rowOk) src.CopyPixels(new System.Windows.Int32Rect(0, sy, sw, 1), row, sw * 4, 0);
                        for (int x = 0; x < p; x++)
                        {
                            int o = (y * p + x) * 4;
                            int sx = (int)Math.Floor((ox + x + 0.5 - dx) / dw * sw);
                            if (rowOk && sx >= 0 && sx < sw)
                            {
                                buf[o] = row[sx * 4]; buf[o + 1] = row[sx * 4 + 1]; buf[o + 2] = row[sx * 4 + 2];
                            }
                            else { buf[o] = ph._bg.B; buf[o + 1] = ph._bg.G; buf[o + 2] = ph._bg.R; }
                            buf[o + 3] = 255;
                        }
                    }
                    ph._corners[c] = buf;
                }
                Shell.Log($"papel de parede (cantos): {System.IO.Path.GetFileName(info.Path)} {ow}x{oh}, ajuste {info.Position}");
            }
            catch (Exception ex) { Shell.Log("papel de parede (cantos): " + ex.Message); }
            return ph;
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
                try { bg = dw.GetBackgroundColor(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                try { pos = dw.GetPosition(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                var color = Color.FromRgb((byte)(bg & 0xFF), (byte)((bg >> 8) & 0xFF), (byte)((bg >> 16) & 0xFF));
                uint n = dw.GetMonitorDevicePathCount();
                for (uint i = 0; i < n; i++)
                {
                    try
                    {
                        var id = dw.GetMonitorDevicePathAt(i);
                        var r = dw.GetMonitorRECT(id);
                        string path = null;
                        try { path = dw.GetWallpaper(id); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                        // Destaque do Windows, apresentação ou caminho que sumiu: o Windows guarda a imagem em uso aqui
                        if (string.IsNullOrEmpty(path) || !File.Exists(path)) path = InUse() ?? path;
                        map[r.ToString()] = Make(path, color, pos);
                    }
                    catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } // monitor desligado: o Windows ainda lista, mas não tem área
                }
            }
            catch (Exception ex) { Shell.Log("papel de parede (lista): " + ex.Message); }
            finally { if (dw != null) Marshal.ReleaseComObject(dw); }
            return map;
        }

        /// <summary>Quando não dá para saber por monitor: o papel de parede em uso guardado pelo Windows.</summary>
        public static Info Fallback() => Make(InUse(), Color.FromRgb(0, 0, 0), 4);

        /// <summary>A imagem que o Windows está mostrando agora (cópia dele mesmo, vale para Destaque e apresentação).</summary>
        static string InUse()
        {
            try
            {
                if (File.Exists(Transcoded)) return Transcoded;
                var cache = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Transcoded)!, "CachedFiles");
                if (Directory.Exists(cache))
                    return new DirectoryInfo(cache).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return null;
        }

        static Info Make(string path, Color color, int pos)
        {
            long stamp = 0;
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) stamp = File.GetLastWriteTimeUtc(path).Ticks; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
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
