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

        /// <summary>Troca de cena. O motor vê que a cena mudou e faz a transição da que entra.</summary>
        public static void Ir(string id)
        {
            var a = Escolhas.A; if (a.CenaAtual == id || a.Cenas.FirstOrDefault(c => c.Id == id) is not { } cena) return;
            // a janela dela pode ter sido fechada e aberta de novo desde a última vez
            if (cena.Tela && cena.Fonte.Tipo == "janela") Janelas.Garantir(a);
            Escolhas.Mudar(x => { _anterior = x.CenaAtual; x.CenaAtual = id; if (cena.Cam) x.WebcamLigada = true; });
        }

        /// <summary>A cena seguinte (1) ou a anterior (-1), na ordem em que elas estão na tela. No fim, dá a volta.</summary>
        public static void Proxima(int passo)
        {
            var l = Escolhas.A.AVista; int i = l.FindIndex(c => c.Id == Escolhas.A.CenaAtual), n = l.Count; if (n == 0) return;
            Ir(l[i < 0 ? passo > 0 ? 0 : n - 1 : (i + passo + n) % n].Id);
        }

        static (string Minha, string Pronta) _doAvancado;

        /// <summary>
        /// Liga ou desliga o Modo avançado. O simples só tem as três prontas: uma cena da pessoa dá lugar à pronta mais parecida, e volta com o Modo avançado. Gravando, o que
        /// está no vídeo não muda por causa disso, e a webcam nunca acende sozinha.
        /// </summary>
        public static void Modo(bool avancado) => Escolhas.Mudar(a =>
        {
            a.Avancado = avancado; if (Motor.Fase != Fase.Parado || a.Atual is not { } c) return;
            if (!avancado && !c.Pronta) { _doAvancado = (c.Id, c.Tela && c.Cam ? "ambas" : c.Tela ? "tela" : "cam"); a.CenaAtual = _doAvancado.Pronta; }
            else if (avancado)
            {
                if (_doAvancado.Pronta == c.Id && a.Cenas.Any(x => x.Id == _doAvancado.Minha)) a.CenaAtual = _doAvancado.Minha;
                else if (c.Escondida) a.CenaAtual = Parecida(a, c.Tela ? "tela" : "cam", x => x.Tela == c.Tela);
                _doAvancado = default;
            }
        });

        /// <summary>A cena pronta pedida; se ela foi excluída do Modo avançado, outra à vista que sirva. Sem nenhuma, a pronta volta.</summary>
        static string Parecida(Ajustes a, string pronta, Func<Cena, bool> serve)
        {
            var l = a.AVista; if (l.Any(c => c.Id == pronta)) return pronta;
            if (l.FirstOrDefault(serve) is { } x) return x.Id;
            a.Cenas.First(c => c.Id == pronta).Escondida = false; return pronta;
        }

        /// <summary>Mostra na prévia como a cena de agora entra, vinda da que estava antes. Nada do que está escolhido muda.</summary>
        public static void Ensaiar()
        {
            var a = Escolhas.A; var de = a.Cenas.FirstOrDefault(c => c.Id == _anterior && c != a.Atual) ?? a.Cenas.FirstOrDefault(c => c != a.Atual && c.Tela != a.Atual.Tela) ?? a.Cenas.First(c => c != a.Atual);
            Motor.Ensaiar(de.Id);
        }

        /// <summary>Ligar leva a uma cena que mostra a webcam; desligar sai da que só tem ela.</summary>
        public static void LigarWebcam(bool sim) => Escolhas.Mudar(a =>
        {
            a.WebcamLigada = sim; a.CamOculta = false;
            if (sim && !a.Atual.Cam) { _anterior = a.CenaAtual; a.CenaAtual = Parecida(a, "ambas", c => c.Cam); }
            else if (!sim && !a.Atual.Tela) { _anterior = a.CenaAtual; a.CenaAtual = Parecida(a, "tela", c => c.Tela); }
        });

        /// <summary>
        /// O atalho: tira a webcam da imagem, com a máscara e a moldura, ou a traz de volta. A cena continua a mesma e a câmera continua aberta, então ela volta na hora, também no meio
        /// de uma gravação. Se a cena de agora não a mostra, vale o mesmo que ligar no painel.
        /// </summary>
        public static void AlternarWebcam()
        {
            var a = Escolhas.A; if (!a.WebcamLigada || !a.Atual.Cam) { LigarWebcam(true); return; }
            Escolhas.Mudar(x => x.CamOculta = !x.CamOculta);
        }

        /// <summary>
        /// Muda de onde vem a imagem. As três cenas prontas são arranjos da mesma gravação e mudam juntas; "só esta" (na aba Cenas) muda uma só, e uma cena da
        /// pessoa muda sempre sozinha.
        /// </summary>
        public static void Fonte(Action<Origem> como, bool soEsta = false) => Escolhas.Mudar(a =>
        {
            foreach (var c in soEsta || !a.Atual.Pronta ? new[] { a.Atual } : a.Cenas.Where(c => c.Pronta).ToArray()) como(c.Fonte);
        });

        /// <summary>Os efeitos (cursor, cliques e zoom): no modo simples, das três prontas; na aba Cenas, só da cena escolhida.</summary>
        public static void Efeito(Action<Cena> como, bool soEsta, bool avisa = true) => Escolhas.Mudar(a =>
        {
            foreach (var c in soEsta || !a.Atual.Pronta ? new[] { a.Atual } : a.Cenas.Where(c => c.Pronta).ToArray()) como(c);
        }, avisa);

        /// <summary>Quanto a webcam aproxima e para onde olha.</summary>
        public static void Enquadrar(double zoom, double x, double y, bool avisa) => Escolhas.Mudar(a =>
        {
            a.CamZoom = Math.Clamp(zoom, 1, 4); a.CamX = Math.Clamp(x, -1, 1); a.CamY = Math.Clamp(y, -1, 1);
        }, avisa);

        /// <summary>A máscara nova pode pedir outra proporção: a webcam muda de largura e continua encostada no mesmo canto.</summary>
        public static void Mascarar(string qual, string arquivo, double imagem)
        {
            double p = qual == "arquivo" ? Medida(arquivo) : Formas.Da(qual).Proporcao;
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

        /// <summary>Guarda o arranjo de agora (fonte, lugares e transição) numa cena nova.</summary>
        public static Cena Nova()
        {
            int n = 1; while (Escolhas.A.Cenas.Any(c => c.Nome == "Cena " + n)) n++;
            var c = Escolhas.A.Atual.Copia(Guid.NewGuid().ToString("N")[..8], "Cena " + n);
            Escolhas.Mudar(a => { _anterior = a.CenaAtual; a.Cenas.Add(c); a.CenaAtual = c.Id; });
            return c;
        }

        /// <summary>Uma igual, logo depois dela. A que está no vídeo continua a mesma.</summary>
        public static void Duplicar(Cena c)
        {
            var raiz = c.Nome.Length > 20 ? c.Nome[..20].TrimEnd() : c.Nome; int n = 2; while (Escolhas.A.Cenas.Any(x => x.Nome == raiz + " " + n)) n++;
            Escolhas.Mudar(a => a.Cenas.Insert(a.Cenas.IndexOf(c) + 1, c.Copia(Guid.NewGuid().ToString("N")[..8], raiz + " " + n)));
        }

        /// <summary>
        /// Tira a cena do Modo avançado. Uma cena da pessoa acaba de vez; uma das prontas fica guardada, porque o modo simples é feito delas. A última à vista nunca sai.
        /// </summary>
        public static void Excluir(Cena c)
        {
            var l = Escolhas.A.Cenas.Where(x => !x.Escondida).ToList(); int i = l.IndexOf(c); if (i < 0 || l.Count < 2) return;
            Atalhos.Por(Atalhos.DaCena(c), null);
            Escolhas.Mudar(a =>
            {
                if (a.CenaAtual == c.Id) a.CenaAtual = l[i == l.Count - 1 ? i - 1 : i + 1].Id;
                if (c.Pronta) c.Escondida = true; else a.Cenas.Remove(c);
            });
        }

        /// <summary>As prontas excluídas voltam ao Modo avançado.</summary>
        public static void Restaurar() => Escolhas.Mudar(a => { foreach (var c in a.Cenas) c.Escondida = false; });

        /// <summary>A ordem nova das cenas à vista. As escondidas ficam onde estavam.</summary>
        public static void Ordenar(IList<string> ids) => Escolhas.Mudar(a =>
        {
            var novas = new Queue<Cena>(ids.Select(id => a.Cenas.First(c => c.Id == id)));
            for (int i = 0; i < a.Cenas.Count && novas.Count > 0; i++) if (!a.Cenas[i].Escondida) a.Cenas[i] = novas.Dequeue();
        });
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
