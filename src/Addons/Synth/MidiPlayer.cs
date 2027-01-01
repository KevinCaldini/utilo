using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Utilo.Addons.Synth
{
    /// <summary>Onde o Reprodutor toca.</summary>
    enum Destino { Pc, Piano, Ambos }

    /// <summary>
    /// Toca um .mid nota por nota: no instrumento do Utilo Synth, no teclado ligado pela USB ou nos dois. Uma linha só conta o tempo e manda
    /// cada mensagem na hora dela; ela acaba quando a música é fechada.
    /// </summary>
    sealed class MidiPlayer : IDisposable
    {
        const int Percussao = 9;
        /// <summary>O pedal de sustentação, o do meio e o abafador.</summary>
        static readonly int[] Pedais = { Mensagem.Sustentar, 66, 67 };
        readonly object _trava = new();
        readonly AutoResetEvent _acorda = new(false);
        readonly Action<uint> _pc;
        readonly PortaAberta _piano;
        readonly Func<bool, int> _pedalDela;
        readonly bool[] _soando = new bool[16 * 128];
        readonly byte[] _acesas = new byte[128];
        readonly Stopwatch _relogio = new();
        long _de; int _proxima; int _canais;
        volatile bool _sair, _tocando = true, _acabou; Destino _destino;

        public Musica Musica { get; }
        public string Nome { get; }
        public string Arquivo { get; }
        public double Segundos => Musica.Segundos;
        public bool Acabou => _acabou;
        /// <summary>O piano saiu da USB no meio da música.</summary>
        public bool PianoCaiu => _piano?.Caiu == true;
        public byte Acesa(int nota) => _acesas[nota];
        public double Posicao { get { lock (_trava) return Math.Min(Segundos, Agora / 1e6); } }

        long Agora => _de + (long)(_relogio.ElapsedTicks * (1e6 / Stopwatch.Frequency));

        /// <param name="pc">Recebe as notas do instrumento do Utilo Synth.</param>
        /// <param name="piano">A saída MIDI aberta (nulo: só no PC). Passa a ser deste objeto.</param>
        /// <param name="pedal">A sustentação de quem toca, fora da música: no piano (verdadeiro) ou no PC.</param>
        public MidiPlayer(Musica m, string arquivo, Destino onde, Action<uint> pc, PortaAberta piano, Func<bool, int> pedal = null)
        {
            Musica = m; Arquivo = arquivo; Nome = System.IO.Path.GetFileNameWithoutExtension(arquivo); _pc = pc; _piano = piano; _pedalDela = pedal; _destino = onde;
            Pular(0); _relogio.Start();
            new Thread(Andar) { IsBackground = true, Name = "Utilo Synth reprodutor", Priority = ThreadPriority.Highest }.Start();
        }

        public bool Tocando
        {
            get => _tocando;
            set
            {
                lock (_trava)
                {
                    if (_tocando == value || _sair) return;
                    _tocando = value;
                    // a pausa soltou o pedal: ele volta ao que a música pede neste ponto
                    if (value) { Pular(_acabou ? 0 : Agora); _relogio.Start(); } else { _relogio.Stop(); Calar(); Dela(false); }
                }
                _acorda.Set();
            }
        }

        public void Ir(double segundos) { lock (_trava) { if (_sair) return; Pular((long)(Math.Clamp(segundos, 0, Segundos) * 1e6)); } _acorda.Set(); }

        public void Dispose()
        {
            lock (_trava) { if (_sair) return; _sair = true; _relogio.Stop(); Calar(); Dela(false); }
            _acorda.Set(); _piano?.Dispose();
        }

        void Pular(long us)
        {
            Calar();
            Dela(true);
            _de = us; if (_relogio.IsRunning) _relogio.Restart(); else _relogio.Reset();
            _acabou = false;
            var n = Musica.Notas; _proxima = 0;
            // o pedal que já estava apertado naquele ponto continua apertado
            var pedal = new uint[16 * 128];
            for (; _proxima < n.Count && n[_proxima].Quadro < us; _proxima++) if (n[_proxima].Msg is var m && Mensagem.Tipo(m) == 0xB0) pedal[(m & 0xF) << 7 | (uint)Mensagem.Um(m)] = m;
            for (int c = 0; c < 16; c++) foreach (int p in Pedais) if (pedal[c << 7 | p] is var m && Mensagem.Dois(m) > 0) Mandar(m);
        }

        void Andar()
        {
            timeBeginPeriod(1);
            try
            {
                while (!_sair)
                {
                    int espera = -1;
                    lock (_trava)
                        if (_tocando && !_sair)
                        {
                            var n = Musica.Notas; long agora = Agora;
                            for (; _proxima < n.Count && n[_proxima].Quadro <= agora; _proxima++) Mandar(n[_proxima].Msg);
                            if (_proxima < n.Count) espera = (int)Math.Clamp((n[_proxima].Quadro - agora) / 1000, 1, 200);
                            else if (agora < Segundos * 1e6) espera = 50;
                            else { Calar(); Dela(false); _relogio.Stop(); _tocando = false; _acabou = true; }
                        }
                    _acorda.WaitOne(espera);
                }
            }
            catch (Exception ex) { Falha.Registrar(ex); _acabou = true; }
            finally { timeEndPeriod(1); }
        }

        /// <summary>
        /// Uma mensagem do arquivo. Ficam de fora a bateria, que num piano seria nota errada, e a troca de timbre, que deixaria o teclado da
        /// pessoa em outro som depois da música.
        /// </summary>
        void Mandar(uint m)
        {
            int canal = (int)(m & 0xF), tipo = Mensagem.Tipo(m), a = Mensagem.Um(m);
            if (canal == Percussao || tipo == 0xC0 || tipo == 0xB0 && a is 0 or 32 or >= 120) return;
            _canais |= 1 << canal;
            if (Mensagem.Aperta(m)) { _soando[canal * 128 + a] = true; _acesas[a] = (byte)Mensagem.Dois(m); }
            else if (Mensagem.Solta(m)) { _soando[canal * 128 + a] = false; _acesas[a] = 0; }
            if (_destino != Destino.Piano) _pc(m & Mensagem.SemCanal);
            if (_destino != Destino.Pc) _piano?.Mandar(m);
        }

        /// <summary>Solta o que está soando e os pedais, sem mexer no que a pessoa toca por cima.</summary>
        void Calar()
        {
            for (int c = 0; c < 16; c++)
            {
                if ((_canais & 1 << c) == 0) continue;
                for (int n = 0; n < 128; n++) if (_soando[c * 128 + n]) Mandar((uint)(0x80 | c | n << 8 | 64 << 16));
                foreach (int p in Pedais) Mandar((uint)(0xB0 | c | p << 8));
                if (_destino != Destino.Pc) _piano?.Mandar((uint)(0xB0 | c | 123 << 8));
            }
            _canais = 0; Array.Clear(_acesas);
        }

        /// <summary>O pedal de quem toca sai de cena quando a música começa, para não borrar tudo, e volta a valer quando ela para.</summary>
        void Dela(bool sai)
        {
            if (_pedalDela == null) return;
            if (_destino != Destino.Piano && _pedalDela(false) is > 0 and var a) _pc(Mensagem.Controle(Mensagem.Sustentar, sai ? 0 : a));
            if (_destino != Destino.Pc && _pedalDela(true) is > 0 and var b) _piano?.Mandar(Mensagem.Controle(Mensagem.Sustentar, sai ? 0 : b));
        }

        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    }
}
