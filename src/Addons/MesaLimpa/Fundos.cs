using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// Os fundos da Tela de Descanso, preparados fora da tela (numa linha de trabalho separada): foto, leitura de arquivo e
    /// desfoque acontecem antes de a animação começar, então ela já começa lisa no primeiro quadro.
    ///
    /// Papel de parede atual, nesta ordem:
    ///  1. Papel de parede "vivo" (Wallpaper Engine, Lively e parecidos): fotografa só a janela em que ele é
    ///     desenhado, atrás dos ícones (PrintWindow com conteúdo completo, que pega também o que a placa de vídeo
    ///     desenha). Se sair preto, passa para o próximo.
    ///  2. Wallpaper Engine aberto: lê (só leitura) o config.json dele para achar o papel escolhido e usa a
    ///     imagem de prévia daquele papel.
    ///  3. Papel de parede do Windows (SPI_GETDESKWALLPAPER, ou o TranscodedWallpaper do tema).
    /// </summary>
    static class Fundos
    {
        /// <summary>Uma imagem pronta por monitor (null: usa a foto da tela).</summary>
        public sealed class Pronto
        {
            public Dictionary<string, BitmapSource> PorTela = new();
        }

        // o papel de parede de arquivo (Windows ou prévia do Wallpaper Engine) fica guardado até mudar
        static string _chaveCache;
        static Dictionary<string, BitmapSource> _cache;
        static readonly object _lock = new();

        public static string Id(System.Windows.Forms.Screen s) => s.DeviceName;

        /// <summary>Prepara tudo numa linha separada. Pode ser chamado de antemão (sem mostrar nada).</summary>
        public static Task<Pronto> Preparar(Config c)
        {
            string fundo = c.Fundo, imagem = c.Imagem, gif = c.Gif;
            bool vidro = c.Vidro;
            var telas = System.Windows.Forms.Screen.AllScreens;
            return Task.Run(() =>
            {
                var r = new Pronto();
                try
                {
                    if (fundo == "gif" && File.Exists(gif ?? "")) return r; // o GIF anda: é tocado na própria tela
                    if (fundo == "papel")
                    {
                        var vivo = PapelVivo(telas, vidro);
                        if (vivo != null) { r.PorTela = vivo; return r; }
                        var arq = ArquivoDoPapel(telas);
                        if (arq != null) { r.PorTela = arq.ToDictionary(kv => kv.Key, kv => Arquivo(kv.Value, vidro)); if (r.PorTela.Values.All(v => v != null)) return r; }
                    }
                    else if (fundo == "imagem" && File.Exists(imagem ?? ""))
                    {
                        var img = Arquivo(imagem, vidro);
                        if (img != null) { foreach (var s in telas) r.PorTela[Id(s)] = img; return r; }
                    }
                    // a tela de agora (ou nada deu certo acima)
                    r.PorTela.Clear();
                    foreach (var s in telas) r.PorTela[Id(s)] = Foto(s.Bounds, vidro);
                }
                catch (Exception ex) { Shell.Log("fundo: " + ex.Message); }
                return r;
            });
        }

        /// <summary>O papel mudou (aviso do Windows): esquece o que estava guardado e já prepara o novo.</summary>
        public static void Invalidar()
        {
            lock (_lock) { _chaveCache = null; _cache = null; }
        }

        // ---------------- 1. papel de parede vivo ----------------

        static readonly string[] Vivos = { "wallpaper32", "wallpaper64", "Lively", "livelywpf", "Livelywpf" };

        static bool AlgumVivo()
        {
            foreach (var n in Vivos)
            {
                var ps = Process.GetProcessesByName(n);
                bool any = ps.Length > 0;
                foreach (var p in ps) p.Dispose();
                if (any) return true;
            }
            return false;
        }

        static Dictionary<string, BitmapSource> PapelVivo(System.Windows.Forms.Screen[] telas, bool vidro)
        {
            if (!AlgumVivo()) return null;
            foreach (var host in Hospedeiros())
            {
                if (!N.GetWindowRect(host, out var hr) || hr.Right - hr.Left < 64 || hr.Bottom - hr.Top < 64) continue;
                var px = Printar(host, hr.Right - hr.Left, hr.Bottom - hr.Top);
                if (px == null) continue;
                var (buf, w, h) = px.Value;
                if (Preto(buf)) continue;
                var r = new Dictionary<string, BitmapSource>();
                foreach (var s in telas)
                {
                    var b = s.Bounds;
                    int x0 = Math.Clamp(b.Left - hr.Left, 0, w), y0 = Math.Clamp(b.Top - hr.Top, 0, h);
                    int x1 = Math.Clamp(b.Right - hr.Left, 0, w), y1 = Math.Clamp(b.Bottom - hr.Top, 0, h);
                    if (x1 - x0 < 16 || y1 - y0 < 16) return null; // o vivo não cobre este monitor: usa outro caminho
                    r[Id(s)] = Recortar(buf, w, x0, y0, x1 - x0, y1 - y0, vidro);
                }
                Shell.Log("fundo: papel de parede vivo");
                return r;
            }
            return null;
        }

        /// <summary>
        /// As janelas onde o papel de parede é desenhado: o WorkerW que fica logo atrás do que tem os ícones
        /// (Windows 10 e 11 até 23H2) e o WorkerW dentro do Progman (Windows 11 24H2 em diante).
        /// </summary>
        static IEnumerable<IntPtr> Hospedeiros()
        {
            var progman = N.FindWindow("Progman", null);
            // pede ao Progman que crie o WorkerW de trás (o mesmo pedido que os programas de papel vivo fazem)
            if (progman != IntPtr.Zero) N.SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), 2 /*ABORTIFHUNG*/, 500, out _);
            var list = new List<IntPtr>();
            N.EnumWindows((h, _) =>
            {
                if (N.FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                {
                    var behind = N.FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
                    if (behind != IntPtr.Zero && N.IsWindowVisible(behind)) list.Add(behind);
                }
                return true;
            }, IntPtr.Zero);
            if (progman != IntPtr.Zero)
            {
                var inner = N.FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
                if (inner != IntPtr.Zero) list.Add(inner);
            }
            return list.Distinct();
        }

        static (uint[] buf, int w, int h)? Printar(IntPtr hwnd, int w, int h)
        {
            IntPtr screen = N.GetDC(IntPtr.Zero), dc = IntPtr.Zero, bmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                dc = N.CreateCompatibleDC(screen);
                var bi = new N.BITMAPINFO { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
                bmp = N.CreateDIBSection(screen, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
                if (bmp == IntPtr.Zero) return null;
                old = N.SelectObject(dc, bmp);
                if (!N.PrintWindow(hwnd, dc, 2 /*PW_RENDERFULLCONTENT*/)) return null;
                var buf = new uint[w * h];
                unsafe { fixed (uint* d = buf) Buffer.MemoryCopy((void*)bits, d, (long)w * h * 4, (long)w * h * 4); }
                for (int i = 0; i < buf.Length; i++) buf[i] |= 0xFF000000;
                return (buf, w, h);
            }
            catch (Exception ex) { Shell.Log("fundo (vivo): " + ex.Message); return null; }
            finally
            {
                if (old != IntPtr.Zero) N.SelectObject(dc, old);
                if (bmp != IntPtr.Zero) N.DeleteObject(bmp);
                if (dc != IntPtr.Zero) N.DeleteDC(dc);
                N.ReleaseDC(IntPtr.Zero, screen);
            }
        }

        /// <summary>Quase tudo preto (ou de uma cor só): a foto não pegou o papel vivo.</summary>
        static bool Preto(uint[] buf)
        {
            int n = 0, claros = 0, step = Math.Max(1, buf.Length / 4000);
            uint first = buf[0] & 0xFFFFFF; bool igual = true;
            for (int i = 0; i < buf.Length; i += step)
            {
                uint p = buf[i];
                int l = (int)((p >> 16) & 255) + (int)((p >> 8) & 255) + (int)(p & 255);
                if (l > 30) claros++;
                if ((p & 0xFFFFFF) != first) igual = false;
                n++;
            }
            return igual || claros < n / 50;
        }

        // ---------------- 2 e 3. papel de parede em arquivo ----------------

        /// <summary>O arquivo do papel de parede para cada monitor (prévia do Wallpaper Engine, ou o do Windows).</summary>
        static Dictionary<string, string> ArquivoDoPapel(System.Windows.Forms.Screen[] telas)
        {
            var r = new Dictionary<string, string>();
            var we = PreviasDoWallpaperEngine();
            if (we != null && we.Count > 0)
            {
                for (int i = 0; i < telas.Length; i++) r[Id(telas[i])] = we[Math.Min(i, we.Count - 1)];
                Shell.Log("fundo: prévia do Wallpaper Engine");
                return r;
            }
            var win = PapelDoWindows();
            if (win == null) return null;
            foreach (var s in telas) r[Id(s)] = win;
            return r;
        }

        /// <summary>Lê o config.json do Wallpaper Engine aberto (só leitura) e devolve as prévias escolhidas, por monitor.</summary>
        static List<string> PreviasDoWallpaperEngine()
        {
            try
            {
                string exe = null;
                foreach (var n in new[] { "wallpaper64", "wallpaper32" })
                    foreach (var p in Process.GetProcessesByName(n))
                        using (p) { try { exe ??= p.MainModule?.FileName; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
                if (exe == null) return null;
                var cfg = Path.Combine(Path.GetDirectoryName(exe)!, "config.json");
                if (!File.Exists(cfg)) return null;
                using var fs = new FileStream(cfg, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var doc = JsonDocument.Parse(fs, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                var files = new List<string>();
                Achar(doc.RootElement, files, 0);
                var previews = new List<string>();
                foreach (var f in files)
                {
                    var pv = Previa(f);
                    if (pv != null) previews.Add(pv);
                }
                return previews;
            }
            catch (Exception ex) { Shell.Log("fundo (wallpaper engine): " + ex.Message); return null; }
        }

        /// <summary>Procura "selectedwallpapers" → cada monitor → "file".</summary>
        static void Achar(JsonElement e, List<string> files, int depth)
        {
            if (depth > 8 || files.Count > 0 && depth > 0 && e.ValueKind != JsonValueKind.Object) return;
            if (e.ValueKind != JsonValueKind.Object) return;
            foreach (var p in e.EnumerateObject())
            {
                if (p.NameEquals("selectedwallpapers") && p.Value.ValueKind == JsonValueKind.Object)
                {
                    foreach (var mon in p.Value.EnumerateObject().OrderBy(m => m.Name))
                        if (mon.Value.ValueKind == JsonValueKind.Object && mon.Value.TryGetProperty("file", out var f) && f.ValueKind == JsonValueKind.String)
                            files.Add(f.GetString());
                    if (files.Count > 0) return;
                }
                else if (p.Value.ValueKind == JsonValueKind.Object) Achar(p.Value, files, depth + 1);
                if (files.Count > 0) return;
            }
        }

        /// <summary>De um project.json (ou do arquivo do papel), a imagem: o próprio arquivo se for imagem, senão a prévia.</summary>
        static string Previa(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            file = file.Replace('/', Path.DirectorySeparatorChar);
            var ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp" && File.Exists(file)) return file;
            var dir = Directory.Exists(file) ? file : Path.GetDirectoryName(file);
            if (dir == null || !Directory.Exists(dir)) return null;
            var proj = Path.Combine(dir, "project.json");
            if (File.Exists(proj))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(proj), new JsonDocumentOptions { AllowTrailingCommas = true });
                    var root = doc.RootElement;
                    if (root.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String && t.GetString()?.ToLowerInvariant() == "image"
                        && root.TryGetProperty("file", out var f) && f.ValueKind == JsonValueKind.String)
                    {
                        var img = Path.Combine(dir, f.GetString()!);
                        if (File.Exists(img)) return img;
                    }
                    if (root.TryGetProperty("preview", out var pv) && pv.ValueKind == JsonValueKind.String)
                    {
                        var img = Path.Combine(dir, pv.GetString()!);
                        if (File.Exists(img)) return img;
                    }
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            foreach (var n in new[] { "preview.jpg", "preview.png", "preview.gif" })
                if (File.Exists(Path.Combine(dir, n))) return Path.Combine(dir, n);
            return null;
        }

        /// <summary>O papel de parede do Windows (null se for cor sólida ou não existir).</summary>
        public static string PapelDoWindows()
        {
            var sb = new StringBuilder(520);
            if (N.SystemParametersInfo(0x0073 /*SPI_GETDESKWALLPAPER*/, sb.Capacity, sb, 0))
            {
                var p = sb.ToString();
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            }
            var t = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
            return File.Exists(t) ? t : null;
        }

        /// <summary>Arquivo de imagem lido já pequeno (e desfocado, com vidro). Guardado até o arquivo mudar.</summary>
        static BitmapSource Arquivo(string path, bool vidro)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                string chave = path + "|" + File.GetLastWriteTimeUtc(path).Ticks + "|" + vidro;
                lock (_lock) { if (_chaveCache == chave && _cache != null && _cache.TryGetValue(path, out var c)) return c; }
                var bi = new BitmapImage();
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    bi.BeginInit();
                    bi.StreamSource = fs;
                    bi.CacheOption = BitmapCacheOption.OnLoad; // lê tudo e solta o arquivo
                    bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    bi.DecodePixelWidth = vidro ? 480 : 2560; // com vidro: 1/8 de uma tela grande basta
                    bi.EndInit();
                }
                bi.Freeze();
                BitmapSource r = bi;
                if (vidro)
                {
                    var conv = new FormatConvertedBitmap(bi, PixelFormats.Bgra32, null, 0);
                    int w = conv.PixelWidth, h = conv.PixelHeight;
                    var buf = new uint[w * h];
                    conv.CopyPixels(buf, w * 4, 0);
                    r = Desfocado(buf, w, h, Math.Max(2, w / 64));
                }
                // não guarda a imagem: com a Tela de Descanso fora da tela, nada dela fica na memória
                return r;
            }
            catch (Exception ex) { Shell.Log("imagem de fundo: " + ex.Message); return null; }
        }

        // ---------------- a tela de agora ----------------

        static BitmapSource Foto(System.Drawing.Rectangle r, bool vidro)
        {
            try
            {
                if (!vidro)
                {
                    using var bmp = new System.Drawing.Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                    using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size);
                    return DeGdi(bmp);
                }
                // com vidro: já fotografa reduzida (1/8), o desfoque fica barato e igual ao de tamanho cheio
                int w = Math.Max(16, r.Width / 8), h = Math.Max(16, r.Height / 8);
                IntPtr screen = N.GetDC(IntPtr.Zero), dc = N.CreateCompatibleDC(screen);
                var bi = new N.BITMAPINFO { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
                IntPtr dib = N.CreateDIBSection(screen, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
                var old = N.SelectObject(dc, dib);
                try
                {
                    N.SetStretchBltMode(dc, 4 /*HALFTONE*/);
                    N.SetBrushOrgEx(dc, 0, 0, IntPtr.Zero);
                    N.StretchBlt(dc, 0, 0, w, h, screen, r.Left, r.Top, r.Width, r.Height, 0x00CC0020 /*SRCCOPY*/);
                    var buf = new uint[w * h];
                    unsafe { fixed (uint* d = buf) Buffer.MemoryCopy((void*)bits, d, (long)w * h * 4, (long)w * h * 4); }
                    return Desfocado(buf, w, h, Math.Max(2, w / 64));
                }
                finally
                {
                    N.SelectObject(dc, old); N.DeleteObject(dib); N.DeleteDC(dc); N.ReleaseDC(IntPtr.Zero, screen);
                }
            }
            catch (Exception ex) { Shell.Log("foto da tela: " + ex.Message); return null; }
        }

        static BitmapSource DeGdi(System.Drawing.Bitmap bmp)
        {
            var data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try
            {
                var s = BitmapSource.Create(bmp.Width, bmp.Height, 96, 96, PixelFormats.Bgr32, null, data.Scan0, data.Stride * bmp.Height, data.Stride);
                s.Freeze();
                return s;
            }
            finally { bmp.UnlockBits(data); }
        }

        /// <summary>Recorte de um monitor dentro da foto grande (reduzido e desfocado com vidro).</summary>
        static BitmapSource Recortar(uint[] buf, int stride, int x0, int y0, int w, int h, bool vidro)
        {
            int k = vidro ? 8 : 1;
            int sw = Math.Max(1, w / k), sh = Math.Max(1, h / k);
            var o = new uint[sw * sh];
            for (int y = 0; y < sh; y++)
                for (int x = 0; x < sw; x++)
                {
                    if (k == 1) { o[y * sw + x] = buf[(y0 + y) * stride + x0 + x]; continue; }
                    // média de um bloco k x k (redução limpa, sem serrilhado)
                    uint r = 0, g = 0, b = 0;
                    for (int yy = 0; yy < k; yy += 2)
                        for (int xx = 0; xx < k; xx += 2)
                        {
                            uint p = buf[(y0 + y * k + yy) * stride + x0 + x * k + xx];
                            r += (p >> 16) & 255; g += (p >> 8) & 255; b += p & 255;
                        }
                    int n = (k / 2) * (k / 2);
                    o[y * sw + x] = 0xFF000000 | ((r / (uint)n) << 16) | ((g / (uint)n) << 8) | (b / (uint)n);
                }
            if (vidro) return Desfocado(o, sw, sh, Math.Max(2, sw / 64));
            var s = BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgr32, null, o, sw * 4);
            s.Freeze();
            return s;
        }

        /// <summary>Desfoque de caixa em três passadas (quase igual ao gaussiano), numa imagem já pequena.</summary>
        static BitmapSource Desfocado(uint[] px, int w, int h, int r)
        {
            var tmp = new uint[px.Length];
            for (int pass = 0; pass < 3; pass++)
            {
                Caixa(px, tmp, w, h, r, true);
                Caixa(tmp, px, w, h, r, false);
            }
            // Esticar 8x direto na tela deixa um quadriculado leve (a interpolação linear "quebra" a cada pixel
            // pequeno). Aqui a imagem é ampliada 4x com interpolação suave, alisada mais uma vez e recebe um
            // pontilhado de 1 nível (sem faixas no degradê); na tela, o resto da ampliação é só 2x.
            const int k = 4;
            int bw = w * k, bh = h * k;
            var big = new uint[bw * bh];
            for (int y = 0; y < bh; y++)
            {
                double fy = (y + 0.5) / k - 0.5;
                int y0 = Math.Clamp((int)Math.Floor(fy), 0, h - 1), y1 = Math.Min(h - 1, y0 + 1);
                double ty = Math.Clamp(fy - y0, 0, 1);
                ty = ty * ty * (3 - 2 * ty); // curva suave entre os pontos (sem quinas)
                for (int x = 0; x < bw; x++)
                {
                    double fx = (x + 0.5) / k - 0.5;
                    int x0 = Math.Clamp((int)Math.Floor(fx), 0, w - 1), x1 = Math.Min(w - 1, x0 + 1);
                    double tx = Math.Clamp(fx - x0, 0, 1);
                    tx = tx * tx * (3 - 2 * tx);
                    uint a = px[y0 * w + x0], b = px[y0 * w + x1], c = px[y1 * w + x0], d = px[y1 * w + x1];
                    double Ch(int sh) =>
                        (((a >> sh) & 255) * (1 - tx) + ((b >> sh) & 255) * tx) * (1 - ty) + (((c >> sh) & 255) * (1 - tx) + ((d >> sh) & 255) * tx) * ty;
                    big[y * bw + x] = 0xFF000000 | ((uint)Ch(16) << 16) | ((uint)Ch(8) << 8) | (uint)Ch(0);
                }
            }
            var tmp2 = new uint[big.Length];
            Caixa(big, tmp2, bw, bh, k, true);
            Caixa(tmp2, big, bw, bh, k, false);
            var rnd = new Random(1);
            for (int i = 0; i < big.Length; i++)
            {
                uint p = big[i];
                int n = rnd.Next(3) - 1;
                int rr = Math.Clamp((int)((p >> 16) & 255) + n, 0, 255), gg = Math.Clamp((int)((p >> 8) & 255) + n, 0, 255), bb = Math.Clamp((int)(p & 255) + n, 0, 255);
                big[i] = 0xFF000000 | ((uint)rr << 16) | ((uint)gg << 8) | (uint)bb;
            }
            var s = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Bgr32, null, big, bw * 4);
            s.Freeze();
            return s;
        }

        /// <summary>Média móvel numa direção (bordas repetidas: os cantos não escurecem).</summary>
        static void Caixa(uint[] src, uint[] dst, int w, int h, int r, bool horiz)
        {
            int len = horiz ? w : h, lines = horiz ? h : w;
            int step = horiz ? 1 : w, lineStep = horiz ? w : 1;
            int n = r * 2 + 1;
            for (int l = 0; l < lines; l++)
            {
                int b0 = l * lineStep;
                int sr = 0, sg = 0, sb = 0;
                for (int k = -r; k <= r; k++)
                {
                    uint p = src[b0 + Math.Clamp(k, 0, len - 1) * step];
                    sr += (int)((p >> 16) & 255); sg += (int)((p >> 8) & 255); sb += (int)(p & 255);
                }
                for (int i = 0; i < len; i++)
                {
                    dst[b0 + i * step] = 0xFF000000 | ((uint)(sr / n) << 16) | ((uint)(sg / n) << 8) | (uint)(sb / n);
                    uint a = src[b0 + Math.Min(i + r + 1, len - 1) * step], d = src[b0 + Math.Max(i - r, 0) * step];
                    sr += (int)((a >> 16) & 255) - (int)((d >> 16) & 255);
                    sg += (int)((a >> 8) & 255) - (int)((d >> 8) & 255);
                    sb += (int)(a & 255) - (int)(d & 255);
                }
            }
        }

        static class N
        {
            [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
            [StructLayout(LayoutKind.Sequential)]
            public struct BITMAPINFO
            {
                public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
                public int bmiColors;
            }
            public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
            [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc proc, IntPtr l);
            [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
            [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
            [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
            [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
            [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
            [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint action, int param, StringBuilder sb, uint ini);
            [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
            [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
            [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
            [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
            [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
            [DllImport("gdi32.dll")] public static extern int SetStretchBltMode(IntPtr dc, int mode);
            [DllImport("gdi32.dll")] public static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr old);
            [DllImport("gdi32.dll")] public static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint rop);
        }
    }
}
