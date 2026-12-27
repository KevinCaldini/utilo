using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.Sound
{
    // guardados como número: valores novos só no fim
    public enum TipoCanal { Entrada, Virtual, Saida, Deck }
    public enum FonteVirtual { Nenhuma, Programa, Arquivo, Cabo, Sistema }
    public enum ModoSaida { Normal, MixDown, StereoRepeat, UpMix, InverterLR, Composite }

    /// <summary>
    /// Um cartão do mixer (E1, EV1, S1...). Só a linha da interface lê e muda; o motor recebe uma cópia imutável
    /// (<see cref="Retrato"/>), nunca este objeto.
    /// </summary>
    public sealed partial class Canal
    {
        public const double GanhoMin = -40, GanhoMax = 40, EqMax = 12, GateMax = 10, CompMax = 10, SupressorMax = 100, TetoMin = -24, TetoMax = 20, TetoNormal = -0.5;

        public int Numero { get; set; }
        public TipoCanal Tipo { get; set; }
        public bool Favorito { get; set; }

        /// <summary>Aparelho escolhido; nulo: nenhum. O nome fica guardado para quando ele estiver desligado.</summary>
        public string AparelhoId { get; set; }
        public string AparelhoNome { get; set; }

        public double Ganho { get; set; }
        public bool Mono { get; set; }
        public bool Solo { get; set; }
        public bool Mudo { get; set; }

        // microfone
        public double Gate { get; set; }
        public double Comp { get; set; }
        /// <summary>Supressor de ruído, em % do efeito (0: desligado).</summary>
        public double Supressor { get; set; }

        // microfone e entrada virtual: manda para o microfone virtual (VB-CABLE)
        public bool UtiloSound { get; set; }
        /// <summary>Cabo escolhido quando há mais de um (nulo: o primeiro).</summary>
        public string CaboId { get; set; }

        // equalizador (entrada virtual e saída)
        public double Graves { get; set; }
        public double Medios { get; set; }
        public double Agudos { get; set; }

        // entrada virtual
        public FonteVirtual Fonte { get; set; }
        public string Programa { get; set; }        // nome do executável, sem .exe
        public string ProgramaNome { get; set; }
        /// <summary>O .exe inteiro: o programa continua escolhido com ele fechado. Nulo nas escolhas antigas, que só guardavam o nome.</summary>
        public string ProgramaCaminho { get; set; }
        public string Arquivo { get; set; }
        /// <summary>A lista do mini-player; <see cref="Arquivo"/> é a faixa da vez.</summary>
        public List<string> Lista { get; set; } = new();
        public bool Repetir { get; set; } = true;
        public int Taxa { get; set; } = 48000;

        // saída
        public bool Eq { get; set; }
        public ModoSaida Modo { get; set; }
        /// <summary>O volume que o limitador não deixa passar, em dB. Acima de 0, quem segura o som é o próprio Windows.</summary>
        public double Teto { get; set; } = TetoNormal;
        public List<string> Monitora { get; set; } = new();
        /// <summary>Toca aqui também tudo o que o Windows toca na saída padrão dele.</summary>
        public bool OuvirPc { get; set; }
        /// <summary>Toca aqui também o que o Windows toca no HI-FI Cable ("Utilo Sound - Saída").</summary>
        public bool OuvirHiFi { get; set; }

        /// <summary>Tocando agora (arquivo). Não é guardado: o Utilo nunca abre tocando sozinho.</summary>
        [System.Text.Json.Serialization.JsonIgnore] public bool Tocando { get; set; }
        /// <summary>Níveis e situação, escritos pelo motor. Dura enquanto o cartão existir.</summary>
        [System.Text.Json.Serialization.JsonIgnore] public Medidor Medidor { get; } = new();

        [System.Text.Json.Serialization.JsonIgnore]
        public string Id => (Tipo switch { TipoCanal.Entrada => "E", TipoCanal.Virtual => "EV", TipoCanal.Deck => "EDV", _ => "S" }) + Numero;

        /// <summary>Há algo escolhido para entrar por este cartão?</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public bool TemFonte => Tipo switch
        {
            TipoCanal.Entrada => AparelhoId != null,
            TipoCanal.Virtual => Fonte switch { FonteVirtual.Programa => Programa != null, FonteVirtual.Arquivo => Arquivo != null, FonteVirtual.Cabo => AparelhoId != null, FonteVirtual.Sistema => true, _ => false },
            TipoCanal.Deck => true,       // toca quando apertam um botão: dá para marcar antes de configurar o primeiro
            _ => false,
        };

        // ---------------- lista do mini-player ----------------

        /// <summary>Muda a cada recomeço: o motor sabe que é para tocar do início.</summary>
        [System.Text.Json.Serialization.JsonIgnore] public int Vez { get; set; }
        [System.Text.Json.Serialization.JsonIgnore] public int Faixa => Lista.IndexOf(Arquivo);

        /// <summary>Troca a lista (ou acrescenta no fim) e põe a primeira das novas como faixa da vez.</summary>
        public void PorNaLista(IEnumerable<string> arquivos, bool somar)
        {
            var novas = arquivos.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (novas.Count == 0) return;
            if (!somar) Lista = new();
            Lista.AddRange(novas.Where(n => !Lista.Contains(n, StringComparer.OrdinalIgnoreCase)));
            if (Lista.Count > MaxLista) Lista.RemoveRange(MaxLista, Lista.Count - MaxLista);
            if (!somar || Faixa < 0) Arquivo = Lista[0];
            Fonte = FonteVirtual.Arquivo;
            _falhas = 0;
        }

        /// <summary>Anda "d" faixas; nas pontas dá a volta só se "volta". Falso: não havia para onde ir.</summary>
        public bool Pular(int d, bool volta)
        {
            int n = Lista.Count, i = Faixa + d;
            if (n < 2) return false;
            if (i < 0 || i >= n) { if (!volta) return false; i = (i % n + n) % n; }
            Arquivo = Lista[i];
            return true;
        }

        /// <summary>
        /// A faixa acabou (ou não abriu): passa para a próxima. Falso: é hora de parar. Repetindo, a lista recomeça; se
        /// nenhuma faixa abrir, para depois de tentar cada uma, em vez de girar para sempre.
        /// </summary>
        public bool Seguinte(bool falhou)
        {
            _falhas = falhou ? _falhas + 1 : 0;
            if (_falhas >= Lista.Count) { _falhas = 0; return false; }
            if (Pular(1, Repetir)) return true;
            if (Lista.Count > 1 && !falhou) Arquivo = Lista[0];      // acabou a lista: da próxima vez começa do começo
            return false;
        }
        int _falhas;
        const int MaxLista = 500;

        /// <summary>Cópia para gravar fora da linha da interface (as listas são só dela).</summary>
        internal Canal Copia() { var c = (Canal)MemberwiseClone(); c.Lista = new(Lista); c.Monitora = new(Monitora); c.Botoes = new(Botoes); return c; }

        /// <summary>O primeiro cartão de cada tipo é permanente.</summary>
        [System.Text.Json.Serialization.JsonIgnore] public bool Permanente => Numero == 1;

        /// <summary>Volta dial, equalizador, Noise Gate, Comp, Supressor e botões ao padrão (aparelho, arquivo e rotas ficam).</summary>
        public void Redefinir()
        {
            Ganho = Gate = Comp = Supressor = Graves = Medios = Agudos = 0;
            Mono = Solo = Mudo = UtiloSound = Eq = false;
            Modo = ModoSaida.Normal;
            Teto = TetoNormal;
        }

        internal void Conferir(int versao)
        {
            static double F(double v, double min, double max) => double.IsFinite(v) ? Math.Clamp(v, min, max) : 0;
            // até a versão 1 o dial ia a -60, que era silêncio: agora o mínimo é -40 dB de verdade, e o silêncio é o Mudo
            if (versao < 2 && Ganho <= -60) Mudo = true;
            Ganho = F(Ganho, GanhoMin, GanhoMax);
            Gate = F(Gate, 0, GateMax); Comp = F(Comp, 0, CompMax); Supressor = F(Supressor, 0, SupressorMax);
            Graves = F(Graves, -EqMax, EqMax); Medios = F(Medios, -EqMax, EqMax); Agudos = F(Agudos, -EqMax, EqMax);
            Teto = double.IsFinite(Teto) ? Math.Clamp(Teto, TetoMin, TetoMax) : TetoNormal;
            if (Taxa != 44100) Taxa = 48000;
            if (!Enum.IsDefined(Modo)) Modo = ModoSaida.Normal;
            if (!Enum.IsDefined(Fonte)) Fonte = FonteVirtual.Nenhuma;
            Monitora ??= new();
            ConferirDeck();
            if (Tipo == TipoCanal.Deck) return;
            // antes só havia um arquivo por cartão: ele vira uma lista de um
            Lista = (Lista ?? new()).Where(FonteArquivo.Aceita).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxLista).ToList();
            if (Arquivo != null && Faixa < 0) Lista.Insert(0, Arquivo);
        }
    }

    /// <summary>Um programa já usado numa Entrada Virtual: dá para voltar a ele mesmo fechado.</summary>
    public sealed record ProgramaGuardado(string Nome, string Exe, string Caminho);

    /// <summary>Os aparelhos padrão do Windows antes de o Utilo Sound trocar (ids e nomes; nulo: não foi trocado).</summary>
    public sealed class PadraoAnterior
    {
        public sealed record Item(string Id, string Nome);
        // um por papel do Windows (geral, mídia e comunicação), em cada sentido. "Chamada" é a do microfone
        public Item MicGeral { get; set; }
        public Item MicMidia { get; set; }
        public Item Chamada { get; set; }
        public Item SaidaGeral { get; set; }
        public Item SaidaMidia { get; set; }
        public Item SaidaChamada { get; set; }
        internal PadraoAnterior Copia() => (PadraoAnterior)MemberwiseClone();
        [System.Text.Json.Serialization.JsonIgnore] public bool Vazio => (MicGeral ?? MicMidia ?? Chamada ?? SaidaGeral ?? SaidaMidia ?? SaidaChamada) == null;
    }

    /// <summary>Configuração guardada em %AppData%\Utilo\Sound\config.json.</summary>
    public sealed class Mesa
    {
        public const int VersaoAtual = 5, Limite = 16;

        public int Versao { get; set; } = VersaoAtual;
        public List<Canal> Canais { get; set; } = new();
        public bool Fixado { get; set; }
        public bool Solta { get; set; }
        /// <summary>Modo avançado ligado. Desligado, só os cartões permanentes funcionam (<see cref="Ativo"/>).</summary>
        public bool Avancado { get; set; }
        public double? X { get; set; }
        public double? Y { get; set; }
        /// <summary>A pessoa fechou o convite do microfone virtual.</summary>
        public bool SemCabo { get; set; }
        /// <summary>A pessoa fechou o convite do HI-FI Cable.</summary>
        public bool SemHiFi { get; set; }
        /// <summary>O Windows já tocava no HI-FI Cable na última vez (veja <see cref="LigarHiFi"/>).</summary>
        public bool WindowsNoHiFi { get; set; }
        /// <summary>As taxas deste HI-FI Cable já foram acertadas sozinhas uma vez: depois disso, valem as que a pessoa escolher.</summary>
        public bool HiFiAcertado { get; set; }
        /// <summary>O que o Gravador grava (ids dos cartões) e o formato ("wav" ou "mp3").</summary>
        public List<string> Gravar { get; set; } = new() { "E1", "EV1" };
        public string FormatoGravacao { get; set; } = "wav";
        /// <summary>Os últimos programas escolhidos nas Entradas Virtuais, do mais novo para o mais antigo.</summary>
        public List<ProgramaGuardado> Programas { get; set; } = new();
        public PadraoAnterior Antes { get; set; } = new();
        const int MaxProgramas = 8;

        public void Lembrar(ProgramaGuardado p)
        {
            if (p.Caminho == null) return;
            Programas.RemoveAll(x => x.Caminho.Equals(p.Caminho, StringComparison.OrdinalIgnoreCase) && x.Nome == p.Nome);
            Programas.Insert(0, p);
            if (Programas.Count > MaxProgramas) Programas.RemoveRange(MaxProgramas, Programas.Count - MaxProgramas);
        }

        internal Mesa Copia() { var m = (Mesa)MemberwiseClone(); m.Canais = Canais.Select(c => c.Copia()).ToList(); m.Gravar = new(Gravar); m.Programas = new(Programas);
            m.Antes = Antes.Copia(); return m; }

        /// <summary>Os cartões que dão som, na ordem das telas e das listas.</summary>
        public static readonly TipoCanal[] TiposDeFonte = { TipoCanal.Entrada, TipoCanal.Virtual, TipoCanal.Deck };
        public IEnumerable<Canal> Fontes => TiposDeFonte.SelectMany(De);

        public IEnumerable<Canal> De(TipoCanal t) => Canais.Where(c => c.Tipo == t).OrderBy(c => c.Numero);
        public Canal Achar(string id) => Canais.FirstOrDefault(c => c.Id == id);

        /// <summary>
        /// Este cartão funciona agora? Fora do Modo avançado, só E1, EV1 e S1: os outros, e todo o Stream Deck Virtual, ficam guardados
        /// como estão, mas não abrem aparelho, não tocam, não vão ao cabo, não aparecem em lista nenhuma e o Solo deles não cala ninguém.
        /// </summary>
        public bool Ativo(Canal c) => Avancado || c.Permanente && c.Tipo != TipoCanal.Deck;
        public IEnumerable<Canal> Ativos(TipoCanal t) => De(t).Where(Ativo);

        // ---------------- um aparelho de saída por cartão ----------------

        /// <summary>O cartão em uso que está com este aparelho de saída, fora o próprio (nulo: livre). Cartão desligado não prende nada.</summary>
        public Canal DonoDaSaida(string id, Canal menos, Catalogo cat) => Ativos(TipoCanal.Saida).FirstOrDefault(s => s != menos && Tem(s, id, cat));
        static bool Tem(Canal s, string id, Catalogo cat) => s.AparelhoId != null && (s.AparelhoId == id || cat.Resolver(s.AparelhoId, s.AparelhoNome, false)?.Id == id);

        /// <summary>
        /// Escolhe o aparelho desta saída (nulo: nenhum). Falso: outro cartão em uso já está com ele. Um cartão desligado pelo Modo
        /// Simples perde o aparelho para este, senão os dois voltariam com o mesmo.
        /// </summary>
        public bool PorSaida(Canal c, string id, string nome, Catalogo cat)
        {
            if (id != null)
            {
                if (DonoDaSaida(id, c, cat) != null) return false;
                foreach (var s in De(TipoCanal.Saida).Where(s => s != c && Tem(s, id, cat))) Largar(s, c);
            }
            c.AparelhoId = id; c.AparelhoNome = id == null ? null : nome;
            return true;
        }

        /// <summary>O mesmo aparelho em duas saídas (configurações antigas): fica no cartão de número menor, e os outros vão para "Nenhum".</summary>
        public bool SoltarRepetidas()
        {
            var donos = new Dictionary<string, Canal>();
            bool mudou = false;
            foreach (var s in De(TipoCanal.Saida).Where(s => s.AparelhoId != null && s.AparelhoId != Catalogo.Padrao))
                if (!donos.TryAdd(s.AparelhoId, s)) { Largar(s, donos[s.AparelhoId]); mudou = true; }
            return mudou;
        }

        static void Largar(Canal s, Canal dono)
        {
            Shell.Log($"saídas: {s.Id} ficou sem aparelho, porque {dono.Id} usa o mesmo");
            s.AparelhoId = s.AparelhoNome = null;
        }

        public Canal Adicionar(TipoCanal t)
        {
            var usados = Canais.Where(c => c.Tipo == t).Select(c => c.Numero).ToHashSet();
            if (usados.Count >= Limite) return null;
            int n = 1;
            while (usados.Contains(n)) n++;
            var novo = new Canal { Tipo = t, Numero = n };
            novo.ConferirDeck();
            Canais.Add(novo);
            return novo;
        }

        /// <summary>
        /// Troca "Padrão do Windows" (configurações antigas e os cartões de fábrica) pelo aparelho que ele é agora. Se o padrão
        /// for o cabo virtual, vale o primeiro aparelho de verdade; sem nenhum ligado, espera aparecer.
        /// </summary>
        public bool FixarPadrao(Catalogo cat)
        {
            bool mudou = false;
            foreach (var c in Canais.Where(c => c.AparelhoId == Catalogo.Padrao))
            {
                if (cat.Resolver(Catalogo.Padrao, null, c.Tipo != TipoCanal.Saida) is not { } a) continue;
                c.AparelhoId = a.Id; c.AparelhoNome = a.Nome;
                mudou = true;
            }
            return mudou;
        }

        /// <summary>
        /// Esta saída está vazia: escolhida, mas sem nada marcado em Monitorar. Um deck não conta: a S1 já nasce ouvindo o EDV1,
        /// que fica calado até alguém apertar um botão.
        /// </summary>
        bool Vazia(Canal s) => !s.OuvirHiFi && !s.OuvirPc && s.Monitora.All(id => Achar(id) is { Tipo: TipoCanal.Deck });

        /// <summary>Alguma saída em uso com aparelho de verdade ouve o PC?</summary>
        public bool AlguemOuveOPc(Catalogo cat) => Reais(cat).Any(s => Ativo(s) && (s.OuvirHiFi || s.OuvirPc || s.Monitora.Any(id => Achar(id) is { Fonte: FonteVirtual.Sistema, Tipo: TipoCanal.Virtual } f && Ativo(f))));
        List<Canal> Reais(Catalogo cat) => De(TipoCanal.Saida).Where(s => cat.Resolver(s.AparelhoId, s.AparelhoNome, false) is { Cabo: null }).ToList();

        /// <summary>
        /// O Windows passou a tocar no HI-FI Cable (o som geral ou só o das chamadas). As saídas com aparelho de verdade e nada
        /// marcado passam a ouvi-lo, e pelo menos a primeira ouve, senão o PC ficaria mudo. É só na troca: se a pessoa desmarcar
        /// depois, fica desmarcado, e o cartão avisa.
        /// </summary>
        public bool LigarHiFi(Catalogo cat)
        {
            if (cat.PadraoDoWindows(false) == null || cat.AlgoNoHiFi == WindowsNoHiFi) return false;    // sem padrão: ainda não se sabe
            if (!cat.AlgoNoHiFi) { WindowsNoHiFi = false; return true; }
            var saidas = Reais(cat);
            if (saidas.FirstOrDefault(Ativo) is not { } primeira) return false;
            bool ninguem = !AlguemOuveOPc(cat);
            foreach (var s in saidas.Where(Vazia)) s.OuvirHiFi = true;
            if (ninguem) primeira.OuvirHiFi = true;
            return WindowsNoHiFi = true;
        }

        /// <summary>Apaga o cartão e tudo o que apontava para ele. O primeiro de cada tipo não sai.</summary>
        public bool Apagar(Canal c)
        {
            if (c.Permanente || !Canais.Remove(c)) return false;
            foreach (var s in Canais) s.Monitora.Remove(c.Id);
            Gravar.Remove(c.Id);
            return true;
        }

        /// <summary>Deixa a configuração lida em ordem: valores nos limites, os permanentes presentes, sem repetidos.</summary>
        internal void Conferir()
        {
            Canais ??= new(); Gravar ??= new();
            Canais = Canais.Where(c => c != null && c.Numero is >= 1 and <= Limite && Enum.IsDefined(c.Tipo))
                           .GroupBy(c => c.Id).Select(g => g.First()).ToList();
            Canal deck = null;
            foreach (var t in TiposDeFonte.Append(TipoCanal.Saida))
                if (!Canais.Any(c => c.Tipo == t && c.Numero == 1))
                {
                    var c = new Canal { Tipo = t, Numero = 1, Favorito = true };
                    if (t is TipoCanal.Entrada or TipoCanal.Saida) c.AparelhoId = Catalogo.Padrao;
                    // o microfone não entra no Monitorar sozinho: nas caixas daria microfonia
                    if (t == TipoCanal.Saida) c.Monitora.Add("EV1");
                    // a primeira saída já ouve os botões do deck: sem isso, o primeiro clique não faria som em lugar nenhum
                    if (t == TipoCanal.Deck) deck = c;
                    Canais.Add(c);
                }
            if (deck != null && Achar("S1") is { } s1) (s1.Monitora ??= new()).Add(deck.Id);
            var ids = Canais.Where(c => c.Tipo != TipoCanal.Saida).Select(c => c.Id).ToHashSet();
            foreach (var c in Canais) { c.Conferir(Versao); c.Monitora = c.Monitora.Where(ids.Contains).Distinct().ToList(); }
            Gravar = Gravar.Where(ids.Contains).Distinct().ToList();
            Programas = (Programas ?? new()).Where(p => p?.Caminho != null && p.Exe != null && p.Nome != null).Take(MaxProgramas).ToList();
            Antes ??= new();
            if (FormatoGravacao != "mp3") FormatoGravacao = "wav";
            if (X is double x && !double.IsFinite(x)) X = null;
            if (Y is double y && !double.IsFinite(y)) Y = null;
            // até a versão 2 só a primeira saída era marcada para ouvir o HI-FI Cable, e as outras ficavam em "Nada", mudas: confere
            // de novo se o Windows já toca nele
            if (Versao < 3) WindowsNoHiFi = false;
            Versao = VersaoAtual;
        }
    }

    /// <summary>
    /// Lê e grava a <see cref="Mesa"/>. Cada mudança só marca que há o que gravar; 700 ms depois da última, a linha da
    /// interface tira uma cópia e uma tarefa de fundo a transforma em texto e grava (girar um dial não grava a cada passo, e
    /// a gravação não prende um giro que recomeçou).
    /// </summary>
    public static class Store
    {
        static readonly object _disco = new();
        static readonly JsonSerializerOptions _formato = new() { WriteIndented = true };
        static DispatcherTimer _espera;
        static bool _pendente;
        static long _pedido, _gravado;

        public static Mesa Mesa { get; private set; } = new();
        static string Arquivo => Path.Combine(Disk.AppData("Sound"), "config.json");

        /// <summary>A configuração veio inteira do disco. Falso: era a primeira vez, ou o arquivo estava ilegível e valeu a cópia.</summary>
        public static bool Leu { get; private set; }

        public static void Load()
        {
            Mesa = Disk.Load<Mesa>(Arquivo) ?? new Mesa();
            Leu = File.Exists(Arquivo);     // o ilegível é tirado do lugar pelo Disk.Load
            Mesa.Conferir();
            if (Mesa.SoltarRepetidas()) Touch();
        }

        public static void Touch()
        {
            _pendente = true;
            if (_espera == null)
            {
                _espera = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(700) };
                _espera.Tick += (_, __) => { _espera.Stop(); Gravar(false); };
            }
            _espera.Stop();
            _espera.Start();
        }

        /// <summary>Grava já o que falta (a extensão vai parar).</summary>
        public static void Flush()
        {
            _espera?.Stop();
            _espera = null;
            Gravar(true);
        }

        static void Gravar(bool agora)
        {
            if (!_pendente) return;
            _pendente = false;
            var copia = Mesa.Copia();
            long n = ++_pedido;
            void Escrever()
            {
                lock (_disco)
                {
                    if (n <= _gravado) return; // uma gravação mais nova já passou na frente
                    try { Disk.WriteAtomic(Arquivo, JsonSerializer.Serialize(copia, _formato)); _gravado = n; }
                    catch (Exception ex) { Falha.Registrar(ex); }
                }
            }
            if (agora) Escrever(); else Task.Run(Escrever);
        }
    }
}
