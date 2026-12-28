using System;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// A saída WASAPI (sempre no modo compartilhado: os outros programas continuam tocando) e a linha do áudio. A cada aviso do aparelho ela
    /// pega as teclas que chegaram, pede o som ao instrumento e o entrega. Aqui nada é criado, nada espera a interface e nada vai ao disco.
    /// </summary>
    sealed unsafe class LinhaDeSom : IDisposable
    {
        const int Maior = 1024;
        readonly string _id; readonly int _bloco; readonly bool _bluetooth;
        readonly FilaMidi _teclas;
        readonly AutoResetEvent _aparelho = new(false);
        readonly ManualResetEvent _parar = new(false);
        readonly ManualResetEventSlim _aberta = new(false);
        readonly float[] _e = new float[Maior], _d = new float[Maior], _e2 = new float[Maior], _d2 = new float[Maior];
        readonly Tocador _tocador = new();
        Thread _linha;
        AudioClient _c; AudioRenderClient _r; WaveFormat _f; Tipo _tipo;
        int _periodo, _tamanho; volatile int _cheio;
        Teto _teto, _tetoFinal;
        float _volumeAgora;
        volatile Som _som, _emUso; volatile Toque _toque = Toque.Puro; volatile Gravador _gravador; volatile Reprodutor _reprodutor;
        volatile float _volume; volatile int _falhas; volatile bool _parou;

        enum Tipo { Real32, Int16, Int24, Int32 }

        /// <summary>A taxa do aparelho. Zero: não abriu.</summary>
        public int Taxa { get; private set; }
        /// <summary>Quanto o som demora da tecla ao aparelho, pelo que está reservado na saída (sem contar o próprio fone, se for Bluetooth).</summary>
        public double AtrasoMs => Taxa == 0 ? 0 : (_cheio + 32) * 1000.0 / Taxa;
        /// <summary>O bloco que o aparelho aceitou, em amostras.</summary>
        public int Periodo => _periodo;
        /// <summary>Quantas vezes o som faltou desde que abriu.</summary>
        public int Falhas => _falhas;
        public Exception Erro { get; private set; }
        /// <summary>A linha acabou sozinha: o aparelho saiu ou recusou.</summary>
        public event Action Caiu;

        public Som Som { set => _som = value; }
        public Toque Toque { set => _toque = value; }
        public float Volume { set => _volume = value; }
        public Gravador Gravador { set => _gravador = value; }
        public Reprodutor Reprodutor { set => _reprodutor = value; }

        /// <param name="bloco">O tamanho pedido, em amostras (64 a 512).</param>
        public LinhaDeSom(string id, bool bluetooth, int bloco, FilaMidi teclas) { _id = id; _bluetooth = bluetooth; _bloco = bloco; _teclas = teclas; }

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
            _aparelho.Dispose(); _parar.Dispose(); _aberta.Dispose();
        }

        /// <summary>Espera a linha do áudio largar este instrumento, para ele poder ser solto.</summary>
        public void Largar(Som velho)
        {
            for (int i = 0; i < 100 && !_parou && ReferenceEquals(_emUso, velho); i++) Thread.Sleep(5);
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
            _c = Cliente(d);
            // uma chamada em outro programa não abaixa o teclado
            try { d.AudioSessionManager.AudioSessionControl.SetDuckingPreference(true); } catch (Exception ex) when (ex is COMException or InvalidCastException or NotSupportedException or NotImplementedException) { Falha.Registrar(ex); }
            _tipo = De(_f);
            _tamanho = _c.BufferSize;
            // o que o aparelho leva de cada vez, mais a folga pedida: é nela que cabe o tempo de calcular
            _cheio = Math.Min(_tamanho, _periodo + (_bluetooth ? _periodo * 3 : _bloco));
            _r = _c.AudioRenderClient;
            _r.GetBuffer(_cheio); _r.ReleaseBuffer(_cheio, AudioClientBufferFlags.Silent);
            Taxa = _f.SampleRate;
            _teto = new Teto(Taxa); _tetoFinal = new Teto(Taxa);
            _volumeAgora = _volume;
            _tocador.Sai = Sair;
            _teclas.Limpar();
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
            var esperas = new WaitHandle[] { _parar, _aparelho };
            long marca = Environment.TickCount64; int seguidas = 0;
            bool primeira = true;
            while (WaitHandle.WaitAny(esperas, 1000) != 0)
            {
                int resta = _c.CurrentPadding;      // se o aparelho saiu, é esta chamada que diz
                if (resta == 0 && !primeira)
                {
                    // faltou som: na terceira vez em poucos segundos a reserva cresce meio bloco, até o dobro do que era
                    _falhas++;
                    if (Environment.TickCount64 - marca > 4000) { marca = Environment.TickCount64; seguidas = 0; }
                    if (++seguidas >= 3 && _cheio < Math.Min(_tamanho, 2 * (_periodo + _bloco))) { seguidas = 0; _cheio = Math.Min(_tamanho, _cheio + Math.Max(32, _periodo / 2)); }
                }
                primeira = false;
                for (int n = _cheio - resta; n > 0;)
                {
                    int k = Math.Min(Maior, n);
                    Preparar(k);
                    Entregar((byte*)_r.GetBuffer(k), k);
                    _r.ReleaseBuffer(k, AudioClientBufferFlags.None);
                    n -= k;
                }
            }
        }

        void Sair(uint m)
        {
            _emUso?.Midi(m);
            _gravador?.Tecla(m);
        }

        void Preparar(int n)
        {
            var e = _e.AsSpan(0, n); var d = _d.AsSpan(0, n);
            var som = _som; var antes = _emUso;
            bool trocou = !ReferenceEquals(som, antes);
            if (trocou)
            {
                // o instrumento antigo some numa rampa curta, por baixo do começo do novo: sem estalo
                if (antes != null) antes.Gerar(_e2.AsSpan(0, n), _d2.AsSpan(0, n)); else { Array.Clear(_e2, 0, n); Array.Clear(_d2, 0, n); }
                _emUso = som;
                _tocador.Recomecar();
            }
            _tocador.Trocar(_toque);
            while (_teclas.Tirar(out uint m)) _tocador.Entrar(m);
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
