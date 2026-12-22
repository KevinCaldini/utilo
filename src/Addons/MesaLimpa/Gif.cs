using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// GIF animado (o WPF só mostra o primeiro quadro). Os quadros são montados uma vez, já no tamanho da tela
    /// (no máximo), e trocados no tempo de cada um. Stop solta tudo: timer, quadros e o arquivo.
    /// </summary>
    sealed class GifPlayer
    {
        readonly List<(BitmapSource img, TimeSpan delay)> _frames = new();
        readonly Image _target;
        DispatcherTimer _t;
        int _i;

        GifPlayer(Image target) { _target = target; }

        /// <summary>Carrega e começa a tocar no Image. maxW: largura máxima dos quadros (economiza memória).</summary>
        public static GifPlayer Play(string path, Image target, int maxW)
        {
            var p = new GifPlayer(target);
            try { p.Load(path, maxW); }
            catch (Exception ex) { Shell.Log("gif: " + ex.Message); }
            if (p._frames.Count == 0) return null;
            target.Source = p._frames[0].img;
            if (p._frames.Count > 1)
            {
                p._t = new DispatcherTimer(DispatcherPriority.Render) { Interval = p._frames[0].delay };
                p._t.Tick += (_, __) => p.Next();
                p._t.Start();
            }
            return p;
        }

        void Next()
        {
            _i = (_i + 1) % _frames.Count;
            _target.Source = _frames[_i].img;
            _t.Interval = _frames[_i].delay;
        }

        void Load(string path, int maxW)
        {
            byte[] bytes = File.ReadAllBytes(path); // lido de uma vez: o arquivo não fica preso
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
            foreach (var f in dec.Frames)
            {
                var md = f.Metadata as BitmapMetadata;
                int left = Q(md, "/imgdesc/Left"), top = Q(md, "/imgdesc/Top"), delay = Q(md, "/grctlext/Delay"), disposal = Q(md, "/grctlext/Disposal");
                if (disposal == 3) { previous = new WriteableBitmap(canvas); previous.Freeze(); }
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                    dc.DrawImage(f, new Rect(left * k, top * k, f.PixelWidth * k, f.PixelHeight * k));
                canvas.Render(dv);
                var shot = new WriteableBitmap(canvas); shot.Freeze();
                _frames.Add((shot, TimeSpan.FromMilliseconds(Math.Max(20, (delay <= 1 ? 10 : delay) * 10))));
                if (disposal == 2)
                {
                    // volta ao fundo transparente na área deste quadro
                    var fresh = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                    var cut = new DrawingVisual();
                    using (var dc = cut.RenderOpen())
                    {
                        dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, w, h)), new RectangleGeometry(new Rect(left * k, top * k, f.PixelWidth * k, f.PixelHeight * k))));
                        dc.DrawImage(shot, new Rect(0, 0, w, h));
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

        public void Pausar(bool pausar)
        {
            if (pausar) _t?.Stop(); else _t?.Start();
        }

        public void Stop()
        {
            _t?.Stop(); _t = null;
            _target.Source = null;
            _frames.Clear();
        }
    }
}
