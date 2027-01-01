using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// A saída WASAPI e a linha do áudio. A cada aviso do aparelho ela pega as teclas que chegaram, pede o som ao instrumento e o entrega.
    /// Aqui nada é criado, nada espera a interface e nada vai ao disco. O modo é o compartilhado, em que os outros programas continuam
    /// tocando; o exclusivo, mais rápido, só quando a pessoa pede, e nele quem marca o compasso é um relógio do Utilo, não o aparelho (veja
    /// <see cref="SoNosso"/>).
    /// </summary>
    sealed unsafe class LinhaDeSom : IDisposable
    {
        /// <summary>O maior bloco que se pede de uma vez ao instrumento.</summary>
        public const int Maior = 1024;
        readonly string _id; readonly int _bloco; readonly bool _bluetooth, _querExclusivo;
        readonly FilaMidi _teclas, _musica;
        readonly AutoResetEvent _aparelho = new(false);
        readonly ManualResetEvent _parar = new(false);
        readonly ManualResetEventSlim _aberta = new(false);
        readonly float[] _e = new float[Maior], _d = new float[Maior], _e2 = new float[Maior], _d2 = new float[Maior];
        readonly Tocador _tocador = new();
        Thread _linha;
        AudioClient _c; AudioRenderClient _r; WaveFormat _f; Tipo _tipo;
        int _periodo, _tamanho, _maximo; volatile int _cheio;
        WaitHandle _relogio, _despertador; WaitHandle[] _paradaOuHora; volatile int _cedo; long _antesDoAviso;
        Teto _teto, _tetoFinal;
        float _volumeAgora;
        Gravador _gravadorDe; int _desvio; long _antes;
        volatile Som _som, _emUso; volatile Toque _toque = Toque.Puro; volatile Gravador _gravador; volatile Reprodutor _reprodutor;
        volatile float _volume; volatile int _falhas; volatile bool _parou;

        /// <summary>Os sons do editor de notas: a música dele toca aqui, e não nos da tela. Não entra na gravação.</summary>
        public volatile Conjunto AParte;

        enum Tipo { Real32, Int16, Int24, Int32 }

        /// <summary>A taxa do aparelho. Zero: não abriu.</summary>
        public int Taxa { get; private set; }
        /// <summary>Quanto o som demora, em média, da tecla ao aparelho, pelo que está reservado na saída (sem contar o próprio fone, se for Bluetooth).</summary>
        public double AtrasoMs => Taxa == 0 ? 0 : (_cedo > 0 ? _cedo + _periodo * 1.5 : Exclusivo ? _cheio + 16 : _cheio + _periodo * 0.5) * 1000.0 / Taxa;
        /// <summary>Abriu no modo exclusivo.</summary>
        public bool Exclusivo { get; private set; }
        /// <summary>O menor bloco que esta saída aceita de verdade, em amostras. Zero: todos.</summary>
        public int MenorBloco { get; private set; }
        /// <summary>Por que o modo exclusivo pedido não valeu (nulo: valeu, ou ninguém pediu).</summary>
        public string SemExclusivo { get; private set; }
        /// <summary>O bloco que o aparelho aceitou, em amostras.</summary>
        public int Periodo => _periodo;
        /// <summary>Quantas vezes o som faltou desde que abriu.</summary>
        public int Falhas => _falhas;
        public Exception Erro { get; private set; }
        /// <summary>A linha do áudio já acabou.</summary>
        public bool Parada => _parou;
        /// <summary>A linha acabou sozinha: o aparelho saiu ou recusou.</summary>
        public event Action Caiu;

        public Som Som { set => _som = value; }
        public Toque Toque { set => _toque = value; }
        public float Volume { set => _volume = value; }
        public Gravador Gravador { set => _gravador = value; }
        public Reprodutor Reprodutor { set => _reprodutor = value; }
        /// <summary>Onde está o pedal do teclado (-1: não se sabe). Só antes de abrir.</summary>
        public int Pedal { set => _tocador.JaApertado(value); }

        /// <param name="bloco">O tamanho pedido, em amostras (32 a 512).</param>
        /// <param name="teclas">O que a pessoa toca, que passa pela curva, pelo pedal e pela transposição.</param>
        /// <param name="musica">O que o Reprodutor toca, que vai direto ao instrumento.</param>
        public LinhaDeSom(string id, bool bluetooth, int bloco, bool exclusivo, FilaMidi teclas, FilaMidi musica)
        {
            _id = id; _bluetooth = bluetooth; _bloco = bloco; _teclas = teclas; _musica = musica; _querExclusivo = exclusivo && !bluetooth;
            if (exclusivo && bluetooth) SemExclusivo = "Fones e caixas Bluetooth não aceitam o modo exclusivo.";
        }

        /// <summary>Abre o aparelho e começa. Volta quando ele respondeu (linha de fundo).</summary>
        public bool Abrir()
        {
            _linha = new Thread(Rodar) { IsBackground = true, Name = "Utilo Synth som" };
            _linha.SetApartmentState(ApartmentState.MTA);
            _linha.Start();
            _aberta.Wait();
            return Erro == null;
        }

        public void Dispose()
        {
            Caiu = null;
            _parar.Set();
            if (_linha != null && !_linha.Join(2000)) { Shell.Log("som: a linha não parou a tempo"); return; }
            _aparelho.Dispose(); _parar.Dispose(); _aberta.Dispose(); _relogio?.Dispose(); _despertador?.Dispose();
        }

        void Rodar()
        {
            nint prioridade = 0;
            try
            {
                Iniciar();
                prioridade = Prioridade();
                _aberta.Set();
                Laco();
            }
            catch (Exception ex)
            {
                Erro = ex;
                if (ex is not AudioDeviceDisconnectedException) Falha.Registrar(ex, "saída de som", Taxa > 0 ? "caiu tocando" : "não abriu", 0);
            }
            finally
            {
                _parou = true; _emUso = null;
                // a gravação pode seguir em outra saída: as teclas que esta segurava não ficam presas nela
                if (_tocador.Sai != null) _tocador.SoltarTudo();
                if (prioridade != 0) AvRevertMmThreadCharacteristics(prioridade);
                try { _c?.Stop(); } catch (COMException) { /* o aparelho já saiu */ }
                try { _r?.Dispose(); _c?.Dispose(); } catch (COMException ex) { Falha.Registrar(ex); }
                bool abriu = _aberta.IsSet;
                _aberta.Set();
                if (abriu && Erro != null) Caiu?.Invoke();
            }
        }

        // ---------------- abrir ----------------

        void Iniciar()
        {
            using var en = new MMDeviceEnumerator();
            using var d = en.GetDevice(_id);
            _c = (_querExclusivo ? SoNosso(d) : null) ?? Cliente(d);
            // uma chamada em outro programa não abaixa o teclado
            try { d.AudioSessionManager.AudioSessionControl.SetDuckingPreference(true); } catch (Exception ex) when (ex is COMException or InvalidCastException or NotSupportedException or NotImplementedException) { Falha.Registrar(ex); }
            _tipo = De(_f);
            _tamanho = _c.BufferSize;
            // o que o aparelho leva de cada vez, mais a folga pedida: é nela que cabe o tempo de calcular
            // no exclusivo pelo relógio, um bloco e uma folga curta; pelos avisos, há dois pedaços do mesmo tamanho: um tocando e outro sendo preenchido
            _cheio = _relogio != null ? Math.Min(_tamanho, _bloco + _f.SampleRate / FolgaDoRelogio) : Exclusivo ? _tamanho * 2 : Math.Min(_tamanho, _periodo + (_bluetooth ? _periodo * 3 : _bloco));
            int cedo = _bloco + _f.SampleRate / 500;
            if (!Exclusivo && !_bluetooth && cedo < _periodo * 0.8 && (_despertador = Relogio()) != null) { _cedo = cedo; _cheio = Math.Min(_tamanho, _periodo); _paradaOuHora = [_parar, _despertador]; }
            _maximo = Math.Min(_tamanho, _cheio + _f.SampleRate / 100);
            _r = _c.AudioRenderClient;
            int comeco = Exclusivo && _relogio == null ? _tamanho : _cheio;
            _r.GetBuffer(comeco); _r.ReleaseBuffer(comeco, AudioClientBufferFlags.Silent);
            Taxa = _f.SampleRate;
            _teto = new Teto(Taxa); _tetoFinal = new Teto(Taxa);
            _volumeAgora = _volume;
            _tocador.Sai = Sair;
            _teclas.Limpar(); _musica.Limpar();
            _c.Start();
        }

        /// <summary>
        /// Com o IAudioClient3 o aparelho trabalha em blocos menores que os 10 ms de sempre, se o driver deixar: pede o mais perto do
        /// escolhido. No Bluetooth, onde o rádio já atrasa mais de 100 ms, e em 512, vale o modo comum, com mais reserva.
        /// </summary>
        AudioClient Cliente(MMDevice d)
        {
            var c = d.CreateAudioClient();
            try
            {
                _f = c.MixFormat;
                if (!_bluetooth && _bloco < 480 && c.SupportsAudioClient3)
                    try
                    {
                        var p = c.GetSharedModeEnginePeriod(_f);
                        uint passo = Math.Max(1, p.FundamentalPeriodInFrames), quer = p.MinPeriodInFrames;
                        while (quer < _bloco && quer + passo <= p.MaxPeriodInFrames) quer += passo;
                        c.InitializeSharedAudioStream(AudioClientStreamFlags.EventCallback, quer, _f, Guid.Empty);
                        c.SetEventHandle(_aparelho.SafeWaitHandle.DangerousGetHandle());
                        _periodo = (int)quer;
                        return c;
                    }
                    catch (Exception ex) when (ex is COMException && ex is not AudioDeviceDisconnectedException)
                    {
                        // outro programa prendeu o período do aparelho: abre do jeito comum, num cliente novo
                        c.Dispose(); c = d.CreateAudioClient();
                    }
                c.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback, _bluetooth ? 800000 : 0, 0, _f, Guid.Empty);
                c.SetEventHandle(_aparelho.SafeWaitHandle.DangerousGetHandle());
                _periodo = _f.SampleRate / 100;
                return c;
            }
            catch { c.Dispose(); throw; }
        }

        /// <summary>A folga da reserva no modo pelo relógio: 1/300 de segundo (160 amostras a 48000 Hz).</summary>
        const int FolgaDoRelogio = 300;

        /// <summary>
        /// O modo exclusivo fala direto com o aparelho, sem o misturador do Windows. Nulo: esta saída não deixa, e vale o modo comum.
        ///
        /// Quem marca o compasso é um relógio de 1 ms, com uma reserva pequena, e não os avisos do aparelho. Pelos avisos a memória são dois
        /// pedaços que se revezam, e um aviso que não chega faz o aparelho tocar de novo o pedaço velho: um estalo ou, em blocos de 3 ms, a mesma
        /// nota duas ou três vezes. Os cabos virtuais avisam a cada 5 ou 10 ms, seja qual for o bloco (medido: com 144 e com 256 amostras só
        /// 60% e 53% dos avisos chegam). Pelo relógio não há pedaço para repetir, e o bloco pode ser menor que o período mínimo do driver. Os
        /// avisos só valem quando o driver recusa o outro jeito, e aí o bloco não desce do mínimo dele.
        /// </summary>
        AudioClient SoNosso(MMDevice d)
        {
            for (int jeito = 0; jeito < 2; jeito++)
            {
                AudioClient c = null;
                try
                {
                    c = d.CreateAudioClient();
                    var mix = c.MixFormat;
                    _f = Array.Find(FormatosExclusivos(mix.SampleRate, mix.Channels), f => c.IsFormatSupported(AudioClientShareMode.Exclusive, f));
                    if (_f == null) { SemExclusivo = "Esta saída não aceita o modo exclusivo."; c.Dispose(); return null; }
                    long minimo = c.MinimumDevicePeriod;
                    if (jeito == 0)
                    {
                        if ((_relogio = Relogio()) == null) { c.Dispose(); continue; }
                        Exclusiva(d, ref c, AudioClientStreamFlags.None, Math.Max(300000, minimo * 2), _ => minimo);
                        _periodo = _bloco;
                    }
                    else
                    {
                        Exclusiva(d, ref c, AudioClientStreamFlags.EventCallback, Math.Max(minimo, (long)Math.Ceiling(1e7 * _bloco / _f.SampleRate)), dura => dura);
                        c.SetEventHandle(_aparelho.SafeWaitHandle.DangerousGetHandle());
                        _periodo = c.BufferSize; MenorBloco = (int)Math.Round(minimo * (double)_f.SampleRate / 1e7);
                    }
                    Exclusivo = true; SemExclusivo = null;
                    return c;
                }
                catch (Exception ex) when (ex is COMException && ex is not AudioDeviceDisconnectedException)
                {
                    uint erro = (uint)ex.HResult;
                    Shell.Log($"som: exclusivo recusado, 0x{erro:X8}{(jeito == 0 ? " pelo relógio" : "")}");
                    c?.Dispose(); _relogio?.Dispose(); _relogio = null;
                    SemExclusivo = erro switch
                    {
                        0x8889000E => "Esta saída não está liberada para o modo exclusivo nas propriedades dela, no Windows.",
                        0x8889000A => "Outro programa está usando esta saída, e o modo exclusivo não abriu.",
                        _ => "Esta saída não abriu no modo exclusivo.",
                    };
                    if (erro is 0x8889000E or 0x8889000A) return null;
                }
            }
            return null;
        }

        /// <summary>O driver pode querer um múltiplo dele: diz qual, e pede para começar de novo num cliente novo.</summary>
        void Exclusiva(MMDevice d, ref AudioClient c, AudioClientStreamFlags jeito, long dura, Func<long, long> periodo)
        {
            for (int vez = 0; ; vez++)
                try { c.Initialize(AudioClientShareMode.Exclusive, jeito, dura, periodo(dura), _f, Guid.Empty); return; }
                catch (COMException ex) when ((uint)ex.HResult == 0x88890019 /*BUFFER_SIZE_NOT_ALIGNED*/ && vez == 0)
                {
                    dura = (long)(1e7 * c.BufferSize / _f.SampleRate + 0.5);
                    c.Dispose(); c = d.CreateAudioClient();
                }
        }

        /// <summary>O relógio fino do Windows, que acorda a linha a cada 1 ms sem mudar o do PC inteiro. Nulo: este Windows não tem.</summary>
        static WaitHandle Relogio()
        {
            nint h = CreateWaitableTimerExW(0, 0, 2 /*CREATE_WAITABLE_TIMER_HIGH_RESOLUTION*/, 0x1F0003);
            return h == 0 ? null : new EventWaitHandle(false, EventResetMode.AutoReset) { SafeWaitHandle = new SafeWaitHandle(h, true) };
        }
        [DllImport("kernel32.dll")] static extern nint CreateWaitableTimerExW(nint seguranca, nint nome, uint jeito, uint acesso);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(SafeWaitHandle h, ref long quando, int repete, nint aviso, nint dado, bool acorda);

        /// <summary>Do melhor ao mais simples. Sem o misturador do Windows, o som tem de sair já no formato do aparelho.</summary>
        static WaveFormat[] FormatosExclusivos(int taxa, int canais)
        {
            var r = new System.Collections.Generic.List<WaveFormat>();
            foreach (int n in canais == 2 ? new[] { 2 } : new[] { 2, canais })
                foreach (var (bits, valem) in new[] { (32, 32), (32, 24), (24, 24), (16, 16) })
                    r.Add(new WaveFormatExtensible(taxa, bits, n, false, valem, n switch { 1 => 0x4, 2 => 0x3, 4 => 0x33, 6 => 0x3F, 8 => 0x63F, _ => 0 }));
            r.Add(new WaveFormat(taxa, 16, 2));
            return r.ToArray();
        }

        static Tipo De(WaveFormat f)
        {
            bool real = f.Encoding == WaveFormatEncoding.IeeeFloat || f is WaveFormatExtensible x && x.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71");
            return real && f.BitsPerSample == 32 ? Tipo.Real32 : f.BitsPerSample switch
            {
                16 => Tipo.Int16, 24 => Tipo.Int24, 32 => Tipo.Int32,
                _ => throw new NotSupportedException("formato de áudio de " + f.BitsPerSample + " bits"),
            };
        }

        // ---------------- tocar ----------------

        void Laco()
        {
            if (_relogio != null) { PeloRelogio(); return; }
            var esperas = new WaitHandle[] { _parar, _aparelho };
            long marca = Environment.TickCount64; int seguidas = 0;
            bool primeira = true;
            while (WaitHandle.WaitAny(esperas, 1000) != 0)
            {
                if (Exclusivo)
                {
                    // um aviso que não chegou, ou um som que demorou: o aparelho já repetiu o pedaço antigo, e é isso que se ouve como estalo
                    long agora = Stopwatch.GetTimestamp();
                    if (!primeira && Stopwatch.GetElapsedTime(_antesDoAviso, agora).TotalSeconds * Taxa > _tamanho * 1.6) _falhas++;
                    _antesDoAviso = agora;
                    Preencher(_tamanho);
                    primeira = false;
                    continue;
                }
                if (_cedo > 0) { if (!NaHora()) return; continue; }
                int resta = _c.CurrentPadding;      // se o aparelho saiu, é esta chamada que diz
                if (resta == 0 && !primeira)
                {
                    // faltou som: na terceira vez em poucos segundos a reserva cresce meio bloco, até o dobro do que era
                    _falhas++;
                    if (Environment.TickCount64 - marca > 4000) { marca = Environment.TickCount64; seguidas = 0; }
                    if (++seguidas >= 3 && _cheio < Math.Min(_tamanho, 2 * (_periodo + _bloco))) { seguidas = 0; _cheio = Math.Min(_tamanho, _cheio + Math.Max(32, _periodo / 2)); }
                }
                primeira = false;
                Encher(resta);
            }
        }

        void Encher(int resta)
        {
            for (int n = _cheio - resta; n > 0;)
            {
                int k = Math.Min(Maior, n);
                Preparar(k);
                Entregar((byte*)_r.GetBuffer(k), k);
                _r.ReleaseBuffer(k, AudioClientBufferFlags.None);
                n -= k;
            }
        }

        /// <summary>
        /// No modo comum o Windows leva um pedaço inteiro de cada vez, em geral de 10 ms, e avisa logo depois da retirada. Escrever o próximo já ali
        /// deixava o som pronto e parado quase 10 ms, e a tecla apertada nesse meio tempo ainda ficava para o seguinte. Então a linha espera até
        /// <see cref="_cedo"/> antes da próxima retirada, e só aí faz a conta, com tudo o que chegou até ela. Não deu tempo: a folga cresce 1 ms.
        /// </summary>
        /// <returns>Falso: é para parar.</returns>
        bool NaHora()
        {
            for (;;)
            {
                long quando = -(long)((_periodo - _cedo) * 1e7 / Taxa);
                if (quando < -5000)
                {
                    SetWaitableTimer(_despertador.SafeWaitHandle, ref quando, 0, 0, 0, false);
                    if (WaitHandle.WaitAny(_paradaOuHora, 1000) == 0) return false;
                }
                Encher(_c.CurrentPadding);
                // o aviso da retirada seguinte já veio: ela levou o pedaço pela metade
                if (!_aparelho.WaitOne(0)) return true;
                _falhas++;
                if (_cedo + Taxa / 1000 < _periodo) _cedo += Taxa / 1000;
                else { _cedo = 0; _cheio = Math.Min(_tamanho, _periodo + Math.Max(_bloco, 32)); }      // este PC não acompanha: reserva inteira, como era
                Encher(_c.CurrentPadding);
                if (_cedo == 0) return true;
            }
        }

        /// <summary>
        /// Exclusivo: a cada 1 ms confere quanto falta tocar e repõe a reserva, sempre em blocos inteiros do tamanho escolhido. Cada bloco leva uma
        /// vez só as teclas que chegaram. Se um dia a reserva acabar (o PC engasgou), ela cresce 1 ms, até 10 a mais. Há aparelho que, depois
        /// disso, passa na frente do que foi escrito e não pede mais nada: ele recomeça do zero, na mesma ligação.
        /// </summary>
        void PeloRelogio()
        {
            var esperas = new[] { _parar, _relogio };
            long marca = 0, andou = Environment.TickCount64, recomeco = 0; int seguidos = 0;
            for (;;)
            {
                long quando = -5000;       // em 100 ns: meio milissegundo, que o Windows arredonda para perto de 1
                SetWaitableTimer(_relogio.SafeWaitHandle, ref quando, 0, 0, 0, false);
                if (WaitHandle.WaitAny(esperas, 50) == 0) return;
                int resta = _c.CurrentPadding;      // se o aparelho saiu, é esta chamada que diz
                long agora = Environment.TickCount64;
                bool perdido = resta > _cheio || agora - andou > 50;        // nunca há mais escrito do que a reserva
                if ((resta == 0 || perdido) && agora - marca > 100) { marca = agora; _falhas++; _cheio = Math.Min(_maximo, _cheio + Taxa / 1000); }
                if (perdido)
                {
                    seguidos = agora - recomeco < 1000 ? seguidos + 1 : 1; recomeco = andou = agora;
                    if (seguidos > 5) throw new System.IO.IOException("a saída parou de andar no modo exclusivo");      // abre de novo sozinha
                    _c.Stop(); _c.Reset();
                    _r.GetBuffer(_cheio); _r.ReleaseBuffer(_cheio, AudioClientBufferFlags.Silent);
                    _c.Start();
                    continue;
                }
                if (_cheio - resta >= _bloco) andou = agora;
                for (; _cheio - resta >= _bloco; resta += _bloco) Preencher(_bloco);
            }
        }

        /// <summary>Um bloco entregue inteiro. Pelos avisos, é o pedaço que o aparelho acabou de largar.</summary>
        void Preencher(int quadros)
        {
            var p = (byte*)_r.GetBuffer(quadros);
            for (int feito = 0; feito < quadros;)
            {
                int k = Math.Min(Maior, quadros - feito);
                Preparar(k); Entregar(p + feito * _f.BlockAlign, k);
                feito += k;
            }
            _r.ReleaseBuffer(quadros, AudioClientBufferFlags.None);
        }

        void Sair(uint m)
        {
            _emUso?.Midi(m);
            _gravador?.Tecla(m, _desvio);
        }

        /// <summary>
        /// Em que quadro do bloco a tecla chegou, contado do bloco anterior. Só a gravação em MIDI usa: sem isto, tudo o que cai no mesmo bloco
        /// (até 11 ms) ficaria no mesmo instante, e o pedal se misturaria com as teclas.
        /// </summary>
        int Desvio(long quando, int n) => (int)Math.Clamp((quando - _antes) * (double)Taxa / Stopwatch.Frequency, 0, n - 1);

        void Preparar(int n)
        {
            var e = _e.AsSpan(0, n); var d = _d.AsSpan(0, n);
            var som = _som; var antes = _emUso;
            bool trocou = !ReferenceEquals(som, antes);
            _desvio = 0;
            if (trocou)
            {
                // o instrumento antigo some numa rampa curta, por baixo do começo do novo: sem estalo
                if (antes != null) antes.Gerar(_e2.AsSpan(0, n), _d2.AsSpan(0, n)); else { Array.Clear(_e2, 0, n); Array.Clear(_d2, 0, n); }
                _emUso = som;
                _tocador.Recomecar();
            }
            _tocador.Trocar(_toque);
            // uma gravação que começa com o pedal já apertado não receberia a mensagem dele, que veio antes
            var grava = _gravador;
            if (!ReferenceEquals(grava, _gravadorDe)) { _gravadorDe = grava; if (_tocador.Pedal > 0) grava?.Tecla(Mensagem.Controle(Mensagem.Sustentar, _tocador.Pedal), 0); }
            var conjunto = som as Conjunto;
            while (_teclas.Tirar(out uint m, out long quando)) { _desvio = Desvio(quando, n); if (conjunto != null) conjunto.SemNoticia = _tocador.SemNoticia; _tocador.Entrar(m); }
            if (conjunto != null) conjunto.SemNoticia = false;      // a música traz o próprio pedal
            var aParte = AParte;
            while (_musica.Tirar(out uint nota, out long quando)) { _desvio = Desvio(quando, n); if (aParte != null) aParte.Midi(nota); else Sair(nota); }
            _antes = Stopwatch.GetTimestamp();
            if (som != null) som.Gerar(e, d); else { e.Clear(); d.Clear(); }
            if (trocou)
                for (int i = 0; i < n; i++) { float g = 1 - (i + 1f) / n; e[i] += _e2[i] * g; d[i] += _d2[i] * g; }
            _teto.Aplicar(_e, _d, n);
            _gravador?.Som(_e, _d, n);
            if (_reprodutor is { } r && r.Ler(_e2, _d2, n))
            {
                for (int i = 0; i < n; i++) { e[i] += _e2[i]; d[i] += _d2[i]; }
                _tetoFinal.Aplicar(_e, _d, n);
            }
            if (aParte != null)
            {
                aParte.Gerar(_e2.AsSpan(0, n), _d2.AsSpan(0, n));
                for (int i = 0; i < n; i++) { e[i] += _e2[i]; d[i] += _d2[i]; }
                _tetoFinal.Aplicar(_e, _d, n);
            }
            // o volume anda em 10 ms: arrastar a barra não chia. Ele é só do que se ouve: a gravação sai sempre inteira
            float alvo = _volume, passo = 1f / (0.01f * Taxa);
            for (int i = 0; i < n; i++)
            {
                if (_volumeAgora < alvo) _volumeAgora = MathF.Min(alvo, _volumeAgora + passo); else if (_volumeAgora > alvo) _volumeAgora = MathF.Max(alvo, _volumeAgora - passo);
                e[i] *= _volumeAgora; d[i] *= _volumeAgora;
            }
        }

        /// <summary>Nos canais e no formato do aparelho: os dois da frente; num aparelho mono, a média.</summary>
        void Entregar(byte* p, int n)
        {
            int nc = _f.Channels, bytes = _f.BitsPerSample / 8;
            for (int i = 0; i < n; i++)
                for (int c = 0; c < nc; c++, p += bytes)
                {
                    float v = nc == 1 ? (_e[i] + _d[i]) * 0.5f : c == 0 ? _e[i] : c == 1 ? _d[i] : 0;
                    v = v > 1 ? 1 : v < -1 ? -1 : v;
                    switch (_tipo)
                    {
                        case Tipo.Real32: *(float*)p = v; break;
                        case Tipo.Int16: *(short*)p = (short)(v * 32767f); break;
                        case Tipo.Int24: { int x = (int)(v * 8388607f); p[0] = (byte)x; p[1] = (byte)(x >> 8); p[2] = (byte)(x >> 16); break; }
                        default: *(int*)p = (int)(v * 2147483520f); break;
                    }
                }
        }

        /// <summary>Avisa o Windows que esta linha é de áudio profissional (MMCSS), sem precisar de administrador.</summary>
        static nint Prioridade()
        {
            uint i = 0;
            var h = AvSetMmThreadCharacteristicsW("Pro Audio", ref i);
            if (h == 0) Thread.CurrentThread.Priority = ThreadPriority.Highest;
            return h;
        }
        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern nint AvSetMmThreadCharacteristicsW(string tarefa, ref uint indice);
        [DllImport("avrt.dll")] static extern bool AvRevertMmThreadCharacteristics(nint h);
    }
}
