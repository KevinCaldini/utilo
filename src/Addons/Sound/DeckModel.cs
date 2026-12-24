using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Um botão do Stream Deck Virtual. Imutável: mudar é trocar por outro, então a cópia que vai para o disco nunca pega um botão
    /// pela metade. O que não foi escolhido é nulo. Imagem e Audio são os caminhos das cópias (<see cref="MidiaDoDeck"/>); ImagemNome e
    /// AudioNome, os nomes que os arquivos tinham. Cor é "#RRGGBB".
    /// </summary>
    public sealed record BotaoDoDeck(int Numero, string Texto = null, string Imagem = null, string Audio = null, string Cor = null, string ImagemNome = null, string AudioNome = null)
    {
        [System.Text.Json.Serialization.JsonIgnore] public bool Vazio => Texto == null && Imagem == null && Audio == null && Cor == null;
        /// <summary>O nome do arquivo de áudio como a pessoa o conhece (nulo: sem áudio).</summary>
        [System.Text.Json.Serialization.JsonIgnore] public string Arquivo => Audio == null ? null : AudioNome ?? MidiaDoDeck.NomeDe(Audio);
        /// <summary>Como ele se chama na tela: o texto, o nome do arquivo ou o número.</summary>
        [System.Text.Json.Serialization.JsonIgnore] public string Nome => Texto ?? (Audio == null ? "Botão " + Numero : System.IO.Path.GetFileNameWithoutExtension(Arquivo));
        /// <summary>O áudio ou a imagem não está mais onde estava: falta escolher de novo.</summary>
        [System.Text.Json.Serialization.JsonIgnore] public bool Quebrado => MidiaDoDeck.Sumiu(Audio) || MidiaDoDeck.Sumiu(Imagem);

        /// <summary>Tira os nomes do que não há mais e deixa a cor num formato só.</summary>
        internal BotaoDoDeck Limpo() => this with { Cor = CorDoBotao.Ler(Cor) is { } c ? CorDoBotao.Texto(c) : null, ImagemNome = Imagem == null ? null : ImagemNome, AudioNome = Audio == null ? null : AudioNome };
    }

    // Entrada de Stream Deck Virtual (EDV1, EDV2...). Para o motor é uma fonte de arquivo como a do mini-player: Arquivo é o som do
    // último botão apertado, e o resto do caminho (ganho, equalizador, Solo, Utilo Sound, Monitorar) é o mesmo.
    public sealed partial class Canal
    {
        public const int GradeMin = 2, GradeMax = 24, MaxTitulo = 40, MaxTexto = 40;

        /// <summary>O nome que a pessoa deu ao deck (nulo: sem título).</summary>
        public string Titulo { get; set; }
        /// <summary>Quantos botões aparecem: par, de 2 a 24.</summary>
        public int Grade { get; set; } = 12;
        /// <summary>Só os configurados, também os que uma grade menor escondeu: aumentar a grade os traz de volta.</summary>
        public List<BotaoDoDeck> Botoes { get; set; } = new();
        /// <summary>O último botão tocado (0: nenhum).</summary>
        public int BotaoDaVez { get; set; }

        public BotaoDoDeck Botao(int numero) => Botoes.FirstOrDefault(b => b.Numero == numero) ?? new BotaoDoDeck(numero);

        /// <summary>Guarda o botão; vazio, ele sai da lista. Trocar o som do botão da vez troca o que o player toca.</summary>
        public void PorBotao(BotaoDoDeck b)
        {
            b = b.Limpo();
            Botoes.RemoveAll(x => x.Numero == b.Numero);
            if (!b.Vazio) Botoes.Add(b);
            Botoes.Sort((x, y) => x.Numero.CompareTo(y.Numero));
            if (b.Numero != BotaoDaVez || b.Audio == Arquivo) return;
            Arquivo = b.Audio;
            if (b.Audio == null) { Tocando = false; BotaoDaVez = 0; }
            Vez++;
        }

        /// <summary>
        /// Troca dois botões de lugar, com tudo o que cada um tem. Os arquivos não mudam, e o que está tocando continua: só o número da
        /// vez vai junto.
        /// </summary>
        public void TrocarBotoes(int a, int b)
        {
            int Novo(int n) => n == a ? b : n == b ? a : n;
            Botoes = Botoes.Select(x => x with { Numero = Novo(x.Numero) }).OrderBy(x => x.Numero).ToList();
            BotaoDaVez = Novo(BotaoDaVez);
        }

        /// <summary>O próximo botão com som à mostra, para a frente ou para trás, dando a volta (0: não há outro).</summary>
        public int Vizinho(int d)
        {
            var com = Botoes.Where(b => b.Numero <= Grade && b.Audio != null).Select(b => b.Numero).ToList();
            if (com.Count == 0) return 0;
            int i = com.IndexOf(BotaoDaVez);
            int novo = i < 0 ? (d > 0 ? com[0] : com[^1]) : com[((i + d) % com.Count + com.Count) % com.Count];
            return novo == BotaoDaVez ? 0 : novo;
        }

        /// <summary>Um texto digitado, aparado e no tamanho; nulo se não sobrou nada.</summary>
        internal static string Limpo(string t, int max)
        {
            t = t?.Trim();
            return string.IsNullOrEmpty(t) ? null : t.Length > max ? t[..max].TrimEnd() : t;
        }

        internal void ConferirDeck()
        {
            Botoes ??= new();
            if (Tipo != TipoCanal.Deck) return;
            Fonte = FonteVirtual.Arquivo;
            Repetir = false; Lista = new();
            Titulo = Limpo(Titulo, MaxTitulo);
            Grade = Math.Clamp(Grade, GradeMin, GradeMax) / 2 * 2;
            Botoes = Botoes.Where(b => b != null && b.Numero is >= 1 and <= GradeMax).GroupBy(b => b.Numero).Select(g => g.First())
                .Select(b => (b with { Texto = Limpo(b.Texto, MaxTexto), Audio = FonteArquivo.Aceita(b.Audio) ? b.Audio : null }).Limpo())
                .Where(b => !b.Vazio).OrderBy(b => b.Numero).ToList();
            Arquivo = Botao(BotaoDaVez).Audio;
            if (Arquivo == null) BotaoDaVez = 0;
        }
    }
}
