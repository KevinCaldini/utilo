using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;

namespace Utilo.Addons.Fotos
{
    sealed record PedidoDeSaida
    {
        public Formato Formato { get; init; }
        /// <summary>De 1 a 100; 101: WebP sem perda.</summary>
        public int Qualidade { get; init; } = 95;
        /// <summary>A cor atrás do que é transparente num JPG.</summary>
        public string Fundo { get; init; } = "#FFFFFF";
        /// <summary>1: o tamanho do projeto.</summary>
        public double Escala { get; init; } = 1;
        public bool Exif { get; init; } = true;
        public bool Gps { get; init; }
        // ---- molduras separadas ----
        public string Pasta { get; init; }
        public bool SubPasta { get; init; } = true;
        public bool SoVisiveis { get; init; } = true;
        public bool ManterTela { get; init; } = true;
    }

    /// <summary>
    /// Faz os arquivos, no tamanho inteiro, a partir das fotos originais. Trabalha em faixas para caber na memória e grava num arquivo temporário
    /// que só toma o lugar do definitivo no fim: cancelar ou falhar não deixa nada pela metade.
    /// </summary>
    static class PhotoExportService
    {
        const int Faixa = 384;

        public static (int W, int H) Tamanho(Caixa area, double escala) => (Math.Max(1, (int)Math.Round(area.W * escala)), Math.Max(1, (int)Math.Round(area.H * escala)));

        /// <summary>Todas as molduras visíveis numa imagem só.</summary>
        public static void Unica(Composicao c, PedidoDeSaida p, string arquivo, ImageStore fotos, IProgress<double> anda, CancellationToken t)
        { var a = Desenhar(c, c.Tela, p, Apoio(fotos), fotos, PrincipalExif(c, fotos), x => anda?.Report(x), t); Gravar(arquivo, a); }

        /// <summary>Um arquivo por moldura, a de cima primeiro. Devolve os caminhos.</summary>
        public static List<string> Separadas(Composicao c, PedidoDeSaida p, ImageStore fotos, IProgress<double> anda, CancellationToken t)
        {
            var quais = c.Camadas.Reverse().Where(x => x.Visivel || !p.SoVisiveis).ToList(); if (quais.Count == 0) throw new ErroDeFoto("Não há nenhuma moldura visível para exportar.");
            var pasta = p.SubPasta ? Path.Combine(p.Pasta, NomeLimpo(c.Nome, "Projeto")) : p.Pasta; Directory.CreateDirectory(pasta); var feitos = new List<string>(); var apoio = Apoio(fotos); int casas = Math.Max(2, quais.Count.ToString().Length);
            for (int i = 0; i < quais.Count; i++)
            {
                var q = quais[i] with { Visivel = true, Mistura = Mistura.Normal }; int n = i;
                // sozinha, uma foto sai com todos os pixels que tem, mesmo que no projeto ela apareça menor
                var area = p.ManterTela ? c.Tela : q.Giro == 0 ? new Caixa(q.X, q.Y, q.W, q.H) : Fora(q.Contorno()); double cheia = !p.ManterTela && q.EhFoto && fotos.De(q.Imagem) is { } f ? Math.Max(1, Geometria.ParaFoto(q, f.W, f.H).Tamanho) : 1;
                var a = Desenhar(c with { Camadas = new(q) }, area, p with { Escala = p.Escala * cheia }, apoio, fotos, q.EhFoto ? fotos.De(q.Imagem)?.Exif : null, x => anda?.Report((n + x) / quais.Count), t);
                var destino = Livre(pasta, (i + 1).ToString().PadLeft(casas, '0') + "_" + NomeLimpo(q.Nome, "Moldura").Replace(' ', '_'), ImageCodecs.Extensao(p.Formato)); Gravar(destino, a); feitos.Add(destino);
            }
            return feitos;
        }

