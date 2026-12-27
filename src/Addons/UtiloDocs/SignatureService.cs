using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenCvSharp;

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
        public BitmapSource Tela => _tela ??= SignatureService.Abrir(Png);
        public void Soltar() => _tela = null;
    }

    /// <summary>
    /// As assinaturas da pessoa. As guardadas ficam em %AppData%\Utilo\UtiloDocs\signatures, cifradas com a DPAPI do Windows para esta conta:
    /// copiar o arquivo para outro PC ou outra conta não serve de nada. As outras vivem só na memória.
    /// </summary>
    static class SignatureService
    {
        static readonly byte[] Marca = Encoding.ASCII.GetBytes("UTILO-SIG1\0");
        static readonly List<Assinatura> _todas = new();
        static bool _lidas;

        public static IReadOnlyList<Assinatura> Todas => _todas;
        public static string Pasta => Disk.AppData(Path.Combine("UtiloDocs", "signatures"));

        /// <summary>Lê as guardadas na primeira vez que o painel Assinar abre.</summary>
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

        static double AspectoDe(byte[] png) { using var m = Cv2.ImDecode(png, ImreadModes.Unchanged); return m.Empty() ? 1 : (double)m.Width / m.Height; }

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

        /// <param name="largura">Reduz ao abrir, com boa qualidade: um traço fino encolhido só na hora de desenhar fica serrilhado.</param>
        public static BitmapSource Abrir(byte[] png, int largura = 0)
        {
            var b = new BitmapImage();
            b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(png);
            if (largura > 0) b.DecodePixelWidth = largura;
            b.EndInit(); b.Freeze();
            return b;
        }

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

        /// <summary>Um texto como imagem transparente: o nome em letra de mão ou a data.</summary>
        public static byte[] DoTexto(string texto, FontFamily letra, Color cor, double corpo = 72, FontStyle? estilo = null)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            var t = new FormattedText(texto.Trim(), CultureInfo.GetCultureInfo("pt-BR"), FlowDirection.LeftToRight, new Typeface(letra, estilo ?? FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), corpo, Tokens.Pincel(cor), 1);
            // letra de mão passa da própria caixa: folga em volta, que o recorte rente tira
            double f = corpo * 0.5;
            return Desenhar(t.WidthIncludingTrailingWhitespace + 2 * f, t.Height + 2 * f, d => d.DrawText(t, new System.Windows.Point(f, f)));
        }

        static byte[] Desenhar(double w, double h, Action<DrawingContext> faz)
        {
            double k = Math.Clamp(1600 / Math.Max(w, h), 1, 4);
            var v = new DrawingVisual();
            using (var d = v.RenderOpen()) { d.PushTransform(new ScaleTransform(k, k)); faz(d); d.Pop(); }
            var b = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(w * k)), Math.Max(1, (int)Math.Ceiling(h * k)), 96, 96, PixelFormats.Pbgra32);
            b.Render(v);
            var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
            using var m = new Mat(c.PixelHeight, c.PixelWidth, MatType.CV_8UC4);
            c.CopyPixels(Int32Rect.Empty, m.Data, (int)(m.Step() * m.Height), (int)m.Step());
            return EmPng(m);
        }

        static byte[] EmPng(Mat bgra)
        {
            using var r = EnhanceService.Rente(bgra);
            if (r == null) return null;
            Cv2.ImEncode(".png", r, out var b);
            return b;
        }

        /// <summary>
        /// A assinatura de uma foto ou de um PNG: um que já é transparente fica como está; numa foto do papel, o fundo sai sozinho. Nulo se não
        /// há traço nenhum.
        /// </summary>
        public static async Task<byte[]> DaImagem(string arquivo)
        {
            if (Path.GetExtension(arquivo).Equals(".png", StringComparison.OrdinalIgnoreCase))
            {
                var pronta = await Task.Run(() =>
                {
                    using var m = Cv2.ImDecode(File.ReadAllBytes(arquivo), ImreadModes.Unchanged);
                    if (m.Empty() || m.Type() != MatType.CV_8UC4) return null;
                    using var a = m.ExtractChannel(3);
                    return Cv2.CountNonZero(a) < a.Total() * 0.9 ? EmPng(m) : null;
                });
                if (pronta != null) return pronta;
            }
            using var foto = await DocumentLoader.Abrir(new Pagina { Arquivo = arquivo }, 2000, default);
            return await Task.Run(() =>
            {
                using var t = EnhanceService.SoATinta(foto);
                if (t == null) return null;
                Cv2.ImEncode(".png", t, out var b);
                return b;
            });
        }
    }
}
