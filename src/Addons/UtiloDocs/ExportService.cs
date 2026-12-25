using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenCvSharp;

namespace Utilo.Addons.Docs
{
    enum FormatoDeSaida { Pdf, Word, Excel, Csv, Png, Jpg, Texto }

    /// <summary>
    /// Leva as páginas para um arquivo. Trabalha uma página por vez, a partir da foto inteira, e escreve num arquivo temporário que só toma
    /// o nome escolhido quando está completo: cancelar ou faltar espaço nunca estraga um arquivo que já existia.
    /// </summary>
    static class ExportService
    {
        public static string Extensao(FormatoDeSaida f) => f switch { FormatoDeSaida.Pdf => ".pdf", FormatoDeSaida.Word => ".docx", FormatoDeSaida.Excel => ".xlsx", FormatoDeSaida.Csv => ".csv", FormatoDeSaida.Png => ".png", FormatoDeSaida.Jpg => ".jpg", _ => ".txt" };
        public static string Nome(FormatoDeSaida f) => f switch { FormatoDeSaida.Pdf => "PDF pesquisável (.pdf)", FormatoDeSaida.Word => "Word (.docx)", FormatoDeSaida.Excel => "Excel (.xlsx)", FormatoDeSaida.Csv => "CSV (.csv)", FormatoDeSaida.Png => "Imagem PNG (.png)", FormatoDeSaida.Jpg => "Imagem JPG (.jpg)", _ => "Texto (.txt)" };
        public static bool EhImagem(FormatoDeSaida f) => f is FormatoDeSaida.Png or FormatoDeSaida.Jpg;
        static bool PrecisaDeTexto(FormatoDeSaida f) => !EhImagem(f);

        /// <summary>Nada para exportar neste formato, com o motivo para a tela.</summary>
        public sealed class SemConteudo : Exception { public SemConteudo(string t) : base(t) { } }

        sealed record Pronta(Mat Imagem, Leitura Leitura, List<LinhaLida> Linhas);

        /// <param name="destino">O arquivo; com várias imagens, a pasta.</param>
        /// <returns>O que foi criado: o arquivo ou a pasta.</returns>
        public static async Task<string> Exportar(IReadOnlyList<Pagina> paginas, FormatoDeSaida f, string destino, Preferencias p, string idioma, IProgress<double> andou, CancellationToken fim)
        {
            var boas = paginas.Where(x => x.Erro == null).ToList();
            if (boas.Count == 0) throw new SemConteudo("Nenhuma página pôde ser aberta para exportar.");
            if (EhImagem(f) && boas.Count > 1) return await Imagens(boas, f, destino, andou, fim).ConfigureAwait(false);

            Directory.CreateDirectory(Path.GetDirectoryName(destino));
            var tmp = destino + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            try
            {
                switch (f)
                {
                    case FormatoDeSaida.Pdf: await Pdf(boas, tmp, Path.GetFileNameWithoutExtension(destino), idioma, andou, fim).ConfigureAwait(false); break;
                    case FormatoDeSaida.Png or FormatoDeSaida.Jpg: await Imagem(boas[0], f, tmp, fim).ConfigureAwait(false); break;
                    default: await Texto(boas, f, tmp, p, idioma, andou, fim).ConfigureAwait(false); break;
                }
                fim.ThrowIfCancellationRequested();
                File.Move(tmp, destino, true);
                return destino;
            }
            finally { Apagar(tmp); }
        }

