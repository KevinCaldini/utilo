using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Toca a música aberta na saída padrão do Windows. Parado, não existe linha nem aparelho aberto: cada "tocar" cria uma
    /// <see cref="Sessao"/>, que se desfaz sozinha ao pausar. A tela só conversa com esta classe.
    /// </summary>
    sealed class MotorDeFaixas
    {
        Plano _plano;
        Sessao _s;
        long _pos;

        /// <summary>A música chegou ao fim ou a saída de som falhou (texto do erro, ou nulo). Chega em qualquer linha.</summary>
        public event Action<string> Parou;

        public bool Tocando => _s != null;
        public Plano Plano { get => _plano; set { _plano = value; _s?.Trocar(value); if (_s == null) _pos = Math.Min(_pos, value?.Total ?? 0); } }

        /// <summary>O quadro que se ouve agora. Parado, exatamente o quadro escolhido.</summary>
        public long Posicao => _s?.Posicao ?? _pos;

        public void Ir(long quadro)
        {
            if (_plano == null) return;
            quadro = Math.Clamp(quadro, 0, _plano.Total);
            if (_s != null) _s.Ir(quadro); else _pos = quadro;
        }

        public void Tocar()
        {
            if (_s != null || _plano == null) return;
            if (_pos >= _plano.Total) _pos = 0;
            Sessao s = null;
            s = new Sessao(_plano, _pos, erro => { if (_s == s) Parou?.Invoke(erro); });
            _s = s;
            s.Comecar();
        }

        /// <summary>Para com uma descida de 5 ms e fica no ponto em que o som parou.</summary>
        public void Pausar()
        {
            if (_s is not { } s) return;
            _pos = Math.Clamp(s.Posicao, 0, _plano.Total);
            _s = null; _velha = s;
            s.Parar();
        }
        Sessao _velha;

        /// <summary>Acabou sozinha: o ponto fica no fim.</summary>
        public void Acabou(bool noFim) { if (_s is not { } s) return; _pos = noFim ? _plano.Total : Math.Clamp(s.Posicao, 0, _plano.Total); _s = null; _velha = s; s.Parar(); }

        /// <summary>Larga a música: só volta quando nenhuma linha estiver mais lendo as faixas.</summary>
        public void Soltar()
        {
            var s = _s ?? _velha; _s = _velha = null; _plano = null; _pos = 0;
            s?.Parar(); s?.Esperar();
        }

        /// <summary>
        /// Duas linhas: uma mistura com folga de uns 70 ms e deixa numa fila; a outra atende o Windows e só copia da fila. A de som não
        /// reserva memória, não lê disco e não espera ninguém.
        /// </summary>
        sealed class Sessao
        {
            const int Tam = 1 << 14 /* quadros */, Mascara = Tam - 1, Folga = 70 * Som.QuadrosPorMs, Descida = 5 * Som.QuadrosPorMs;
            readonly float[] _fila = new float[Tam * 2];
            readonly Mistura _m;
            readonly Action<string> _fim;
            readonly AutoResetEvent _gastou = new(false), _aparelho = new(false);
            readonly Thread _mistura, _saida;
            long _escrito, _lido, _corte;                  // contagem corrida de quadros; antes de _corte, o som já não vale
            long _pedido = -1;
            volatile bool _parar, _acabou;
            volatile string _erro;

            // de onde veio cada trecho da fila: só a mistura escreve e só a tela lê
            readonly object _trava = new();
            readonly (long Em, long Ponto, double Ritmo)[] _marcas = new (long, long, double)[512];
            int _marca = -1;
            // o que está saindo na caixa agora, e quando foi medido
            long _ouvido, _quando; int _vez;

            public Sessao(Plano p, long pos, Action<string> fim)
            {
                _m = new Mistura(p, pos); _fim = fim;
                Marcar();
                _mistura = new Thread(Misturar) { IsBackground = true, Name = "Utilo Faixas mistura", Priority = ThreadPriority.AboveNormal };
                _saida = new Thread(Sair) { IsBackground = true, Name = "Utilo Faixas som" };
            }

            public void Comecar() { _mistura.Start(); _saida.Start(); }
            public void Trocar(Plano p) { if (p != null) _m.Plano = p; }
            public void Ir(long q) { Interlocked.Exchange(ref _pedido, q); _gastou.Set(); }
            public void Parar() { _parar = true; }
            public void Esperar() { _saida.Join(3000); _mistura.Join(); }

            public long Posicao
            {
                get
                {
                    long pedido = Interlocked.Read(ref _pedido);
                    if (pedido >= 0) return pedido;
                    long em, quando; int v;
                    do { v = Volatile.Read(ref _vez); em = Volatile.Read(ref _ouvido); quando = Volatile.Read(ref _quando); } while ((v & 1) != 0 || v != Volatile.Read(ref _vez));
                    // entre um pedido do Windows e o próximo, o som continua andando
                    if (quando != 0) em += Math.Min(Som.Taxa / 20, (long)((Stopwatch.GetTimestamp() - quando) * (double)Som.Taxa / Stopwatch.Frequency));
                    lock (_trava)
                    {
                        em = Math.Clamp(em, _corte, _escrito);
                        for (int k = 0, i = _marca; k < _marcas.Length && i >= 0; k++, i = (i + _marcas.Length - 1) % _marcas.Length)
                            if (_marcas[i].Em <= em || k == _marcas.Length - 1) return _marcas[i].Ponto + (long)((em - _marcas[i].Em) * _marcas[i].Ritmo);
                    }
                    return 0;
                }
            }

            void Marcar() { lock (_trava) { _marca = (_marca + 1) % _marcas.Length; _marcas[_marca] = (_escrito, _m.Ponto, _m.Ritmo); } }

            // ---------------- mistura ----------------

            void Misturar()
            {
                IntPtr mm = Avrt.Entrar("Audio");
                try
                {
                    var b = new float[256 * 2];
                    while (!_parar)
                    {
                        long ir = Interlocked.Read(ref _pedido);
                        if (ir >= 0)
                        {
                            _m.Ir(ir); _acabou = false;
                            lock (_trava) { Volatile.Write(ref _corte, _escrito); Marcar(); }
                            // chegou outro pedido no meio: vale o último
                            Interlocked.CompareExchange(ref _pedido, -1, ir);
                        }
                        if (_acabou || _escrito - Math.Max(Volatile.Read(ref _lido), _corte) >= Folga) { _gastou.WaitOne(20); continue; }
                        Marcar();
                        int n = _m.Gerar(b, 0, 256);
                        for (int i = 0; i < n; i++) { int j = (int)((_escrito + i) & Mascara) * 2; _fila[j] = b[i * 2]; _fila[j + 1] = b[i * 2 + 1]; }
                        Volatile.Write(ref _escrito, _escrito + n);
                        if (n < 256) _acabou = true;
                    }
                }
                catch (Exception ex) { Falha.Registrar(ex); _erro = "O som parou por um erro."; _parar = true; _fim(_erro); }
                finally { Avrt.Sair(mm); }
            }

            // ---------------- saída ----------------

            unsafe void Sair()
            {
                AudioClient c = null; AudioRenderClient r = null; IntPtr mm = IntPtr.Zero;
                try
                {
                    using (var en = new MMDeviceEnumerator())
                    using (var d = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
                    {
                        c = d.CreateAudioClient();
                        // sempre 48000 Hz estéreo; se o aparelho usa outro formato, o próprio Windows converte
                        c.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback | AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality,
                            400000 /* 40 ms */, 0, WaveFormat.CreateIeeeFloatWaveFormat(Som.Taxa, 2), Guid.Empty);
                        c.SetEventHandle(_aparelho.SafeWaitHandle.DangerousGetHandle());
                        r = c.AudioRenderClient;
                    }
                    int tam = c.BufferSize, alvo = Math.Min(tam, 30 * Som.QuadrosPorMs);
                    while (!_parar && !_acabou && Volatile.Read(ref _escrito) < Folga / 2) Thread.Sleep(1);
                    mm = Avrt.Entrar("Pro Audio");
                    c.Start();
                    Laco(c, r, alvo);
                    // o resto que já está no aparelho termina de sair antes de fechar
                    Thread.Sleep(45);
                    c.Stop();
                }
                catch (Exception ex) when (ex is COMException or InvalidOperationException or ArgumentException or NotSupportedException)
                {
                    // fone tirado no meio, aparelho desligado ou nenhum aparelho
                    if (!_parar) { Falha.Registrar(ex); _erro = "A saída de som não está disponível. Confira o aparelho de som do Windows e toque de novo."; }
                }
                finally
                {
                    Avrt.Sair(mm);
                    try { r?.Dispose(); c?.Dispose(); } catch (COMException ex) { Falha.Registrar(ex); }
                    bool sozinha = !_parar;
                    _parar = true; _gastou.Set();
                    if (sozinha) _fim(_erro);
                }
            }

            unsafe void Laco(AudioClient c, AudioRenderClient r, int alvo)
            {
                float ganho = 0; const float passo = 1f / Descida;
                while (true)
                {
                    _aparelho.WaitOne(100);
                    int cheio = c.CurrentPadding, n = alvo - cheio;
                    if (n <= 0) continue;
                    var d = (float*)r.GetBuffer(n);
                    bool parando = _parar;
                    long lido = _lido, escrito = Volatile.Read(ref _escrito), corte = Volatile.Read(ref _corte);
                    for (int i = 0; i < n; i++)
                    {
                        bool velho = lido < corte;
                        // desce até o silêncio antes de pular para o ponto novo ou de parar; depois sobe de novo
                        if (velho && (ganho <= 0 || lido >= escrito)) { lido = corte; velho = false; ganho = 0; }
                        bool ha = lido < escrito;
                        ganho = velho || parando ? Math.Max(0, ganho - passo) : ha ? Math.Min(1, ganho + passo) : 0;
                        if (!ha) { d[i * 2] = d[i * 2 + 1] = 0; continue; }
                        int j = (int)(lido & Mascara) * 2;
                        d[i * 2] = _fila[j] * ganho; d[i * 2 + 1] = _fila[j + 1] * ganho;
                        lido++;
                    }
                    r.ReleaseBuffer(n, AudioClientBufferFlags.None);
                    Volatile.Write(ref _lido, lido);
                    _vez++; Thread.MemoryBarrier();
                    _ouvido = lido - cheio - n; _quando = Stopwatch.GetTimestamp();
                    Thread.MemoryBarrier(); _vez++;
                    _gastou.Set();
                    if (parando && ganho <= 0) return;
                    if (_acabou && lido >= Volatile.Read(ref _escrito) && Volatile.Read(ref _corte) <= lido && Interlocked.Read(ref _pedido) < 0) return;
                }
            }
        }

        /// <summary>Pede ao Windows prioridade de áudio para a linha (MMCSS), sem precisar de administrador.</summary>
        static class Avrt
        {
            public static IntPtr Entrar(string tarefa) { uint i = 0; return AvSetMmThreadCharacteristicsW(tarefa, ref i); }
            public static void Sair(IntPtr h) { if (h != IntPtr.Zero) AvRevertMmThreadCharacteristics(h); }
            [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristicsW(string tarefa, ref uint indice);
            [DllImport("avrt.dll")] static extern bool AvRevertMmThreadCharacteristics(IntPtr h);
        }
    }
}
