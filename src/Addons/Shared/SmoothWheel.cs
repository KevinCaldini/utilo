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
            // janela escondida ou fechada no meio da rolagem: para na hora e devolve os cliques ao conteúdo
            host.IsVisibleChanged += (_, __) => { if (!host.IsVisible) w.Stop(); };
            host.Unloaded += (_, __) => w.Stop();
            return w;
        }

        /// <summary>Marca um controle que usa a roda do mouse sozinho (roleta de horário...): a lista de fora não rola.</summary>
        public static readonly DependencyProperty OwnWheelProperty =
            DependencyProperty.RegisterAttached("OwnWheel", typeof(bool), typeof(SmoothWheel), new PropertyMetadata(false));
        public static void SetOwnWheel(DependencyObject d, bool v) => d.SetValue(OwnWheelProperty, v);

        /// <summary>Intervalo entre cliques da roda que ainda conta como o mesmo giro (ms).</summary>
        const double Continuidade = 450;

        void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Handled) return;
            // a rolagem anterior ficou sem quadros (janela escondida, desenho parado): recomeça do zero, sem deixar a lista
            // sem cliques nem a roda presa numa lista antiga
            if (_running && _clock.Elapsed.TotalMilliseconds - _lastMs > 250) Stop();
            // controle que usa a roda sozinho (seletor de min:seg): só fica com a roda quando a página NÃO está rolando.
            // No meio de um giro (a página andando ou parou há pouco), o seletor que passa debaixo do mouse não rouba a
            // roda: antes ele pegava os cliques seguintes, a página travava e o valor do seletor mudava sem querer
            bool continuando = _running || (DateTime.Now - LastWheel).TotalMilliseconds < Continuidade;
            if (!continuando)
                for (var d = e.OriginalSource as DependencyObject; d != null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                    if ((bool)d.GetValue(OwnWheelProperty)) return;
            // rolando agora (itens sem hover): a roda continua indo para a mesma lista
            var sv = _running && _semHover != null && _sv != null ? _sv : FindParent<ScrollViewer>(e.OriginalSource as DependencyObject);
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
                if (_sv != null && _sv != sv) { Place(_sv, Math.Round(_pos)); Destampar(); SoltarCache(); Rolagem.Parou(_sv); }
                _sv = sv; _target = _pos = sv.VerticalOffset;
            }
            Rolagem.Andou(sv);   // daqui até parar, hover sem transição e o conversor de tema espera (HoverBorder.cs)
            Cache(sv);
            Tampar(sv);
            // ~48 px por clique da roda (o mesmo passo do Windows com 3 linhas por clique)
            double step = e.Delta / 120.0 * 16 * Math.Max(1, SystemParameters.WheelScrollLines);
            _target = Math.Round(Math.Max(0, Math.Min(sv.ScrollableHeight, _target - step)));
            if (!_running)
            {
                _running = true;
                _clock.Restart();
                _lastMs = 0;
                // responde já neste clique (sem esperar o próximo quadro): um primeiro passo de ~1/3 do caminho
                _pos += (_target - _pos) * 0.3;
                Place(sv, _pos);
                CompositionTarget.Rendering += OnFrame;
            }
        }

        void OnFrame(object sender, EventArgs e)
        {
            // nenhuma exceção sai para o laço de desenho (pararia o desenho de todas as janelas do processo)
            try { Passo(); }
            catch (Exception ex) { Falha.Registrar(ex); Stop(); }
        }

        void Passo()
        {
            var sv = _sv;
            if (sv == null || !sv.IsVisible) { Stop(); return; }
            double now = _clock.Elapsed.TotalMilliseconds;
            double dt = Math.Min(50, Math.Max(1, now - _lastMs));
            _lastMs = now;
            Rolagem.Andou(sv);
            _quadros++; _soma += dt; _pior = Math.Max(_pior, dt);
            _target = Math.Min(_target, sv.ScrollableHeight);
            double diff = _target - _pos;
            if (Math.Abs(diff) < 0.05) { _pos = _target; Place(sv, _pos); Stop(); return; }
            // aproxima ~63% do caminho a cada 55 ms (desaceleração exponencial): acompanha a roda sem ficar para trás
            _pos += diff * (1 - Math.Exp(-dt / 55.0));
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
        /// <summary>
        /// Marca um conteúdo que se anima sozinho (miniaturas, ícones animados): ele NÃO vira imagem em cache, porque
        /// cada quadro da animação obrigaria a refazer a imagem da lista inteira (era o que deixava a rolagem lenta).
        /// </summary>
        public static readonly DependencyProperty NoCacheProperty =
            DependencyProperty.RegisterAttached("NoCache", typeof(bool), typeof(SmoothWheel), new PropertyMetadata(false));
        public static void SetNoCache(DependencyObject d, bool v) => d.SetValue(NoCacheProperty, v);

        void Cache(ScrollViewer sv)
        {
            if (sv.Content is not FrameworkElement el || el.CacheMode != null) return;
            if ((bool)el.GetValue(NoCacheProperty)) return;
            // lista virtualizada: quem anda são as linhas por dentro do conteúdo, que fica parado. A imagem mudaria inteira a cada
            // quadro, e refazê-la custa mais do que desenhar as linhas
            if (sv.CanContentScroll) return;
            if (el.ActualHeight > 6000) return; // muito comprido: a imagem ficaria grande demais
            double scale = 1;
            try { scale = VisualTreeHelper.GetDpi(_host).DpiScaleX; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            el.CacheMode = new BitmapCache(scale) { SnapsToDevicePixels = true };
            _cacheEl = el;
        }

        // a imagem em cache vale só enquanto a lista desliza: parada, o conteúdo volta a ser desenhado normalmente.
        // Uma imagem que ficava para sempre no conteúdo podia continuar mostrando a página antiga depois que ela era
        // refeita (ajustes do Clima: cliques nos controles novos, invisíveis, sobre a imagem velha) e ocupava memória
        // da placa em todo painel que já tinha rolado.
        FrameworkElement _cacheEl;

        void SoltarCache()
        {
            if (_cacheEl == null) return;
            if (_cacheEl.CacheMode is BitmapCache) _cacheEl.CacheMode = null;
            _cacheEl = null;
        }

        // enquanto rola, os itens sob o mouse não trocam de destaque: cada troca refaria a imagem da lista inteira em cache. Quem recebe o mouse
        // é uma tampa vazia por cima do conteúdo (RecorteArredondado): desligar o próprio conteúdo faz o WPF passar por cada elemento dele, no
        // começo e no fim de cada giro, e numa lista cheia o primeiro clique da roda chegava atrasado
        UIElement _semHover;
        RecorteArredondado _tampado;

        void Tampar(ScrollViewer sv)
        {
            if (_semHover != null || sv.Content is not UIElement c) return;
            _semHover = c;
            c.IsVisibleChanged += SoltarAoSumir;
            DependencyObject d = c;
            while (d != null && d != sv && d is not RecorteArredondado) d = VisualTreeHelper.GetParent(d);
            _tampado = d as RecorteArredondado;
            if (_tampado != null) _tampado.Tampado = true; else c.IsHitTestVisible = false;
        }

        void Destampar()
        {
            if (_semHover == null) return;
            _semHover.IsVisibleChanged -= SoltarAoSumir;
            if (_tampado != null) _tampado.Tampado = false; else _semHover.IsHitTestVisible = true;
            _semHover = null; _tampado = null;
        }

        void SoltarAoSumir(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is UIElement u && !u.IsVisible) Stop();
        }

        void Stop()
        {
            _running = false;
            CompositionTarget.Rendering -= OnFrame;
            Destampar();
            SoltarCache();
            Rolagem.Parou(_sv);
            Anotar();
        }

        // quanto demorou cada quadro deste giro. Vai para o registro o primeiro giro de verdade de cada extensão e, no máximo um por minuto, os que
        // engasgarem: é por aí que se confere, no PC de quem usa, se a rolagem piorou de uma versão para outra
        int _quadros;
        double _soma, _pior;
        static bool _primeiro;
        static DateTime _anotou;

        void Anotar()
        {
            int n = _quadros; double meio = _soma / Math.Max(1, n), pior = _pior;
            _quadros = 0; _soma = _pior = 0;
            if (n < 15 || _primeiro && (meio < 20 && pior < 45 || (DateTime.Now - _anotou).TotalSeconds < 60)) return;
            _primeiro = true; _anotou = DateTime.Now;
            RegistroDisco.Escrever(typeof(SmoothWheel).Assembly.GetName().Name, $"rolagem: {n} quadros, {meio:0.0} ms cada, o pior {pior:0} ms ({(_host as Window)?.Title ?? _host.GetType().Name}, desenho {RenderCapability.Tier >> 16})");
        }

        static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null && d is not T) d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as T;
        }
    }
}
