using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using FFmpeg.AutoGen;
using Vortice.Direct3D11;
using Vortice.DXGI;
using MapFlags = Vortice.Direct3D11.MapFlags;
using ID3D11Texture2D = Vortice.Direct3D11.ID3D11Texture2D;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// A prévia e os medidores que a tela do Utilo mostra. Os números vão pela memória dividida. A imagem não sai da placa de vídeo: o motor desenha numa de quatro texturas que
    /// a tela também abriu e só avisa qual é a mais nova. Sem placa, ou se a tela não conseguiu abrir as texturas, a imagem vai copiada pela memória.
    /// </summary>
    sealed unsafe class Painel : IDisposable
    {
        readonly MemoryMappedFile _m; readonly MemoryMappedViewAccessor _v; readonly byte* _p; readonly EventWaitHandle _novo;
        readonly Textura[] _dividas = new Textura[Mural.NaPlaca]; ID3D11Query _fim; int _remessa, _remessas;
        Textura _peq; ID3D11Texture2D _lida; int _w, _h, _vez, _qual; long _quando; bool _placa, _recusou;

        public Painel(string nome)
        {
            _m = MemoryMappedFile.CreateOrOpen(nome, Mural.Tamanho); _v = _m.CreateViewAccessor(0, Mural.Tamanho); _novo = new EventWaitHandle(false, EventResetMode.AutoReset, nome + Mural.AvisoDeQuadro);
            byte* p = null; _v.SafeMemoryMappedViewHandle.AcquirePointer(ref p); _p = p;
        }

        public void Num(int onde, int v) => Volatile.Write(ref *(int*)(_p + onde), v);
        public void Num(int onde, float v) => Volatile.Write(ref *(float*)(_p + onde), v);
        public void Num(int onde, double v) => Volatile.Write(ref *(double*)(_p + onde), v);
        public void Num(int onde, long v) => Volatile.Write(ref *(long*)(_p + onde), v);

        /// <summary>Uma imagem foi pedida à placa e ainda não chegou à tela.</summary>
        public bool Falta { get; private set; }

        /// <summary>Desenha a prévia no tamanho pedido. Quem a entrega é <see cref="Entregar"/>, um milésimo depois, sem prender o desenho.</summary>
        public void Pedir(Gpu g, Compositor c, int w, int h, bool placa, double agora)
        {
            var im = c.Imagem; long quando = Stopwatch.GetTimestamp();
            placa &= !g.PeloProcessador && !_recusou;
            if (_w != w || _h != h || _placa != placa || (placa ? _dividas[0] == null : _peq == null)) { Soltar(); (_w, _h, _placa) = (w, h, placa); if (placa) Dividir(g); }
            if (!_placa && _peq == null) { _peq = g.Nova(w, h); _lida = g.Leitura(w, h, Format.B8G8R8A8_UNorm); }
            // a de antes ainda não ficou pronta: esta a substitui, e a prévia nunca acumula atraso
            if (_placa)
            {
                if (!Falta) _qual = Livre(Mural.NaPlaca);
                g.Levar(im, _dividas[_qual]); c.SinalDaPrevia(_dividas[_qual], agora); g.Ctx.End(_fim);
            }
            else { g.Levar(im, _peq); c.SinalDaPrevia(_peq, agora); g.Ctx.CopyResource(_lida, _peq.Tex); }
            g.Ctx.Flush(); Falta = true; _quando = quando;
        }

        void Dividir(Gpu g)
        {
            try
            {
                for (int i = 0; i < _dividas.Length; i++) { _dividas[i] = g.Nova(_w, _h, dividida: true); Num(Mural.Alcas + i * 8, _dividas[i].Alca.ToInt64()); }
                _fim = g.Disp.CreateQuery(QueryType.Event); Num(Mural.Placa, g.Luid); _remessa = ++_remessas;
            }
            catch (SharpGen.Runtime.SharpGenException ex) { Fala.Falha("prévia na placa", ex); Soltar(); _recusou = true; _placa = false; }
        }

        /// <summary>Uma que a tela não está lendo nem é a que ela mostra, e por último a que saiu da tela há mais tempo.</summary>
        int Livre(int quantas)
        {
            int lendo = Volatile.Read(ref *(int*)(_p + Mural.Lendo)) - 1, ultima = Volatile.Read(ref *(int*)(_p + Mural.Qual)), q = (_qual + 1) % quantas;
            while (q == lendo || q == ultima) q = (q + 1) % quantas;
            return q;
        }

        /// <summary>Entrega a imagem pedida, se a placa já terminou. Verdadeiro: não falta mais nada.</summary>
        public bool Entregar(Gpu g)
        {
            if (!Falta) return true;
            if (_placa) { if (!g.Ctx.IsDataAvailable(_fim, AsyncGetDataFlags.DoNotFlush)) return false; }
            else
            {
                var r = g.Ctx.Map(_lida, 0, MapMode.Read, MapFlags.DoNotWait, out var m);
                if (r.Code == Vortice.DXGI.ResultCode.WasStillDrawing.Code) return false;
                r.CheckError(); _qual = Livre(Mural.Imagens);
                var d = _p + Mural.Cabecalho + (long)_qual * Mural.UmaImagem;
                for (int y = 0; y < _h; y++) Buffer.MemoryCopy((byte*)m.DataPointer + (long)y * m.RowPitch, d + (long)y * _w * 4, _w * 4, _w * 4);
                g.Ctx.Unmap(_lida, 0);
            }
            Falta = false;
            Num(Mural.Largura, _w); Num(Mural.Altura, _h); Num(Mural.Remessa, _placa ? _remessa : 0); Num(Mural.Quando, _quando); Num(Mural.Qual, _qual); Num(Mural.Vez, ++_vez);
            _novo.Set();      // a tela dorme até aqui: nada fica perguntando se há imagem nova
            return true;
        }

        public void Soltar()
        {
            _peq?.Dispose(); _peq = null; _lida?.Dispose(); _lida = null; _fim?.Dispose(); _fim = null; Falta = false; Num(Mural.Vez, 0);      // o que está lá já não vale: ninguém tenta abrir uma textura que acabou
            for (int i = 0; i < _dividas.Length; i++) { _dividas[i]?.Dispose(); _dividas[i] = null; }
        }

        public void Dispose() { Soltar(); _v.SafeMemoryMappedViewHandle.ReleasePointer(); _v.Dispose(); _m.Dispose(); _novo.Dispose(); }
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
