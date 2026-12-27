using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using FFmpeg.AutoGen;
using Vortice.Direct3D11;
using Vortice.DXGI;
using ID3D11Texture2D = Vortice.Direct3D11.ID3D11Texture2D;

namespace Utilo.Addons.Record
{
    /// <summary>A memória dividida com a tela do Utilo: a prévia e os medidores.</summary>
    sealed unsafe class Painel : IDisposable
    {
        readonly MemoryMappedFile _m; readonly MemoryMappedViewAccessor _v; readonly byte* _p;
        Textura _peq; readonly ID3D11Texture2D[] _lidas = new ID3D11Texture2D[2]; int _n, _w, _h, _vez;

        public Painel(string nome)
        {
            _m = MemoryMappedFile.CreateOrOpen(nome, Mural.Tamanho); _v = _m.CreateViewAccessor(0, Mural.Tamanho);
            byte* p = null; _v.SafeMemoryMappedViewHandle.AcquirePointer(ref p); _p = p;
        }

        public void Num(int onde, int v) => Volatile.Write(ref *(int*)(_p + onde), v);
        public void Num(int onde, float v) => Volatile.Write(ref *(float*)(_p + onde), v);
        public void Num(int onde, double v) => Volatile.Write(ref *(double*)(_p + onde), v);
        public void Num(int onde, long v) => Volatile.Write(ref *(long*)(_p + onde), v);

        /// <summary>Encolhe a imagem na placa e a entrega um quadro depois, sem parar a linha de desenho.</summary>
        public void Mostrar(Gpu g, Textura im, int maxW, int maxH)
        {
            double k = Math.Min(1, Math.Min(Math.Clamp(maxW, 64, Mural.LarguraMaior) / (double)im.W, Math.Clamp(maxH, 64, Mural.AlturaMaior) / (double)im.H));
            k = Math.Min(k, Math.Sqrt(Mural.UmaImagem / 4.0 / (im.W * (double)im.H)));
            int w = Math.Max(16, (int)(im.W * k)) & ~1, h = Math.Max(16, (int)(im.H * k)) & ~1;
            if (_peq == null || _w != w || _h != h)
            {
                Soltar(); _w = w; _h = h; _peq = g.Nova(w, h);
                for (int i = 0; i < 2; i++) _lidas[i] = g.Leitura(w, h, Format.B8G8R8A8_UNorm);
            }
            g.Copiar(im, _peq.Alvo, w, h);
            g.Ctx.CopyResource(_lidas[_n & 1], _peq.Tex); _n++;
            if (_n < 2) return;
            var t = _lidas[_n & 1]; var m = g.Ctx.Map(t, 0, MapMode.Read);
            int lendo = Volatile.Read(ref *(int*)(_p + Mural.Lendo)) - 1, ultima = Volatile.Read(ref *(int*)(_p + Mural.Qual)), qual = 0;
            while (qual == lendo || qual == ultima) qual++;
            var d = _p + Mural.Cabecalho + (long)qual * Mural.UmaImagem;
            for (int y = 0; y < h; y++) Buffer.MemoryCopy((byte*)m.DataPointer + (long)y * m.RowPitch, d + (long)y * w * 4, w * 4, w * 4);
            g.Ctx.Unmap(t, 0);
            Num(Mural.Largura, w); Num(Mural.Altura, h); Num(Mural.Qual, qual); Num(Mural.Vez, ++_vez);
        }

        public void Soltar() { _peq?.Dispose(); _peq = null; for (int i = 0; i < 2; i++) { _lidas[i]?.Dispose(); _lidas[i] = null; } _n = 0; }

        public void Dispose() { Soltar(); _v.SafeMemoryMappedViewHandle.ReleasePointer(); _v.Dispose(); _m.Dispose(); }
    }

    /// <summary>Uma foto da imagem gravada, em PNG.</summary>
    static unsafe class Foto
    {
        public static byte[] Trazer(Gpu g, Textura im)
        {
            using var t = g.Leitura(im.W, im.H, Format.B8G8R8A8_UNorm); g.Ctx.CopyResource(t, im.Tex);
            var m = g.Ctx.Map(t, 0, MapMode.Read); var b = new byte[im.W * im.H * 4];
            fixed (byte* d = b) for (int y = 0; y < im.H; y++) Buffer.MemoryCopy((byte*)m.DataPointer + (long)y * m.RowPitch, d + (long)y * im.W * 4, im.W * 4, im.W * 4);
            g.Ctx.Unmap(t, 0);
            return b;
        }

        public static void Gravar(byte[] b, int w, int h, string png)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(png));
            AVCodecContext* c = null; AVFrame* q = null; AVPacket* p = null; SwsContext* s = null;
            try
            {
                var cod = ffmpeg.avcodec_find_encoder(AVCodecID.AV_CODEC_ID_PNG); c = ffmpeg.avcodec_alloc_context3(cod);
                c->width = w; c->height = h; c->pix_fmt = AVPixelFormat.AV_PIX_FMT_RGB24; c->time_base = new AVRational { num = 1, den = 1 }; c->compression_level = 6;
                Ff.Ok(ffmpeg.avcodec_open2(c, cod, null), "abrir o PNG");
                q = ffmpeg.av_frame_alloc(); q->format = (int)c->pix_fmt; q->width = w; q->height = h; Ff.Ok(ffmpeg.av_frame_get_buffer(q, 0), "memória da foto");
                s = ffmpeg.sws_getContext(w, h, AVPixelFormat.AV_PIX_FMT_BGRA, w, h, c->pix_fmt, (int)SwsFlags.SWS_POINT, null, null, null);
                fixed (byte* d = b) { var dd = new byte_ptrArray4(); var dl = new int_array4(); dd[0] = d; dl[0] = w * 4; ffmpeg.sws_scale(s, dd, dl, 0, h, q->data, q->linesize); }
                p = ffmpeg.av_packet_alloc(); Ff.Ok(ffmpeg.avcodec_send_frame(c, q), "foto"); Ff.Ok(ffmpeg.avcodec_send_frame(c, null), "foto"); Ff.Ok(ffmpeg.avcodec_receive_packet(c, p), "foto");
                var tmp = png + ".tmp"; using (var f = File.Create(tmp)) f.Write(new ReadOnlySpan<byte>(p->data, p->size));
                File.Move(tmp, png);
            }
            finally
            {
                if (s != null) ffmpeg.sws_freeContext(s); if (p != null) ffmpeg.av_packet_free(&p); if (q != null) ffmpeg.av_frame_free(&q); if (c != null) ffmpeg.avcodec_free_context(&c);
            }
        }
    }
}
