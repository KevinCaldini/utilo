using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using FFmpeg.AutoGen;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Lê imagens de um arquivo (PNG, WebP, GIF, WebM com transparência) ou de uma webcam e as entrega em BGRA. A leitura e a conversão ficam numa
    /// linha própria; a de desenho só pega o quadro da vez.
    /// </summary>
    sealed unsafe class Video : IDisposable
    {
        const int Guardados = 6;
        readonly struct Quadro { public Quadro(byte[] b, double t) { Dados = b; T = t; } public readonly byte[] Dados; public readonly double T; }

        readonly string _de; readonly bool _camera, _repete;
        readonly Thread _linha;
        readonly object _vez = new();
        readonly Queue<Quadro> _fila = new();
        readonly Stack<byte[]> _livres = new();
        readonly AutoResetEvent _cabe = new(false);
        readonly AVIOInterruptCB_callback _para;
        volatile bool _fim, _pronto, _morreu, _acabou;
        byte[] _novo;       // webcam: só o quadro mais novo importa
        double _base = double.NaN, _limite;
        Textura _t; bool _parada;

        public int W { get; private set; }
        public int H { get; private set; }
        /// <summary>O arquivo não abriu ou a webcam saiu.</summary>
        public bool Morreu => _morreu;
        /// <summary>Um vídeo que não repete chegou ao fim e o último quadro já passou.</summary>
        public bool Acabou { get; private set; }
        public bool Pronto => _pronto;
        /// <summary>O contorno de uma moldura: 255 onde a webcam pode aparecer (dentro dela), 0 do lado de fora.</summary>
        public byte[] Contorno { get; private set; }
        public string Erro { get; private set; }

        /// <param name="contorno">É a moldura da webcam: descobre o que fica do lado de fora.</param>
        public Video(string de, bool camera, bool repete, bool contorno = false)
        {
            _de = de; _camera = camera; _repete = repete; _comContorno = contorno;
            _para = _ => _fim || _camera && Relogio.Segundos > _limite ? 1 : 0;
            _linha = new Thread(Ler) { IsBackground = true, Name = camera ? "webcam" : "imagem", Priority = camera ? ThreadPriority.Normal : ThreadPriority.BelowNormal };
            _linha.Start();
        }
        readonly bool _comContorno;

        void Ler()
        {
            AVFormatContext* f = null; AVCodecContext* c = null; AVFrame* q = null; AVPacket* p = null; SwsContext* s = null;
            try
            {
                Abrir(ref f, ref c, out int st);
                q = ffmpeg.av_frame_alloc(); p = ffmpeg.av_packet_alloc();
                double soma = 0, ultimo = 0, passo = 1 / 25.0;
                var b = f->streams[st]->time_base; var taxa = f->streams[st]->avg_frame_rate;
                if (taxa.num > 0 && taxa.den > 0) passo = (double)taxa.den / taxa.num;
                int vistos = 0;
                while (!_fim)
                {
                    _limite = Relogio.Segundos + 5;       // webcam parada há 5 s: saiu do ar
                    int r = ffmpeg.av_read_frame(f, p);
                    if (r < 0)
                    {
                        if (_camera) throw new FfErro("webcam", r);
                        ffmpeg.avcodec_send_packet(c, null); Sair();
                        if (vistos == 0) throw new InvalidDataException("nenhuma imagem no arquivo");
                        if (vistos == 1 || !_repete) { _acabou = true; return; }
                        soma += ultimo + passo; ultimo = 0; vistos = 0;
                        ffmpeg.avcodec_flush_buffers(c);
                        Ff.Ok(ffmpeg.av_seek_frame(f, st, 0, ffmpeg.AVSEEK_FLAG_BACKWARD), "voltar ao começo");
                        continue;
                    }
                    if (p->stream_index == st) { int e = ffmpeg.avcodec_send_packet(c, p); if (e < 0 && e != ffmpeg.AVERROR(ffmpeg.EAGAIN) && !_camera) Fala.Registro("imagem: " + Ff.Texto(e)); Sair(); }
                    ffmpeg.av_packet_unref(p);
                }

                void Sair()
                {
                    while (!_fim && ffmpeg.avcodec_receive_frame(c, q) >= 0)
                    {
                        long pts = q->best_effort_timestamp;
                        double t = pts == ffmpeg.AV_NOPTS_VALUE ? vistos * passo : pts * (double)b.num / b.den - (f->streams[st]->start_time is var i && i != ffmpeg.AV_NOPTS_VALUE ? i * (double)b.num / b.den : 0);
                        vistos++; ultimo = Math.Max(ultimo, t);
                        Entregar(q, ref s, soma + t);
                        ffmpeg.av_frame_unref(q);
                    }
                }
            }
            catch (Exception ex) when (ex is FfErro or InvalidDataException or NotSupportedException)
            {
                if (!_fim) { Erro = ex.Message; Fala.Falha(_camera ? "webcam" : "imagem " + Path.GetFileName(_de), ex); }
                _morreu = true;
            }
            catch (Exception ex) { Fala.Falha("vídeo", ex); _morreu = true; }
            finally
            {
                if (s != null) ffmpeg.sws_freeContext(s);
                Soltar(f, c, q, p);
            }
        }

        static void Soltar(AVFormatContext* f, AVCodecContext* c, AVFrame* q, AVPacket* p)
        {
            if (p != null) ffmpeg.av_packet_free(&p);
            if (q != null) ffmpeg.av_frame_free(&q);
            if (c != null) ffmpeg.avcodec_free_context(&c);
            if (f != null) ffmpeg.avformat_close_input(&f);
        }

        void Abrir(ref AVFormatContext* f, ref AVCodecContext* c, out int st)
        {
            _limite = Relogio.Segundos + 10;
            int r = -1; AVFormatContext* x = null;
            if (_camera)
            {
                var ds = ffmpeg.av_find_input_format("dshow");
                // primeiro o que toda webcam comum faz bem; se ela recusar, o que ela preferir
                foreach (var tam in new[] { "1280x720", "640x480", null })
                {
                    AVDictionary* o = null;
                    if (tam != null) { ffmpeg.av_dict_set(&o, "video_size", tam, 0); ffmpeg.av_dict_set(&o, "framerate", "30", 0); }
                    ffmpeg.av_dict_set(&o, "rtbufsize", "64M", 0);
                    x = ffmpeg.avformat_alloc_context(); x->interrupt_callback.callback = _para; x->flags |= ffmpeg.AVFMT_FLAG_NOBUFFER;
                    r = ffmpeg.avformat_open_input(&x, "video=" + _de, ds, &o);
                    ffmpeg.av_dict_free(&o);
                    if (r >= 0 || _fim) break;
                }
            }
            else
            {
                x = ffmpeg.avformat_alloc_context(); x->interrupt_callback.callback = _para;
                r = ffmpeg.avformat_open_input(&x, _de, null, null);
            }
            Ff.Ok(r, "abrir"); f = x;
            Ff.Ok(ffmpeg.avformat_find_stream_info(f, null), "ler o formato");
            AVCodec* cod = null;
            st = Ff.Ok(ffmpeg.av_find_best_stream(f, AVMediaType.AVMEDIA_TYPE_VIDEO, -1, -1, &cod, 0), "achar a imagem");
            var par = f->streams[st]->codecpar;
            // a transparência do WebM vem num canal à parte, que só o decodificador do libvpx junta
            var alfa = ffmpeg.av_dict_get(f->streams[st]->metadata, "alpha_mode", null, 0);
            if (alfa != null && Marshal.PtrToStringUTF8((IntPtr)alfa->value) == "1")
            {
                var vpx = ffmpeg.avcodec_find_decoder_by_name(par->codec_id == AVCodecID.AV_CODEC_ID_VP8 ? "libvpx" : "libvpx-vp9");
                if (vpx != null) cod = vpx;
            }
            c = ffmpeg.avcodec_alloc_context3(cod);
            Ff.Ok(ffmpeg.avcodec_parameters_to_context(c, par), "preparar"); 
            // com várias linhas o decodificador segura alguns quadros: numa webcam isso é atraso
            if (_camera) { c->thread_count = 1; c->flags |= ffmpeg.AV_CODEC_FLAG_LOW_DELAY; } else c->thread_count = Math.Min(4, Environment.ProcessorCount);
            Ff.Ok(ffmpeg.avcodec_open2(c, cod, null), "abrir o decodificador");
        }

        void Entregar(AVFrame* q, ref SwsContext* s, double t)
        {
            // figuras enormes diminuem aqui: nenhuma camada passa de 1920
            double k = Math.Min(1, 1920.0 / Math.Max(q->width, q->height));
            int w = Math.Max(2, (int)(q->width * k)), h = Math.Max(2, (int)(q->height * k));
            if (W == 0) { W = w; H = h; }
            var fmt = (AVPixelFormat)q->format; bool cheia = q->color_range == AVColorRange.AVCOL_RANGE_JPEG;
            // os formatos "J" são os comuns com a faixa completa
            fmt = fmt switch { AVPixelFormat.AV_PIX_FMT_YUVJ420P => AVPixelFormat.AV_PIX_FMT_YUV420P, AVPixelFormat.AV_PIX_FMT_YUVJ422P => AVPixelFormat.AV_PIX_FMT_YUV422P, AVPixelFormat.AV_PIX_FMT_YUVJ444P => AVPixelFormat.AV_PIX_FMT_YUV444P, _ => fmt };
            if (fmt != (AVPixelFormat)q->format) cheia = true;
            s = ffmpeg.sws_getCachedContext(s, q->width, q->height, fmt, W, H, AVPixelFormat.AV_PIX_FMT_BGRA, (int)SwsFlags.SWS_BILINEAR, null, null, null);
            if (s == null) throw new NotSupportedException("formato de imagem");
            var tabela = ffmpeg.sws_getCoefficients(q->colorspace == AVColorSpace.AVCOL_SPC_BT709 ? ffmpeg.SWS_CS_ITU709 : ffmpeg.SWS_CS_ITU601);
            var t4 = new int_array4(); for (uint i = 0; i < 4; i++) t4[i] = tabela[i];
            ffmpeg.sws_setColorspaceDetails(s, t4, cheia ? 1 : 0, t4, 1, 0, 1 << 16, 1 << 16);

            if (!_camera)       // arquivo: poucos quadros adiantados, e espera quem os mostra
                while (!_fim) { lock (_vez) if (_fila.Count < Guardados) break; _cabe.WaitOne(100); _limite = Relogio.Segundos + 5; }
            if (_fim) return;
            byte[] b; lock (_vez) b = _livres.Count > 0 ? _livres.Pop() : null;
            b ??= new byte[W * H * 4];
            fixed (byte* d = b)
            {
                var dd = new byte_ptrArray4(); var dl = new int_array4(); dd[0] = d; dl[0] = W * 4;
                ffmpeg.sws_scale(s, q->data, q->linesize, 0, q->height, dd, dl);
            }
            if (_comContorno && Contorno == null) Contorno = Fora(b, W, H);
            lock (_vez)
            {
                if (_camera) { if (_novo != null) _livres.Push(_novo); _novo = b; }
                else _fila.Enqueue(new(b, t));
            }
            _pronto = true;
        }

        /// <summary>
        /// O que a transparência da moldura alcança a partir das beiradas da figura é o lado de fora; o buraco do meio não encosta nelas, e é por
        /// ele que a webcam aparece.
        /// </summary>
        static byte[] Fora(byte[] b, int w, int h)
        {
            var m = new byte[w * h]; Array.Fill(m, (byte)255);
            var pilha = new Stack<int>();
            void Ver(int i) { if (m[i] != 0 && b[i * 4 + 3] < 128) { m[i] = 0; pilha.Push(i); } }
            for (int x = 0; x < w; x++) { Ver(x); Ver((h - 1) * w + x); }
            for (int y = 0; y < h; y++) { Ver(y * w); Ver(y * w + w - 1); }
            while (pilha.Count > 0)
            {
                int i = pilha.Pop(), x = i % w, y = i / w;
                if (x > 0) Ver(i - 1); if (x < w - 1) Ver(i + 1); if (y > 0) Ver(i - w); if (y < h - 1) Ver(i + w);
            }
            // uma moldura aberta (sem buraco fechado) não esconde a webcam inteira
            return m[(h / 2) * w + w / 2] == 0 ? null : m;
        }

        /// <summary>Há um quadro esperando para aparecer.</summary>
        public bool TemNovo { get { lock (_vez) return _camera ? _novo != null : !_parada && (_fila.Count > 0 || !_acabou); } }
        /// <summary>A linha de leitura acabou, e com ela o aparelho foi solto. Antes disso, abrir a mesma webcam de novo falha: ela ainda está em uso.</summary>
        public bool Solto => !_linha.IsAlive;

        /// <summary>A textura do instante "agora" (nulo: nada ainda). Só a linha de desenho chama.</summary>
        public Textura Da(Gpu g, double agora)
        {
            byte[] mostra = null;
            lock (_vez)
            {
                if (_camera) { mostra = _novo; _novo = null; }
                else if (!_parada && _fila.Count > 0)
                {
                    if (double.IsNaN(_base)) _base = agora - _fila.Peek().T;
                    while (_fila.Count > 0 && _fila.Peek().T <= agora - _base + 0.004) { if (mostra != null) _livres.Push(mostra); mostra = _fila.Dequeue().Dados; }
                }
                if (!_camera && _acabou && _fila.Count == 0) { if (mostra == null) Acabou = true; if (_repete) _parada = true; }
            }
            if (mostra != null)
            {
                if (_t == null || _t.W != W || _t.H != H) { _t?.Dispose(); _t = g.Nova(W, H, alvo: false); }
                fixed (byte* p = mostra) g.Ctx.UpdateSubresource(_t.Tex, 0, null, (IntPtr)p, (uint)W * 4, 0);
                lock (_vez) { if (_livres.Count < 3) _livres.Push(mostra); }
                _cabe.Set();
            }
            return _t;
        }

        public void Dispose()
        {
            _fim = true; _cabe.Set();
            _t?.Dispose(); _t = null;
        }

        /// <summary>As webcams do PC, pelo nome que o Windows mostra.</summary>
        public static List<string> Cameras()
        {
            var r = new List<string>();
            AVDeviceInfoList* l = null;
            int n = ffmpeg.avdevice_list_input_sources(ffmpeg.av_find_input_format("dshow"), null, null, &l);
            if (n < 0 || l == null) return r;
            for (int i = 0; i < l->nb_devices; i++)
            {
                var d = l->devices[i]; bool video = false;
                for (int k = 0; k < d->nb_media_types; k++) video |= d->media_types[k] == AVMediaType.AVMEDIA_TYPE_VIDEO;
                var nome = Marshal.PtrToStringUTF8((IntPtr)d->device_description);
                if (video && !string.IsNullOrEmpty(nome) && !r.Contains(nome)) r.Add(nome);
            }
            ffmpeg.avdevice_free_list_devices(&l);
            return r;
        }
    }
}
