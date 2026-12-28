using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Utilo.Addons.Synth
{
    /// <summary>Uma porta de entrada MIDI ligada agora.</summary>
    sealed record Teclado(string Id, string Nome);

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
        public IReadOnlyList<Teclado> Lista { get; private set; } = Array.Empty<Teclado>();
        /// <summary>O que está em uso (ou o que não abriu, com o motivo em <see cref="Situacao"/>).</summary>
        public Teclado Atual { get; private set; }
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
            uint n = MidiNative.Quantos();
            var lista = new List<Teclado>(); var indices = new List<uint>();
            for (uint i = 0; i < n; i++)
            {
                if (MidiNative.Nome(i) is not { Length: > 0 } nome) continue;
                // um aparelho com várias portas tem o mesmo endereço em todas: o nome as separa
                string id = MidiNative.Endereco(i) + "|" + nome, mostra = nome;
                for (int k = 2; lista.Any(x => x.Id == id); k++) id = id.TrimEnd('#') + "#";
                for (int k = 2; lista.Any(x => x.Nome == mostra); k++) mostra = $"{nome} ({k})";
                lista.Add(new Teclado(id, mostra)); indices.Add(i);
            }
            Lista = lista;

            string quero = _quero, queroNome = _queroNome;
            int qual = quero == null ? -1 : lista.FindIndex(x => x.Id == quero);
            // ligado em outra porta USB o endereço muda, e o nome não
            if (qual < 0 && queroNome != null) qual = lista.FindIndex(x => x.Nome == queroNome);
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
