using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using FFmpeg.AutoGen;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// O som de uma fonte, estéreo e a 48000 Hz, guardado pelo instante em que aconteceu (amostras desde o começo do relógio do motor). O que ninguém
    /// escreveu é silêncio. É isto que mantém imagem e som juntos: os dois são postos no mesmo relógio, e nenhum "espera" o outro.
    /// </summary>
    sealed class LinhaDoTempo
    {
        const int N = 1 << 17, M = N - 1;       // 2,7 s
        readonly float[] _b = new float[N * 2];
        long _ate;

        public void Escrever(float[] de, int inicio, int n, long pos)
        {
            long ate = Volatile.Read(ref _ate);
            // um buraco: o que sobrou da volta anterior não pode aparecer no meio dele
            for (long p = Math.Max(ate, pos - N); p < pos; p++) { int i = (int)(p & M) * 2; _b[i] = _b[i + 1] = 0; }
            for (int k = 0; k < n; k++) { int i = (int)((pos + k) & M) * 2; _b[i] = de[(inicio + k) * 2]; _b[i + 1] = de[(inicio + k) * 2 + 1]; }
            if (pos + n > ate) Volatile.Write(ref _ate, pos + n);
        }

        public void Ler(float[] para, int n, long pos)
        {
            long ate = Volatile.Read(ref _ate);
            for (int k = 0; k < n; k++)
            {
                long p = pos + k; bool tem = p >= 0 && p < ate && p >= ate - N; int i = (int)(p & M) * 2;
                para[k * 2] = tem ? _b[i] : 0; para[k * 2 + 1] = tem ? _b[i + 1] : 0;
            }
        }
    }

    /// <summary>
    /// Um microfone ou o som de uma saída (loopback), numa linha própria. Cada bloco chega com a hora em que foi captado; a diferença entre o relógio
    /// do aparelho e o do PC é corrigida aos poucos, sem salto que se ouça, então uma gravação de horas termina em sincronia.
    /// </summary>
    sealed unsafe class FonteDeSom : IDisposable
    {
        public const int Taxa = 48000;
        readonly bool _saida;
        readonly string _id;
        readonly Thread _linha;
        readonly ManualResetEvent _parar = new(false);
        readonly AutoResetEvent _evento = new(false);
        public readonly LinhaDoTempo Linha = new();

        public float Ganho = 1, Porta;      // a porta em volume linear; 0: desligada
        float _pico; public float Pico { get { float p = Volatile.Read(ref _pico); Volatile.Write(ref _pico, 0); return p; } }
        /// <summary>O aparelho está tocando ou captando agora.</summary>
        public volatile bool Aberto;
        public string Id => _id;

        /// <param name="id">Nulo: o padrão do Windows, acompanhando as trocas. "teste": um apito a cada segundo, junto do clarão da tela de teste.</param>
        public FonteDeSom(string id, bool saida)
        {
            _id = id; _saida = saida;
            _linha = new Thread(Rodar) { IsBackground = true, Name = saida ? "som do PC" : "microfone", Priority = ThreadPriority.Highest };
            _linha.SetApartmentState(ApartmentState.MTA);
            _linha.Start();
        }

        void Rodar()
        {
            bool avisou = false; int n = 0; uint t = 0; var prio = AvSetMmThreadCharacteristics("Pro Audio", ref t);
            try
            {
                if (_id == "teste") { Apito(); return; }
                while (!_parar.WaitOne(0))
                {
                    try { Captar(); if (avisou) { avisou = false; Fala.Dizer(new { e = "som", qual = _saida ? "saida" : "mic", texto = "" }); } }
                    catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException or ArgumentException or FfErro or InvalidCastException)
                    {
                        if (!avisou) { avisou = true; Fala.Falha(_saida ? "som do PC" : "microfone", ex); Fala.Dizer(new { e = "som", qual = _saida ? "saida" : "mic", texto = _saida ? "O som do PC parou de chegar. O Utilo Record tenta de novo sozinho." : "O microfone foi desconectado ou está em uso exclusivo por outro programa." }); }
                    }
                    Aberto = false;
                    if (_parar.WaitOne(n++ < 3 ? 300 : 2000)) break;
                }
            }
            catch (Exception ex) { Fala.Falha("linha de som", ex); }
            finally { Aberto = false; if (prio != IntPtr.Zero) AvRevertMmThreadCharacteristics(prio); }
        }

        /// <summary>Volta quando o padrão do Windows muda (para abrir o novo); uma queda do aparelho sai como erro.</summary>
        void Captar()
        {
            using var en = new MMDeviceEnumerator();
            var fluxo = _saida ? DataFlow.Render : DataFlow.Capture;
            using var d = _id == null ? en.GetDefaultAudioEndpoint(fluxo, Role.Multimedia) : en.GetDevice(_id);
            string id = d.ID;
            using var c = d.CreateAudioClient();
            var f = c.MixFormat;
            c.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback | (_saida ? AudioClientStreamFlags.Loopback : 0), _saida ? 400000 : 800000, 0, f, Guid.Empty);
            c.SetEventHandle(_evento.SafeWaitHandle.DangerousGetHandle());
            using var cap = c.AudioCaptureClient;
            using var r = new Ajustador(f.SampleRate, this);
            var tipo = Amostras.De(f); var b = new float[8192 * 2];
            c.Start(); Aberto = true;
            try
            {
                var esperas = new WaitHandle[] { _parar, _evento }; double conferir = Relogio.Segundos + 2;
                while (true)
                {
                    if (WaitHandle.WaitAny(esperas, 500) == 0) return;
                    while (cap.GetNextPacketSize() > 0)
                    {
                        var p = (byte*)cap.GetBuffer(out int q, out var marca, out _, out long qpc);
                        if (q == 0) break;
                        double quando = (marca & AudioClientBufferFlags.TimestampError) != 0 ? double.NaN : Relogio.DoAudio(qpc);
                        for (int feito = 0; feito < q;)
                        {
                            int k = Math.Min(8192, q - feito);
                            if ((marca & AudioClientBufferFlags.Silent) != 0) Array.Clear(b, 0, k * 2); else Amostras.ParaEstereo(p + (long)feito * f.BlockAlign, tipo, f.Channels, k, b);
                            r.Por(b, k, quando + feito / (double)f.SampleRate); feito += k;
                        }
                        cap.ReleaseBuffer(q);
                    }
                    if (_id == null && Relogio.Segundos > conferir)
                    {
                        conferir = Relogio.Segundos + 2;
                        if (en.TryGetDefaultAudioEndpoint(fluxo, Role.Multimedia, out var novo)) using (novo) if (novo.ID != id) return;
                    }
                }
            }
            finally { try { c.Stop(); } catch (COMException) { /* o aparelho já saiu */ } }
        }

        void Apito()
        {
            Aberto = true; long pos = (long)(Relogio.Segundos * Taxa); var b = new float[480 * 2];
            using var r = new Ajustador(Taxa, this);
            while (!_parar.WaitOne(5))
                while (pos + 480 < Relogio.Segundos * Taxa)
                {
                    for (int i = 0; i < 480; i++) { double s = (pos + i) / (double)Taxa; float v = s % 1 < 0.1 ? (float)(0.5 * Math.Sin(s * 2 * Math.PI * (_saida ? 660 : 1000))) : 0; b[i * 2] = b[i * 2 + 1] = v; }
                    r.Por(b, 480, pos / (double)Taxa); pos += 480;
                }
        }

        float _g, _aberta; int _segura;
        /// <summary>Volume, porta e medidor, já a 48000 Hz.</summary>
        internal void Entregar(float[] b, int n, long pos)
        {
            float alvo = Volatile.Read(ref Ganho), porta = Volatile.Read(ref Porta), pico = 0;
            for (int i = 0; i < n * 2; i += 2)
            {
                float v = Math.Max(Math.Abs(b[i]), Math.Abs(b[i + 1])), g = 1;
                if (porta > 0)
                {
                    // abre na hora, segura 150 ms e fecha macio: a porta não come o fim das palavras
                    if (v >= porta) _segura = Taxa * 150 / 1000; else if (_segura > 0) _segura--;
                    _aberta += ((_segura > 0 ? 1 : 0) - _aberta) * (_segura > 0 ? 0.01f : 0.0006f); g = _aberta;
                }
                _g += (alvo - _g) * 0.002f; g *= _g;
                b[i] *= g; b[i + 1] *= g; v *= g; if (v > pico) pico = v;
            }
            if (pico > Volatile.Read(ref _pico)) Volatile.Write(ref _pico, pico);
            Linha.Escrever(b, 0, n, pos);
        }

        public void Dispose() { _parar.Set(); }

        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristics(string t, ref uint i);
        [DllImport("avrt.dll")] static extern bool AvRevertMmThreadCharacteristics(IntPtr h);
    }

    /// <summary>Leva o som do aparelho para 48000 Hz e para o lugar certo do relógio, esticando ou encolhendo milésimos quando os relógios divergem.</summary>
    sealed unsafe class Ajustador : IDisposable
    {
        readonly FonteDeSom _para; readonly int _taxa; SwrContext* _s;
        readonly float[] _saida = new float[48000 * 2];
        double _prox = double.NaN, _erro; int _blocos;

        public Ajustador(int taxa, FonteDeSom para)
        {
            _taxa = taxa; _para = para;
            AVChannelLayout l; ffmpeg.av_channel_layout_default(&l, 2); SwrContext* s = null;
            Ff.Ok(ffmpeg.swr_alloc_set_opts2(&s, &l, AVSampleFormat.AV_SAMPLE_FMT_FLT, FonteDeSom.Taxa, &l, AVSampleFormat.AV_SAMPLE_FMT_FLT, taxa, 0, null), "conversor de som");
            _s = s;
            ffmpeg.av_opt_set_int(_s, "flags", ffmpeg.SWR_FLAG_RESAMPLE, 0);     // sempre ligado, mesmo de 48000 para 48000: é ele que corrige a diferença dos relógios
            Ff.Ok(ffmpeg.swr_init(_s), "conversor de som");
        }

        public void Por(float[] b, int n, double quando)
        {
            const double T = FonteDeSom.Taxa;
            if (double.IsFinite(quando))
            {
                double certo = quando * T, atraso = ffmpeg.swr_get_delay(_s, FonteDeSom.Taxa);
                double erro = double.IsNaN(_prox) ? double.PositiveInfinity : certo - (_prox + atraso);
                if (Math.Abs(erro) > T * 0.05)
                {
                    // começo, silêncio do Windows ou som perdido: recomeça no lugar certo
                    ffmpeg.swr_init(_s); _prox = Math.Round(certo); _erro = 0; _blocos = 0;
                }
                else
                {
                    _erro += (erro - _erro) * 0.05;
                    if (++_blocos % 25 == 0) ffmpeg.swr_set_compensation(_s, (int)Math.Clamp(Math.Round(_erro * 0.5), -240, 240), FonteDeSom.Taxa);
                }
            }
            else if (double.IsNaN(_prox)) return;
            int saiu;
            fixed (float* e = b, s = _saida)
            {
                byte* pe = (byte*)e, ps = (byte*)s;
                saiu = Ff.Ok(ffmpeg.swr_convert(_s, &ps, _saida.Length / 2, &pe, n), "converter o som");
            }
            if (saiu <= 0) return;
            _para.Entregar(_saida, saiu, (long)_prox); _prox += saiu;
        }

        public void Dispose() { var s = _s; if (s != null) ffmpeg.swr_free(&s); _s = null; }
    }

    /// <summary>Do formato do aparelho para estéreo em número real.</summary>
    static unsafe class Amostras
    {
        public enum Tipo { Real32, Int16, Int24, Int32 }

        public static Tipo De(WaveFormat f)
        {
            bool real = f.Encoding == WaveFormatEncoding.IeeeFloat || f is WaveFormatExtensible x && x.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71");
            return real && f.BitsPerSample == 32 ? Tipo.Real32 : f.BitsPerSample switch { 16 => Tipo.Int16, 24 => Tipo.Int24, 32 => Tipo.Int32, _ => throw new NotSupportedException("áudio de " + f.BitsPerSample + " bits") };
        }

        static float Uma(byte* p, Tipo t) => t switch { Tipo.Real32 => *(float*)p, Tipo.Int16 => *(short*)p / 32768f, Tipo.Int24 => ((p[0] << 8 | p[1] << 16 | p[2] << 24) >> 8) / 8388608f, _ => *(int*)p / 2147483648f };

        /// <summary>Mono vai para os dois lados; em 5.1 e 7.1, o centro (a fala dos filmes) e os de trás entram nos dois da frente.</summary>
        public static void ParaEstereo(byte* p, Tipo t, int canais, int quadros, float[] s)
        {
            int bytes = t == Tipo.Int16 ? 2 : t == Tipo.Int24 ? 3 : 4, passo = bytes * canais, d = canais > 1 ? bytes : 0;
            for (int i = 0; i < quadros; i++, p += passo)
            {
                float e = Uma(p, t), r = Uma(p + d, t);
                if (canais is 6 or 8)
                {
                    float c = Uma(p + 2 * bytes, t) * 0.707f; e += c; r += c;
                    for (int k = 4; k < canais; k += 2) { e += Uma(p + k * bytes, t) * 0.5f; r += Uma(p + (k + 1) * bytes, t) * 0.5f; }
                }
                s[i * 2] = e; s[i * 2 + 1] = r;
            }
        }
    }
}
