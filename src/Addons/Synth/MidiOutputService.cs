using System;
using System.Collections.Generic;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// As saídas MIDI: os teclados que tocam sozinhos quando o PC manda as notas. Só aparelhos de verdade entram na lista. A porta só fica
    /// aberta enquanto uma música toca nela, para outro programa poder usá-la.
    /// </summary>
    sealed class MidiOutputService
    {
        readonly Serie _linha = new();

        public IReadOnlyList<PortaMidi> Lista { get; private set; } = Array.Empty<PortaMidi>();
        /// <summary>A lista mudou. Vem da linha de fundo.</summary>
        public event Action Mudou;

        public void Reler() => _linha.Por(() => { Lista = PortaMidi.Ler(MidiNative.QuantasSaidas(), MidiNative.NomeDaSaida, MidiNative.EnderecoDaSaida, out _); Mudou?.Invoke(); });

        /// <summary>
        /// A escolhida. Sem escolha, ou com ela desligada, a do mesmo aparelho que está na entrada; senão, a primeira. Nulo: não há nenhuma.
        /// </summary>
        public PortaMidi Qual(string id, string nome, PortaMidi entrada)
        {
            var l = new List<PortaMidi>(Lista);
            if (l.Count == 0) return null;
            int i = PortaMidi.Achar(l, id, nome);
            if (i < 0 && entrada != null) i = l.FindIndex(x => x.Id == entrada.Id);
            return l[Math.Max(0, i)];
        }

        /// <summary>Abre a porta (linha de fundo: há drivers que demoram). Nulo: ela não abriu.</summary>
        public PortaAberta Abrir(PortaMidi p)
        {
            // o número da porta só vale na hora: a lista pode ter mudado desde a última leitura
            var l = PortaMidi.Ler(MidiNative.QuantasSaidas(), MidiNative.NomeDaSaida, MidiNative.EnderecoDaSaida, out var indices);
            int i = l.FindIndex(x => x.Id == p.Id);
            if (i < 0) return null;
            uint r = MidiNative.AbrirSaida(indices[i], out nint h);
            Shell.Log(r == 0 ? "midi: saída aberta " + p.Nome : $"midi: a saída {p.Nome} não abriu ({r})");
            return r == 0 ? new PortaAberta(h) : null;
        }
    }

    /// <summary>Uma saída MIDI aberta. Quem manda é uma linha só; fechar pode vir de outra.</summary>
    sealed class PortaAberta : IDisposable
    {
        readonly object _trava = new();
        nint _h;
        public PortaAberta(nint h) => _h = h;
        /// <summary>O aparelho saiu no meio da música.</summary>
        public bool Caiu { get; private set; }

        public void Mandar(uint m) { lock (_trava) if (_h != 0 && MidiNative.Mandar(_h, m) is 2 /*MMSYSERR_BADDEVICEID*/ or 5 /*INVALHANDLE*/ or 6 /*NODRIVER*/) Caiu = true; }
        public void Dispose() { lock (_trava) { if (_h == 0) return; MidiNative.FecharSaida(_h); _h = 0; } }
    }
}
