using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// Os quadros de um GIF, montados uma vez só numa linha própria e usados por todos os monitores (cada quadro é
    /// congelado, então pode ser mostrado em qualquer janela). Quem toca pode começar no primeiro quadro, com o resto
    /// ainda sendo montado. Dispose cancela a montagem e solta os quadros.
    /// </summary>
    sealed class GifQuadros : IDisposable
    {
        readonly object _lock = new();
        readonly List<(BitmapSource img, TimeSpan delay)> _frames = new();
        readonly CancellationTokenSource _cts = new();
        readonly TaskCompletionSource _primeiro = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool _fim;

        /// <summary>Termina quando há um quadro para mostrar, ou quando não vai haver (erro ou cancelado).</summary>
        public Task Primeiro => _primeiro.Task;

        /// <summary>maxW: largura máxima dos quadros (economiza memória).</summary>
        public GifQuadros(string path, int maxW)
        {
            var cancel = _cts.Token;
            var th = new Thread(() =>
            {
                try { Load(path, maxW, cancel); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Shell.Log("gif: " + ex.Message); }
                finally
                {
                    lock (_lock) _fim = true;
                    _primeiro.TrySetResult();
                    // desenhar fora da tela cria um Dispatcher nesta linha: sem encerrar, ele ficaria preso com a memória dele
                    Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();
                }
            }) { IsBackground = true, Name = "Utilo.TelaDeDescanso.Gif", Priority = ThreadPriority.BelowNormal };
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
        }

        /// <summary>O quadro i, se já estiver pronto. total: quantos existem até agora; fim: não vem mais nenhum.</summary>
        public bool Quadro(int i, out BitmapSource img, out TimeSpan delay, out int total, out bool fim)
        {
            lock (_lock)
            {
                total = _frames.Count; fim = _fim;
                bool ok = i >= 0 && i < total;
                (img, delay) = ok ? _frames[i] : (null, default);
                return ok;
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            lock (_lock) { _frames.Clear(); _fim = true; }
        }

        void Guardar(RenderTargetBitmap canvas, ref byte[] pixels, TimeSpan delay, CancellationToken cancel)
        {
            int stride = canvas.PixelWidth * 4;
            pixels ??= new byte[stride * canvas.PixelHeight];
            canvas.CopyPixels(pixels, stride, 0);
            var img = BitmapSource.Create(canvas.PixelWidth, canvas.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            img.Freeze();
            // dentro da trava: um Dispose no meio não deixa quadro para trás
            lock (_lock) { cancel.ThrowIfCancellationRequested(); _frames.Add((img, delay)); }
            _primeiro.TrySetResult();
        }

        void Load(string path, int maxW, CancellationToken cancel)
        {
            byte[] bytes = File.ReadAllBytes(path); // lido de uma vez: o arquivo não fica preso
            cancel.ThrowIfCancellationRequested();
            using var ms = new MemoryStream(bytes);
            var dec = new GifBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            int W = 0, H = 0;
            try
            {
                var meta = dec.Metadata as BitmapMetadata;
                W = Convert.ToInt32(meta?.GetQuery("/logscrdesc/Width") ?? 0);
                H = Convert.ToInt32(meta?.GetQuery("/logscrdesc/Height") ?? 0);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            if (W <= 0 || H <= 0) { W = dec.Frames[0].PixelWidth; H = dec.Frames[0].PixelHeight; }
            double k = Math.Min(1, maxW / (double)W);
            // muitos quadros grandes: diminui mais para não pesar na memória (até ~120 milhões de pixels no total)
            double budget = 120_000_000.0 / Math.Max(1, dec.Frames.Count);
            if (W * H * k * k > budget) k = Math.Sqrt(budget / (W * H));
            int w = Math.Max(1, (int)(W * k)), h = Math.Max(1, (int)(H * k));

            var canvas = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            BitmapSource previous = null;
            byte[] pixels = null; // o mesmo espaço para todos os quadros
            foreach (var f in dec.Frames)
            {
                cancel.ThrowIfCancellationRequested();
                var md = f.Metadata as BitmapMetadata;
                int left = Q(md, "/imgdesc/Left"), top = Q(md, "/imgdesc/Top"), delay = Q(md, "/grctlext/Delay"), disposal = Q(md, "/grctlext/Disposal");
                if (disposal == 3) { previous = new WriteableBitmap(canvas); previous.Freeze(); }
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                    dc.DrawImage(f, new Rect(left * k, top * k, f.PixelWidth * k, f.PixelHeight * k));
                canvas.Render(dv);
                Guardar(canvas, ref pixels, TimeSpan.FromMilliseconds(Math.Max(20, (delay <= 1 ? 10 : delay) * 10)), cancel);
                if (disposal == 2)
                {
                    // volta ao fundo transparente na área deste quadro
                    var fresh = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                    var cut = new DrawingVisual();
                    using (var dc = cut.RenderOpen())
                    {
                        dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, w, h)), new RectangleGeometry(new Rect(left * k, top * k, f.PixelWidth * k, f.PixelHeight * k))));
                        dc.DrawImage(canvas, new Rect(0, 0, w, h));
                        dc.Pop();
                    }
                    fresh.Render(cut);
                    canvas = fresh;
                }
                else if (disposal == 3 && previous != null)
                {
                    var back = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                    var dv2 = new DrawingVisual();
                    using (var dc = dv2.RenderOpen()) dc.DrawImage(previous, new Rect(0, 0, w, h));
                    back.Render(dv2);
                    canvas = back;
                }
            }
        }

        static int Q(BitmapMetadata m, string q)
        {
            try { var v = m?.GetQuery(q); return v == null ? 0 : Convert.ToInt32(v); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return 0; }
        }
    }

    /// <summary>
    /// Toca um GIF num monitor (o WPF só mostra o primeiro quadro), trocando os quadros compartilhados no tempo de cada um.
    /// Stop solta o timer e a imagem; os quadros são de quem os criou.
    /// </summary>
    sealed class GifPlayer
    {
        static readonly TimeSpan Espera = TimeSpan.FromMilliseconds(40);
        readonly GifQuadros _quadros;
        readonly Image _target;
        DispatcherTimer _t;
        int _i = -1;

        GifPlayer(GifQuadros quadros, Image target) { _quadros = quadros; _target = target; }

        /// <summary>Começa a tocar no Image com o que já estiver pronto.</summary>
        public static GifPlayer Play(GifQuadros quadros, Image target)
        {
            var p = new GifPlayer(quadros, target);
            p._t = new DispatcherTimer(DispatcherPriority.Render) { Interval = Espera };
            p._t.Tick += (_, __) => p.Next();
            p._t.Start();
            p.Next();
            return p;
        }

        void Next()
        {
            if (_quadros.Quadro(_i + 1, out var img, out var delay, out int total, out bool fim)) _i++;
            else if (!fim) { _t.Interval = Espera; return; }       // o próximo ainda está sendo montado: segura este
            else if (total > 1 && _quadros.Quadro(0, out img, out delay, out _, out _)) _i = 0;
            else { _t.Stop(); return; }                             // um quadro só (ou nenhum): nada para trocar
            _target.Source = img;
            _t.Interval = delay;
        }

        public void Pausar(bool pausar)
        {
            if (pausar) _t?.Stop(); else _t?.Start();
        }

        public void Stop()
        {
            _t?.Stop(); _t = null;
            _target.Source = null;
        }
    }
}
