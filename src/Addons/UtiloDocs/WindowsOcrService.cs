using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using OpenCvSharp;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Utilo.Addons.Docs
{
    sealed record IdiomaDeOcr(string Codigo, string Nome);

    /// <summary>
    /// Quem lê o texto de uma imagem. A tela, as tabelas e a exportação só conhecem esta interface: um motor mais forte (por exemplo um
    /// modelo próprio para letra de mão) entra no lugar do Windows sem mexer no resto.
    /// </summary>
    interface IOcrProvider
    {
        IReadOnlyList<IdiomaDeOcr> Idiomas { get; }
        /// <summary>As palavras de uma página em pé, em cinza, com as caixas em frações dela.</summary>
        Task<List<Palavra>> Ler(Mat cinza, string idioma, CancellationToken fim);
    }

    /// <summary>O OCR que já vem no Windows (Windows.Media.Ocr): roda no PC, sem internet. Lê os idiomas que têm o pacote instalado.</summary>
    sealed class WindowsOcrService : IOcrProvider
    {
        public const string ComoInstalar = "Configurações do Windows > Hora e idioma > Idioma e região: adicione “Português (Brasil)” e, nos três pontinhos dele, em Opções de idioma, instale “Reconhecimento óptico de caracteres”.";

        public IReadOnlyList<IdiomaDeOcr> Idiomas
        {
            get
            {
                try { return OcrEngine.AvailableRecognizerLanguages.Select(l => new IdiomaDeOcr(l.LanguageTag, Nome(l))).OrderBy(l => l.Nome, StringComparer.CurrentCulture).ToList(); }
                catch (Exception ex) { Falha.Registrar(ex); return Array.Empty<IdiomaDeOcr>(); }
            }
        }

        static string Nome(Language l)
        {
            try { var c = new System.Globalization.CultureInfo(l.LanguageTag); var n = c.DisplayName; return char.ToUpper(n[0]) + n[1..]; }
            catch (System.Globalization.CultureNotFoundException) { return l.DisplayName; }
        }

        public async Task<List<Palavra>> Ler(Mat cinza, string idioma, CancellationToken fim)
        {
            var motor = (idioma == null ? null : OcrEngine.TryCreateFromLanguage(new Language(idioma))) ?? OcrEngine.TryCreateFromUserProfileLanguages()
                ?? throw new ErroDeArquivo("O Windows não tem nenhum pacote de OCR instalado.");
            // letra miúda (foto pequena) é lida melhor ampliada; o motor tem um tamanho máximo
            double maior = Math.Max(cinza.Width, cinza.Height), teto = OcrEngine.MaxImageDimension;
            double k = Math.Min(teto / maior, maior < 1700 ? 2 : 1);
            using var m = new Mat();
            if (Math.Abs(k - 1) < 0.01) cinza.CopyTo(m); else Cv2.Resize(cinza, m, new OpenCvSharp.Size(Math.Max(40, Math.Floor(cinza.Width * k)), Math.Max(40, Math.Floor(cinza.Height * k))), 0, 0, k < 1 ? InterpolationFlags.Area : InterpolationFlags.Cubic);
            int w = m.Width, h = m.Height;
            m.GetArray(out byte[] pontos);
            using var foto = SoftwareBitmap.CreateCopyFromBuffer(pontos.AsBuffer(), BitmapPixelFormat.Gray8, w, h);
            var r = await motor.RecognizeAsync(foto).AsTask(fim).ConfigureAwait(false);

            // texto torto: as caixas vêm no papel endireitado pelo motor, girado em volta do centro da imagem
            double a = (r.TextAngle ?? 0) * Math.PI / 180, cos = Math.Cos(a), sen = Math.Sin(a);
            var saida = new List<Palavra>();
            foreach (var l in r.Lines)
                foreach (var p in l.Words)
                {
                    if (string.IsNullOrWhiteSpace(p.Text)) continue;
                    var b = p.BoundingRect;
                    double cx = b.X + b.Width / 2 - w / 2.0, cy = b.Y + b.Height / 2 - h / 2.0;
                    double x = cx * cos - cy * sen + w / 2.0, y = cx * sen + cy * cos + h / 2.0;
                    double rw = b.Width / w, rh = b.Height / h;
                    saida.Add(new Palavra { Texto = p.Text, Caixa = new Ret(Math.Clamp(x / w - rw / 2, 0, 1 - rw), Math.Clamp(y / h - rh / 2, 0, 1 - rh), rw, rh) });
                }
            return saida;
        }
    }

    /// <summary>O caminho inteiro da leitura de uma página: endireitar, limpar, ler, achar tabelas e pôr na ordem.</summary>
    static class Ocr
    {
        public static IOcrProvider Motor { get; set; } = new WindowsOcrService();

        /// <summary>
        /// O idioma a usar: o escolhido em Configurações, se ainda estiver instalado; senão português do Brasil, qualquer português, inglês e, por
        /// fim, o que houver. Nulo: nenhum pacote instalado.
        /// </summary>
        public static IdiomaDeOcr Escolher(IReadOnlyList<IdiomaDeOcr> ha, string preferido) =>
            ha.FirstOrDefault(i => i.Codigo.Equals(preferido, StringComparison.OrdinalIgnoreCase))
            ?? ha.FirstOrDefault(i => i.Codigo.Equals("pt-BR", StringComparison.OrdinalIgnoreCase)) ?? ha.FirstOrDefault(i => Portugues(i.Codigo))
            ?? ha.FirstOrDefault(i => i.Codigo.StartsWith("en", StringComparison.OrdinalIgnoreCase)) ?? ha.FirstOrDefault();

        public static bool Portugues(string codigo) => codigo != null && codigo.StartsWith("pt", StringComparison.OrdinalIgnoreCase);

        /// <param name="reta">A página já endireitada e girada, sem filtro: a mesma geometria que a tela mostra.</param>
        public static async Task<Leitura> Ler(Mat reta, string idioma, CancellationToken fim)
        {
            using var limpa = await Task.Run(() => EnhanceService.Aplicar(reta, Filtro.Cinza), fim).ConfigureAwait(false);
            using var letras = limpa.Clone();
            await Task.Run(() => TableDetectionService.ApagarRiscos(letras), fim).ConfigureAwait(false);
            var palavras = await Motor.Ler(letras, idioma, fim).ConfigureAwait(false);
            fim.ThrowIfCancellationRequested();
            double pr = (double)reta.Height / reta.Width;
            var t = await Task.Run(() => TableDetectionService.Detectar(limpa, palavras, pr), fim).ConfigureAwait(false);
            palavras.AddRange(await EmptyCellReader.Ler(Motor, letras, t, palavras, idioma, fim).ConfigureAwait(false));
            return await Task.Run(() => new Leitura { Idioma = idioma, Proporcao = pr, Tabelas = t, Linhas = TextLayout.Ordenar(palavras, t, pr) }, fim).ConfigureAwait(false);
        }
    }
}
