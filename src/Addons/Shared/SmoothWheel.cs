using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons
{
    /// <summary>
    /// Rolagem suave padrão (a mesma do Vitals): cada clique da roda soma ~48 px ao destino e a lista desliza até lá,
    /// rápida no começo e freando no fim. O passo é pelo tempo real entre os quadros; a lista anda em pixels inteiros e a
    /// fração que sobra vai num deslocamento fino do conteúdo (em cache na placa de vídeo), então o fim da freada é contínuo.
    /// Funciona sem precisar clicar antes: basta o mouse estar em cima.
    /// </summary>
    public sealed class SmoothWheel
    {
        ScrollViewer _sv;
        double _target, _pos;
        bool _running;
        readonly Stopwatch _clock = new();
        double _lastMs;
        readonly FrameworkElement _host;

        /// <summary>Última vez que a roda girou (para quem atualiza a tela sozinho esperar a rolagem acabar).</summary>
        public static DateTime LastWheel { get; private set; } = DateTime.MinValue;

        SmoothWheel(FrameworkElement host) { _host = host; }

        public static SmoothWheel Attach(FrameworkElement host)
        {
            var w = new SmoothWheel(host);
            host.PreviewMouseWheel += w.OnWheel;
            return w;
        }

        /// <summary>Marca um controle que usa a roda do mouse sozinho (roleta de horário...): a lista de fora não rola.</summary>
        public static readonly DependencyProperty OwnWheelProperty =
            DependencyProperty.RegisterAttached("OwnWheel", typeof(bool), typeof(SmoothWheel), new PropertyMetadata(false));
        public static void SetOwnWheel(DependencyObject d, bool v) => d.SetValue(OwnWheelProperty, v);

        void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Handled) return;
            for (var d = e.OriginalSource as DependencyObject; d != null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if ((bool)d.GetValue(OwnWheelProperty)) return;
            var sv = FindParent<ScrollViewer>(e.OriginalSource as DependencyObject);
            // lista interna que já chegou no fim: a roda passa para a lista de fora
            while (sv != null && sv.ScrollableHeight > 0 &&
                   ((e.Delta > 0 && sv.VerticalOffset <= 0) || (e.Delta < 0 && sv.VerticalOffset >= sv.ScrollableHeight)) &&
                   FindParent<ScrollViewer>(VisualTreeHelper.GetParent(sv)) is ScrollViewer outer)
                sv = outer;
            while (sv != null && sv.ScrollableHeight <= 0)
                sv = FindParent<ScrollViewer>(VisualTreeHelper.GetParent(sv));
            if (sv == null) return;
            e.Handled = true;
            LastWheel = DateTime.Now;
            if (sv != _sv || !_running)
            {
                if (_sv != null && _sv != sv) Place(_sv, Math.Round(_pos));
                _sv = sv; _target = _pos = sv.VerticalOffset;
            }
            Cache(sv);
            // ~48 px por clique da roda (o mesmo passo do Windows com 3 linhas por clique)
            double step = e.Delta / 120.0 * 16 * Math.Max(1, SystemParameters.WheelScrollLines);
            _target = Math.Round(Math.Max(0, Math.Min(sv.ScrollableHeight, _target - step)));
            if (!_running)
            {
                _running = true;
                _clock.Restart();
                _lastMs = 0;
                CompositionTarget.Rendering += OnFrame;
            }
        }

        void OnFrame(object sender, EventArgs e)
        {
            var sv = _sv;
            if (sv == null || !sv.IsVisible) { Stop(); return; }
            double now = _clock.Elapsed.TotalMilliseconds;
            double dt = Math.Min(50, Math.Max(1, now - _lastMs));
            _lastMs = now;
            _target = Math.Min(_target, sv.ScrollableHeight);
            double diff = _target - _pos;
            if (Math.Abs(diff) < 0.05) { _pos = _target; Place(sv, _pos); Stop(); return; }
            // aproxima ~63% do caminho a cada 90 ms (desaceleração exponencial)
            _pos += diff * (1 - Math.Exp(-dt / 90.0));
            Place(sv, _pos);
        }

        static void Place(ScrollViewer sv, double pos)
        {
            double whole = Math.Floor(pos);
            sv.ScrollToVerticalOffset(whole);
            if (sv.Content is UIElement el)
            {
                if (el.RenderTransform is not TranslateTransform tt) el.RenderTransform = tt = new TranslateTransform();
                tt.Y = -(pos - whole);
            }
        }

        // o conteúdo vira uma imagem pronta na placa de vídeo: rolar só move a imagem, sem redesenhar tudo a cada quadro
        void Cache(ScrollViewer sv)
        {
            if (sv.Content is not FrameworkElement el || el.CacheMode != null) return;
            if (el.ActualHeight > 6000) return; // muito comprido: a imagem ficaria grande demais
            double scale = 1;
            try { scale = VisualTreeHelper.GetDpi(_host).DpiScaleX; } catch { }
            el.CacheMode = new BitmapCache(scale) { SnapsToDevicePixels = true };
        }

        void Stop()
        {
            _running = false;
            CompositionTarget.Rendering -= OnFrame;
        }

        static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null && d is not T) d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as T;
        }
    }
}
