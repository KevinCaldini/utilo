using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Utilo.Addons
{
    /// <summary>
    /// O tom do Mica calculado aqui, para uma janela sem a moldura do Windows (PanelWindow semMoldura): com cantos de 8 px, a moldura traz sempre a
    /// sombra pesada, e recortada ela perde o Mica. A conta é a do Windows 11: o papel de parede bem desfocado dá o matiz, e a luminosidade é fixa.
    /// Medido no PC do Kevin contra o Mica de verdade: diferença máxima de 1 em 255 nos três canais.
    ///
    /// O papel de parede só é lido fora da linha da interface, em 1/16 do tamanho, e guardado até ele, o monitor ou o arquivo mudarem.
    /// </summary>
    static class MicaProprio
    {
        const int K = 16;                       // cada ponto do cálculo vale 16 px da tela
        const double Desfoque = 120.0 / K;

        public sealed record Pronto(string Chave, Int32Rect Monitor, BitmapSource Escuro, BitmapSource Claro);

        static readonly object _vez = new();
        static Pronto _ultimo;

        /// <summary>O material do monitor em que está este ponto da tela (nulo: sem papel de parede legível ou com a transparência desligada no Windows).</summary>
        public static Task<Pronto> De(int x, int y)
        {
            var fim = new TaskCompletionSource<Pronto>(TaskCreationOptions.RunContinuationsAsynchronously);
            // o objeto do papel de parede é de uma linha só (STA)
            var t = new Thread(() =>
            {
                Pronto p = null;
                try { lock (_vez) p = Montar(x, y); }
                catch (Exception ex) { Falha.Registrar(ex); }
                fim.SetResult(p);
            }) { IsBackground = true, Name = "Utilo Mica" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
            return fim.Task;
        }

        static Pronto Montar(int x, int y)
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) is 0) return null;
            var tipo = Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"), false); if (tipo == null) return null;
            var d = (IDesktopWallpaper)Activator.CreateInstance(tipo);
            try
            {
                d.GetPosition(out int modo); d.GetBackgroundColor(out uint cor); d.GetMonitorDevicePathCount(out uint n);
                RECT m = default, tudo = default; string arquivo = null; bool achou = false;
                for (uint i = 0; i < n; i++)
                {
                    d.GetMonitorDevicePathAt(i, out var nome); RECT r;
                    try { d.GetMonitorRECT(nome, out r); } catch (COMException) { continue; }       // monitor desligado: continua na lista, sem tamanho
                    if (r.R <= r.L || r.B <= r.T) continue;
                    tudo = tudo.R <= tudo.L ? r : new RECT { L = Math.Min(tudo.L, r.L), T = Math.Min(tudo.T, r.T), R = Math.Max(tudo.R, r.R), B = Math.Max(tudo.B, r.B) };
                    if (achou && !(x >= r.L && x < r.R && y >= r.T && y < r.B)) continue;
                    m = r; achou = true; d.GetWallpaper(nome, out arquivo);
                }
                if (!achou) return null;
                bool tem = !string.IsNullOrEmpty(arquivo) && File.Exists(arquivo);
                var chave = $"{arquivo}|{(tem ? File.GetLastWriteTimeUtc(arquivo).Ticks : 0)}|{modo}|{cor}|{m.L},{m.T},{m.R},{m.B}|{tudo.L},{tudo.T},{tudo.R},{tudo.B}";
                if (_ultimo?.Chave == chave) return _ultimo;
                int w = Math.Max(1, (m.R - m.L + K - 1) / K), h = Math.Max(1, (m.B - m.T + K - 1) / K);
                var p = new float[w * h * 3]; for (int i = 0; i < p.Length; i += 3) { p[i] = cor & 255; p[i + 1] = cor >> 8 & 255; p[i + 2] = cor >> 16 & 255; }
                if (tem) Por(p, w, h, arquivo, modo, m, tudo);
                Desfocar(p, w, h);
                return _ultimo = new Pronto(chave, new Int32Rect(m.L, m.T, m.R - m.L, m.B - m.T), Pintar(p, w, h, 32, 0.2), Pintar(p, w, h, 243, 0.5));
            }
            finally { Marshal.FinalReleaseComObject(d); }
        }

        /// <summary>A imagem no lugar em que o Windows a põe (centro, lado a lado, esticar, ajustar, preencher ou estender), em pontos do cálculo.</summary>
        static void Por(float[] p, int w, int h, string arquivo, int modo, RECT m, RECT tudo)
        {
            using var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var cab = BitmapDecoder.Create(f, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            double iw = cab.PixelWidth, ih = cab.PixelHeight, mw = m.R - m.L, mh = m.B - m.T, ox = 0, oy = 0;
            if (modo == 5) { mw = tudo.R - tudo.L; mh = tudo.B - tudo.T; ox = tudo.L - m.L; oy = tudo.T - m.T; }
            double kx = modo switch { 0 or 1 => 1, 2 => mw / iw, 3 => Math.Min(mw / iw, mh / ih), _ => Math.Max(mw / iw, mh / ih) }, ky = modo == 2 ? mh / ih : kx;
            double x0 = modo == 1 ? 0 : ox + (mw - iw * kx) / 2, y0 = modo == 1 ? 0 : oy + (mh - ih * ky) / 2;
            f.Position = 0;
            var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; b.StreamSource = f; b.DecodePixelWidth = (int)Math.Clamp(iw * kx / K * 2, 1, iw); b.EndInit();
            var s = new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0); int bw = s.PixelWidth, bh = s.PixelHeight; var q = new byte[bw * bh * 4]; s.CopyPixels(q, bw * 4, 0);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float r = 0, g = 0, a = 0; int n = 0;
                    for (int j = 0; j < 4; j++)
                    {
                        double u = ((x + 0.25 + j % 2 * 0.5) * K - x0) / (iw * kx), v = ((y + 0.25 + j / 2 * 0.5) * K - y0) / (ih * ky);
                        if (modo == 1) { u -= Math.Floor(u); v -= Math.Floor(v); }
                        if (u < 0 || u >= 1 || v < 0 || v >= 1) continue;
                        int i = ((int)(v * bh) * bw + (int)(u * bw)) * 4; a += q[i]; g += q[i + 1]; r += q[i + 2]; n++;
                    }
                    if (n == 0) continue;
                    int o = (y * w + x) * 3; float resto = 4 - n; p[o] = (r + p[o] * resto) / 4; p[o + 1] = (g + p[o + 1] * resto) / 4; p[o + 2] = (a + p[o + 2] * resto) / 4;
                }
        }

        static void Desfocar(float[] p, int w, int h)
        {
            int al = (int)Math.Ceiling(Desfoque * 3); var peso = new float[al * 2 + 1]; float soma = 0;
            for (int i = -al; i <= al; i++) soma += peso[i + al] = (float)Math.Exp(-i * i / (2 * Desfoque * Desfoque));
            for (int i = 0; i < peso.Length; i++) peso[i] /= soma;
            var t = new float[p.Length];
            void Passar(float[] de, float[] para, bool deitado)
            {
                int lado = deitado ? w : h;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        for (int c = 0; c < 3; c++)
                        {
                            float v = 0; int aqui = deitado ? x : y;
                            for (int i = -al; i <= al; i++) { int k = Math.Clamp(aqui + i, 0, lado - 1); v += peso[i + al] * de[((deitado ? y : k) * w + (deitado ? k : x)) * 3 + c]; }
                            para[(y * w + x) * 3 + c] = v;
                        }
            }
            Passar(p, t, true); Passar(t, p, false);
        }

        /// <summary>Matiz do papel de parede com a luminosidade do tema, misturado ao cinza do tema (é a receita do Mica: 20% no escuro e 50% no claro).</summary>
        internal static (double R, double G, double B) Tom(double r, double g, double b, double luz, double quanto)
        {
            double l = 0.3 * r + 0.59 * g + 0.11 * b; r += luz - l; g += luz - l; b += luz - l;
            double menor = Math.Min(r, Math.Min(g, b)), maior = Math.Max(r, Math.Max(g, b)), k = 1;
            if (menor < 0) k = luz / (luz - menor); if (maior > 255) k = Math.Min(k, (255 - luz) / (maior - luz));
            k *= quanto; return (luz + (r - luz) * k, luz + (g - luz) * k, luz + (b - luz) * k);
        }

        static BitmapSource Pintar(float[] p, int w, int h, double luz, double quanto)
        {
            var q = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) { var (r, g, b) = Tom(p[i * 3], p[i * 3 + 1], p[i * 3 + 2], luz, quanto); q[i * 4] = (byte)Math.Round(b); q[i * 4 + 1] = (byte)Math.Round(g); q[i * 4 + 2] = (byte)Math.Round(r); q[i * 4 + 3] = 255; }
            var s = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, q, w * 4); s.Freeze(); return s;
        }

        /// <summary>O pedaço do material que fica atrás de uma janela (posição e tamanho em pixels da tela).</summary>
        public static Brush Atras(Pronto p, bool claro, Rect janela)
        {
            var b = new ImageBrush(claro ? p.Claro : p.Escuro) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = Pedaco(p, janela) };
            RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.Linear); return b;
        }
        public static Rect Pedaco(Pronto p, Rect j) => new((j.X - p.Monitor.X) / K, (j.Y - p.Monitor.Y) / K, Math.Max(1, j.Width / K), Math.Max(1, j.Height / K));

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string arquivo);
            void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] out string arquivo);
            void GetMonitorDevicePathAt(uint i, [MarshalAs(UnmanagedType.LPWStr)] out string monitor);
            void GetMonitorDevicePathCount(out uint n);
            void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out RECT r);
            void SetBackgroundColor(uint c);
            void GetBackgroundColor(out uint c);
            void SetPosition(int p);
            void GetPosition(out int p);
        }
    }
}