        static Apoio Apoio(ImageStore f) => new(f.Pegar, f.PegarMapa);
        static ExifBlock PrincipalExif(Composicao c, ImageStore f) => c.Camadas.Where(x => x.EhFoto && x.Visivel).Select(x => f.De(x.Imagem)?.Exif).FirstOrDefault(e => e != null);
        /// <summary>A caixa em pixels inteiros: a beirada de uma camada já no lugar certo não borra.</summary>
        static Caixa Fora(Caixa c) { double x = Math.Floor(c.X + 1e-3), y = Math.Floor(c.Y + 1e-3); return new(x, y, Math.Max(1, Math.Ceiling(c.Direita - 1e-3) - x), Math.Max(1, Math.Ceiling(c.Embaixo - 1e-3) - y)); }

        static byte[] Desenhar(Composicao c, Caixa area, PedidoDeSaida p, Apoio apoio, ImageStore fotos, ExifBlock exif, Action<double> anda, CancellationToken t)
        {
            var (w, h) = Tamanho(area, p.Escala); if ((long)w * h > 500_000_000) throw new ErroDeFoto("A imagem ficaria grande demais. Diminua o tamanho da saída."); var v = new byte[(long)w * h * 4]; Vector3? fundo = p.Formato == Formato.Jpg ? Tom.Cor(p.Fundo) : null; double e = w / area.W;
            // a altura arredondada para pixels inteiros: sem este acerto de menos de um pixel, a última linha sairia meio transparente
            double ky = h / e / area.H; if (Math.Abs(ky - 1) > 1e-12) c = c with { Camadas = Serie.De(c.Camadas.Select(x => x.Giro != 0 || x.Tipo == TipoDeCamada.Texto ? x : x with { Y = area.Y + (x.Y - area.Y) * ky, H = x.H * ky })) };
            for (int y = 0; y < h; y += Faixa)
            {
                t.ThrowIfCancellationRequested(); int n = Math.Min(Faixa, h - y); var f = Compositor.Compor(c, new Vista(area.X, area.Y + y / e, e), w, n, true, apoio, t); Compositor.ParaArquivo(f, w, n, v, y * w * 4, fundo); anda(0.85 * (y + n) / h);
            }
            bool opaca = true; for (long i = 3; i < v.LongLength; i += 4) if (v[i] != 255) { opaca = false; break; }
            var a = ImageCodecs.Gravar(v, w, h, p.Formato, p.Qualidade, opaca); t.ThrowIfCancellationRequested(); if (p.Exif && exif != null) a = ExifBlock.PorNoArquivo(a, exif.Escrever(w, h, p.Gps), w, h, !opaca); anda(1); return a;
        }

        static void Gravar(string destino, byte[] dados)
        {
            var tmp = destino + "." + Ids.Novo() + ".tmp";
            try { File.WriteAllBytes(tmp, dados); File.Move(tmp, destino, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                try { File.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Falha.Registrar(e); }
                throw new ErroDeFoto((ex.HResult & 0xFFFF) is 112 or 39 ? "Não há espaço no disco para gravar a imagem." : "Não deu para gravar em " + Path.GetDirectoryName(destino) + ". Veja se a pasta aceita arquivos novos e se a imagem não está aberta em outro programa.", ex);
            }
        }

        static readonly string[] Reservados = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        /// <summary>Um nome que o Windows aceita, com os acentos de quem escreveu.</summary>
        public static string NomeLimpo(string n, string vazio)
        {
            var b = new StringBuilder(); foreach (var c in n ?? "") b.Append(c < 32 || "<>:\"/\\|?*".Contains(c) ? '_' : c); var r = b.ToString().Trim().TrimEnd('.', ' '); if (r.Length > 80) r = r[..80].TrimEnd('.', ' '); if (r.Trim('_', ' ').Length == 0) r = vazio;
            return Reservados.Contains(r.Split('.')[0].ToUpperInvariant()) ? "_" + r : r;
        }
        /// <summary>Nunca por cima do que já está lá.</summary>
        public static string Livre(string pasta, string nome, string ext) { var a = Path.Combine(pasta, nome + ext); for (int i = 2; File.Exists(a); i++) a = Path.Combine(pasta, $"{nome} ({i}){ext}"); return a; }
    }
}
