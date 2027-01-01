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
    /// rápida no começo e freando no fim. O passo é pelo tempo real entre os quadros do monitor (60, 120, 144 Hz…), e a fração de pixel também
    /// anda: em pixels inteiros, a freada do fim vinha aos degraus. Parada, a lista fica sempre num pixel inteiro, com a letra nítida. Funciona
    /// sem precisar clicar antes: basta o mouse estar em cima.
    ///
    /// O conteúdo NÃO vira imagem (BitmapCache) para rolar. Era assim, e a cada giro a placa pintava a página inteira numa imagem antes do
    /// primeiro quadro, também o que estava fora da vista, e a pintava de novo ao soltá-la no fim: uns 30 ms parados no começo e no fim de cada
    /// giro, quatro a cinco quadros perdidos num monitor de 144 Hz. Era a rolagem "travada" de todos os menus.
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
                if (_sv != null && _sv != sv) { Assentar(_sv, _pos); Destampar(); Rolagem.Parou(_sv); }
                _sv = sv; _target = _pos = sv.VerticalOffset;
            }
            Rolagem.Andou(sv);   // daqui até parar, hover sem transição e o conversor de tema espera (HoverBorder.cs)
            Tampar(sv);
            // ~48 px por clique da roda (o mesmo passo do Windows com 3 linhas por clique)
            double step = e.Delta / 120.0 * 16 * Math.Max(1, SystemParameters.WheelScrollLines);
            // sem arredondar o destino: o touchpad manda passos de menos de 1 px, e eles sumiam um por um
            _target = Math.Max(0, Math.Min(sv.ScrollableHeight, _target - step));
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
            double passou = now - _lastMs, dt = Math.Min(50, Math.Max(1, passou));
            _lastMs = now;
            Rolagem.Andou(sv);
            _quadros++; _soma += passou; _pior = Math.Max(_pior, passou);
            _target = Math.Min(_target, sv.ScrollableHeight);
            double diff = _target - _pos;
            if (Math.Abs(diff) < 0.3) { _pos = _target; Stop(); return; }
            // aproxima ~63% do caminho a cada 45 ms (desaceleração exponencial): acompanha a roda sem ficar para trás
            _pos += diff * (1 - Math.Exp(-dt / 45.0));
            Place(sv, _pos);
        }

        /// <summary>No meio do caminho: o pixel inteiro é a posição da lista, e a fração é um deslocamento do conteúdo, que não refaz o layout.</summary>
        static void Place(ScrollViewer sv, double pos)
        {
            double e = VisualTreeHelper.GetDpi(sv).DpiScaleY, inteiro = Math.Floor(pos * e) / e;
            sv.ScrollToVerticalOffset(inteiro);
            if (sv.Content is not UIElement el) return;
            if (el.RenderTransform is not TranslateTransform t || t.IsFrozen) el.RenderTransform = t = new TranslateTransform();
            t.Y = inteiro - pos;
        }

        /// <summary>Parou: um pixel inteiro, sem sobra nenhuma no deslocamento.</summary>
        static void Assentar(ScrollViewer sv, double pos)
        {
            double e = VisualTreeHelper.GetDpi(sv).DpiScaleY;
            sv.ScrollToVerticalOffset(Math.Round(pos * e) / e);
            if (sv.Content is UIElement { RenderTransform: TranslateTransform { IsFrozen: false } t }) t.Y = 0;
        }

        // enquanto rola, os itens sob o mouse não trocam de destaque: seria uma animação de cor por linha que passa. Quem recebe o mouse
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
            if (_running && _sv != null) Assentar(_sv, _pos);
            _running = false;
            CompositionTarget.Rendering -= OnFrame;
            Destampar();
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
            if (n < 15 || _primeiro && (meio < 20 && pior < 28 || (DateTime.Now - _anotou).TotalSeconds < 60)) return;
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
