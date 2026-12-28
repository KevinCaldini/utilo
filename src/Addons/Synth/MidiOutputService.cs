using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// As saídas MIDI: os teclados que tocam quando o PC manda as notas. Só aparelhos de verdade entram na lista. A porta fica aberta com a
    /// janela à vista ou com uma música tocando nela; fora disso, outro programa pode usá-la.
    /// </summary>
    sealed class MidiOutputService
    {
        readonly Serie _linha = new();
        readonly object _trava = new();
        PortaAberta _porta; string _portaId;

        public IReadOnlyList<PortaMidi> Lista { get; private set; } = Array.Empty<PortaMidi>();
        /// <summary>A lista mudou. Vem da linha de fundo.</summary>
        public event Action Mudou;

        public void Reler() => _linha.Por(() => { Lista = PortaMidi.Ler(MidiNative.QuantasSaidas(), MidiNative.NomeDaSaida, MidiNative.EnderecoDaSaida, out _); lock (_trava) if (_porta != null && !Lista.Any(x => x.Id == _portaId)) _porta.Saiu(); Mudou?.Invoke(); });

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

        /// <summary>
        /// Abre a porta (linha de fundo: há drivers que demoram). Nulo: ela não abriu. O piano da tela e o Reprodutor dividem a mesma, porque há
        /// drivers que não abrem duas vezes; cada um solta a sua parte.
        /// </summary>
        public PortaAberta Abrir(PortaMidi p)
        {
            lock (_trava)
            {
                if (_porta != null && _portaId == p.Id && _porta.Dividir()) return _porta;
                var a = AbrirNova(p);
                if (a != null) { _porta = a; _portaId = p.Id; }
                return a;
            }
        }

        static PortaAberta AbrirNova(PortaMidi p)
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

    /// <summary>Uma saída MIDI aberta. Cada dono a solta uma vez, e ela fecha com o último.</summary>
    sealed class PortaAberta : IDisposable
    {
        readonly object _trava = new();
        nint _h; int _donos = 1;
        public PortaAberta(nint h) => _h = h;
        /// <summary>O aparelho saiu da USB.</summary>
        public bool Caiu { get; private set; }
        public void Saiu() => Caiu = true;
        /// <summary>Mais um dono. Falso: ela já fechou ou caiu.</summary>
        public bool Dividir() { lock (_trava) { if (_h == 0 || Caiu) return false; _donos++; return true; } }

        public void Mandar(uint m) { lock (_trava) if (_h != 0 && MidiNative.Mandar(_h, m) is 2 /*MMSYSERR_BADDEVICEID*/ or 5 /*INVALHANDLE*/ or 6 /*NODRIVER*/) Caiu = true; }
        public void Dispose() { lock (_trava) { if (_h == 0 || --_donos > 0) return; MidiNative.FecharSaida(_h); _h = 0; } }
    }
}