        static void Apagar(string tmp) { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); } }

        // ---------------- cada página, na resolução inteira ----------------

        /// <summary>A página da foto inteira, endireitada e com o filtro. Lê o texto se ele for preciso e ainda não houver.</summary>
        static async Task<Pronta> Preparar(Pagina x, bool imagem, bool texto, string idioma, CancellationToken fim)
        {
            Mat reta = null;
            try
            {
                if (imagem || (texto && x.Leitura == null))
                {
                    using var foto = await DocumentLoader.Abrir(x, 0, fim).ConfigureAwait(false);
                    await DocumentPipeline.Procurar(x, foto, fim).ConfigureAwait(false);
                    var a = x.Ajuste;
                    reta = await Task.Run(() => PerspectiveService.Endireitar(foto, a.Cantos, a.Giro), fim).ConfigureAwait(false);
                    if (texto && x.Leitura == null)
                    {
                        var l = await Ocr.Ler(reta, idioma, fim).ConfigureAwait(false);
                        // a página pode ter mudado na tela durante a leitura
                        if (x.Ajuste.Cantos.SequenceEqual(a.Cantos) && x.Giro == a.Giro) x.Leitura = l; else return await Preparar(x, imagem, texto, idioma, fim).ConfigureAwait(false);
                    }
                }
                Mat pronta = null;
                if (imagem)
                {
                    var a = x.Ajuste; var selos = x.Selos.ToList(); var de = reta;
                    pronta = await Task.Run(() => EnhanceService.Assinar(EnhanceService.Aplicar(de, a.Filtro, a.Brilho, a.Contraste), selos), fim).ConfigureAwait(false);
                }
                return new Pronta(pronta, x.Leitura, texto ? TextLayout.Valendo(x.Leitura, x.TextoEditado) : null);
            }
            finally { reta?.Dispose(); }
        }

        static async Task Pdf(List<Pagina> paginas, string tmp, string titulo, string idioma, IProgress<double> andou, CancellationToken fim)
        {
            using var pdf = new PdfWriter(new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16));
            for (int i = 0; i < paginas.Count; i++)
            {
                fim.ThrowIfCancellationRequested();
                var x = paginas[i];
                // sem nenhum pacote de OCR no Windows o PDF sai só com a imagem, em vez de não sair
                var r = await Preparar(x, true, idioma != null || x.Leitura != null, idioma, fim).ConfigureAwait(false);
                using var img = r.Imagem;
                var jpeg = await Task.Run(() => { Cv2.ImEncode(".jpg", img, out var b, new ImageEncodingParam(ImwriteFlags.JpegQuality, 88)); return b; }, fim).ConfigureAwait(false);
                var (w, h) = Papel(x, img.Width, img.Height);
                pdf.Pagina(jpeg, img.Width, img.Height, img.Channels() == 1, w, h, new Ret(0, 0, w, h), r.Linhas);
                andou?.Report((i + 1.0) / paginas.Count);
            }
            pdf.Terminar(titulo);
        }

        /// <summary>
        /// O tamanho da folha, em pontos: o do PDF de onde a página veio, A4 se a foto tem a proporção de uma folha A4 e, no resto, a proporção
        /// da própria imagem com o lado maior de uma A4.
        /// </summary>
        static (double, double) Papel(Pagina x, int w, int h)
        {
            if (x.Dpi > 0) return (w * 72 / x.Dpi, h * 72 / x.Dpi);
            const double L = 595.28, A = 841.89;
            double pr = (double)Math.Max(w, h) / Math.Min(w, h);
            if (Math.Abs(pr / (A / L) - 1) < 0.035) return w <= h ? (L, A) : (A, L);
            return w <= h ? (A / pr, A) : (A, A / pr);
        }

        static async Task Texto(List<Pagina> paginas, FormatoDeSaida f, string tmp, Preferencias p, string idioma, IProgress<double> andou, CancellationToken fim)
        {
            if (idioma == null && paginas.Any(x => x.Leitura == null)) throw new SemConteudo("Este formato precisa do OCR, e o Windows não tem nenhum idioma de OCR instalado.");
            var prontas = new List<Pronta>();
            for (int i = 0; i < paginas.Count; i++)
            {
                fim.ThrowIfCancellationRequested();
                prontas.Add(await Preparar(paginas[i], false, true, idioma, fim).ConfigureAwait(false));
                andou?.Report((i + 1.0) / paginas.Count);
            }
            await Task.Run(() =>
            {
                if (f == FormatoDeSaida.Texto)
                {
                    var t = string.Join("\r\n\r\n", prontas.Select((r, i) => (paginas[i].TextoEditado ?? TextLayout.Texto(r.Leitura)).Replace("\r\n", "\n").Replace("\n", "\r\n").TrimEnd()));
                    if (t.Trim() == "") throw new SemConteudo("Nenhum texto foi encontrado para exportar.");
                    File.WriteAllText(tmp, t + "\r\n", new System.Text.UTF8Encoding(false));
                }
                else if (f == FormatoDeSaida.Word)
                    WordWriter.Gravar(tmp, prontas.Select((r, i) => new PaginaDeTexto(r.Linhas, p.DetectarTabelas ? r.Leitura.Tabelas : new List<Tabela>(), r.Leitura.Proporcao, paginas[i].Selos.ToList())).ToList());
                else
                {
                    var grades = prontas.SelectMany(r => r.Leitura.Tabelas.Select(t => Grade.De(t, r.Linhas, r.Leitura.Proporcao))).ToList();
                    if (grades.Count == 0) throw new SemConteudo(paginas.Count == 1 ? "Nenhuma tabela foi encontrada nesta página." : "Nenhuma tabela foi encontrada nas páginas.");
                    for (int i = 0; i < grades.Count; i++) grades[i].Nome = "Tabela " + (i + 1);
                    if (f == FormatoDeSaida.Csv) SheetWriter.Csv(tmp, grades); else SheetWriter.Xlsx(tmp, grades, p.TabelasJuntas);
                }
            }, fim).ConfigureAwait(false);
        }

        static async Task Imagem(Pagina x, FormatoDeSaida f, string tmp, CancellationToken fim)
        {
            var r = await Preparar(x, true, false, null, fim).ConfigureAwait(false);
            using var img = r.Imagem;
            await Task.Run(() =>
            {
                Cv2.ImEncode(Extensao(f), img, out var b, f == FormatoDeSaida.Jpg ? new ImageEncodingParam(ImwriteFlags.JpegQuality, 94) : new ImageEncodingParam(ImwriteFlags.PngCompression, 4));
                File.WriteAllBytes(tmp, b);
            }, fim).ConfigureAwait(false);
        }

        /// <summary>Uma imagem por página, numa pasta, sem escrever por cima de nada que já esteja lá.</summary>
        static async Task<string> Imagens(List<Pagina> paginas, FormatoDeSaida f, string pasta, IProgress<double> andou, CancellationToken fim)
        {
            Directory.CreateDirectory(pasta);
            var feitas = new List<string>();
            try
            {
                for (int i = 0; i < paginas.Count; i++)
                {
                    fim.ThrowIfCancellationRequested();
                    var x = paginas[i];
                    var nome = Path.GetFileNameWithoutExtension(x.Arquivo) + (x.De > 1 ? $" - página {x.Indice + 1}" : "");
                    var ate = Path.Combine(pasta, nome + Extensao(f));
                    for (int n = 2; File.Exists(ate); n++) ate = Path.Combine(pasta, $"{nome} ({n}){Extensao(f)}");
                    var tmp = ate + ".tmp";
                    try { await Imagem(x, f, tmp, fim).ConfigureAwait(false); File.Move(tmp, ate); feitas.Add(ate); }
                    finally { Apagar(tmp); }
                    andou?.Report((i + 1.0) / paginas.Count);
                }
            }
            // cancelado no meio: metade das páginas soltas numa pasta só confunde
            catch { foreach (var a in feitas) Apagar(a); throw; }
            return pasta;
        }
    }
}
