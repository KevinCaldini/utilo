using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Utilo.Addons.Pdf;

// A janela "Nova assinatura" é a do Utilo Docs, linkada: o que ela chama tem os mesmos nomes aqui, sem o OpenCV e com a pasta desta extensão.
namespace Utilo.Addons.Docs
{
    /// <summary>Uma assinatura pronta para usar: um PNG transparente recortado rente.</summary>
    sealed class Assinatura
    {
        public string Id;
        public byte[] Png;
        public double Aspecto = 1;
        /// <summary>Está no disco, cifrada. Falso: só até fechar o Utilo.</summary>
        public bool Guardada;
        BitmapSource _tela;
        public BitmapSource Tela => _tela ??= Midia.Abrir(Png, 480);
        public void Soltar() => _tela = null;
    }

    /// <summary>
    /// As assinaturas da pessoa. As guardadas ficam em %AppData%\Utilo\UtiloPDF\signatures, cifradas com a DPAPI do Windows para esta conta:
    /// copiar o arquivo para outro PC ou outra conta não serve de nada. As outras vivem só na memória.
    /// </summary>
    static class SignatureService
    {
        static readonly byte[] Marca = Encoding.ASCII.GetBytes("UTILO-SIG1\0");
        static readonly List<Assinatura> _todas = new();
        static bool _lidas;

        public static IReadOnlyList<Assinatura> Todas => _todas;
        static string Pasta => Disk.AppData(Path.Combine("UtiloPDF", "signatures"));

        /// <summary>Lê as guardadas na primeira vez que a gaveta Assinaturas abre.</summary>
        public static async Task Carregar()
        {
            if (_lidas) return;
            _lidas = true;
            var l = await Task.Run(() =>
            {
                var r = new List<Assinatura>();
                foreach (var a in Directory.EnumerateFiles(Pasta, "*.sig").OrderBy(x => x))
                    try
                    {
                        var b = File.ReadAllBytes(a);
                        if (!b.AsSpan().StartsWith(Marca)) throw new InvalidDataException("arquivo de assinatura desconhecido");
                        var png = Cofre.Abrir(b[Marca.Length..]);
                        r.Add(new Assinatura { Id = Path.GetFileNameWithoutExtension(a), Png = png, Aspecto = AspectoDe(png), Guardada = true });
                    }
                    // de outra conta, ou danificada: não aparece, mas o arquivo continua lá
                    catch (Exception ex) { Falha.Registrar(ex); }
                return r;
            });
            _todas.InsertRange(0, l);
        }

        static double AspectoDe(byte[] png) { var b = Midia.Abrir(png); return (double)b.PixelWidth / b.PixelHeight; }

        /// <summary>Entra na lista, por enquanto só na memória.</summary>
        public static Assinatura Nova(byte[] png)
        {
            var a = new Assinatura { Id = DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N")[..6], Png = png, Aspecto = AspectoDe(png) };
            _todas.Add(a);
            return a;
        }

        /// <summary>Vai cifrada para o disco. Se a cifra falhar, nada é gravado e a exceção sai.</summary>
        public static async Task Guardar(Assinatura a) { await Task.Run(() => Gravar(a)); a.Guardada = true; }

        static void Gravar(Assinatura a)
        {
            // de propósito sem Cofre.Gravar, que na falta da DPAPI grava aberto: assinatura nunca vai para o disco sem cifra
            var cifrada = Cofre.Fechar(a.Png);
            var ate = Path.Combine(Pasta, a.Id + ".sig"); var tmp = ate + ".tmp";
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(Marca); f.Write(cifrada); f.Flush(true); }
            File.Move(tmp, ate, true);
        }

