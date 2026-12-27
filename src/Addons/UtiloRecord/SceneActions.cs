using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>O que se faz com as cenas e a webcam, chamado pela tela, pelos atalhos e pelo menu da prévia.</summary>
    static class Cenas
    {
        static string _anterior;

        /// <summary>Troca de cena. O motor vê que a cena mudou e faz a transição escolhida.</summary>
        public static void Ir(string id)
        {
            var a = Escolhas.A; if (a.CenaAtual == id || a.Cenas.FirstOrDefault(c => c.Id == id) is not { } cena) return;
            Escolhas.Mudar(x => { _anterior = x.CenaAtual; x.CenaAtual = id; if (cena.Cam) x.WebcamLigada = true; });
        }

        /// <summary>O botão de transição: vai para a cena de antes e volta.</summary>
        public static void Alternar()
        {
            var a = Escolhas.A;
            if (_anterior != null && _anterior != a.CenaAtual && a.Cenas.Any(c => c.Id == _anterior)) Ir(_anterior); else Proxima();
        }

        public static void Proxima() { var a = Escolhas.A; int i = a.Cenas.FindIndex(c => c.Id == a.CenaAtual); Ir(a.Cenas[(i + 1) % a.Cenas.Count].Id); }

        /// <summary>Ligar leva a uma cena que mostra a webcam; desligar tira a que só tem ela.</summary>
        public static void LigarWebcam(bool sim) => Escolhas.Mudar(a =>
        {
            a.WebcamLigada = sim;
            if (sim && !a.Atual.Cam) { _anterior = a.CenaAtual; a.CenaAtual = "ambas"; }
            else if (!sim && a.Atual.Cam) { _anterior = a.CenaAtual; a.CenaAtual = "tela"; }
        });

        /// <summary>A máscara nova pode pedir outra proporção: a webcam muda de largura e continua encostada no mesmo canto.</summary>
        public static void Mascarar(string qual, string arquivo, double imagem)
        {
            double p = qual switch { "circulo" or "hexagono" => 1, "arquivo" => Medida(arquivo), _ => 16 / 9.0 };
            Escolhas.Mudar(a =>
            {
                a.Mascara = qual; if (arquivo != null) { a.MascaraArquivo = arquivo; if (!a.Mascaras.Contains(arquivo)) a.Mascaras.Add(arquivo); }
                foreach (var c in a.Cenas) if (!c.CamCheia) Proporcao(c, p, imagem);
            });
        }

        static void Proporcao(Lugar l, double p, double imagem)
        {
            double w = l.H * p / imagem, h = l.H, direita = l.X + l.W / 2 > 0.5 ? l.X + l.W : double.NaN; if (w > 0.9) { h *= 0.9 / w; w = 0.9; }
            double embaixo = l.Y + l.H / 2 > 0.5 ? l.Y + l.H : double.NaN;
            l.W = w; l.H = h; if (!double.IsNaN(direita)) l.X = direita - w; if (!double.IsNaN(embaixo)) l.Y = embaixo - h;
        }

        /// <summary>Largura por altura de uma imagem. Um vídeo, ou o que o Windows não abre, conta como quadrado.</summary>
        public static double Medida(string arquivo)
        {
            try
            {
                if (arquivo == null || Path.GetExtension(arquivo).ToLowerInvariant() is ".webm" or ".mp4" or ".mov") return 1;
                using var f = File.OpenRead(arquivo); var q = BitmapDecoder.Create(f, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                return q.PixelWidth / (double)Math.Max(1, q.PixelHeight);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or System.Runtime.InteropServices.COMException) { Falha.Registrar(ex); return 1; }
        }

        public static Cena Nova()
        {
            var de = Escolhas.A.Atual; int n = Escolhas.A.Cenas.Count(c => !c.Pronta) + 1;
            var c = new Cena { Id = Guid.NewGuid().ToString("N")[..8], Nome = "Cena " + n, Tela = de.Tela, Cam = de.Cam, CamCheia = de.CamCheia, X = de.X, Y = de.Y, W = de.W, H = de.H, Ocultas = new(de.Ocultas) };
            Escolhas.Mudar(a => { _anterior = a.CenaAtual; a.Cenas.Add(c); a.CenaAtual = c.Id; });
            return c;
        }

        public static void Excluir(Cena c) { if (!c.Pronta) Escolhas.Mudar(a => { a.Cenas.Remove(c); if (a.CenaAtual == c.Id) a.CenaAtual = "tela"; }); }
    }

    /// <summary>As camadas por cima da imagem: logotipo, texto e desfoque de privacidade.</summary>
    static class Camadas
    {
        public static readonly string Pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Record", "textos");
        public const string Imagens = "Imagens e animações|*.png;*.webp;*.jpg;*.jpeg;*.gif;*.webm;*.bmp";

        public static Camada Imagem(string arquivo, double imagem)
        {
            double p = Cenas.Medida(arquivo), h = 0.2, w = h * p / imagem; if (w > 0.4) { h *= 0.4 / w; w = 0.4; }
            return Nova(new Camada { Tipo = "imagem", Nome = Path.GetFileNameWithoutExtension(arquivo), Arquivo = arquivo, W = w, H = h, X = 0.03, Y = 0.05 });
        }

        public static Camada Texto(double imagem)
        {
            var c = new Camada { Tipo = "texto", Nome = "Texto", Texto = "Seu texto", H = 0.09, X = 0.03, Y = 0.86 };
            Desenhar(c, imagem); return Nova(c);
        }

        public static Camada Desfoque() => Nova(new Camada { Tipo = "desfoque", Nome = "Desfoque", X = 0.35, Y = 0.4, W = 0.3, H = 0.2 });

        static Camada Nova(Camada c) { Escolhas.Mudar(a => a.Camadas.Add(c)); return c; }

        public static void Excluir(Camada c)
        {
            Escolhas.Mudar(a => { a.Camadas.Remove(c); foreach (var s in a.Cenas) s.Ocultas.Remove(c.Id); });
            Limpar();
        }

        /// <summary>
        /// O texto vira uma imagem, que o motor trata como qualquer outra: a mesma letra na prévia e na gravação. Cada versão tem um nome próprio, para o
        /// motor perceber a troca. A altura na tela fica; a largura acompanha o texto.
        /// </summary>
        public static void Desenhar(Camada c, double imagem)
        {
            const double Corpo = 72; var cor = CorDoBotao.Ler(c.Cor) ?? Colors.White; var texto = string.IsNullOrWhiteSpace(c.Texto) ? " " : c.Texto.Trim();
            var t = new FormattedText(texto, System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), Corpo, new SolidColorBrush(cor), 1) { MaxTextWidth = 1700, MaxTextHeight = 900 };
            double mx = c.Fundo ? 40 : 6, my = c.Fundo ? 20 : 4; int w = (int)Math.Ceiling(t.WidthIncludingTrailingWhitespace + mx * 2), h = (int)Math.Ceiling(t.Height + my * 2);
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                // atrás do texto, um fundo que dá leitura em qualquer cor de letra
                if (c.Fundo) d.DrawRoundedRectangle(new SolidColorBrush(CorDoBotao.Luz(cor) > 0.35 ? Color.FromArgb(0xB3, 0x14, 0x14, 0x14) : Color.FromArgb(0xD9, 0xFA, 0xFA, 0xFA)), null, new Rect(0, 0, w, h), 22, 22);
                d.DrawText(t, new Point(mx, my));
            }
            var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v);
            var marca = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto + c.Cor + c.Fundo)), 0, 6); var arq = Path.Combine(Pasta, c.Id + "-" + marca + ".png");
            Directory.CreateDirectory(Pasta);
            if (!File.Exists(arq)) { var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); var tmp = arq + ".tmp"; using (var f = File.Create(tmp)) p.Save(f); File.Move(tmp, arq, true); }
            c.Arquivo = arq; int linhas = Math.Max(1, (int)Math.Round(t.Height / (Corpo * 1.33)));
            // mais linhas crescem para baixo; a letra continua do mesmo tamanho
            if (c.W > 0) { double porLinha = c.H / Math.Max(1, c.Linhas); c.H = Math.Clamp(porLinha * linhas, 0.02, 1.2); }
            c.Linhas = linhas; c.W = Math.Clamp(c.H * w / h / imagem, 0.02, 1.5);
        }

        /// <summary>Apaga os desenhos de texto que nenhuma camada usa mais.</summary>
        public static void Limpar()
        {
            var usados = Escolhas.A.Camadas.Select(c => c.Arquivo).Where(x => x != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Task.Run(() =>
            {
                try { if (Directory.Exists(Pasta)) foreach (var f in Directory.GetFiles(Pasta)) if (!usados.Contains(f) && File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddMinutes(-2)) File.Delete(f); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
            });
        }
    }
}
