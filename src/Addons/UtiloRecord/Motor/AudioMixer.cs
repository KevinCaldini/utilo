using System;
using System.Collections.Generic;
using System.Threading;
using FFmpeg.AutoGen;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Junta microfone e som do PC em blocos de 1024 amostras e os codifica em AAC. Anda um décimo de segundo atrás do presente: é o tempo que o som
    /// leva para chegar do aparelho, e assim todo bloco sai completo.
    /// </summary>
    sealed unsafe class Mistura : IDisposable
    {
        public const int Bloco = 1024, Atras = FonteDeSom.Taxa * 12 / 100;
        readonly Func<FonteDeSom> _mic, _som;
        readonly Action<int, IntPtr> _sai;      // a trilha e o pacote (de quem recebe)
        readonly long _t0;
        readonly Thread _linha;
        readonly AutoResetEvent _anda = new(false);
        readonly AVCodecContext*[] _cod;
        long _ate = long.MaxValue;
        float _reduz = 1;

        public int Trilhas => _cod.Length;
        public AVCodecContext* Codigo(int i) => _cod[i];

        /// <param name="t0">O instante zero da gravação, em segundos do relógio do motor.</param>
        public Mistura(double t0, bool separadas, int kbps, Func<FonteDeSom> mic, Func<FonteDeSom> som, Action<int, IntPtr> sai)
        {
            _mic = mic; _som = som; _sai = sai; _t0 = (long)Math.Round(t0 * FonteDeSom.Taxa);
            _cod = new AVCodecContext*[separadas ? 3 : 1];
            try
            {
                for (int i = 0; i < _cod.Length; i++)
                {
                    var c = ffmpeg.avcodec_alloc_context3(ffmpeg.avcodec_find_encoder(AVCodecID.AV_CODEC_ID_AAC)); _cod[i] = c;
                    c->sample_rate = FonteDeSom.Taxa; c->sample_fmt = AVSampleFormat.AV_SAMPLE_FMT_FLTP; c->bit_rate = kbps * 1000L; c->time_base = new AVRational { num = 1, den = FonteDeSom.Taxa };
                    ffmpeg.av_channel_layout_default(&c->ch_layout, 2); c->flags |= ffmpeg.AV_CODEC_FLAG_GLOBAL_HEADER;
                    Ff.Ok(ffmpeg.avcodec_open2(c, null, null), "abrir o AAC");
                }
            }
            catch { Soltar(); throw; }
            _linha = new Thread(Rodar) { IsBackground = true, Name = "mistura", Priority = ThreadPriority.AboveNormal };
        }

        public void Comecar() => _linha.Start();

        /// <summary>Codifica até este instante da gravação (segundos), esvazia e para. Só volta com tudo entregue.</summary>
        public void Terminar(double ate) { Volatile.Write(ref _ate, (long)Math.Ceiling(ate * FonteDeSom.Taxa)); _anda.Set(); if (_linha.IsAlive) _linha.Join(4000); }

        void Rodar()
        {
            AVFrame* q = null; AVPacket* p = null;
            try
            {
                q = ffmpeg.av_frame_alloc(); p = ffmpeg.av_packet_alloc();
                var m = new float[Bloco * 2]; var s = new float[Bloco * 2]; var t = new float[Bloco * 2]; long pos = 0;
                while (pos < Volatile.Read(ref _ate))
                {
                    long agora = (long)(Relogio.Segundos * FonteDeSom.Taxa) - _t0;
                    long falta = pos + Bloco + Atras - agora;
                    if (falta > 0) { _anda.WaitOne((int)Math.Clamp(falta * 1000 / FonteDeSom.Taxa + 1, 1, 200)); continue; }
                    // o PC dormiu no meio: pula o que passou, em blocos inteiros
                    if (falta < -FonteDeSom.Taxa * 2) { pos += (-falta / Bloco) * Bloco; continue; }
                    Ler(_mic(), m, pos); Ler(_som(), s, pos);
                    for (int i = 0; i < t.Length; i++) t[i] = m[i] + s[i];
                    Limitar(t);
                    for (int i = 0; i < _cod.Length; i++) Codificar(_cod[i], i, i == 0 ? t : i == 1 ? m : s, pos, q, p);
                    pos += Bloco;
                }
                for (int i = 0; i < _cod.Length; i++) { ffmpeg.avcodec_send_frame(_cod[i], null); Receber(_cod[i], i, p); }
            }
            catch (Exception ex) { Fala.Falha("mistura do som", ex); Fala.Aviso("O som parou de ser gravado. O vídeo continua."); }
            finally { if (q != null) ffmpeg.av_frame_free(&q); if (p != null) ffmpeg.av_packet_free(&p); }
        }

        void Ler(FonteDeSom f, float[] b, long pos) { if (f == null) Array.Clear(b); else f.Linha.Ler(b, Bloco, pos + _t0); }

        /// <summary>Voz e jogo somados podem passar do máximo: abaixa o bloco em vez de estourar.</summary>
        void Limitar(float[] b)
        {
            float pico = 0; foreach (var v in b) pico = Math.Max(pico, Math.Abs(v));
            float alvo = pico * _reduz > 0.95f || pico > 0.95f ? 0.95f / Math.Max(pico, 0.95f) : Math.Min(1, _reduz + 0.02f), de = _reduz;
            for (int i = 0; i < b.Length; i += 2)
            {
                float g = alvo < de ? de + (alvo - de) * Math.Min(1, i / 256f) : de + (alvo - de) * i / b.Length;
                b[i] = Math.Clamp(b[i] * g, -1, 1); b[i + 1] = Math.Clamp(b[i + 1] * g, -1, 1);
            }
            _reduz = alvo;
        }

        void Codificar(AVCodecContext* c, int i, float[] b, long pos, AVFrame* q, AVPacket* p)
        {
            ffmpeg.av_frame_unref(q);
            q->nb_samples = Bloco; q->format = (int)AVSampleFormat.AV_SAMPLE_FMT_FLTP; q->sample_rate = FonteDeSom.Taxa; q->pts = pos;
            ffmpeg.av_channel_layout_default(&q->ch_layout, 2);
            Ff.Ok(ffmpeg.av_frame_get_buffer(q, 0), "memória do som");
            float* e = (float*)q->data[0], d = (float*)q->data[1];
            for (int k = 0; k < Bloco; k++) { e[k] = b[k * 2]; d[k] = b[k * 2 + 1]; }
            Ff.Ok(ffmpeg.avcodec_send_frame(c, q), "codificar o som");
            Receber(c, i, p);
        }

        void Receber(AVCodecContext* c, int i, AVPacket* p)
        {
            while (ffmpeg.avcodec_receive_packet(c, p) >= 0) { _sai(i, (IntPtr)ffmpeg.av_packet_clone(p)); ffmpeg.av_packet_unref(p); }
        }

        void Soltar() { for (int i = 0; i < _cod.Length; i++) { var c = _cod[i]; if (c != null) ffmpeg.avcodec_free_context(&c); _cod[i] = null; } }
        public void Dispose() { Terminar(0); Soltar(); }
    }
}
