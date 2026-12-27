using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using FFmpeg.AutoGen;

namespace Utilo.Addons.Record
{
    /// <summary>Uma trilha da gravação: o formato que o codificador fixou e a unidade de tempo dos pacotes dela.</summary>
    sealed unsafe class Fluxo : IDisposable
    {
        public AVCodecParameters* Par { get; private set; }
        public readonly AVRational Base; public readonly string Titulo;
        public Fluxo(AVCodecContext* c, string titulo)
        {
            Par = ffmpeg.avcodec_parameters_alloc(); Base = c->time_base; Titulo = titulo;
            Ff.Ok(ffmpeg.avcodec_parameters_from_context(Par, c), "formato");
            // o começo do AAC já vem com o instante certo em cada pacote: declarar o enchimento o descontaria duas vezes
            if (Par->codec_type == AVMediaType.AVMEDIA_TYPE_AUDIO) Par->initial_padding = 0;
        }
        public double Segundos(AVPacket* p) => p->pts * (double)Base.num / Base.den;
        /// <summary>Um replay pode estar sendo salvo depois da sessão acabar: a memória só volta quando ninguém mais usa.</summary>
        ~Fluxo() => Dispose();
        public void Dispose() { if (Par == null) return; var p = Par; ffmpeg.avcodec_parameters_free(&p); Par = null; }
    }

    /// <summary>
    /// Um arquivo de vídeo sendo escrito, numa linha própria. Recebe os pacotes de todas as trilhas e guarda só os que caem nos trechos dele: pausar
    /// fecha um trecho e continuar abre outro, e o mesmo corte vale para imagem e som. É sempre MKV: se a luz acabar, o que já foi escrito abre.
    /// </summary>
    sealed unsafe class Arquivo
    {
        const long LimiteDaFila = 256L << 20, DiscoMinimo = 500L << 20;
        readonly IReadOnlyList<Fluxo> _fluxos; readonly int _fps; readonly bool _semLimite;
        readonly List<(long Ini, long Fim)> _trechos = new();      // em quadros da sessão
        readonly Queue<(IntPtr P, int F)> _fila = new(); long _naFila;
        readonly bool[] _passou;
        long _chaveDe = -1, _bytes, _ultimo; double _fechouEm = double.NaN;
        bool _final, _secou;
        readonly Thread _linha;

        public string Mkv { get; }
        public long Bytes => Volatile.Read(ref _bytes);
        /// <summary>Duração do que já está no arquivo.</summary>
        public double Segundos => Volatile.Read(ref _ultimo) / (double)_fps;
        /// <summary>Por que a gravação tem de parar: "disco" ou "erro". Nulo: tudo bem.</summary>
        public volatile string Parou;
        public string Erro { get; private set; }

        /// <param name="pronto">Chamado da linha do arquivo quando ele está fechado.</param>
        public Arquivo(string mkv, IReadOnlyList<Fluxo> fluxos, int fps, long ini, Action<Arquivo> pronto, bool semLimite = false)
        {
            Mkv = mkv; _fluxos = fluxos; _fps = fps; _semLimite = semLimite; _passou = new bool[fluxos.Count];
            _trechos.Add((ini, long.MaxValue));
            _linha = new Thread(() => { try { Rodar(); } catch (Exception ex) { Erro = ex.Message; Parou ??= "erro"; Fala.Falha("arquivo", ex); } finally { Limpar(); pronto(this); } }) { IsBackground = false, Name = "arquivo" };
            _linha.Start();
        }

        public void Pausar(long quadro) { lock (_fila) { var (i, f) = _trechos[^1]; if (f == long.MaxValue) _trechos[^1] = (i, quadro); } }
        public void Continuar(long quadro) { lock (_fila) if (_trechos[^1].Fim != long.MaxValue) _trechos.Add((quadro, long.MaxValue)); }
        /// <summary>Nada depois deste quadro entra; o arquivo termina quando todas as trilhas chegarem lá.</summary>
        public void Fechar(long quadro) { lock (_fila) { var (i, f) = _trechos[^1]; _trechos[^1] = (i, Math.Min(f, quadro)); _final = true; _fechouEm = Relogio.Segundos; Monitor.Pulse(_fila); } }
        /// <summary>Não vem mais pacote nenhum.</summary>
        public void Secou() { lock (_fila) { _final = _secou = true; Monitor.Pulse(_fila); } }
        public void Esperar() => _linha.Join();

