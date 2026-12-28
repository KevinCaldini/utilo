using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Utilo.Addons.Synth
{
    /// <summary>Uma porta MIDI ligada agora, de entrada ou de saída. O Id é do aparelho físico: o teclado tem o mesmo nas duas listas.</summary>
    sealed record PortaMidi(string Id, string Modelo, bool TemSerie, string Nome)
    {
        /// <summary>Lê uma das listas do Windows, na ordem dele (linha de fundo). "Índices" diz o número de cada uma agora, que não vale depois.</summary>
        public static List<PortaMidi> Ler(uint n, Func<uint, string> nome, Func<uint, string> endereco, out List<uint> indices)
        {
            var nomes = new List<string>(); indices = new List<uint>(); var r = new List<PortaMidi>();
            for (uint i = 0; i < n; i++) if (nome(i) is { Length: > 0 } x) { nomes.Add(x); indices.Add(i); }
            var limpos = DeviceIdentity.NomesLimpos(nomes);
            for (int i = 0; i < nomes.Count; i++)
            {
                var q = DeviceIdentity.De(endereco(indices[i]), limpos[i]);
                // um aparelho com várias portas tem a mesma chave em todas: a ordem delas dentro dele as separa
                string id = q.Chave; for (int k = 2; r.Any(x => x.Id == id); k++) id = q.Chave + "#" + k;
                r.Add(new PortaMidi(id, q.Modelo + id[q.Chave.Length..], q.TemSerie, limpos[i]));
            }
            return r;
        }

        /// <summary>A que a pessoa escolheu: a mesma; ou, em outra porta USB, a única do mesmo modelo; ou a do mesmo nome.</summary>
        public static int Achar(List<PortaMidi> l, string id, string nome)
        {
            int i = id == null ? -1 : l.FindIndex(x => x.Id == id);
            if (i < 0 && id != null && l.Count(x => id.StartsWith(x.Modelo + "\\", StringComparison.Ordinal)) == 1) i = l.FindIndex(x => id.StartsWith(x.Modelo + "\\", StringComparison.Ordinal));
            return i < 0 && nome != null ? l.FindIndex(x => x.Nome == nome) : i;
        }
    }

    enum SituacaoMidi { Desligado, Procurando, Nenhum, Pronto, EmUso, Falhou }

    /// <summary>
    /// O teclado MIDI: acha, abre e reabre sozinho quando a pessoa o liga ou tira da USB. Toda conversa com o driver fica numa linha à parte
    /// (há drivers que demoram ou travam ao abrir), e a mensagem de cada tecla vai do driver para a fila do som sem passar pela interface.
    /// </summary>
    sealed class MidiInputService
    {
        readonly Serie _linha = new();
        readonly Action<uint> _chegou;
        volatile bool _ligado;
        volatile string _quero, _queroNome;
        nint _h;
        string _aberto;
        long _ultima;

        public MidiInputService(Action<uint> chegou) => _chegou = chegou;

        /// <summary>Os teclados ligados agora, na ordem do Windows.</summary>
        public IReadOnlyList<PortaMidi> Lista { get; private set; } = Array.Empty<PortaMidi>();
        /// <summary>O que está em uso (ou o que não abriu, com o motivo em <see cref="Situacao"/>).</summary>
        public PortaMidi Atual { get; private set; }
        public SituacaoMidi Situacao { get; private set; }
        /// <summary>Quando chegou a última tecla (para a luz do cartão).</summary>
        public long Ultima => Volatile.Read(ref _ultima);
        /// <summary>A lista ou o teclado em uso mudou. Vem da linha de fundo.</summary>
        public event Action Mudou;

        /// <summary>Procura e abre o teclado escolhido; sem um escolhido, ou com ele desligado, o primeiro que houver.</summary>
        public void Ligar(string id, string nome) { _quero = id; _queroNome = nome; _ligado = true; Reler(); }

        /// <summary>Solta a porta: outro programa já pode usar o teclado.</summary>
        public void Desligar() { _ligado = false; _linha.Por(() => { if (_ligado) return; Soltar(); Situacao = SituacaoMidi.Desligado; Atual = null; Mudou?.Invoke(); }); }

        /// <summary>Um aparelho foi ligado ou tirado: confere a lista de novo.</summary>
        public void Reler() => _linha.Por(Conferir);

        void Conferir()
        {
            if (!_ligado) return;
            var lista = PortaMidi.Ler(MidiNative.Quantos(), MidiNative.Nome, MidiNative.Endereco, out var indices);
            Lista = lista;

            int qual = PortaMidi.Achar(lista, _quero, _queroNome);
            // sem o escolhido por perto, continua no que já está tocando; senão, o primeiro
            if (qual < 0 && _aberto != null) qual = lista.FindIndex(x => x.Id == _aberto);
            if (qual < 0 && lista.Count > 0) qual = 0;

            if (qual < 0) { Soltar(); Atual = null; Situacao = SituacaoMidi.Nenhum; Mudou?.Invoke(); return; }
            var t = lista[qual];
            if (_h == 0 || _aberto != t.Id)
            {
                Soltar();
                MidiNative.Chegou = Entrou;
                uint r = MidiNative.Abrir(indices[qual], out _h);
                Situacao = r == 0 ? SituacaoMidi.Pronto : r == MidiNative.EmUso ? SituacaoMidi.EmUso : SituacaoMidi.Falhou;
                _aberto = r == 0 ? t.Id : null;
                Shell.Log(r == 0 ? "midi: aberto " + t.Nome : $"midi: {t.Nome} não abriu ({r})");
            }
            Atual = t;
            Mudou?.Invoke();
        }

        void Soltar()
        {
            if (_h == 0) return;
            MidiNative.Fechar(_h);
            _h = 0; _aberto = null;
            // o teclado saiu com uma tecla apertada: a nota não pode ficar presa
            _chegou(Mensagem.Silencio);
        }

        /// <summary>Na linha do driver. Fica o que se toca: relógio, "ainda estou aqui" e troca de programa do teclado não interessam.</summary>
        void Entrou(uint m)
        {
            if ((m & 0xFF) >= 0xF0 || Mensagem.Tipo(m) == 0xC0) return;
            Volatile.Write(ref _ultima, Environment.TickCount64);
            // o instrumento é um só: a mensagem vale em qualquer canal que o teclado use
            _chegou(m & 0x00FFFFF0);
        }
    }
}
