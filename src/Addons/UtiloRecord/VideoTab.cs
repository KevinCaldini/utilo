using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Mudar um detalhe do vídeo leva a qualidade para "Personalizada", começando do que a qualidade pronta estava usando: nada mais muda de lugar
    /// sozinho.
    /// </summary>
    static class Manual
    {
        public static void Mudar(Action<Ajustes> como, bool avisa = true) => Escolhas.Mudar(a =>
        {
            if (a.Qualidade != "manual")
            {
                var p = Nomes.Plano(a); a.Qualidade = "manual";
                a.Altura = BlocoDaImagem.Linhas(p); a.Fps = p.Fps; a.Controle = p.Controle; a.Kbps = 0; a.Cq = p.Cq; a.GopSegundos = p.Gop;
                a.Codec = p.Com?.Codec ?? "h264"; a.Codificador = "auto"; a.Cor = p.Bt601 ? "601" : "709"; a.FaixaCompleta = p.Completa;
            }
            como(a);
        }, avisa);
    }

    /// <summary>Aba Captura: tamanho, quadros por segundo e o jeito de capturar.</summary>
    sealed class BlocoDaImagem : Bloco
    {
        static readonly int[] Alturas = { 0, 2160, 1440, 1080, 720, 480 };
        readonly Button _alto; readonly TextBlock _limite = Kit.Estilo(new TextBlock { TextWrapping = TextWrapping.Wrap, Tag = "atencao", Margin = new Thickness(0, 8, 0, 0) }, "Aviso"); readonly Border _fps, _metodo; readonly CheckBox _cursor, _icone, _esconder;

        public BlocoDaImagem(UtiloRecordView v)
        {
            _alto = Pecas.Lista(s => { foreach (var h in Alturas) s.Item(Nome(h), Agora == h, () => Manual.Mudar(a => a.Altura = h), Tamanho(h)); });
            _fps = Pecas.Partes<int>("Fps", 4, x => Manual.Mudar(a => a.Fps = x), (24, "24"), (30, "30"), (60, "60"), (120, "120"));
            _metodo = Pecas.Partes<string>("Metodo", 3, x => Escolhas.Mudar(a => a.Metodo = x), ("auto", "Automático"), ("wgc", "WGC"), ("dxgi", "DXGI"));
            _cursor = Pecas.Chave("Mostrar o cursor", x => Escolhas.Mudar(a => a.Cursor = x), out var l1, Pecas.Info("Mostrar o cursor", "Desligado, a seta do mouse não aparece no vídeo. Você continua vendo a sua normalmente.")); l1.Margin = new Thickness(0, 10, 0, 0);
            _icone = Pecas.IconeDeGravador(out var l3);
            _esconder = Pecas.Chave("Esconder esta janela na gravação", x => { Escolhas.Mudar(a => a.Esconder = x); v.Esconder(); }, out var l2, Pecas.Info("Esconder esta janela", "Você continua vendo o Utilo Record na sua tela, mas ele não aparece no vídeo."));
            Cartao = Peca.Cartao(Peca.Titulo("Imagem"),
                Pecas.Campo("Resolução", Pecas.Grupo(_alto, _limite), Pecas.Info("Resolução", "Você pode gravar em 2K ou 4K mesmo com um monitor 1080p. Nesse caso a imagem é ampliada (upscaling), sem esticar nem cortar.\n\nVale a pena para o YouTube, que guarda vídeos em 2K e 4K com mais qualidade: a imagem fica mais nítida depois do envio. Em troca, exige mais da placa de vídeo e do processador, e o arquivo fica maior.\n\nEm Original, o vídeo sai do tamanho da tela, janela ou região."), true),
                Pecas.Campo("Quadros por segundo", _fps, Pecas.Info("Quadros por segundo", "60 deixa o movimento liso. 30 basta para aulas e ocupa menos espaço. 120 só vale a pena em monitores rápidos.")),
                Pecas.Campo("Método de captura", _metodo, Pecas.Info("Método de captura", "Automático usa a captura do Windows (WGC) e passa para a DXGI se ela falhar. Troque só se a prévia ficar preta ou travar. Uma janela é sempre gravada pela WGC.")), l1, l3, l2);
        }

        /// <summary>A escolha que dá este vídeo: uma das alturas da lista, se a imagem diminui, ou 0, que é o tamanho original.</summary>
        public static int Linhas(Plano p) { var f = Nomes.Medida(A); return p.Linhas < Math.Min(f.Width, f.Height) - 1 && Alturas.Contains(p.Linhas) ? p.Linhas : 0; }
        static int Agora => A.Qualidade == "manual" ? A.Altura : Linhas(Nomes.Plano(A));
        static string Nome(int h) => h switch { 0 => "Original", 2160 => "4K (2160p)", 1440 => "2K (1440p)", 1080 => "Full HD (1080p)", 720 => "HD (720p)", _ => h + "p" };

        /// <summary>O tamanho exato do vídeo em cada escolha, e quando a imagem é ampliada para chegar nele.</summary>
        static string Tamanho(int h)
        {
            var f = Nomes.Medida(A); if (h == 0) return $"{f.Width:0} × {f.Height:0}";
            var (w, a) = Plano.Medida((int)f.Width, (int)f.Height, h, true); return $"{w} × {a}" + (h > Math.Min(f.Width, f.Height) + 1 ? " · ampliado" : "");
        }

        public override void Atualizar()
        {
            var p = Nomes.Plano(A); Pecas.Por(_alto, $"{Nome(Agora)} · {p.Largura} × {p.Altura}");
            _limite.Text = Motor.Maquina != null && Agora > p.Linhas ? $"Este PC só grava até {p.Linhas}p. O vídeo sai nesse tamanho." : Agora >= 1440 && p.Com is { Marca: "software" } ? "Sem uma placa de vídeo que grave, este tamanho pesa bastante no processador." : ""; _limite.Visibility = Peca.Se(_limite.Text.Length > 0);
            Peca.Marcar(_fps, A.Qualidade == "manual" ? A.Fps : p.Fps); Peca.Marcar(_metodo, A.Metodo); _cursor.IsChecked = A.Cursor; _icone.IsChecked = A.IconeDeGravador; _esconder.IsChecked = A.Esconder;
        }
    }

    /// <summary>Aba Vídeo: quem codifica, como e em que arquivo.</summary>
    sealed class BlocoDoCodificador : Bloco
    {
        static readonly string[] Marcas = { "auto", "nvenc", "amf", "qsv", "software" };
        readonly Button _quem; readonly Border _codec, _controle; readonly Slider _kbps, _cq, _gop; readonly CheckBox _sozinha; readonly FrameworkElement _caixaKbps, _caixaCq, _linhaSozinha;
        readonly TextBlock _usa = Peca.Fraco();

        public BlocoDoCodificador()
        {
            _quem = Pecas.Lista(s =>
            {
                foreach (var m in Marcas)
                {
                    bool tem = m == "auto" || Motor.Maquina?.Codificadores.Any(c => c.Marca == m) == true;
                    var sub = m == "auto" ? "O melhor que passou no teste deste PC" : tem ? string.Join(", ", Motor.Maquina.Codificadores.Where(c => c.Marca == m).Select(c => Maquina.NomeDoCodec(c.Codec)).Distinct()) : "Não funciona neste PC";
                    if (tem) s.Item(Nome(m), Marca == m, () => Manual.Mudar(a => { a.Codificador = m; if (Motor.Maquina?.Achar(m, a.Codec) == null) a.Codec = "h264"; }), sub);
                    else s.Marcar(null, Nome(m), false, _ => { }, sub, false);
                }
            });
            _codec = Pecas.Partes<string>("Codec", 3, x => Manual.Mudar(a => a.Codec = x), ("h264", "H.264"), ("hevc", "H.265"), ("av1", "AV1"));
            _controle = Pecas.Partes<string>("Controle", 3, x => Manual.Mudar(a => a.Controle = x), ("vbr", "VBR"), ("cbr", "CBR"), ("cqp", "CQP"));
            // de 1 a 100 Mbps com mais precisão embaixo, onde a diferença se vê
            _kbps = Peca.Barra("Taxa de bits", 0, 100, x => { _sozinha.IsChecked = false; Manual.Mudar(a => a.Kbps = Kbps(x), false); }, out _caixaKbps, x => Kbps(x).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + " kbps");
            Pecas.Explicar(_caixaKbps, Pecas.Info("Taxa de bits (bitrate)", "É quanto espaço cada segundo de vídeo pode usar. Mais alta: imagem melhor, principalmente em jogos e cenas agitadas. Muito alta: o arquivo fica bem maior, quase sem diferença para os olhos."));
            _sozinha = Pecas.Chave("Taxa automática", x => { int k = Nomes.Plano(A).Kbps; Manual.Mudar(a => a.Kbps = x ? 0 : k); }, out _linhaSozinha, Pecas.Info("Taxa automática", "Escolhe a taxa de bits certa para a resolução e os quadros por segundo, e muda junto com eles. Mexer na barra passa a valer o seu número.")); _linhaSozinha.Margin = new Thickness(0, 8, 0, -4);
            _cq = Peca.Barra("Qualidade constante", 14, 36, x => Manual.Mudar(a => a.Cq = (int)Math.Round(x), false), out _caixaCq, x => $"CQ {Math.Round(x)}");
            _gop = Peca.Barra("Intervalo de quadros-chave", 1, 10, x => Manual.Mudar(a => a.GopSegundos = (int)Math.Round(x), false), out var g, x => Math.Round(x) + " s");
            Pecas.Explicar(g, Pecas.Info("Intervalo de quadros-chave (keyframe)", "De quantos em quantos segundos o vídeo guarda uma imagem completa. Menor: fica mais fácil avançar, voltar e cortar no editor, e o arquivo cresce um pouco. 2 segundos serve para quase tudo."));
            foreach (var x in new[] { _caixaKbps, _caixaCq, g }) x.Margin = new Thickness(0, 12, 0, 0);
            _usa.Margin = new Thickness(0, 8, 0, 0);
            Cartao = Peca.Cartao(Pecas.Titulo("Codificador", Pecas.Info("Codificador", "Quem transforma a imagem em vídeo. A placa de vídeo faz isso quase sem pesar no PC. O processador é a reserva.")), _quem, _usa,
                Pecas.Campo("Formato do vídeo", _codec, Pecas.Info("Formato do vídeo", "H.264 abre em qualquer lugar. H.265 e AV1 ocupam menos espaço, mas alguns editores e sites ainda não abrem.")),
                Pecas.Campo("Controle da taxa", _controle, Pecas.Info("Controle da taxa", "VBR gasta mais nas cenas agitadas e menos nas paradas: o melhor para gravar. CBR usa sempre a mesma taxa. CQP mantém a mesma qualidade e deixa o tamanho do arquivo variar.")),
                _linhaSozinha, _caixaKbps, _caixaCq, g);
        }

        static int Kbps(double x) => (int)(Math.Round(1000 * Math.Pow(100, x / 100) / 100) * 100);
        static double Lugar(int k) => Math.Clamp(Math.Log(k / 1000.0) / Math.Log(100) * 100, 0, 100);
        static string Nome(string m) => m switch { "auto" => "Automático", "software" => "Processador (software)", _ => Maquina.NomeDa(m) };
        static string Marca => A.Qualidade == "manual" ? A.Codificador : "auto";

        public override void Atualizar()
        {
            var p = Nomes.Plano(A); bool meu = A.Qualidade == "manual"; Pecas.Por(_quem, Nome(Marca));
            _usa.Text = Motor.Maquina == null ? "Testando os codificadores deste PC…" : p.Com == null ? "Nenhum codificador funcionou neste PC." : "Em uso: " + Maquina.NomeDa(p.Com.Marca) + " · " + Maquina.NomeDoCodec(p.Com.Codec);
            Peca.Marcar(_codec, p.Com?.Codec ?? "h264");
            foreach (RadioButton r in ((Panel)_codec.Child).Children)
            {
                bool ha = Motor.Maquina == null || Motor.Maquina.Achar(Marca, (string)r.Tag) != null; r.IsEnabled = ha; r.Opacity = ha ? 1 : 0.4;
                r.ToolTip = ha ? null : "Este codificador não grava neste formato"; ToolTipService.SetShowOnDisabled(r, true);
            }
            var controle = meu ? A.Controle : p.Controle; Peca.Marcar(_controle, controle); _linhaSozinha.Visibility = _caixaKbps.Visibility = Peca.Se(controle != "cqp"); _sozinha.IsChecked = !meu || A.Kbps == 0; _caixaCq.Visibility = Peca.Se(controle == "cqp");
            if (!_kbps.IsMouseCaptureWithin) Peca.Por(_kbps, Lugar(p.Kbps)); if (!_cq.IsMouseCaptureWithin) Peca.Por(_cq, meu ? A.Cq : p.Cq); if (!_gop.IsMouseCaptureWithin) Peca.Por(_gop, meu ? A.GopSegundos : p.Gop);
        }
    }

    sealed class BlocoDoArquivo : Bloco
    {
        readonly Border _tipo, _cor, _faixa;
        public BlocoDoArquivo()
        {
            _tipo = Pecas.Partes<string>("Arquivo", 2, x => Escolhas.Mudar(a => a.Arquivo = x), ("mkv", "MKV"), ("mp4", "MP4 ao parar"));
            _cor = Pecas.Partes<string>("Cor", 2, x => Manual.Mudar(a => a.Cor = x), ("709", "BT.709"), ("601", "BT.601"));
            _faixa = Pecas.Partes<bool>("Faixa", 2, x => Manual.Mudar(a => a.FaixaCompleta = x), (false, "Limitada"), (true, "Completa"));
            Cartao = Peca.Cartao(Peca.Titulo("Arquivo e cor"),
                Pecas.Campo("Formato do arquivo", _tipo, Pecas.Info("Formato do arquivo", "A gravação é feita em MKV, que não se perde se o PC desligar no meio. Em \"MP4 ao parar\", ela é passada para MP4 no fim, sem perder qualidade e em poucos segundos."), true),
                Pecas.Campo("Espaço de cor", _cor, Pecas.Info("Espaço de cor", "BT.709 é o de todo vídeo em HD. BT.601 só para programas antigos.")),
                Pecas.Campo("Faixa de cor", _faixa, Pecas.Info("Faixa de cor", "Limitada é o que os players esperam. A completa pode deixar o vídeo escuro ou lavado em alguns deles.")));
        }
        public override void Atualizar() { Peca.Marcar(_tipo, A.Arquivo); var p = Nomes.Plano(A); Peca.Marcar(_cor, p.Bt601 ? "601" : "709"); Peca.Marcar(_faixa, p.Completa); }
    }

    /// <summary>Aba Áudio: as trilhas e a qualidade do som.</summary>
    sealed class BlocoDasTrilhas : Bloco
    {
        readonly CheckBox _trilhas; readonly Border _kbps;
        public BlocoDasTrilhas()
        {
            _trilhas = Pecas.Chave("Trilhas separadas", x => Escolhas.Mudar(a => a.Trilhas = x), out var l, Pecas.Info("Trilhas separadas", "O arquivo leva três trilhas, para mexer em cada uma no editor. Os players comuns tocam a primeira.", "Tudo junto", "Só o microfone", "Só o som do PC"));
            l.Margin = default;
            _kbps = Pecas.Partes<int>("KbpsAudio", 5, x => Escolhas.Mudar(a => a.KbpsAudio = x), (128, "128"), (160, "160"), (192, "192"), (256, "256"), (320, "320"));
            Cartao = Peca.Cartao(Peca.Titulo("Gravação do som"), l, Pecas.Campo("Qualidade do som (kbps)", _kbps, Pecas.Info("Qualidade do som", "AAC estéreo em 48 kHz. 192 kbps já não se distingue do original na maioria dos casos.")));
        }
        public override void Atualizar() { _trilhas.IsChecked = A.Trilhas; Peca.Marcar(_kbps, A.KbpsAudio); }
    }
}