        public static void Excluir(Assinatura a)
        {
            _todas.Remove(a);
            if (!a.Guardada) return;
            try { File.Delete(Path.Combine(Pasta, a.Id + ".sig")); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        }

        public static void ExcluirGuardadas() { foreach (var a in _todas.Where(a => a.Guardada).ToList()) Excluir(a); }
        public static void SoltarImagens() { foreach (var a in _todas) a.Soltar(); }

        public static BitmapSource Abrir(byte[] png) => Midia.Abrir(png, 1024);

        // ---------------- fazer ----------------

        public static readonly Color Preta = Color.FromRgb(0x14, 0x14, 0x14), Azul = Color.FromRgb(0x16, 0x3A, 0x70);

        /// <summary>O traço da pessoa numa resolução boa para imprimir, recortado rente. Nulo: nada desenhado.</summary>
        public static byte[] DosTracos(StrokeCollection tracos)
        {
            if (tracos.Count == 0) return null;
            var c = tracos.GetBounds(); c.Inflate(4, 4);
            return Desenhar(c.Width, c.Height, d => { d.PushTransform(new TranslateTransform(-c.X, -c.Y)); tracos.Draw(d); d.Pop(); });
        }

        /// <summary>As letras de mão instaladas, até quatro. As quatro primeiras vêm em todo Windows 11.</summary>
        public static IReadOnlyList<FontFamily> Letras()
        {
            var ha = Fonts.SystemFontFamilies.Select(f => f.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var r = new[] { "Segoe Script", "Ink Free", "Gabriola", "Segoe Print", "Lucida Handwriting", "Brush Script MT", "Freestyle Script", "Monotype Corsiva", "Mistral", "Bradley Hand ITC" }.Where(ha.Contains).Take(4).Select(n => new FontFamily(n)).ToList();
            if (r.Count == 0) r.Add(new FontFamily("Segoe UI"));
            return r;
        }

        /// <summary>O nome em letra de mão como imagem transparente.</summary>
        public static byte[] DoTexto(string texto, FontFamily letra, Color cor)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            const double corpo = 72, f = corpo * 0.5;      // letra de mão passa da própria caixa: folga em volta, que o recorte rente tira
            var t = new FormattedText(texto.Trim(), Medida.Portugues, FlowDirection.LeftToRight, new Typeface(letra, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), corpo, Tokens.Pincel(cor), 1);
            return Desenhar(t.WidthIncludingTrailingWhitespace + 2 * f, t.Height + 2 * f, d => d.DrawText(t, new Point(f, f)));
        }

        static byte[] Desenhar(double w, double h, Action<DrawingContext> faz)
        {
            double k = Math.Clamp(1600 / Math.Max(w, h), 1, 4);
            var v = new DrawingVisual();
            using (var d = v.RenderOpen()) { d.PushTransform(new ScaleTransform(k, k)); faz(d); d.Pop(); }
            var b = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(w * k)), Math.Max(1, (int)Math.Ceiling(h * k)), 96, 96, PixelFormats.Pbgra32);
            b.Render(v);
            return Rente(Midia.Pixels(b), b.PixelWidth, b.PixelHeight);
        }

