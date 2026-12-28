using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Threading;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>Uma etapa da sequência. Os tempos são em ms.</summary>
    sealed class Etapa
    {
        public Movimento Movimento { get; set; }
        public List<string> Cores { get; set; } = [];
        /// <summary>Quanto a etapa dura até passar para a próxima.</summary>
        public int Duracao { get; set; } = 4000;
        /// <summary>Quanto dura uma volta do efeito dentro dela.</summary>
        public int Ciclo { get; set; } = 2000;
        /// <summary>De quanto em quanto tempo a luz muda: 0 é liso, 500 anda aos saltos.</summary>
        public int Passo { get; set; }

        public Etapa Copia() => new() { Movimento = Movimento, Cores = [.. Cores], Duracao = Duracao, Ciclo = Ciclo, Passo = Passo };
        public void Conferir()
        {
            if (!RgbPresets.Etapas.Any(e => e.Movimento == Movimento)) Movimento = Movimento.Fixa;
            Cores = Luz.SoCores(Cores, RgbPresets.Etapas.First(e => e.Movimento == Movimento).Cores);
            Duracao = Math.Clamp(Duracao, 200, 600000); Ciclo = Math.Clamp(Ciclo, 100, 60000); Passo = Math.Clamp(Passo, 0, 2000);
        }
    }

    enum TipoDeLuz { DaPeca, Efeito, Sequencia }

    /// <summary>O que uma parte do PC mostra.</summary>
    sealed class Luz
    {
        public const int MaximoDeCores = 8, MaximoDeEtapas = 12;

        public TipoDeLuz Tipo { get; set; }
        /// <summary>O modo da peça (o nome do OpenRGB), quando o efeito é dela.</summary>
        public string Modo { get; set; } = "Static";
        /// <summary>Um dos <see cref="RgbPresets"/>, quando quem faz é o Utilo.</summary>
        public string Efeito { get; set; } = RgbPresets.Simples[0].Id;
        public List<string> Cores { get; set; } = ["#1769C4"];
        public bool Aleatoria { get; set; }
        /// <summary>De 0 a 100.</summary>
        public int Brilho { get; set; } = 100;
        /// <summary>De 0 a 100, nos modos da peça.</summary>
        public int Velocidade { get; set; } = 50;
        /// <summary>A duração de uma volta em ms, nos efeitos do Utilo.</summary>
        public int Ciclo { get; set; } = 2000;
        public List<Etapa> Etapas { get; set; } = [];
        public bool Repetir { get; set; } = true;
        /// <summary>Uma etapa entra por cima da outra, sem corte.</summary>
        public bool Suavizar { get; set; } = true;

        public Luz Copia() => new()
        {
            Tipo = Tipo, Modo = Modo, Efeito = Efeito, Cores = [.. Cores], Aleatoria = Aleatoria, Brilho = Brilho, Velocidade = Velocidade, Ciclo = Ciclo,
            Etapas = Etapas.ConvertAll(e => e.Copia()), Repetir = Repetir, Suavizar = Suavizar,
        };

        public static Luz De(Efeito e) => new() { Tipo = TipoDeLuz.Efeito, Efeito = e.Id, Cores = [.. e.Cores], Ciclo = e.Ciclo };

        public static List<string> SoCores(List<string> cores, params string[] senao)
        {
            var boas = (cores ?? []).Where(c => CorDoBotao.Ler(c) != null).Take(MaximoDeCores).ToList();
            return boas.Count > 0 ? boas : [.. senao];
        }

        public void Conferir()
        {
            if (!Enum.IsDefined(Tipo)) Tipo = TipoDeLuz.DaPeca;
            Modo ??= "Static"; Efeito = RgbPresets.Achar(Efeito).Id; Cores = SoCores(Cores, "#1769C4");
            Brilho = Math.Clamp(Brilho, 0, 100); Velocidade = Math.Clamp(Velocidade, 0, 100); Ciclo = Math.Clamp(Ciclo, 200, 20000);
            Etapas = (Etapas ?? []).Where(e => e != null).Take(MaximoDeEtapas).ToList(); foreach (var e in Etapas) e.Conferir();
        }
    }

    /// <summary>As luzes do PC inteiro: uma para tudo, ou uma por parte (<see cref="Parte"/>).</summary>
    sealed class Cena
    {
        /// <summary>A chave da luz que vale para tudo, e para a parte que não tem a sua.</summary>
        public const string Tudo = "tudo";
        public bool Sincronizar { get; set; } = true;
        public Dictionary<string, Luz> Luzes { get; set; } = [];

        [JsonIgnore] public Luz Geral => Luzes.TryGetValue(Tudo, out var l) ? l : Luzes[Tudo] = new Luz();

        /// <summary>A luz que vale numa parte: a dela, a do grupo dela ou a geral.</summary>
        public Luz Da(string parte)
        {
            if (Sincronizar || parte == null) return Geral;
            if (Luzes.TryGetValue(parte, out var l)) return l;
            int barra = parte.IndexOf('/');
            return barra > 0 && Luzes.TryGetValue(parte[..barra], out l) ? l : Geral;
        }

        /// <summary>A mesma, pronta para ser mudada sem mexer nas outras partes.</summary>
        public Luz Editar(string parte)
        {
            if (Sincronizar || parte == null) return Geral;
            return Luzes.TryGetValue(parte, out var l) ? l : Luzes[parte] = Da(parte).Copia();
        }

        /// <summary>O grupo todo volta a ter uma luz só: as das partes dele saem.</summary>
        public void Juntar(string grupo) { foreach (var k in Luzes.Keys.Where(k => k.StartsWith(grupo + "/", StringComparison.Ordinal)).ToList()) Luzes.Remove(k); }

        public Cena Copia() => new() { Sincronizar = Sincronizar, Luzes = Luzes.ToDictionary(p => p.Key, p => p.Value.Copia()) };
        public bool Igual(Cena o) => o != null && JsonSerializer.Serialize(this) == JsonSerializer.Serialize(o);
        public void Conferir()
        {
            Luzes = (Luzes ?? []).Where(p => p.Value != null).ToDictionary(p => p.Key, p => p.Value);
            foreach (var l in Luzes.Values) l.Conferir();
        }
    }

    sealed class Perfil
    {
        public const int MaiorNome = 32;
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Nome { get; set; } = "";
        public Cena Cena { get; set; } = new();
        /// <summary>O que a pessoa mudou e ainda não salvou no perfil. Também atravessa um reinício.</summary>
        public Cena Rascunho { get; set; }
        [JsonIgnore] public Cena Atual => Rascunho ?? Cena;
    }

    sealed class Preferencias
    {
        public const int VersaoAtual = 1, MaximoDePerfis = 6;

        public int Versao { get; set; } = VersaoAtual;
        /// <summary>A área de trabalho única: só volta ao começo quando é salva num perfil.</summary>
        public Cena Personalizado { get; set; } = new();
        public List<Perfil> Perfis { get; set; } = [];
        /// <summary>O que está nas peças: volta sozinho quando o Utilo abre. Nulo: nada foi aplicado.</summary>
        public Cena EmUso { get; set; }
        /// <summary>De onde veio: "inicio:&lt;id&gt;", "personalizado", "perfil:&lt;id&gt;" ou "apagado".</summary>
        public string Origem { get; set; }
        /// <summary>Toda peça guardou a luz em uso na memória dela: ao abrir com o Windows não há nada a fazer.</summary>
        public bool NaMemoria { get; set; }
        /// <summary>O número de LEDs de uma saída de 5 V que o OpenRGB informa como 0 e que ninguém preencheu: com 0, nada acende e parece quebrado.</summary>
        public const int LedsDeInicio = 16;
        /// <summary>Quantos LEDs tem a fita de cada saída ("aparelho|zona"), nas que a pessoa escreveu. Zero também é escolha dela.</summary>
        public Dictionary<string, int> Fitas { get; set; } = [];
        /// <summary>A memória RAM já apareceu neste PC: se um dia faltar, vale procurar de novo sem ninguém pedir.</summary>
        public bool ViuRam { get; set; }
        /// <summary>Já procurou a memória uma vez num PC em que ela nunca apareceu: não procura mais sozinho.</summary>
        public bool ProcurouRam { get; set; }
        /// <summary>Com um efeito em uso, o Utilo abre também o OpenRGB ao entrar no Windows.</summary>
        public bool AbrirOpenRgb { get; set; }
        public bool Solta { get; set; }
        public bool Fixado { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }

        /// <summary>Um arquivo mexido à mão ou de outra versão nunca deixa um valor que a tela não conhece.</summary>
        public void Conferir()
        {
            Versao = VersaoAtual;
            (Personalizado ??= new()).Conferir(); EmUso?.Conferir(); Fitas ??= [];
            Perfis = (Perfis ?? []).Where(p => p != null).Take(MaximoDePerfis).ToList();
            foreach (var p in Perfis)
            {
                p.Id ??= Guid.NewGuid().ToString("N"); if (string.IsNullOrWhiteSpace(p.Nome)) p.Nome = "Perfil";
                (p.Cena ??= new()).Conferir(); p.Rascunho?.Conferir();
            }
        }
    }

    static class RgbProfileStorage
    {
        static readonly object _disco = new();
        static readonly JsonSerializerOptions _formato = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() }, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        static DispatcherTimer _espera;
        static bool _pendente;
        static long _pedido, _gravado;

        public static Preferencias Valor { get; private set; } = new();
        static string Arquivo => Path.Combine(Disk.AppData("RGB"), "config.json");

        public static void Load() { Valor = Disk.Load<Preferencias>(Arquivo, _formato) ?? new Preferencias(); Valor.Conferir(); }

        /// <summary>Mudou: grava daqui a pouco, uma vez só para uma série de mudanças.</summary>
        public static void Touch()
        {
            _pendente = true;
            if (_espera == null)
            {
                _espera = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(700) };
                _espera.Tick += (_, __) => { _espera.Stop(); Gravar(false); };
            }
            _espera.Stop(); _espera.Start();
        }

        /// <summary>Grava já o que falta (a extensão vai parar).</summary>
        public static void Flush() { _espera?.Stop(); _espera = null; Gravar(true); }

        static void Gravar(bool agora)
        {
            if (!_pendente) return;
            _pendente = false;
            var texto = JsonSerializer.Serialize(Valor, _formato);
            long n = ++_pedido;
            void Escrever()
            {
                lock (_disco)
                {
                    if (n <= _gravado) return;      // uma gravação mais nova já passou na frente
                    try { Disk.WriteAtomic(Arquivo, texto); _gravado = n; }
                    catch (Exception ex) { Falha.Registrar(ex); }
                }
            }
            if (agora) Escrever(); else Task.Run(Escrever);
        }

        // ---------------- perfis ----------------

        /// <summary>Um perfil novo, no fim da lista. Nulo: já são os seis.</summary>
        /// <param name="nome">Nulo ou vazio: "Perfil 1", "Perfil 2"…</param>
        public static Perfil Criar(Cena cena, string nome = null)
        {
            if (Valor.Perfis.Count >= Preferencias.MaximoDePerfis) return null;
            var novo = new Perfil { Nome = string.IsNullOrWhiteSpace(nome) ? NomeLivre() : nome.Trim(), Cena = cena };
            Valor.Perfis.Add(novo); Touch();
            return novo;
        }

        /// <summary>O primeiro "Perfil N" que ninguém usa.</summary>
        public static string NomeLivre() { int n = 1; while (Valor.Perfis.Any(p => p.Nome == "Perfil " + n)) n++; return "Perfil " + n; }

        /// <summary>O Personalizado vira um perfil e volta ao começo. Só aqui ele é zerado.</summary>
        public static Perfil GuardarPersonalizado(string nome)
        {
            var p = Criar(Valor.Personalizado.Copia(), nome);
            if (p == null) return null;
            if (Valor.Origem == "personalizado") Valor.Origem = "perfil:" + p.Id;
            Valor.Personalizado = new Cena();
            return p;
        }
    }
}