        /// <summary>O pacote é copiado por referência: quem chama continua dono do dele.</summary>
        public void Por(int f, AVPacket* p)
        {
            lock (_fila)
            {
                if (Parou != null) return;
                double t = _fluxos[f].Segundos(p);
                if (_final && t >= _trechos[^1].Fim / (double)_fps) { _passou[f] = true; Monitor.Pulse(_fila); return; }
                if (_naFila > LimiteDaFila && !_semLimite) { Parou = "lento"; Monitor.Pulse(_fila); return; }
                // o trecho e o instante no arquivo são decididos aqui: depois o trecho pode mudar
                double antes = 0; long quadros = 0; int qual = -1;
                for (int i = 0; i < _trechos.Count; i++)
                {
                    var (ini, fim) = _trechos[i];
                    if (t >= ini / (double)_fps - 1e-6 && t < fim / (double)_fps - 1e-6) { qual = i; break; }
                    if (fim != long.MaxValue) { quadros += fim - ini; antes = quadros / (double)_fps; }
                }
                if (qual < 0) return;
                long de = _trechos[qual].Ini;
                if (f == 0)
                {
                    // cada trecho começa num quadro-chave; o que vier antes dele não abre em lugar nenhum
                    if (_chaveDe != de) { if ((p->flags & ffmpeg.AV_PKT_FLAG_KEY) == 0) return; _chaveDe = de; }
                }
                var c = ffmpeg.av_packet_clone(p); if (c == null) return;
                long pts = f == 0 ? p->pts - de + quadros : (long)Math.Round((t - de / (double)_fps + antes) * _fluxos[f].Base.den / _fluxos[f].Base.num);
                c->pts = c->dts = pts; c->stream_index = f;
                if (f == 0) Volatile.Write(ref _ultimo, pts + 1);
                _fila.Enqueue(((IntPtr)c, f)); _naFila += c->size; Monitor.Pulse(_fila);
            }
        }

        AVFormatContext* _s; bool _aberto;

        void Rodar()
        {
            double disco = 0;
            while (true)
            {
                (IntPtr P, int F) x;
                lock (_fila)
                {
                    while (_fila.Count == 0)
                    {
                        bool todas = Array.TrueForAll(_passou, p => p);
                        if (_secou || Parou != null || _final && (todas || Relogio.Segundos - _fechouEm > 3)) return;
                        Monitor.Wait(_fila, 500);
                    }
                    x = _fila.Dequeue(); _naFila -= ((AVPacket*)x.P)->size;
                }
                var p = (AVPacket*)x.P;
                try
                {
                    if (!_aberto) { if (x.F != 0) { Guardar(p, x.F); continue; } Abrir(p); }
                    Escrever(p, x.F);
                }
                finally { ffmpeg.av_packet_free(&p); }
                if (Relogio.Segundos > disco) { disco = Relogio.Segundos + 2; if (!_semLimite && Livre(Mkv) < DiscoMinimo) Parou ??= "disco"; }
            }
        }

        // o som que chega antes do primeiro quadro espera: o cabeçalho pode depender dele
        readonly List<(IntPtr P, int F)> _cedo = new();
        void Guardar(AVPacket* p, int f) { if (_cedo.Count < 2000) _cedo.Add(((IntPtr)ffmpeg.av_packet_clone(p), f)); }

