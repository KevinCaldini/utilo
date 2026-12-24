using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// As imagens dos botões do Stream Deck Virtual, lidas da cópia pequena que a <see cref="MidiaDoDeck"/> guarda. Tudo o que toca o
    /// disco roda fora da linha da interface.
    /// </summary>
    static class ImagensDoDeck
    {
        /// <summary>O lado maior guardado: sobra para o maior botão, que é o da grade de 2.</summary>
        const int Lado = 512;
        public const string Filtro = "Imagens (png, jpg, webp)|*.png;*.jpg;*.jpeg;*.webp";

        /// <summary>"Vazada": tem partes transparentes. Essas aparecem inteiras, com respiro; as outras cobrem o botão.</summary>
        public sealed record Imagem(BitmapSource Desenho, bool Vazada);
        static readonly ConcurrentDictionary<string, Imagem> _prontas = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>A imagem, se já foi lida.</summary>
        public static Imagem Pronta(string caminho) => caminho != null && _prontas.TryGetValue(caminho, out var i) ? i : null;

        /// <summary>Lê a imagem guardada (nulo: sumiu ou está ilegível). Numa tarefa de fundo.</summary>
        public static Task<Imagem> Ler(string caminho) => Task.Run(() =>
        {
            if (Pronta(caminho) is { } ja) return ja;
            var b = Abrir(caminho);
            return b == null ? null : _prontas[caminho] = new Imagem(b, TemVazado(b));
        });

        /// <summary>A imagem escolhida, no tamanho de um botão, em PNG (nulo: não é uma imagem). Numa tarefa de fundo.</summary>
        public static byte[] Reduzir(string origem)
        {
            if (Abrir(origem) is not { } b) return null;
            using var m = new MemoryStream();
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); e.Save(m);
            return m.ToArray();
        }

        /// <summary>A cópia foi apagada do disco.</summary>
        public static void Esquecer(string caminho) => _prontas.TryRemove(caminho, out _);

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
