using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FFmpeg.AutoGen;

namespace Utilo.Addons.Record
{
    /// <summary>Os últimos segundos, já codificados, na memória. Nada vai para o disco até a pessoa pedir.</summary>
    sealed unsafe class Replay : IDisposable
    {
        readonly IReadOnlyList<Fluxo> _fluxos; readonly int _fps; readonly long _limite; readonly double _seg;
        readonly Queue<(IntPtr P, int F)> _q = new(); readonly Queue<long> _chaves = new(); long _bytes, _ultimo;
        bool _solto;

        public Replay(IReadOnlyList<Fluxo> f, int fps, int seg, double ramGB) { _fluxos = f; _fps = fps; _seg = seg; _limite = (long)(Math.Clamp(ramGB / 8, 0.25, 1.5) * 1073741824); }
        public long Bytes { get { lock (_q) return _bytes; } }
        public double Segundos { get { lock (_q) return _chaves.Count == 0 ? 0 : Math.Min(_seg, (_ultimo - _chaves.Peek()) / (double)_fps); } }

        public void Por(int f, AVPacket* p)
        {
            lock (_q)
            {
                if (_solto) return;
                bool chave = f == 0 && (p->flags & ffmpeg.AV_PKT_FLAG_KEY) != 0;
                if (_chaves.Count == 0 && !chave) return;
                if (chave) _chaves.Enqueue(p->pts); if (f == 0) _ultimo = p->pts;
                var c = ffmpeg.av_packet_clone(p); if (c == null) return;
                _q.Enqueue(((IntPtr)c, f)); _bytes += c->size;
                // some o grupo mais velho quando o seguinte já cobre o tempo pedido, ou quando a memória passa do teto
                while (_chaves.Count > 1 && (Segunda() <= _ultimo - _seg * _fps || _bytes > _limite))
                {
                    _chaves.Dequeue(); long ate = _chaves.Peek();
                    while (_q.TryPeek(out var x) && !(x.F == 0 && ((AVPacket*)x.P)->pts >= ate)) { _q.Dequeue(); var v = (AVPacket*)x.P; _bytes -= v->size; ffmpeg.av_packet_free(&v); }
                }
            }
        }

        long Segunda() { int i = 0; foreach (var c in _chaves) if (i++ == 1) return c; return long.MaxValue; }

        /// <summary>Escreve o que há na memória num arquivo novo, fora da linha de quem chamou.</summary>
        public bool Salvar(string mkv, Action<Arquivo> pronto)
        {
            var copia = new List<(IntPtr P, int F)>(); long ini;
            lock (_q)
            {
                if (_chaves.Count == 0 || _ultimo - _chaves.Peek() < _fps / 2) return false;
                ini = _chaves.Peek(); foreach (var (p, f) in _q) copia.Add(((IntPtr)ffmpeg.av_packet_clone((AVPacket*)p), f));
            }
            Task.Run(() =>
            {
                var a = new Arquivo(mkv, _fluxos, _fps, ini, pronto, semLimite: true);
                foreach (var (x, f) in copia) { var p = (AVPacket*)x; a.Por(f, p); ffmpeg.av_packet_free(&p); }
                a.Secou();
            });
            return true;
        }

        public void Dispose() { lock (_q) { _solto = true; while (_q.TryDequeue(out var x)) { var p = (AVPacket*)x.P; ffmpeg.av_packet_free(&p); } _chaves.Clear(); _bytes = 0; } }
    }

    /// <summary>
    /// Os codificadores ligados e quem recebe o que sai deles: o arquivo da gravação, os que ainda estão fechando e o replay. Gravação e replay
    /// dividem os mesmos codificadores, então ligar os dois não custa o dobro.
    /// </summary>
    sealed unsafe class Sessao : IDisposable
    {
        public readonly Plano Plano; public readonly CodificadorDeVideo Video; public readonly Mistura Som;
        public readonly double T0; public readonly List<Fluxo> Fluxos = new();
        public long Proximo;        // o próximo quadro
        public Replay Replay; public Arquivo Atual; public bool Pausada;
        public int Parte = 1; public double SegundosAntes; public long BytesAntes, Perdidos, Repetidos;
        public bool PedirChave = true;
        readonly object _vez = new(); readonly List<Arquivo> _fechando = new();

        public Sessao(Gpu g, Plano p, bool separadas, int kbps, Func<FonteDeSom> mic, Func<FonteDeSom> som)
        {
            Plano = p;
            Video = new CodificadorDeVideo(g, p, x => Receber(0, x));
            try
            {
                T0 = Relogio.Segundos + 0.02;
                Som = new Mistura(T0, separadas, kbps, mic, som, (i, x) => Receber(i + 1, x));
                Fluxos.Add(new Fluxo(Video.Codigo, null));
                var nomes = new[] { "Mixagem", "Microfone", "Som do PC" };
                for (int i = 0; i < Som.Trilhas; i++) Fluxos.Add(new Fluxo(Som.Codigo(i), Som.Trilhas > 1 ? nomes[i] : null));
                Som.Comecar();
            }
            catch { Som?.Dispose(); Video.Dispose(); throw; }
        }

        void Receber(int f, IntPtr x)
        {
            var p = (AVPacket*)x;
            lock (_vez)
            {
                Atual?.Por(f, p); Replay?.Por(f, p);
                for (int i = _fechando.Count - 1; i >= 0; i--) _fechando[i].Por(f, p);
            }
            ffmpeg.av_packet_free(&p);
        }

        public void Por(Action a) { lock (_vez) a(); }

        public void Abrir(string mkv, Action<Arquivo> pronto) { lock (_vez) Atual = new Arquivo(mkv, Fluxos, Plano.Fps, Proximo, pronto); PedirChave = true; }

        /// <summary>O arquivo da vez para neste quadro; ele continua recebendo o som que falta chegar.</summary>
        public void Fechar()
        {
            lock (_vez) { if (Atual == null) return; Atual.Fechar(Proximo); _fechando.Add(Atual); Atual = null; }
        }

        public void Largar(Arquivo a) { lock (_vez) _fechando.Remove(a); }

        bool _solta;
        public void Dispose()
        {
            if (_solta) return; _solta = true;
            Video.Terminar(); Som.Terminar(Proximo / (double)Plano.Fps + 0.05);
            List<Arquivo> fim; lock (_vez) { if (Atual != null) { Atual.Fechar(Proximo); _fechando.Add(Atual); Atual = null; } fim = new(_fechando); }
            foreach (var a in fim) a.Secou();
            foreach (var a in fim) a.Esperar();
            Replay?.Dispose(); Som.Dispose(); Video.Dispose();
        }
    }
}