        void Abrir(AVPacket* primeiro)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Mkv));
            AVFormatContext* s = null; Ff.Ok(ffmpeg.avformat_alloc_output_context2(&s, null, "matroska", Mkv), "criar o MKV"); _s = s;
            for (int i = 0; i < _fluxos.Count; i++)
            {
                var st = ffmpeg.avformat_new_stream(_s, null);
                Ff.Ok(ffmpeg.avcodec_parameters_copy(st->codecpar, _fluxos[i].Par), "trilha"); st->codecpar->codec_tag = 0; st->time_base = _fluxos[i].Base;
                if (i == 0) { st->avg_frame_rate = st->r_frame_rate = new AVRational { num = _fps, den = 1 }; if (st->codecpar->extradata_size == 0) Cabecalho(st->codecpar, primeiro); }
                if (i <= 1) st->disposition = ffmpeg.AV_DISPOSITION_DEFAULT;
                if (_fluxos[i].Titulo != null) ffmpeg.av_dict_set(&st->metadata, "title", _fluxos[i].Titulo, 0);
            }
            AVDictionary* o = null; ffmpeg.av_dict_set(&o, "cluster_time_limit", "1000", 0);
            _s->flags |= ffmpeg.AVFMT_FLAG_FLUSH_PACKETS;
            Ff.Ok(ffmpeg.avio_open(&s->pb, Mkv, ffmpeg.AVIO_FLAG_WRITE), "criar o arquivo");
            int r = ffmpeg.avformat_write_header(_s, &o); ffmpeg.av_dict_free(&o); Ff.Ok(r, "cabeçalho"); _aberto = true;
            foreach (var (c, f) in _cedo) { var p = (AVPacket*)c; Escrever(p, f); ffmpeg.av_packet_free(&p); }
            _cedo.Clear();
        }

        /// <summary>Um codificador que só manda os parâmetros junto do primeiro quadro: eles são tirados de lá.</summary>
        static void Cabecalho(AVCodecParameters* par, AVPacket* p)
        {
            AVBSFContext* b = null;
            Ff.Ok(ffmpeg.av_bsf_alloc(ffmpeg.av_bsf_get_by_name("extract_extradata"), &b), "cabeçalho do vídeo");
            try
            {
                ffmpeg.avcodec_parameters_copy(b->par_in, par); Ff.Ok(ffmpeg.av_bsf_init(b), "cabeçalho do vídeo");
                var c = ffmpeg.av_packet_clone(p); Ff.Ok(ffmpeg.av_bsf_send_packet(b, c), "cabeçalho do vídeo");
                if (ffmpeg.av_bsf_receive_packet(b, c) >= 0)
                {
                    ulong n = 0; var d = ffmpeg.av_packet_get_side_data(c, AVPacketSideDataType.AV_PKT_DATA_NEW_EXTRADATA, &n);
                    if (d != null)
                    {
                        par->extradata = (byte*)ffmpeg.av_mallocz(n + ffmpeg.AV_INPUT_BUFFER_PADDING_SIZE); par->extradata_size = (int)n;
                        Buffer.MemoryCopy(d, par->extradata, (long)n, (long)n);
                    }
                }
                ffmpeg.av_packet_free(&c);
            }
            finally { ffmpeg.av_bsf_free(&b); }
        }

        void Escrever(AVPacket* p, int f)
        {
            long n = p->size;
            ffmpeg.av_packet_rescale_ts(p, _fluxos[f].Base, _s->streams[f]->time_base); p->pos = -1;
            int r = ffmpeg.av_interleaved_write_frame(_s, p);
            if (r < 0) { Erro = Ff.Texto(r); throw new FfErro("gravar no disco", r); }
            Volatile.Write(ref _bytes, _bytes + n);
        }

        void Limpar()
        {
            lock (_fila) { while (_fila.TryDequeue(out var x)) { var p = (AVPacket*)x.P; ffmpeg.av_packet_free(&p); } _naFila = 0; }
            foreach (var (c, _) in _cedo) { var p = (AVPacket*)c; ffmpeg.av_packet_free(&p); }
            if (_s == null) return;
            if (_aberto) { int r = ffmpeg.av_write_trailer(_s); if (r < 0) { Erro ??= Ff.Texto(r); Fala.Registro("fim do MKV: " + Ff.Texto(r)); } }
            var s = _s; if (s->pb != null) ffmpeg.avio_closep(&s->pb); ffmpeg.avformat_free_context(s); _s = null;
        }

        public static long Livre(string caminho)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(caminho))).AvailableFreeSpace; }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return long.MaxValue; }      // pasta da rede: não dá para saber
        }
    }
}
