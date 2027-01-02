using System;
using System.IO;
using FFmpeg.AutoGen;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Do MKV para o MP4 sem mexer em imagem nem som: só a embalagem muda. O MKV só é apagado depois que o MP4 foi aberto de novo e tem a mesma
    /// duração e as mesmas trilhas.
    /// </summary>
    static unsafe class Embalar
    {
        /// <summary>O MP4, ou nulo se algo não deu certo (e o MKV continua lá).</summary>
        public static string ParaMp4(string mkv)
        {
            var mp4 = Path.ChangeExtension(mkv, ".mp4"); var tmp = mp4 + ".tmp";
            try
            {
                if (Arquivo.Livre(mkv) < new FileInfo(mkv).Length + (64L << 20)) { Fala.Aviso("Falta espaço para fazer o MP4. A gravação ficou em MKV, que abre do mesmo jeito."); return null; }
                double foi = Copiar(mkv, tmp); var (dur, trilhas) = Medir(tmp); var (antes, eram) = Medir(mkv);
                if (trilhas != eram || Math.Abs(dur - foi) > 0.5 || antes > 0 && Math.Abs(dur - antes) > 0.5) throw new InvalidDataException($"o MP4 não confere: {dur:0.00} s de {foi:0.00} s, {trilhas} de {eram} trilhas");
                if (File.Exists(mp4)) mp4 = Nomes.Livre(mp4);
                File.Move(tmp, mp4); File.Delete(mkv);
                return mp4;
            }
            catch (Exception ex) when (ex is FfErro or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Fala.Falha("fazer o MP4", ex);
                try { File.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Fala.Falha("apagar o que sobrou", e); }
                return null;
            }
        }

        static (double, uint) Medir(string arq)
        {
            AVFormatContext* f = null; Ff.Ok(ffmpeg.avformat_open_input(&f, arq, null, null), "abrir de novo");
            try { Ff.Ok(ffmpeg.avformat_find_stream_info(f, null), "ler de novo"); return (f->duration > 0 ? f->duration / 1e6 : 0, f->nb_streams); } finally { ffmpeg.avformat_close_input(&f); }
        }

        static double Copiar(string de, string para)
        {
            AVFormatContext* f = null, s = null; AVPacket* p = null; double fim = 0;
            try
            {
                Ff.Ok(ffmpeg.avformat_open_input(&f, de, null, null), "abrir a gravação"); Ff.Ok(ffmpeg.avformat_find_stream_info(f, null), "ler a gravação");
                Ff.Ok(ffmpeg.avformat_alloc_output_context2(&s, null, "mp4", para), "criar o MP4");
                int n = (int)f->nb_streams; var prox = new long[n]; var bases = new AVRational[n]; var ultimo = new long[n]; Array.Fill(prox, long.MinValue); Array.Fill(ultimo, long.MinValue);
                for (int i = 0; i < n; i++)
                {
                    var a = f->streams[i]; var b = ffmpeg.avformat_new_stream(s, null); bool video = a->codecpar->codec_type == AVMediaType.AVMEDIA_TYPE_VIDEO;
                    Ff.Ok(ffmpeg.avcodec_parameters_copy(b->codecpar, a->codecpar), "trilha");
                    // a etiqueta que o Windows e a Apple reconhecem no H.265
                    b->codecpar->codec_tag = a->codecpar->codec_id == AVCodecID.AV_CODEC_ID_HEVC ? 0x31637668u : 0;
                    var taxa = a->avg_frame_rate.num > 0 ? a->avg_frame_rate : new AVRational { num = 60, den = 1 };
                    bases[i] = video ? new AVRational { num = taxa.den, den = taxa.num } : new AVRational { num = 1, den = a->codecpar->sample_rate };
                    b->time_base = video ? new AVRational { num = 1, den = taxa.num * 512 / Math.Max(1, taxa.den) } : bases[i];
                    if (video) b->avg_frame_rate = taxa;
                    b->disposition = a->disposition; ffmpeg.av_dict_copy(&b->metadata, a->metadata, 0);
                    var titulo = ffmpeg.av_dict_get(a->metadata, "title", null, 0); if (titulo != null) ffmpeg.av_dict_set(&b->metadata, "handler_name", System.Runtime.InteropServices.Marshal.PtrToStringUTF8((IntPtr)titulo->value), 0);
                }
                Ff.Ok(ffmpeg.avio_open(&s->pb, para, ffmpeg.AVIO_FLAG_WRITE), "criar o arquivo");
                AVDictionary* o = null; ffmpeg.av_dict_set(&o, "movflags", "+faststart", 0);
                int r = ffmpeg.avformat_write_header(s, &o); ffmpeg.av_dict_free(&o); Ff.Ok(r, "cabeçalho do MP4");
                p = ffmpeg.av_packet_alloc();
                while (ffmpeg.av_read_frame(f, p) >= 0)
                {
                    int i = p->stream_index; if (i >= n || p->pts == ffmpeg.AV_NOPTS_VALUE) { ffmpeg.av_packet_unref(p); continue; }
                    // o MKV guarda milésimos: o quadro e a amostra certos voltam aqui, senão o vídeo treme em alguns editores
                    long t = ffmpeg.av_rescale_q(p->pts, f->streams[i]->time_base, bases[i]);
                    if (f->streams[i]->codecpar->codec_type == AVMediaType.AVMEDIA_TYPE_AUDIO) { if (prox[i] != long.MinValue && Math.Abs(t - prox[i]) < 100) t = prox[i]; prox[i] = t + 1024; }
                    if (t <= ultimo[i]) t = ultimo[i] + 1; ultimo[i] = t;
                    fim = Math.Max(fim, t * (double)bases[i].num / bases[i].den);
                    p->pts = p->dts = t; p->duration = f->streams[i]->codecpar->codec_type == AVMediaType.AVMEDIA_TYPE_AUDIO ? 1024 : 1; p->pos = -1;
                    ffmpeg.av_packet_rescale_ts(p, bases[i], s->streams[i]->time_base);
                    Ff.Ok(ffmpeg.av_interleaved_write_frame(s, p), "gravar o MP4");
                }
                Ff.Ok(ffmpeg.av_write_trailer(s), "fechar o MP4");
                return fim;
            }
            finally
            {
                if (p != null) ffmpeg.av_packet_free(&p);
                if (f != null) ffmpeg.avformat_close_input(&f);
                if (s != null) { if (s->pb != null) ffmpeg.avio_closep(&s->pb); ffmpeg.avformat_free_context(s); }
            }
        }
    }

    /// <summary>O nome dos arquivos.</summary>
    static class Nomes
    {
        /// <param name="tipo">"Replay" ou "Captura" trocam o começo do modelo; nulo: gravação.</param>
        public static string Novo(Ajustes a, string ext, string tipo = null, int parte = 1)
        {
            var d = DateTime.Now; var m = string.IsNullOrWhiteSpace(a.Modelo) ? "Gravação {data} {hora}" : a.Modelo;
            if (tipo != null) m = tipo + " {data} {hora}";
            m = m.Replace("{data}", d.ToString("yyyy-MM-dd")).Replace("{hora}", d.ToString("HH.mm.ss")).Replace("{janela}", a.Fonte.Tipo == "janela" ? a.Fonte.Titulo ?? "" : "").Replace("{qualidade}", a.Qualidade);
            foreach (var c in Path.GetInvalidFileNameChars()) m = m.Replace(c, ' ');
            m = m.Trim().TrimEnd('.'); if (m.Length == 0) m = "Gravação"; if (m.Length > 150) m = m[..150].Trim();
            if (parte > 1) m += " - parte " + parte;
            return Livre(Path.Combine(Pasta(a), m + ext));
        }

        public static string Pasta(Ajustes a) => !string.IsNullOrWhiteSpace(a.Pasta) ? a.Pasta : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Utilo Record");

        /// <summary>O mesmo nome com um número, se já houver (também em MP4 ou MKV): nunca por cima de nada.</summary>
        public static string Livre(string c)
        {
            string p = Path.GetDirectoryName(c), n = Path.GetFileNameWithoutExtension(c), e = Path.GetExtension(c);
            bool Ha(string x) => File.Exists(Path.Combine(p, x + e)) || e is ".mkv" or ".mp4" && (File.Exists(Path.Combine(p, x + ".mkv")) || File.Exists(Path.Combine(p, x + ".mp4")));
            if (e == ".mp4" && !File.Exists(c)) return c;
            var v = n; for (int i = 2; Ha(v); i++) v = $"{n} ({i})";
            return Path.Combine(p, v + e);
        }
    }
}
