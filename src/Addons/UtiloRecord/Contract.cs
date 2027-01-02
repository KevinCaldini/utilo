using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Tudo o que a pessoa escolheu. A tela guarda isto no disco e manda inteiro ao motor (Motor/) a cada mudança: os dois lados leem a mesma
    /// classe, e o motor compara com o que já tem. Medidas de lugar são frações da imagem gravada (0 a 1), para valerem em qualquer resolução.
    /// </summary>
    public sealed class Ajustes
    {
        public const int VersaoAtual = 4;
        /// <summary>Um arquivo sem este número é da versão 1.</summary>
        public int Versao { get; set; } = 1;

        // ---- o que gravar ----
        /// <summary>A fonte da cena de agora. Cada cena guarda a sua (<see cref="Cena.Fonte"/>).</summary>
        [JsonIgnore] public Origem Fonte => Atual.Fonte;
        /// <summary>"auto", "wgc" ou "dxgi".</summary>
        public string Metodo { get; set; } = "auto";
        public bool Cursor { get; set; } = true;
        /// <summary>O estado do gravador no canto de cima do monitor (IconeNaTela), à direita: quadrado azul parado, círculo vermelho gravando, duas barras cinza em pausa. Só quem grava o vê: nem a prévia nem o vídeo o mostram.</summary>
        public bool IconeDeGravador { get; set; }
        /// <summary>A janela do Utilo Record não sai na gravação.</summary>
        public bool Esconder { get; set; } = true;

        // ---- vídeo ----
        /// <summary>"auto", "leve", "equilibrado", "alta" ou "manual" (o que está abaixo).</summary>
        public string Qualidade { get; set; } = "auto";
        /// <summary>Quantas linhas o vídeo tem (o lado menor da imagem); 0: as da fonte. Mais que as da fonte: a imagem é ampliada.</summary>
        public int Altura { get; set; }
        public int Fps { get; set; } = 60;
        /// <summary>"auto", "nvenc", "amf", "qsv" ou "software".</summary>
        public string Codificador { get; set; } = "auto";
        /// <summary>"h264", "hevc" ou "av1".</summary>
        public string Codec { get; set; } = "h264";
        /// <summary>"vbr", "cbr" ou "cqp".</summary>
        public string Controle { get; set; } = "vbr";
        /// <summary>A taxa de bits; 0: automática, na medida do tamanho e dos quadros por segundo.</summary>
        public int Kbps { get; set; }
        public int Cq { get; set; } = 21;
        public int GopSegundos { get; set; } = 2;
        /// <summary>"709" ou "601".</summary>
        public string Cor { get; set; } = "709";
        public bool FaixaCompleta { get; set; }
        /// <summary>O arquivo final: "mp4" ou "mkv". A gravação em si é sempre em MKV, que não se perde numa queda.</summary>
        public string Arquivo { get; set; } = "mp4";

        // ---- áudio ----
        /// <summary>Nulo: o microfone padrão do Windows; "": nenhum.</summary>
        public string Mic { get; set; }
        public string MicNome { get; set; }
        public bool MicMudo { get; set; }
        /// <summary>Nulo: a saída padrão do Windows; "": nenhuma.</summary>
        public string Saida { get; set; }
        public string SaidaNome { get; set; }
        public bool SaidaMuda { get; set; }
        public double GanhoMic { get; set; }
        public double GanhoSaida { get; set; }
        /// <summary>Abaixo deste volume (dB) o microfone se cala; -80: desligado.</summary>
        public double Porta { get; set; } = -80;
        /// <summary>Trilhas separadas: mixagem, microfone e som do PC.</summary>
        public bool Trilhas { get; set; }
        public int KbpsAudio { get; set; } = 192;

        // ---- webcam, cenas e camadas ----
        public bool WebcamLigada { get; set; }
        /// <summary>
        /// Ligada, mas fora da imagem, com a máscara e a moldura dela: o que o atalho faz. A câmera continua aberta, porque abri-la de novo leva segundos. Só vale até o Utilo
        /// fechar.
        /// </summary>
        public bool CamOculta { get; set; }
        /// <summary>A webcam pode aparecer na imagem: ligada e não escondida.</summary>
        [JsonIgnore] public bool CamNoAr => WebcamLigada && !CamOculta;
        /// <summary>O nome no Windows; nulo: a primeira.</summary>
        public string Webcam { get; set; }
        public bool Espelhar { get; set; } = true;
        /// <summary>Uma das <see cref="Formas"/> ou "arquivo".</summary>
        public string Mascara { get; set; } = "circulo";
        /// <summary>Um contorno branco e fino em volta da máscara.</summary>
        public bool Contorno { get; set; }
        /// <summary>O enquadramento da webcam dentro da máscara: quanto aproxima (1 a 4) e para onde olha (-1 a 1 em cada sentido).</summary>
        public double CamZoom { get; set; } = 1;
        public double CamX { get; set; }
        public double CamY { get; set; }
        public string MascaraArquivo { get; set; }
        public List<string> Mascaras { get; set; } = new();
        public List<Cena> Cenas { get; set; } = new();
        public string CenaAtual { get; set; } = "tela";
        /// <summary>Cores de fundo que a pessoa montou e guardou, a mais nova por último.</summary>
        public List<string> CoresDeFundo { get; set; } = new();
        public const int MaximoDeCores = 18;
        public List<Camada> Camadas { get; set; } = new();

        // ---- saída ----
        public string Pasta { get; set; }
        public string Modelo { get; set; } = "Gravação {data} {hora}";
        public int DividirMB { get; set; }
        public int DividirMin { get; set; }
        /// <summary>Quantos segundos o replay guarda; 0: desligado.</summary>
        public int ReplaySeg { get; set; }

        // ---- só da tela ----
        public bool Avancado { get; set; }
        public int Aba { get; set; }
        /// <summary>Como o cartão Cenas mostra as cenas: "pilulas", "grade" ou "lista".</summary>
        public string VistaDasCenas { get; set; } = "pilulas";
        public bool Solta { get; set; }
        public bool Fixado { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }
        public bool UsarX264 { get; set; }
        /// <summary>Ação e atalho ("mods,tecla"). Vazio: sem atalho.</summary>
        public Dictionary<string, string> Atalhos { get; set; } = new();
        /// <summary>A gravação que estava no meio: se ainda estiver aqui na próxima abertura, o motor caiu ou o PC desligou.</summary>
        public string NoMeio { get; set; }

        [JsonIgnore] public Cena Atual => Cenas.FirstOrDefault(c => c.Id == CenaAtual) ?? Cenas.FirstOrDefault();
        /// <summary>As cenas que a pessoa vê: no modo simples, só as três prontas; no Modo avançado, todas menos as prontas que ela excluiu dali.</summary>
        [JsonIgnore] public List<Cena> AVista => Cenas.Where(c => Avancado ? !c.Escondida : c.Pronta).ToList();

        /// <summary>
        /// As cenas mostram fontes diferentes, ou a tela está menor que a imagem: a gravação sai do tamanho do monitor, e cada fonte cabe dentro dela. Com
        /// uma fonte só, na imagem inteira, o vídeo tem o tamanho dela.
        /// </summary>
        [JsonIgnore] public bool QuadroLivre
        {
            get
            {
                var t = Cenas.Where(c => c.Tela && (!c.Escondida || c.Id == CenaAtual)).ToList();
                return t.Any(c => !c.LugarDaTela.Cheio) || t.Skip(1).Any(c => !c.Fonte.Mesma(t[0].Fonte));
            }
        }

        // ---- só para ler o arquivo da versão 1, em que a fonte e a transição eram uma só para todas as cenas ----
        [JsonPropertyName("Fonte"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string FonteV1 { get; set; }
        [JsonPropertyName("Monitor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string MonitorV1 { get; set; }
        [JsonPropertyName("JanelaPrograma"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string ProgramaV1 { get; set; }
        [JsonPropertyName("JanelaTitulo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string TituloV1 { get; set; }
        [JsonPropertyName("RX"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? RXV1 { get; set; }
        [JsonPropertyName("RY"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? RYV1 { get; set; }
        [JsonPropertyName("RW"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? RWV1 { get; set; }
        [JsonPropertyName("RH"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? RHV1 { get; set; }
        [JsonPropertyName("Transicao"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string TransicaoV1 { get; set; }
        [JsonPropertyName("TransicaoMs"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? TransicaoMsV1 { get; set; }
        [JsonPropertyName("TransicaoArquivo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string TransicaoArquivoV1 { get; set; }
        [JsonPropertyName("CorteMs"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? CorteMsV1 { get; set; }

        // ---- e o da versão 2, em que os efeitos também eram de todas ----
        [JsonPropertyName("DestacarCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? CursorV2 { get; set; }
        [JsonPropertyName("DestacarCliques"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? CliquesV2 { get; set; }
        [JsonPropertyName("PontoDeGravacao"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? PontoV2 { get; set; }
        [JsonPropertyName("ZoomNoClique"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? ZoomV2 { get; set; }
        [JsonPropertyName("ZoomForca"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? ForcaV2 { get; set; }

        /// <summary>
        /// Da versão 2 para a 3: cada cena leva os efeitos que valiam para todas, e a taxa de bits volta à automática. A de antes ficava parada no número da resolução
        /// antiga, e um vídeo em 4K sairia borrado com ela.
        /// </summary>
        void MigrarEfeitos()
        {
            foreach (var c in Cenas) (c.DestacarCursor, c.DestacarCliques, c.PontoV3, c.ZoomNoClique, c.ZoomForca) = (CursorV2 ?? false, CliquesV2 ?? false, PontoV2, ZoomV2 ?? false, ForcaV2 ?? 1.6);
            CursorV2 = CliquesV2 = PontoV2 = ZoomV2 = null; ForcaV2 = null; Kbps = 0;
        }

        /// <summary>Da versão 3 para a 4: o ponto de gravação de cada cena dá lugar ao ícone de gravador, um só para todas. Quem tinha o ponto em alguma cena fica com o ícone.</summary>
        void MigrarPonto() { IconeDeGravador = Cenas.Any(c => c.PontoV3 == true); foreach (var c in Cenas) c.PontoV3 = null; }

        /// <summary>Da versão 1 para a 2: o que era de todas as cenas passa a ser de cada uma. Quem já usava não vê diferença nenhuma.</summary>
        void Migrar()
        {
            foreach (var c in Cenas)
            {
                c.Fonte = new Origem { Tipo = FonteV1 ?? "tela", Monitor = MonitorV1, Programa = ProgramaV1, Titulo = TituloV1, X = RXV1 ?? 0, Y = RYV1 ?? 0, W = RWV1 ?? 0, H = RHV1 ?? 0 };
                c.Transicao = TransicaoV1 ?? "suave"; c.TransicaoMs = TransicaoMsV1 ?? 500; c.TransicaoArquivo = TransicaoArquivoV1; c.CorteMs = CorteMsV1 ?? 500;
            }
            FonteV1 = MonitorV1 = ProgramaV1 = TituloV1 = TransicaoV1 = TransicaoArquivoV1 = null; RXV1 = RYV1 = RWV1 = RHV1 = TransicaoMsV1 = CorteMsV1 = null;
        }

        internal static string Um(string v, string padrao, params string[] outros) => v == padrao || outros.Contains(v) ? v : padrao;
        internal static double Num(double v, double de, double ate, double padrao) => double.IsFinite(v) ? Math.Clamp(v, de, ate) : padrao;

        /// <summary>Um arquivo mexido à mão ou de outra versão nunca deixa um valor que a tela ou o motor não conhece.</summary>
        public Ajustes Conferir()
        {
            Metodo = Um(Metodo, "auto", "wgc", "dxgi");
            Qualidade = Um(Qualidade, "auto", "leve", "equilibrado", "alta", "manual");
            Altura = new[] { 0, 480, 720, 1080, 1440, 2160 }.Contains(Altura) ? Altura : 0;
            Fps = new[] { 24, 30, 60, 120 }.Contains(Fps) ? Fps : 60;
            Codificador = Um(Codificador, "auto", "nvenc", "amf", "qsv", "software"); Codec = Um(Codec, "h264", "hevc", "av1");
            Controle = Um(Controle, "vbr", "cbr", "cqp"); Cor = Um(Cor, "709", "601"); Arquivo = Um(Arquivo, "mp4", "mkv");
            Kbps = Kbps <= 0 ? 0 : Math.Clamp(Kbps, 500, 200000); Cq = Math.Clamp(Cq, 10, 45); GopSegundos = Math.Clamp(GopSegundos, 1, 10);
            GanhoMic = Num(GanhoMic, -20, 20, 0); GanhoSaida = Num(GanhoSaida, -20, 20, 0); Porta = Num(Porta, -80, -10, -80);
            KbpsAudio = new[] { 128, 160, 192, 256, 320 }.Contains(KbpsAudio) ? KbpsAudio : 192;
            Mascara = Mascara == "arquivo" || Formas.Todas.Any(f => f.Id == Mascara) ? Mascara : "circulo";
            CamZoom = Num(CamZoom, 1, 4, 1); CamX = Num(CamX, -1, 1, 0); CamY = Num(CamY, -1, 1, 0);
            DividirMB = Math.Clamp(DividirMB, 0, 1 << 20); DividirMin = Math.Clamp(DividirMin, 0, 600);
            ReplaySeg = ReplaySeg <= 0 ? 0 : Math.Clamp(ReplaySeg, 30, 300);
            Aba = Math.Clamp(Aba, 0, 4); VistaDasCenas = Um(VistaDasCenas, "pilulas", "grade", "lista");
            CoresDeFundo = (CoresDeFundo ?? new()).Where(Cena.Cor).Distinct(StringComparer.OrdinalIgnoreCase).TakeLast(MaximoDeCores).ToList();
            Mascaras = (Mascaras ?? new()).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct().ToList();
            Camadas = (Camadas ?? new()).Where(c => c != null).ToList(); Atalhos ??= new();
            if (string.IsNullOrWhiteSpace(Modelo)) Modelo = "Gravação {data} {hora}";
            Cenas = (Cenas ?? new()).Where(c => c != null && !string.IsNullOrEmpty(c.Id)).GroupBy(c => c.Id).Select(g => g.First()).ToList();
            foreach (var p in Cena.Prontas().Reverse()) if (Cenas.All(c => c.Id != p.Id)) Cenas.Insert(0, p);
            if (Versao < 2) Migrar();
            if (Versao < 3) MigrarEfeitos();
            if (Versao < 4) MigrarPonto();
            Versao = VersaoAtual;
            foreach (var c in Cenas) c.Conferir();
            foreach (var c in Camadas) c.Conferir();
            if (Cenas.All(c => c.Id != CenaAtual)) CenaAtual = "tela";
            return this;
        }
    }

    /// <summary>Um retângulo em frações da imagem gravada.</summary>
    public abstract class Lugar
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }

        public void Conferir()
        {
            if (!double.IsFinite(X) || !double.IsFinite(Y) || !double.IsFinite(W) || !double.IsFinite(H)) (X, Y, W, H) = (0.35, 0.35, 0.3, 0.3);
            W = Math.Clamp(W, 0.02, 1.5); H = Math.Clamp(H, 0.02, 1.5); X = Math.Clamp(X, -W + 0.01, 0.99); Y = Math.Clamp(Y, -H + 0.01, 0.99);
        }
    }

    /// <summary>De onde vem a imagem de uma cena: uma tela inteira, uma janela ou uma região.</summary>
    public sealed class Origem
    {
        /// <summary>"tela", "janela" ou "regiao" ("teste" e "teste2": os padrões desenhados pelo motor, só nos testes).</summary>
        public string Tipo { get; set; } = "tela";
        /// <summary>\\.\DISPLAY1; nulo: a tela principal.</summary>
        public string Monitor { get; set; }
        /// <summary>Só vale enquanto o programa está aberto; entre uma abertura e outra, a janela é achada pelo programa e pelo título.</summary>
        public long Janela { get; set; }
        public string Programa { get; set; }
        public string Titulo { get; set; }
        /// <summary>A região, em pixels da área de trabalho inteira.</summary>
        public int X { get; set; }
        public int Y { get; set; }
        public int W { get; set; }
        public int H { get; set; }

        [JsonIgnore] public bool DeTeste => Tipo is "teste" or "teste2";
        public Origem Copia() => (Origem)MemberwiseClone();
        /// <summary>O que identifica a captura: duas cenas com a mesma chave usam a mesma.</summary>
        public string Chave() => Tipo switch { "janela" => "j" + Janela + "|" + Programa + (Janela == 0 ? "|" + Titulo : ""), "regiao" => $"r{X},{Y},{W},{H}", _ => Tipo + Monitor };
        public bool Mesma(Origem o) => o != null && Chave() == o.Chave();
        public void Conferir() { Tipo = Ajustes.Um(Tipo, "tela", "janela", "regiao", "teste", "teste2"); W = Math.Max(0, W); H = Math.Max(0, H); if (Tipo == "regiao" && (W < 16 || H < 16)) Tipo = "tela"; }
    }

    /// <summary>Onde a tela gravada fica dentro da imagem. A fonte cabe inteira ali, sem deformar.</summary>
    public sealed class Area : Lugar
    {
        public Area() => (W, H) = (1, 1);
        [JsonIgnore] public bool Cheio => X is > -0.002 and < 0.002 && Y is > -0.002 and < 0.002 && W is > 0.996 and < 1.004 && H is > 0.996 and < 1.004;
        public void Encher() => (X, Y, W, H) = (0, 0, 1, 1);
    }

    /// <summary>
    /// Uma cena inteira: de onde vem a imagem, onde ela e a webcam ficam, o fundo e como a cena entra. O retângulo dela mesma é o da webcam.
    /// </summary>
    public sealed class Cena : Lugar
    {
        public string Id { get; set; }
        public string Nome { get; set; }
        public Origem Fonte { get; set; } = new();
        public bool Tela { get; set; } = true;
        public Area LugarDaTela { get; set; } = new();
        /// <summary>O que aparece onde não há nada: "#RRGGBB".</summary>
        public string Fundo { get; set; } = "#000000";
        public bool Cam { get; set; }
        /// <summary>A webcam ocupa a imagem inteira, sem máscara.</summary>
        public bool CamCheia { get; set; }
        /// <summary>Camadas que esta cena não mostra.</summary>
        public List<string> Ocultas { get; set; } = new();
        /// <summary>Como ela entra: "suave", "deslizar", "vidro", "zoom", "corte" ou "arquivo".</summary>
        public string Transicao { get; set; } = "suave";
        public int TransicaoMs { get; set; } = 500;
        public string TransicaoArquivo { get; set; }
        public int CorteMs { get; set; } = 500;

        // ---- efeitos ----
        public bool DestacarCursor { get; set; }
        public bool DestacarCliques { get; set; }
        public bool ZoomNoClique { get; set; }
        /// <summary>Quantas vezes a imagem aumenta (1,2 a 3).</summary>
        public double ZoomForca { get; set; } = 1.6;
        /// <summary>Só para ler os arquivos da versão 3, em que o ponto de gravação era de cada cena.</summary>
        [JsonPropertyName("PontoDeGravacao"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? PontoV3 { get; set; }

        /// <summary>Uma das três prontas que a pessoa excluiu do Modo avançado. No modo simples ela continua, e dá para trazer de volta.</summary>
        public bool Escondida { get; set; }

        [JsonIgnore] public bool Pronta => Id is "ambas" or "tela" or "cam";

        /// <summary>A ordem das prontas no modo simples, que não muda com a do Modo avançado.</summary>
        public static readonly string[] Ordem = { "ambas", "tela", "cam" };
        public static Cena[] Prontas() => new[]
        {
            new Cena { Id = "ambas", Nome = "Tela + Cam", Cam = true, X = 0.81, Y = 0.70, W = 0.16, H = 0.2844 },
            new Cena { Id = "tela", Nome = "Só Tela", X = 0.81, Y = 0.70, W = 0.16, H = 0.2844 },
            new Cena { Id = "cam", Nome = "Só Cam", Tela = false, Cam = true, CamCheia = true, W = 1, H = 1 },
        };

        /// <summary>
        /// Onde a webcam aparece, com a proporção da máscara: um círculo continua círculo mesmo que a imagem gravada mude de formato (outra janela, outro monitor).
        /// </summary>
        /// <param name="imagem">Largura por altura da imagem gravada.</param>
        public (double X, double Y, double W, double H) LugarDaCam(string mascara, double imagem)
        {
            if (CamCheia) return (0, 0, 1, 1);
            if (Formas.Da(mascara).Proporcao is not (> 0 and var p)) return (X, Y, W, H);
            double w = Math.Min(W, H * p / imagem), h = w * imagem / p;
            return (X + (W - w) / 2, Y + (H - h) / 2, w, h);
        }

        /// <summary>Uma igual, com outro nome.</summary>
        public Cena Copia(string id, string nome)
        {
            var c = (Cena)MemberwiseClone(); (c.Id, c.Nome, c.Escondida) = (id, nome, false); c.Fonte = Fonte.Copia(); c.Ocultas = new(Ocultas);
            c.LugarDaTela = new Area { X = LugarDaTela.X, Y = LugarDaTela.Y, W = LugarDaTela.W, H = LugarDaTela.H };
            return c;
        }

        /// <summary>É uma cor escrita como "#RRGGBB".</summary>
        public static bool Cor(string c) => c is { Length: 7 } && c[0] == '#' && int.TryParse(c.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier, null, out _);

        public new void Conferir()
        {
            base.Conferir(); (Fonte ??= new()).Conferir(); (LugarDaTela ??= new()).Conferir(); Ocultas ??= new(); if (string.IsNullOrWhiteSpace(Nome)) Nome = "Cena";
            if (!Cor(Fundo)) Fundo = "#000000";
            ZoomForca = Ajustes.Num(ZoomForca, 1.2, 3, 1.6); Escondida &= Pronta;
            Transicao = Ajustes.Um(Transicao, "suave", "deslizar", "vidro", "zoom", "corte", "arquivo"); TransicaoMs = Math.Clamp(TransicaoMs, 100, 3000); CorteMs = Math.Clamp(CorteMs, 0, 10000);
        }
    }

    /// <summary>
    /// As máscaras prontas da webcam. As orgânicas são um círculo com ondas somadas: a mesma conta, com os mesmos números, está no programa da placa
    /// (<c>Forma</c>, em Shaders.cs), que as desenha nítidas em qualquer tamanho; aqui ela serve à miniatura.
    /// </summary>
    public static class Formas
    {
        /// <param name="Numero">O número dela no programa da placa.</param>
        /// <param name="Proporcao">Largura por altura.</param>
        public readonly record struct Forma(string Id, string Nome, int Numero, double Proporcao);

        public static readonly Forma[] Todas =
        {
            new("circulo", "Círculo", 1, 1), new("quadrado", "Quadrada", 2, 1), new("redondo", "Arredondada", 2, 16 / 9.0),
            new("hexagono", "Hexágono", 3, 1), new("organica", "Orgânica", 4, 1), new("espelho", "Espelho", 5, 0.86),
            new("ondas", "Ondulada", 6, 1), new("moldura", "Moldura", 2, 16 / 9.0), new("nenhuma", "Reta", 0, 16 / 9.0),
        };
        public static Forma Da(string id) => Todas.FirstOrDefault(f => f.Id == id);

        /// <summary>A distância do centro à borda naquele ângulo, de 0 a 1 da metade do retângulo.</summary>
        public static double Raio(int numero, double t) => numero switch
        {
            4 => (1 + 0.075 * Math.Cos(2 * t + 0.6) + 0.07 * Math.Cos(3 * t - 0.9) + 0.02 * Math.Cos(5 * t + 1.7)) / 1.15,
            5 => (1 + 0.05 * Math.Cos(2 * t - 0.8) + 0.055 * Math.Cos(3 * t + 0.7) + 0.05 * Math.Cos(4 * t + 0.35)) / 1.135,
            6 => (1 + 0.045 * Math.Cos(9 * t)) / 1.045,
            _ => 1,
        };
    }

    /// <summary>O que fica por cima da imagem: uma imagem (também o texto, que a tela desenha num PNG) ou um desfoque.</summary>
    public sealed class Camada : Lugar
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
        /// <summary>"imagem", "texto" ou "desfoque".</summary>
        public string Tipo { get; set; } = "imagem";
        public string Nome { get; set; }
        public bool Visivel { get; set; } = true;
        public double Opacidade { get; set; } = 1;
        public string Arquivo { get; set; }
        public string Texto { get; set; }
        public string Cor { get; set; } = "#FFFFFF";
        public bool Fundo { get; set; } = true;
        /// <summary>Quantas linhas o texto tem: a letra guarda o tamanho quando elas mudam.</summary>
        public int Linhas { get; set; } = 1;
        /// <summary>A força do desfoque (0,2 a 1).</summary>
        public double Forca { get; set; } = 0.6;

        public new void Conferir()
        {
            base.Conferir();
            if (string.IsNullOrEmpty(Id)) Id = Guid.NewGuid().ToString("N")[..8];
            if (Tipo is not ("texto" or "desfoque")) Tipo = "imagem";
            Opacidade = double.IsFinite(Opacidade) ? Math.Clamp(Opacidade, 0.05, 1) : 1; Forca = double.IsFinite(Forca) ? Math.Clamp(Forca, 0.2, 1) : 0.6;
        }
    }

    /// <summary>Um codificador que passou no teste: gravou alguns quadros de verdade neste PC.</summary>
    /// <param name="Marca">"nvenc", "amf", "qsv" ou "software".</param>
    /// <param name="Codec">"h264", "hevc" ou "av1".</param>
    /// <param name="Nome">O nome no FFmpeg.</param>
    /// <param name="NaPlaca">Recebe a imagem direto da memória da placa, sem passar pelo processador.</param>
    /// <param name="Ate">O maior tamanho que ele gravou no teste, em linhas: 2160 (4K), 1440 (2K) ou 1080.</param>
    public sealed record Testado(string Marca, string Codec, string Nome, bool NaPlaca, int Ate = 2160);

    /// <summary>O que o motor descobriu do PC.</summary>
    public sealed class Maquina
    {
        public string Chave { get; set; }
        public List<string> Placas { get; set; } = new();
        public int Nucleos { get; set; }
        public double RamGB { get; set; }
        public List<Testado> Codificadores { get; set; } = new();

        public Testado Achar(string marca, string codec) => Codificadores.FirstOrDefault(c => c.Codec == codec && (marca == "auto" || c.Marca == marca));
        /// <summary>A melhor placa que grava, ou nulo.</summary>
        public string Placa => Codificadores.FirstOrDefault(c => c.Marca != "software")?.Marca;
        public static string NomeDa(string marca) => marca switch { "nvenc" => "NVIDIA NVENC", "amf" => "AMD AMF", "qsv" => "Intel QuickSync", _ => "Processador" };
        public static string NomeDoCodec(string c) => c switch { "hevc" => "H.265", "av1" => "AV1", _ => "H.264" };
    }

    /// <summary>O que vai ser gravado de fato, depois de juntar a escolha da pessoa com o que o PC aguenta.</summary>
    public sealed record Plano(int Largura, int Altura, int Fps, Testado Com, string Controle, int Kbps, int Cq, int Gop, bool Bt601, bool Completa, int Esforco)
    {
        /// <summary>O lado menor da imagem: é ele que dá nome à resolução, também num vídeo em pé.</summary>
        public int Linhas => Math.Min(Largura, Altura);
        public string Resumo => $"{Linhas}p · {Fps} fps · {Maquina.NomeDoCodec(Com?.Codec)} · {Maquina.NomeDa(Com?.Marca)}";

        /// <summary>
        /// A qualidade automática: a placa de vídeo faz o trabalho pesado, então com ela o limite é a memória; só com o processador, quem manda são
        /// os núcleos. Uma qualidade pronta nunca aumenta a imagem; a resolução escolhida pela pessoa vale sempre, e uma fonte menor é ampliada até ela.
        /// </summary>
        public static Plano Fazer(Ajustes a, Maquina m, int fw, int fh)
        {
            fw = Math.Max(fw, 64); fh = Math.Max(fh, 64);
            bool placa = m.Placa != null, forte = m.Placa is "nvenc" or "amf";
            int alto, fps; double peso; int esforco;      // esforço: 0 leve, 1 médio, 2 alto
            bool amplia = false; string marca = "auto", codec = "h264", controle = "vbr"; int cq = 21, gop = 2; bool bt601 = false, cheia = false; int kbps = 0;
            switch (a.Qualidade)
            {
                case "leve": (alto, fps, peso, esforco) = (720, 30, 0.10, 0); break;
                case "equilibrado": (alto, fps, peso, esforco) = (1080, placa || m.Nucleos >= 12 ? 60 : 30, 0.11, 1); break;
                case "alta": (alto, fps, peso, esforco) = (2160, 60, 0.16, 2); break;
                case "manual":
                    (alto, fps, peso, esforco) = (a.Altura == 0 ? int.MaxValue : a.Altura, a.Fps, 0.12, 1); amplia = a.Altura > 0;
                    marca = a.Codificador; codec = a.Codec; controle = a.Controle; kbps = a.Kbps; cq = a.Cq; gop = a.GopSegundos; bt601 = a.Cor == "601"; cheia = a.FaixaCompleta;
                    break;
                default:
                    if (forte) (alto, fps) = m.RamGB < 7.5 ? (1080, 60) : (1440, 60);
                    else if (placa) (alto, fps) = m.Nucleos <= 4 || m.RamGB < 7.5 ? (1080, 30) : (1080, 60);
                    else (alto, fps) = m.Nucleos >= 16 ? (1080, 60) : m.Nucleos >= 8 ? (1080, 30) : (720, 30);
                    (peso, esforco) = (0.12, placa ? 1 : 0);
                    break;
            }
            var (w, h) = Medida(fw, fh, alto, amplia);
            // o H.264 das placas para em 4096 de largura; acima disso o caminho é o H.265 e, sem ele, diminuir
            if (codec == "h264" && w > 4096 && m.Achar(marca, "hevc") is { Marca: not "software" }) codec = "hevc";
            else if (codec == "h264" && w > 4096) { h = Par(h * 4096.0 / w); w = 4096; }
            var com = m.Achar(marca, codec) ?? m.Achar(marca, "h264") ?? m.Achar("auto", codec) ?? m.Achar("auto", "h264") ?? m.Codificadores.FirstOrDefault();
            // o escolhido não gravou neste tamanho no teste: vale outro da mesma placa, depois qualquer um que grave e, sem nenhum, o maior tamanho dele
            if (com != null && Math.Min(w, h) > com.Ate)
            {
                int linhas = Math.Min(w, h); var outro = m.Codificadores.Where(c => c.Ate >= linhas).OrderBy(c => c.Marca == com.Marca ? 0 : c.Marca != "software" ? 1 : 2).ThenBy(c => c.Codec == codec ? 0 : 1).FirstOrDefault();
                if (outro != null) com = outro; else (w, h) = Medida(fw, fh, com.Ate, amplia);
            }
            if (kbps == 0) kbps = (int)Math.Clamp(w * (double)h * fps * peso / 1000 * (com?.Codec is "hevc" or "av1" ? 0.65 : 1), 1500, 90000);
            return new Plano(w, h, fps, com, controle, kbps, cq, gop, bt601, cheia, esforco);
        }

        /// <summary>
        /// O tamanho do vídeo para tantas linhas, sem deformar. Uma fonte de 16:9 dá o tamanho exato do nome (2560 x 1440, 3840 x 2160), também quando ela foge um pixel disso,
        /// como uma tela de 1366 x 768.
        /// </summary>
        public static (int W, int H) Medida(int fw, int fh, int linhas, bool amplia)
        {
            double k = linhas / (double)Math.Min(fw, fh); if (k >= 1 && !amplia) return (Par(fw), Par(fh));
            double p = Math.Max(fw, fh) / (double)Math.Min(fw, fh); int longo = Math.Abs(p - 16 / 9.0) < 0.012 ? Par(linhas * 16 / 9.0) : Par(Math.Max(fw, fh) * k), curto = Par(linhas);
            // nenhum formato de vídeo comum passa de 8192 de lado
            if (longo > 8192) { curto = Par(curto * 8192.0 / longo); longo = 8192; }
            return fw >= fh ? (longo, curto) : (curto, longo);
        }

        static int Par(double v) => Math.Max(64, (int)Math.Round(v / 2) * 2);
    }

    /// <summary>
    /// A memória que o motor e a tela dividem: um cabeçalho com medidores e, depois, três imagens da prévia. O motor escreve numa que a tela não
    /// está lendo e só então diz qual é a mais nova. Nada disso passa pela linha de comandos.
    /// </summary>
    public static class Mural
    {
        public const int LarguraMaior = 3840, AlturaMaior = 2160, Imagens = 3, NaPlaca = 4, Cabecalho = 256, UmaImagem = 1920 * 1080 * 4;
        public const long Tamanho = Cabecalho + (long)Imagens * UmaImagem;

        /// <summary>
        /// O tamanho exato da prévia: a maior imagem daquele formato que cabe na área, em pontos da tela. O motor desenha nele e a tela mostra um ponto por ponto, sem esticar
        /// nem encolher de novo: era a segunda conta que borrava. Na memória há um teto; na placa, não.
        /// </summary>
        public static (int W, int H) Caber(int w, int h, int areaW, int areaH, bool placa)
        {
            double p = w / (double)h, aw = Math.Clamp(areaW, 64, LarguraMaior), ah = Math.Clamp(areaH, 64, AlturaMaior), cw = Math.Min(aw, ah * p);
            if (!placa) cw = Math.Min(cw, Math.Sqrt(UmaImagem / 4.0 * p) - 1);
            int r = Math.Max(16, (int)Math.Round(cw)); return (r, Math.Max(16, (int)Math.Round(r / p)));
        }

        /// <summary>O nome do aviso "há imagem nova" é o do mural com isto no fim.</summary>
        public const string AvisoDeQuadro = ".novo";
        // deslocamentos no cabeçalho ("Quando": a hora em que a imagem foi pega da tela, no contador do Windows)
        public const int Vez = 0, Qual = 4, Largura = 8, Altura = 12, NivelMic = 16, NivelSaida = 20, Estado = 24, Fps = 28, Tempo = 32, Bytes = 40, Perdidos = 48, Cpu = 52, RamMB = 56, Lendo = 60, ReplaySeg = 64, ReplayMB = 68, FonteW = 72, FonteH = 76, TemCam = 80, TelaW = 84, TelaH = 88, Quando = 96, CamW = 104, CamH = 108;
        // a prévia que não sai da placa de vídeo: "Remessa" muda quando as texturas são outras (0: a imagem está na memória, aqui embaixo), "Placa" é o número da placa no
        // Windows e "Alcas" são as NaPlaca alças divididas, uma por textura
        public const int Remessa = 112, Placa = 120, Alcas = 128;
    }
}
