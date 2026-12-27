using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using FFmpeg.AutoGen;
using Vortice.Direct3D11;
using Vortice.DXGI;
using ID3D11Texture2D = Vortice.Direct3D11.ID3D11Texture2D;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Recebe a imagem pronta, converte para NV12 na placa e codifica numa linha própria. Com a placa certa a imagem nunca passa pela memória do PC;
    /// nos outros casos (QuickSync, processador, segunda placa) ela é trazida de volta dois quadros depois, sem ninguém esperar.
    /// </summary>
    sealed unsafe class CodificadorDeVideo : IDisposable
    {
        const int Espera = 3;       // quadros a caminho da memória do PC
        readonly Gpu _g; readonly Plano _p;
        AVCodecContext* _c; AVBufferRef* _disp, _quadros;
        readonly Anel<IntPtr> _fila = new(32);
        readonly Thread _linha;
        readonly Action<IntPtr> _sai;
        readonly Dictionary<IntPtr, (ID3D11RenderTargetView Y, ID3D11RenderTargetView Uv)> _vistas = new();
        Textura _y, _uv; readonly ID3D11Texture2D[] _ly = new ID3D11Texture2D[Espera], _luv = new ID3D11Texture2D[Espera];
        readonly Queue<(long Pts, bool Chave, int Vezes)> _aCaminho = new(); int _roda;
        volatile bool _acabou, _morreu;

        public AVCodecContext* Codigo => _c;
        public Plano Plano => _p;
        /// <summary>O codificador parou de responder (driver trocado, placa retirada).</summary>
        public bool Morreu => _morreu;
        public string Erro { get; private set; }
        /// <summary>Quantos quadros esperam a vez.</summary>
        public int Atraso => _fila.Conta;
        /// <summary>Perto de encher: é a hora de pular quadros repetidos.</summary>
        public bool Apertado => _fila.Conta >= 12;
        public bool Cheio => _fila.Conta >= 28;

        /// <param name="sai">Recebe cada pacote, que passa a ser dele. Chamado da linha do codificador.</param>
        public CodificadorDeVideo(Gpu g, Plano p, Action<IntPtr> sai)
        {
            _g = g; _p = p; _sai = sai;
            try { Abrir(); } catch { Soltar(); throw; }
            _linha = new Thread(Rodar) { IsBackground = true, Name = "codificador", Priority = ThreadPriority.AboveNormal };
            _linha.Start();
        }

        void Abrir()
        {
            var com = _p.Com; var cod = ffmpeg.avcodec_find_encoder_by_name(com.Nome);
            if (cod == null) throw new NotSupportedException("codificador " + com.Nome + " não está no FFmpeg");
            _c = ffmpeg.avcodec_alloc_context3(cod);
            _c->width = _p.Largura; _c->height = _p.Altura; _c->time_base = new AVRational { num = 1, den = _p.Fps }; _c->framerate = new AVRational { num = _p.Fps, den = 1 };
            _c->sample_aspect_ratio = new AVRational { num = 1, den = 1 };
            _c->gop_size = _p.Fps * _p.Gop; _c->max_b_frames = 0; _c->flags |= ffmpeg.AV_CODEC_FLAG_GLOBAL_HEADER;
            _c->color_range = _p.Completa ? AVColorRange.AVCOL_RANGE_JPEG : AVColorRange.AVCOL_RANGE_MPEG;
            _c->colorspace = _p.Bt601 ? AVColorSpace.AVCOL_SPC_SMPTE170M : AVColorSpace.AVCOL_SPC_BT709;
            _c->color_primaries = AVColorPrimaries.AVCOL_PRI_BT709; _c->color_trc = AVColorTransferCharacteristic.AVCOL_TRC_BT709;
            if (com.NaPlaca) NaPlaca(); else { _c->pix_fmt = Formato(com.Nome); Memoria(); }
            Taxa(com);
            Ff.Ok(ffmpeg.avcodec_open2(_c, cod, null), "abrir " + com.Nome);
        }

        static AVPixelFormat Formato(string nome) => nome is "libopenh264" or "libsvtav1" ? AVPixelFormat.AV_PIX_FMT_YUV420P : AVPixelFormat.AV_PIX_FMT_NV12;

        void NaPlaca()
        {
            _disp = ffmpeg.av_hwdevice_ctx_alloc(AVHWDeviceType.AV_HWDEVICE_TYPE_D3D11VA);
            var h = (AVD3D11VADeviceContext*)((AVHWDeviceContext*)_disp->data)->hwctx;
            h->device = (FFmpeg.AutoGen.ID3D11Device*)_g.Disp.NativePointer; Marshal.AddRef(_g.Disp.NativePointer);      // o FFmpeg solta a referência dele no fim
            Ff.Ok(ffmpeg.av_hwdevice_ctx_init(_disp), "aparelho da placa");
            _quadros = ffmpeg.av_hwframe_ctx_alloc(_disp);
            var q = (AVHWFramesContext*)_quadros->data;
            q->format = AVPixelFormat.AV_PIX_FMT_D3D11; q->sw_format = AVPixelFormat.AV_PIX_FMT_NV12; q->width = _p.Largura; q->height = _p.Altura; q->initial_pool_size = 0;
            ((AVD3D11VAFramesContext*)q->hwctx)->BindFlags = (uint)BindFlags.RenderTarget;
            Ff.Ok(ffmpeg.av_hwframe_ctx_init(_quadros), "quadros da placa");
            _c->pix_fmt = AVPixelFormat.AV_PIX_FMT_D3D11; _c->sw_pix_fmt = AVPixelFormat.AV_PIX_FMT_NV12;
            _c->hw_device_ctx = ffmpeg.av_buffer_ref(_disp); _c->hw_frames_ctx = ffmpeg.av_buffer_ref(_quadros);
        }

        void Memoria()
        {
            int w = _p.Largura, h = _p.Altura;
            _y = _g.Nova(w, h, Format.R8_UNorm); _uv = _g.Nova(w / 2, h / 2, Format.R8G8_UNorm);
            for (int i = 0; i < Espera; i++) { _ly[i] = _g.Leitura(w, h, Format.R8_UNorm); _luv[i] = _g.Leitura(w / 2, h / 2, Format.R8G8_UNorm); }
        }

        /// <summary>O controle de taxa e as opções de cada marca. Prioridade para não atrasar: gravar não pode pesar no jogo.</summary>
        void Taxa(Testado com)
        {
            var o = _c->priv_data; long taxa = _p.Kbps * 1000L; int e = _p.Esforco, cq = _p.Cq; string rc = _p.Controle, n = com.Nome;
            void Bits() { _c->bit_rate = taxa; _c->rc_max_rate = rc == "cbr" ? taxa : taxa * 3 / 2; _c->rc_buffer_size = (int)Math.Min(int.MaxValue, taxa * 2); }
            if (n.EndsWith("_nvenc"))
            {
                Ff.Opcao(o, "preset", e == 0 ? "p2" : e == 1 ? "p4" : "p5"); Ff.Opcao(o, "tune", "hq"); Ff.Opcao(o, "forced-idr", "1"); Ff.Opcao(o, "zerolatency", "0"); Ff.Opcao(o, "delay", "0");
                Ff.Opcao(o, "rc", rc == "cqp" ? "constqp" : rc);
                if (rc == "cqp") Ff.Opcao(o, "qp", (com.Codec == "av1" ? cq * 4 : cq).ToString()); else { Bits(); Ff.Opcao(o, "spatial-aq", "1"); }
            }
            else if (n.EndsWith("_amf"))
            {
                Ff.Opcao(o, "usage", "transcoding"); Ff.Opcao(o, "quality", e == 0 ? "speed" : e == 1 ? "balanced" : "quality"); Ff.Opcao(o, "forced_idr", "1");
                Ff.Opcao(o, "rc", rc == "cqp" ? "cqp" : rc == "cbr" ? "cbr" : "vbr_peak");
                if (rc == "cqp") { var q = (com.Codec == "av1" ? cq * 4 : cq).ToString(); Ff.Opcao(o, "qp_i", q); Ff.Opcao(o, "qp_p", q); } else Bits();
            }
            else if (n.EndsWith("_qsv"))
            {
                Ff.Opcao(o, "preset", e == 0 ? "veryfast" : e == 1 ? "medium" : "slow"); Ff.Opcao(o, "async_depth", "4"); Ff.Opcao(o, "forced_idr", "1");
                if (rc == "cqp") { _c->flags |= ffmpeg.AV_CODEC_FLAG_QSCALE; _c->global_quality = ffmpeg.FF_QP2LAMBDA * cq; } else Bits();
            }
            else if (n == "h264_mf")
            {
                Ff.Opcao(o, "hw_encoding", "0"); Ff.Opcao(o, "scenario", "archive"); _c->bit_rate = taxa; _c->rc_max_rate = taxa * 3 / 2;
                Ff.Opcao(o, "rate_control", rc == "cqp" ? "quality" : rc == "cbr" ? "cbr" : "pc_vbr"); if (rc == "cqp") Ff.Opcao(o, "quality", Math.Clamp(140 - cq * 3, 20, 95).ToString());
            }
            else if (n is "libx264" or "libx265")
            {
                Ff.Opcao(o, "preset", e == 0 ? "ultrafast" : e == 1 ? "veryfast" : "faster"); Ff.Opcao(o, "forced-idr", "1");
                if (rc == "cqp") Ff.Opcao(o, "crf", cq.ToString()); else { Bits(); if (rc == "cbr") _c->rc_min_rate = taxa; }
                if (n == "libx265") Ff.Opcao(o, "x265-params", "log-level=error");
            }
            else if (n == "libsvtav1") { Ff.Opcao(o, "preset", e == 0 ? "11" : "10"); Ff.Opcao(o, "svtav1-params", "pred-struct=1"); if (rc == "cqp") Ff.Opcao(o, "crf", (cq + 12).ToString()); else _c->bit_rate = _c->rc_max_rate = taxa; }   // sem quadros fora de ordem ele só aceita taxa constante
            else { _c->bit_rate = taxa; _c->rc_max_rate = taxa * 3 / 2; Ff.Opcao(o, "allow_skip_frames", "0"); _c->thread_count = Math.Clamp(Environment.ProcessorCount / 2, 1, 8); }
        }

        /// <summary>
        /// Converte e põe na fila. "vezes" repete o mesmo quadro nos instantes seguintes: foi o tempo que passou enquanto o PC estava ocupado, e assim o
        /// vídeo continua com o ritmo certo.
        /// </summary>
        public void Por(Textura im, long pts, bool chave, int vezes)
        {
            if (_morreu) return;
            if (_p.Com.NaPlaca)
            {
                var q = ffmpeg.av_frame_alloc();
                int r = ffmpeg.av_hwframe_get_buffer(_quadros, q, 0);
                if (r < 0) { ffmpeg.av_frame_free(&q); throw new FfErro("memória da placa", r); }
                var t = (IntPtr)q->data[0];
                if (!_vistas.TryGetValue(t, out var v))
                {
                    Marshal.AddRef(t); using var tex = new ID3D11Texture2D(t);
                    v = (_g.Disp.CreateRenderTargetView(tex, new RenderTargetViewDescription(RenderTargetViewDimension.Texture2D, Format.R8_UNorm)),
                         _g.Disp.CreateRenderTargetView(tex, new RenderTargetViewDescription(RenderTargetViewDimension.Texture2D, Format.R8G8_UNorm)));
                    _vistas[t] = v;
                }
                Converter(im, v.Y, v.Uv);
                _g.Ctx.OMSetRenderTargets((ID3D11RenderTargetView)null); _g.Ctx.Flush();
                Mandar(q, pts, chave, vezes);
                return;
            }
            Converter(im, _y.Alvo, _uv.Alvo);
            _g.Ctx.CopyResource(_ly[_roda], _y.Tex); _g.Ctx.CopyResource(_luv[_roda], _uv.Tex);
            _roda = (_roda + 1) % Espera; _aCaminho.Enqueue((pts, chave, vezes));
            if (_aCaminho.Count == Espera) Trazer(_roda);
        }

        void Converter(Textura im, ID3D11RenderTargetView y, ID3D11RenderTargetView uv)
        {
            int w = _p.Largura, h = _p.Altura; bool c = _p.Completa;
            var p = new Parametros
            {
                Ret = Gpu.Inteiro, Uv = Gpu.Inteiro, Tam = new(w, h, im.W, im.H), A = _p.Bt601 ? new(0.299f, 0.114f, 0, 0) : new(0.2126f, 0.0722f, 0, 0),
                B = c ? new(1, 0, 0, 0) : new(219 / 255f, 16 / 255f, 0, 0), C = new(c ? 1 : 224 / 255f, 0, 0, 0),
            };
            _g.Alvo(y, w, h); _g.Pintar("PsY", p, im.Le);
            _g.Alvo(uv, w / 2, h / 2); _g.Pintar("PsUV", p, im.Le);
        }

        void Trazer(int i)
        {
            var (pts, chave, vezes) = _aCaminho.Dequeue(); int w = _p.Largura, h = _p.Altura;
            var q = ffmpeg.av_frame_alloc(); q->format = (int)_c->pix_fmt; q->width = w; q->height = h;
            Ff.Ok(ffmpeg.av_frame_get_buffer(q, 0), "memória do quadro");
            var m = _g.Ctx.Map(_ly[i], 0, MapMode.Read);
            for (int y = 0; y < h; y++) Buffer.MemoryCopy((byte*)m.DataPointer + (long)y * m.RowPitch, q->data[0] + (long)y * q->linesize[0], w, w);
            _g.Ctx.Unmap(_ly[i], 0);
            m = _g.Ctx.Map(_luv[i], 0, MapMode.Read);
            bool nv12 = _c->pix_fmt == AVPixelFormat.AV_PIX_FMT_NV12;
            for (int y = 0; y < h / 2; y++)
            {
                var de = (byte*)m.DataPointer + (long)y * m.RowPitch; var u = q->data[1] + (long)y * q->linesize[1];
                if (nv12) { Buffer.MemoryCopy(de, u, w, w); continue; }
                var v = q->data[2] + (long)y * q->linesize[2];
                for (int x = 0; x < w / 2; x++) { u[x] = de[x * 2]; v[x] = de[x * 2 + 1]; }
            }
            _g.Ctx.Unmap(_luv[i], 0);
            Mandar(q, pts, chave, vezes);
        }

        void Mandar(AVFrame* q, long pts, bool chave, int vezes)
        {
            q->color_range = _c->color_range; q->colorspace = _c->colorspace; q->color_primaries = _c->color_primaries; q->color_trc = _c->color_trc;
            for (int k = 0; k < vezes; k++)
            {
                var c = k == vezes - 1 ? q : ffmpeg.av_frame_clone(q);
                c->pts = pts + k; c->pict_type = chave && k == 0 ? AVPictureType.AV_PICTURE_TYPE_I : AVPictureType.AV_PICTURE_TYPE_NONE;
                if (!_fila.Por((IntPtr)c)) { ffmpeg.av_frame_free(&c); }
            }
        }

        /// <summary>Entrega o que ainda está a caminho, esvazia o codificador e espera. Depois disto nenhum pacote chega.</summary>
        public void Terminar()
        {
            if (_acabou) return;
            if (!_morreu) { int n = _aCaminho.Count; for (int k = n; k > 0; k--) Trazer((_roda - k + Espera * 2) % Espera); }
            _acabou = true; _fila.Acordar();
            if (_linha != null && !_linha.Join(8000)) Fala.Registro("o codificador não terminou a tempo");
        }

        void Rodar()
        {
            var p = ffmpeg.av_packet_alloc();
            try
            {
                while (true)
                {
                    if (!_fila.Tirar(out var x)) { if (_acabou) break; _fila.Tem.WaitOne(500); continue; }
                    var q = (AVFrame*)x; int r;
                    while ((r = ffmpeg.avcodec_send_frame(_c, q)) == ffmpeg.AVERROR(ffmpeg.EAGAIN)) if (Receber(p) == 0) Thread.Sleep(1);
                    ffmpeg.av_frame_free(&q);
                    Ff.Ok(r, "codificar");
                    Receber(p);
                }
                ffmpeg.avcodec_send_frame(_c, null); Receber(p);
            }
            catch (Exception ex) { Erro = ex.Message; Fala.Falha("codificador", ex); _morreu = true; }
            finally { ffmpeg.av_packet_free(&p); }
        }

        int Receber(AVPacket* p)
        {
            int n = 0, r;
            while ((r = ffmpeg.avcodec_receive_packet(_c, p)) >= 0)
            {
                n++; if (p->duration == 0) p->duration = 1;
                _sai((IntPtr)ffmpeg.av_packet_clone(p)); ffmpeg.av_packet_unref(p);
            }
            if (r != ffmpeg.AVERROR(ffmpeg.EAGAIN) && r != ffmpeg.AVERROR_EOF) Ff.Ok(r, "receber do codificador");
            return n;
        }

        void Soltar()
        {
            while (_fila.Tirar(out var x)) { var q = (AVFrame*)x; ffmpeg.av_frame_free(&q); }
            foreach (var v in _vistas.Values) { v.Y.Dispose(); v.Uv.Dispose(); }
            _vistas.Clear(); _y?.Dispose(); _uv?.Dispose();
            foreach (var t in _ly) t?.Dispose(); foreach (var t in _luv) t?.Dispose();
            if (_c != null) { var c = _c; ffmpeg.avcodec_free_context(&c); _c = null; }
            if (_quadros != null) { var b = _quadros; ffmpeg.av_buffer_unref(&b); _quadros = null; }
            if (_disp != null) { var b = _disp; ffmpeg.av_buffer_unref(&b); _disp = null; }
        }

        public void Dispose() { Terminar(); if (_linha == null || !_linha.IsAlive) Soltar(); }
    }
}