        /// <summary>Só o pedaço em que há tinta, em PNG. Nulo: não há nenhuma.</summary>
        static byte[] Rente(byte[] p, int w, int h)
        {
            int x0 = w, y0 = h, x1 = -1, y1 = -1;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (p[(y * w + x) * 4 + 3] > 10) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            if (x1 < x0) return null;
            var s = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, p, w * 4);
            return Midia.Png(new CroppedBitmap(s, new Int32Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1)));
        }

        /// <summary>
        /// A assinatura de uma foto ou de um PNG: um que já é transparente fica como está; numa foto do papel, o fundo sai sozinho. Nulo se não
        /// há traço nenhum.
        /// </summary>
        public static Task<byte[]> DaImagem(string arquivo) => Task.Run(() =>
        {
            var foto = Midia.Abrir(Midia.DeArquivo(arquivo), 1600); int w = foto.PixelWidth, h = foto.PixelHeight; var p = Midia.Pixels(foto);
            int vazios = 0; for (int i = 3; i < p.Length; i += 4) if (p[i] < 25) vazios++;
            return Rente(vazios > w * h / 10 ? p : SoATinta(p, w, h), w, h);
        });

        /// <summary>
        /// O papel de cada região é a parte mais clara em volta dela: assim uma sombra na foto não vira tinta. O que é bem mais escuro que o papel
        /// fica; o resto some aos poucos, com a borda do traço macia.
        /// </summary>
        static byte[] SoATinta(byte[] p, int w, int h)
        {
            var luz = new byte[w * h]; for (int i = 0; i < luz.Length; i++) luz[i] = (byte)((p[4 * i] * 29 + p[4 * i + 1] * 150 + p[4 * i + 2] * 77) >> 8);
            int lado = Math.Max(8, Math.Max(w, h) / 40), gw = (w + lado - 1) / lado, gh = (h + lado - 1) / lado; var papel = new double[gw * gh]; var conta = new int[256];
            for (int gy = 0; gy < gh; gy++)
                for (int gx = 0; gx < gw; gx++)
                {
                    // o tom que 85% do quadradinho e dos vizinhos não passam
                    Array.Clear(conta); int n = 0;
                    for (int y = Math.Max(0, (gy - 1) * lado); y < Math.Min(h, (gy + 2) * lado); y += 2) for (int x = Math.Max(0, (gx - 1) * lado); x < Math.Min(w, (gx + 2) * lado); x += 2) { conta[luz[y * w + x]]++; n++; }
                    int acima = 0, t = 255; while (t > 0 && (acima += conta[t]) < n * 0.15) t--;
                    papel[gy * gw + gx] = Math.Max(40, t);
                }
            var r = new byte[p.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double fx = Math.Clamp((x + 0.5) / lado - 0.5, 0, gw - 1), fy = Math.Clamp((y + 0.5) / lado - 0.5, 0, gh - 1); int a = (int)fx, b = (int)fy, a2 = Math.Min(a + 1, gw - 1), b2 = Math.Min(b + 1, gh - 1); fx -= a; fy -= b;
                    double fundo = (papel[b * gw + a] * (1 - fx) + papel[b * gw + a2] * fx) * (1 - fy) + (papel[b2 * gw + a] * (1 - fx) + papel[b2 * gw + a2] * fx) * fy;
                    int i = y * w + x; double escuro = 1 - luz[i] / fundo, alfa = Math.Clamp((escuro - 0.16) / 0.26, 0, 1); if (alfa <= 0) continue;
                    // a cor da borda do traço é tinta misturada com papel: aqui ela volta a ser só tinta
                    for (int c = 0; c < 3; c++) r[4 * i + c] = (byte)Math.Clamp((p[4 * i + c] - (1 - alfa) * fundo) / alfa, 0, 255);
                    r[4 * i + 3] = (byte)(alfa * 255);
                }
            // sujeira do papel: um ponto sem companhia não é traço
            var limpo = (byte[])r.Clone();
            for (int y = 1; y < h - 1; y++) for (int x = 1; x < w - 1; x++)
                {
                    int i = (y * w + x) * 4 + 3; if (r[i] == 0) continue; int perto = 0;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (r[i + (dy * w + dx) * 4] > 60) perto++;
                    if (perto < 3) limpo[i] = 0;
                }
            return limpo;
        }
    }

    static class SignPanel { public static readonly Brush PapelNoHover = Tokens.Pincel(Color.FromRgb(0xEE, 0xF5, 0xFB)); }

    static class DocumentLoader
    {
        public static string Traduzir(Exception ex, string arquivo)
        {
            Falha.Registrar(ex);
            return ex is FileNotFoundException or DirectoryNotFoundException ? "O arquivo não foi encontrado." : ex is UnauthorizedAccessException ? "O Windows não deixou abrir este arquivo." : ex is IOException ? "O arquivo está aberto em outro programa." : "O Windows não consegue abrir esta imagem.";
        }
    }

    static class UtiloDocsTooltips
    {
        public static T Guardar<T>(T el) where T : FrameworkElement => UtiloPdfTooltips.GuardarAssinatura(el);
    }
}
