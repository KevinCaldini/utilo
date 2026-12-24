using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// As imagens dos botões do Stream Deck Virtual. A escolhida vira uma cópia pequena em %LocalAppData%\Utilo\assets\edv: o botão
    /// continua com ela mesmo que a pessoa mova ou apague o arquivo. Tudo o que toca o disco roda fora da linha da interface.
    /// </summary>
    static class ImagensDoDeck
    {
        /// <summary>O lado maior guardado: sobra para o maior botão, que é o da grade de 2.</summary>
        const int Lado = 512;
        public const string Filtro = "Imagens (png, jpg, webp)|*.png;*.jpg;*.jpeg;*.webp";

        /// <summary>"Vazada": tem partes transparentes. Essas aparecem inteiras, com respiro; as outras cobrem o botão.</summary>
        public sealed record Imagem(BitmapSource Desenho, bool Vazada);
        static readonly ConcurrentDictionary<string, Imagem> _prontas = new(StringComparer.OrdinalIgnoreCase);

        static string Pasta => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "assets", "edv");

        /// <summary>A imagem, se já foi lida.</summary>
        public static Imagem Pronta(string caminho) => caminho != null && _prontas.TryGetValue(caminho, out var i) ? i : null;

        /// <summary>Lê a imagem guardada (nulo: sumiu ou está ilegível). Numa tarefa de fundo.</summary>
        public static Task<Imagem> Ler(string caminho) => Task.Run(() =>
        {
            if (Pronta(caminho) is { } ja) return ja;
            var b = Abrir(caminho);
            return b == null ? null : _prontas[caminho] = new Imagem(b, TemVazado(b));
        });

        /// <summary>Copia a imagem escolhida para a pasta do Utilo e devolve o caminho da cópia (nulo: não é uma imagem).</summary>
        public static Task<string> Guardar(string origem) => Task.Run(() =>
        {
            if (Abrir(origem) is not { } b) return null;
            try
            {
                Directory.CreateDirectory(Pasta);
                using var m = new MemoryStream();
                var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); e.Save(m);
                var bytes = m.ToArray();
                // o nome sai do conteúdo: a mesma imagem em dois botões é um arquivo só
                string destino = Path.Combine(Pasta, Convert.ToHexString(SHA256.HashData(bytes), 0, 12).ToLowerInvariant() + ".png");
                if (!File.Exists(destino))
                {
                    string meio = destino + ".tmp";
                    File.WriteAllBytes(meio, bytes);
                    File.Move(meio, destino, true);
                }
                _prontas[destino] = new Imagem(b, TemVazado(b));
                return destino;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); return null; }
        });

        /// <summary>Um botão largou esta imagem: a cópia é apagada se nenhum outro a usa.</summary>
        public static void Soltar(string caminho)
        {
            if (caminho == null || !caminho.StartsWith(Pasta, StringComparison.OrdinalIgnoreCase)) return;
            if (Store.Mesa.Canais.SelectMany(c => c.Botoes).Any(b => caminho.Equals(b.Imagem, StringComparison.OrdinalIgnoreCase))) return;
            _prontas.TryRemove(caminho, out _);
            Task.Run(() =>
            {
                try { File.Delete(caminho); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
            });
        }

        static BitmapSource Abrir(string caminho)
        {
            try
            {
                if (!File.Exists(caminho)) return null;
                using var f = File.OpenRead(caminho);
                var q = BitmapDecoder.Create(f, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                double vira = Giro(q), k = Math.Min(1, (double)Lado / Math.Max(q.PixelWidth, q.PixelHeight));
                BitmapSource b = q;
                if (k < 1 || vira != 0)
                {
                    var t = new TransformGroup();
                    t.Children.Add(new ScaleTransform(k, k)); t.Children.Add(new RotateTransform(vira));
                    b = new TransformedBitmap(q, t);
                }
                b = new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0);
                // uma cópia só dos pixels, em 96 dpi: solta o arquivo e tira a resolução, que mudaria o tamanho na tela
                int passo = b.PixelWidth * 4;
                var px = new byte[passo * b.PixelHeight];
                b.CopyPixels(px, passo, 0);
                b = BitmapSource.Create(b.PixelWidth, b.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, px, passo);
                b.Freeze();
                return b;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FormatException or ArgumentException or OverflowException or InvalidOperationException
                or System.Runtime.InteropServices.COMException) { Falha.Registrar(ex); return null; }
        }

        /// <summary>Quanto girar a foto do celular, que é gravada deitada com um aviso de qual lado é o de cima.</summary>
        static double Giro(BitmapFrame q)
        {
            try
            {
                return q.Metadata is BitmapMetadata m && m.GetQuery("System.Photo.Orientation") is ushort o ? o switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 } : 0;
            }
            catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException or IOException) { return 0; }   // este formato não guarda a posição
        }

        static bool TemVazado(BitmapSource b)
        {
            var px = new byte[b.PixelWidth * 4 * b.PixelHeight];
            b.CopyPixels(px, b.PixelWidth * 4, 0);
            int claros = 0;
            for (int i = 3; i < px.Length; i += 4) if (px[i] < 200) claros++;
            return claros > px.Length / 4 / 50;
        }
    }
}
