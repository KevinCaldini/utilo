using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.Synth
{
    enum CurvaDeToque { Leve, Normal, Firme, Fixa }
    /// <summary>Os números estão no disco: nome novo entra no fim.</summary>
    enum ModoDoPedal { Pedal, Ligado, Desligado, JaAtivo }
    enum OrigemDoSom { Utilo, SoundFont, Plugin }

    /// <summary>O instrumento escolhido no Modo avançado. No simples é sempre o piano.</summary>
    sealed class Instrumento
    {
        public OrigemDoSom Origem { get; set; }
        /// <summary>O .sf2 ou o .vst3 da pessoa (nulo nos timbres do Utilo).</summary>
        public string Arquivo { get; set; }
        public int Banco { get; set; }
        /// <summary>O timbre dentro do SoundFont, ou qual dos sete do Utilo.</summary>
        public int Timbre { get; set; }
        /// <summary>A classe do plugin dentro do .vst3.</summary>
        public string Classe { get; set; }
        public string Nome { get; set; }

        public Instrumento Copia() => (Instrumento)MemberwiseClone();
        public bool Igual(Instrumento o) => o != null && Origem == o.Origem && Arquivo == o.Arquivo && Banco == o.Banco && Timbre == o.Timbre && Classe == o.Classe;
    }

    /// <summary>O que fica guardado entre uma abertura e outra.</summary>
    sealed class Preferencias
    {
        public const int VersaoAtual = 2;
        /// <summary>Os tamanhos do bloco de som, em amostras. Quanto menor, mais rápido o som sai depois da tecla.</summary>
        public static readonly int[] Blocos = { 32, 64, 128, 256, 512 };
        public const int BlocoRapido = 128, BlocoFolgado = 512, MaximoDeTom = 24;

        public int Versao { get; set; } = VersaoAtual;
        public bool Avancado { get; set; }
        /// <summary>O teclado escolhido: a chave do aparelho (<see cref="Identidade"/>) e o nome. Nulo: o primeiro que aparecer.</summary>
        public string MidiId { get; set; }
        public string MidiNome { get; set; }
        /// <summary>O teclado que toca as músicas do Reprodutor. Nulo: o mesmo da entrada.</summary>
        public string PianoId { get; set; }
        public string PianoNome { get; set; }
        /// <summary>A saída MIDI está calada: nada vai para o piano, que continua escolhido.</summary>
        public bool PianoMudo { get; set; }
        /// <summary>Os nomes que a pessoa deu aos teclados, presos ao aparelho e não à porta.</summary>
        public List<Apelido> Apelidos { get; set; } = new();
        public Destino Destino { get; set; }
        /// <summary>A pasta de músicas .mid que o Reprodutor lista.</summary>
        public string PastaDeMusicas { get; set; }
        /// <summary>A saída de som. Nulo: a padrão do Windows, seja qual for.</summary>
        public string SaidaId { get; set; }
        public string SaidaNome { get; set; }
        public double Volume { get; set; } = 0.8;
        public int Bloco { get; set; } = BlocoRapido;
        /// <summary>A saída só para o Utilo Synth enquanto ele está aberto: o caminho mais curto até o aparelho.</summary>
        public bool Exclusivo { get; set; }
        public Instrumento Instrumento { get; set; } = new();
        /// <summary>O último escolhido em cada origem: trocar de aba e voltar não pede para procurar de novo.</summary>
        public Instrumento DoUtilo { get; set; } = new();
        public Instrumento DoSoundFont { get; set; }
        public Instrumento DoPlugin { get; set; }
        public CurvaDeToque Curva { get; set; } = CurvaDeToque.Normal;
        public ModoDoPedal Pedal { get; set; }
        public int Tom { get; set; }
        /// <summary>Uma pasta de plugins além das do Windows.</summary>
        public string PastaDeVst { get; set; }
        public bool Solta { get; set; }
        public bool Fixado { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }

        /// <summary>Um arquivo mexido à mão ou de outra versão nunca deixa um valor que a tela não conhece.</summary>
        public void Conferir()
        {
            // até a versão 1 a chave do teclado era o endereço inteiro da porta: o nome, que continua, acha o mesmo teclado
            if (Versao < 2) MidiId = null;
            Versao = VersaoAtual;
            Apelidos = (Apelidos ?? new()).Where(a => a?.Chave != null && !string.IsNullOrWhiteSpace(a.Texto)).ToList();
            if (!Enum.IsDefined(Destino)) Destino = Destino.Pc;
            if (!Blocos.Contains(Bloco)) Bloco = BlocoRapido;
            Volume = double.IsFinite(Volume) ? Math.Clamp(Volume, 0, 1) : 0.8;
            Tom = Math.Clamp(Tom, -MaximoDeTom, MaximoDeTom);
            if (!Enum.IsDefined(Curva)) Curva = CurvaDeToque.Normal;
            if (!Enum.IsDefined(Pedal)) Pedal = ModoDoPedal.Pedal;
            Instrumento = Inteiro(Instrumento, Instrumento?.Origem ?? OrigemDoSom.Utilo) ?? new();
            DoUtilo = Inteiro(DoUtilo, OrigemDoSom.Utilo) ?? new(); DoSoundFont = Inteiro(DoSoundFont, OrigemDoSom.SoundFont); DoPlugin = Inteiro(DoPlugin, OrigemDoSom.Plugin);
        }

        static Instrumento Inteiro(Instrumento i, OrigemDoSom origem)
        {
            if (i == null || i.Origem != origem || !Enum.IsDefined(origem) || origem != OrigemDoSom.Utilo && i.Arquivo == null || origem == OrigemDoSom.Plugin && i.Classe == null) return null;
            if (origem == OrigemDoSom.Utilo) i.Timbre = Math.Clamp(i.Timbre, 0, Timbres.Nomes.Length - 1);
            return i;
        }

        /// <summary>Toca este a partir de agora, e volta nele quando a pessoa voltar à aba dele.</summary>
        public void Usar(Instrumento i)
        {
            Instrumento = i;
            if (i.Origem == OrigemDoSom.Utilo) DoUtilo = i; else if (i.Origem == OrigemDoSom.SoundFont) DoSoundFont = i; else DoPlugin = i;
        }
    }

    /// <summary>Os timbres de fábrica, na ordem em que estão no utilo-piano.sf2 (tools/piano/enxugar.py).</summary>
    static class Timbres
    {
        public static readonly string[] Nomes = { "Piano de cauda", "Piano brilhante", "Piano elétrico", "Órgão", "Vibrafone", "Violão de nylon", "Pad" };
    }

    static class SynthSettings
    {
        static readonly object _disco = new();
        static readonly JsonSerializerOptions _formato = new() { WriteIndented = true };
        static DispatcherTimer _espera;
        static bool _pendente;
        static long _pedido, _gravado;

        public static Preferencias Valor { get; private set; } = new();
        static string Arquivo => Path.Combine(Disk.AppData("Synth"), "config.json");
        /// <summary>O que é deste PC e pode ser refeito: gravações e a lista de plugins.</summary>
        public static string Local => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Synth");
        /// <summary>O que a pessoa ajustou dentro de cada plugin.</summary>
        public static string Plugins => Path.Combine(Disk.AppData("Synth"), "plugins");

        public static void Load() { Valor = Disk.Load<Preferencias>(Arquivo) ?? new Preferencias(); Valor.Conferir(); }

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
    }
}
