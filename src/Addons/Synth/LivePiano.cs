using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// O teclado da tela tocando no piano de verdade, pela Saída MIDI. Só o que se toca na tela sai por aqui: o que chega do piano nunca volta
    /// para ele, então não há como uma nota ficar dando voltas. O pedal do teclado vai junto, para a nota da tela durar como as outras.
    /// Quem fala com o driver é uma linha própria, que existe enquanto a porta está aberta.
    /// </summary>
    sealed class PianoAoVivo
    {
        readonly Serie _abrir = new();
        readonly MidiOutputService _saidas;
        readonly long[] _quando = new long[128]; readonly int[] _forca = new int[128];
        PortaMidi _quer; Linha _linha;      // só a interface mexe em _quer; só a Serie, em _linha
        volatile Linha _agora; volatile Toque _toque = Toque.Puro; volatile bool _mesmo; volatile int _pe = -1;

        public PianoAoVivo(MidiOutputService saidas) => _saidas = saidas;

        public Toque Toque { set { _toque = value; _agora?.Acordar(); } }
        /// <summary>A porta escolhida não abriu: outro programa a usa.</summary>
        public bool NaoAbriu { get; private set; }
        /// <summary>Abriu, fechou ou não deu (linha de fundo).</summary>
        public event Action Mudou;

        /// <summary>
        /// O piano que toca junto com a tela; nulo solta a porta. Pode ser chamado a toda hora: só faz algo quando muda ou quando o piano saiu
        /// e voltou.
        /// </summary>
        /// <param name="mesmoDaEntrada">É dele que vêm as teclas e o pedal.</param>
        public Task Usar(PortaMidi p, bool mesmoDaEntrada)
        {
            if (p != null) _mesmo = mesmoDaEntrada;
            if (p?.Id == _quer?.Id && _agora?.Caiu != true) return Task.CompletedTask;
            _quer = p;
            return _abrir.Por(() =>
            {
                if (_linha != null) { _agora = null; _linha.Fechar(); _linha = null; }
                NaoAbriu = false;
                if (p != null)
                {
                    if (_saidas.Abrir(p) is { } porta) _agora = _linha = new Linha(this, porta); else NaoAbriu = true;
                }
                Mudou?.Invoke();
            });
        }

        /// <summary>A porta estava ocupada e pode ter sido solta: a próxima chamada de <see cref="Usar"/> tenta outra vez.</summary>
        public void TentarDeNovo() { if (NaoAbriu) _quer = null; }

        /// <summary>Uma nota do teclado da tela (linha da interface: nada espera).</summary>
        public void Tocar(uint m) => _agora?.Por(m);

        /// <summary>O pedal do teclado mudou de lugar; menos de zero, não se sabe onde está (linha do driver).</summary>
        public void Pedal(int valor)
        {
            bool mudou = valor >= 64 != _pe >= 64 || valor < 0 != _pe < 0;
            _pe = valor;
            if (mudou) _agora?.Acordar();
        }

        /// <summary>
        /// Alguns teclados repetem na saída deles o que recebem. A repetição de uma nota que a tela acabou de mandar não é alguém tocando: sem
        /// isto ela soaria duas vezes no PC.
        /// </summary>
        public bool Eco(uint m)
        {
            if (!Mensagem.Aperta(m)) return false;
            int n = Mensagem.Um(m); long t = Volatile.Read(ref _quando[n]);
            if (t == 0 || Stopwatch.GetElapsedTime(t).TotalMilliseconds > 300 || Volatile.Read(ref _forca[n]) != Mensagem.Dois(m)) return false;
            Volatile.Write(ref _quando[n], 0);
            return true;
        }

        sealed class Linha
        {
            readonly PianoAoVivo _d;
            readonly PortaAberta _porta;
            readonly FilaMidi _fila = new();
            readonly AutoResetEvent _acorda = new(false);
            readonly Tocador _tocador = new();
            readonly Thread _linha;
            int _teclas; bool _pedalLa;         // quantas teclas da tela estão apertadas, e se o piano recebeu um pedal daqui
            volatile bool _sair;

            public Linha(PianoAoVivo d, PortaAberta porta)
            {
                _d = d; _porta = porta;
                _tocador.Sai = Sair;
                _linha = new Thread(Rodar) { IsBackground = true, Name = "Utilo Synth piano", Priority = ThreadPriority.Highest };
                _linha.Start();
            }

            public bool Caiu => _porta.Caiu;
            public void Por(uint m) { _fila.Por(m); _acorda.Set(); }
            public void Acordar() => _acorda.Set();
            public void Fechar() { _sair = true; _acorda.Set(); if (!_linha.Join(2000)) Shell.Log("midi: a linha do piano não parou a tempo"); }

            void Rodar()
            {
                try
                {
                    while (!_sair)
                    {
                        // a força e a transposição são as do PC; o pedal tem as próprias regras, logo abaixo
                        var t = _d._toque;
                        if (t.Curva != _curva || t.Tom != _tom) { _curva = t.Curva; _tom = t.Tom; _tocador.Trocar(new Toque(t.Curva, ModoDoPedal.Desligado, t.Tom)); }
                        Sustentar(false);
                        while (_fila.Tirar(out uint m)) _tocador.Entrar(m);
                        _acorda.WaitOne();
                    }
                }
                catch (Exception ex) { Falha.Registrar(ex); }
                finally
                {
                    // nada fica soando no piano depois que a tela o solta
                    _tocador.SoltarTudo();
                    // o que ele já sustenta por conta própria continua como estava
                    if (_pedalLa && !(_d._mesmo && _d._toque.DoTeclado && Quer)) _porta.Mandar(Mensagem.Controle(Mensagem.Sustentar, 0));
                    _porta.Dispose();
                }
            }
            CurvaDeToque _curva; int _tom;

            bool Quer => _d._toque.Sustenta(_d._pe) >= 64;

            void Sair(uint m)
            {
                if (Mensagem.Aperta(m))
                {
                    Sustentar(true); _teclas++;
                    // calada, a nota não vai, e a mesma tecla tocada no piano não é a repetição dela
                    if (!_porta.Muda) { int n = Mensagem.Um(m); Volatile.Write(ref _d._forca[n], Mensagem.Dois(m)); Volatile.Write(ref _d._quando[n], Stopwatch.GetTimestamp()); }
                }
                else _teclas--;
                _porta.Mandar(m);
            }

            /// <summary>
            /// O pedal segue junto de uma nota da tela, e o soltar segue o apertar que foi daqui: no máximo um par por nota, e por isso nem um
            /// piano que repete o que recebe entra num vaivém. Fora disso, o pedal do próprio piano já faz efeito lá.
            /// </summary>
            void Sustentar(bool vemNota)
            {
                bool quer = Quer;
                if (quer && (vemNota || _teclas > 0 && !_pedalLa && !_d._mesmo)) { _pedalLa = true; _porta.Mandar(Mensagem.Controle(Mensagem.Sustentar, 127)); }
                else if (!quer && _pedalLa) { _pedalLa = false; _porta.Mandar(Mensagem.Controle(Mensagem.Sustentar, 0)); }
            }
        }
    }
}
