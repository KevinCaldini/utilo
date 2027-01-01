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

    /// <summary>Os ajustes que todo timbre tem na tela.</summary>
    enum Ajuste { Dinamica, Reverberacao, Ganho, Pedal, Panorama, Afinacao }

    /// <summary>Um timbre escolhido no Modo avançado, com os ajustes dele. No simples é sempre o piano.</summary>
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

        /// <summary>Quem é este na lista: dois podem vir do mesmo plugin.</summary>
        public string Id { get; set; } = NovoId();
        public static string NovoId() => Guid.NewGuid().ToString("N")[..8];
        /// <summary>O som dentro do plugin, quando ele diz: o arquivo e a versão na biblioteca do Splice, ou o número do programa (-1: não se sabe).</summary>
        public string Som { get; set; }
        public string VersaoDoSom { get; set; }
        public int Programa { get; set; } = -1;
        /// <summary>O arquivo em que o plugin guarda este timbre, sem o fim do nome. Nulo: o de antes, um por plugin.</summary>
        public string Estado { get; set; }
        /// <summary>Calado, mas ainda na lista e com os ajustes dele.</summary>
        public bool Mudo { get; set; }
        /// <summary>Os ajustes que são do Utilo, de 0 a 1. Os que o plugin tem moram no estado dele.</summary>
        public double Dinamica { get; set; } = 0.5;
        public double Reverberacao { get; set; } = SoundFontVoice.EcoDeFabrica;
        public double Ganho { get; set; } = 0.5;
        public double Panorama { get; set; } = 0.5;
        public double Afinacao { get; set; } = 0.5;
        /// <summary>Quanto a nota dura depois de a tecla subir com o pedal ativo: de 0 (meio segundo) a 1 (sem limite).</summary>
        public double Pedal { get; set; } = 1;
        public const double MenorPedal = 0.5, MaiorPedal = 8;
        /// <summary>O tempo em segundos. Zero: sem limite.</summary>
        public static double SegundosDoPedal(double v) => Math.Round((MenorPedal + v * MaiorPedal) * 2) / 2 is var s && s > MaiorPedal ? 0 : s;

        public static double DeFabrica(Ajuste a) => a switch { Ajuste.Reverberacao => SoundFontVoice.EcoDeFabrica, Ajuste.Pedal => 1, _ => 0.5 };
        public double Valor(Ajuste a) => a switch { Ajuste.Dinamica => Dinamica, Ajuste.Reverberacao => Reverberacao, Ajuste.Ganho => Ganho, Ajuste.Pedal => Pedal, Ajuste.Panorama => Panorama, _ => Afinacao };
        public void Por(Ajuste a, double v)
        {
            v = double.IsFinite(v) ? Math.Clamp(v, 0, 1) : DeFabrica(a);
            switch (a) { case Ajuste.Dinamica: Dinamica = v; break; case Ajuste.Reverberacao: Reverberacao = v; break; case Ajuste.Ganho: Ganho = v; break; case Ajuste.Pedal: Pedal = v; break; case Ajuste.Panorama: Panorama = v; break; default: Afinacao = v; break; }
        }

        public Instrumento Copia() => (Instrumento)MemberwiseClone();
        /// <summary>A mesma fonte de som, sem contar os ajustes nem o som escolhido dentro do plugin.</summary>
        public bool Igual(Instrumento o) => o != null && Origem == o.Origem && Arquivo == o.Arquivo && Banco == o.Banco && Timbre == o.Timbre && Classe == o.Classe && Estado == o.Estado;
    }

    /// <summary>O que fica guardado entre uma abertura e outra.</summary>
    sealed class Preferencias
    {
        public const int VersaoAtual = 3;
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
        /// <summary>O vídeo tutorial leva a partitura em cima.</summary>
        public bool VideoComPartitura { get; set; } = true;
        /// <summary>A saída de som. Nulo: a padrão do Windows, seja qual for.</summary>
        public string SaidaId { get; set; }
        public string SaidaNome { get; set; }
        public double Volume { get; set; } = 0.8;
        public int Bloco { get; set; } = BlocoRapido;
        /// <summary>A saída só para o Utilo Synth enquanto ele está aberto: o caminho mais curto até o aparelho.</summary>
        public bool Exclusivo { get; set; }
        /// <summary>Quantos timbres cabem ao mesmo tempo: cada plugin é um programa a mais aberto.</summary>
        public const int MaximoDeSons = 8;
        /// <summary>Os timbres que tocam juntos no Modo avançado, na ordem em que foram marcados. Pode ficar vazia.</summary>
        public List<Instrumento> Sons { get; set; }
        /// <summary>O timbre que os botões circulares mudam.</summary>
        public string Editando { get; set; }
        /// <summary>A lista que a tela mostra: de onde vêm os sons que dá para marcar.</summary>
        public OrigemDoSom Catalogo { get; set; }
        /// <summary>O SoundFont e o plugin abertos nela.</summary>
        public string SoundFont { get; set; }
        public Instrumento DoPlugin { get; set; }
        /// <summary>Até a versão 2 havia um instrumento só. Lido uma vez, para a escolha não se perder.</summary>
        public Instrumento Instrumento { get; set; }
        public CurvaDeToque Curva { get; set; } = CurvaDeToque.Normal;
        /// <summary>Com que força sai cada faixa do toque. Nulo: os de fábrica.</summary>
        public NiveisDeForca Niveis { get; set; }
        public ModoDoPedal Pedal { get; set; }
        public int Tom { get; set; }
        public Toque DoToque() => new(Curva, Pedal, Tom, Niveis ?? NiveisDeForca.DeFabrica);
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
            Niveis = (Niveis ?? NiveisDeForca.DeFabrica).Certos();
            if (Niveis == NiveisDeForca.DeFabrica) Niveis = null;
            if (Sons == null)
            {
                Sons = new() { Inteiro(Instrumento) ?? new() };
                Catalogo = Sons[0].Origem;
                if (Catalogo == OrigemDoSom.SoundFont) SoundFont = Sons[0].Arquivo;
            }
            Instrumento = null;
            Sons = Sons.Where(i => Inteiro(i) != null).DistinctBy(i => i.Id).Take(MaximoDeSons).ToList();
            DoPlugin = DoPlugin is { Origem: OrigemDoSom.Plugin } ? Inteiro(DoPlugin) : null;
            if (!Enum.IsDefined(Catalogo)) Catalogo = OrigemDoSom.Utilo;
            Acertar();
        }

        /// <summary>Quem os botões circulares mudam é sempre um da lista.</summary>
        public void Acertar() { if (!Sons.Exists(i => i.Id == Editando)) Editando = Sons.LastOrDefault()?.Id; }
        public Instrumento EmEdicao => Sons.Find(i => i.Id == Editando);

        static Instrumento Inteiro(Instrumento i)
        {
            if (i == null || !Enum.IsDefined(i.Origem) || i.Origem != OrigemDoSom.Utilo && i.Arquivo == null || i.Origem == OrigemDoSom.Plugin && i.Classe == null) return null;
            if (string.IsNullOrEmpty(i.Id)) i.Id = Instrumento.NovoId();
            // o nome vira arquivo: nada que saia da pasta
            if (i.Estado != null && i.Estado.AsSpan().ContainsAnyExcept(_letras)) i.Estado = null;
            if (i.Origem == OrigemDoSom.Utilo) { i.Timbre = Math.Clamp(i.Timbre, 0, Timbres.Nomes.Length - 1); i.Nome = Timbres.Nomes[i.Timbre]; }
            foreach (var a in Enum.GetValues<Ajuste>()) i.Por(a, i.Valor(a));
            return i;
        }
        static readonly System.Buffers.SearchValues<char> _letras = System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_");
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
        /// <summary>A cópia dos SoundFonts que a pessoa abriu.</summary>
        public static string SoundFonts => Path.Combine(Disk.AppData("Synth"), "SoundFonts");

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
