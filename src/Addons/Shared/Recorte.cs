using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Utilo.Addons
{
    /// <summary>
    /// Janela de rolagem com respiro embaixo e recorte arredondado (usado no modelo da rolagem fina, OverlayScroll, e
    /// portanto em toda tela com rolagem). Antes o recorte arredondava só os cantos da área inteira, que fica rente às
    /// bordas da janela: os cartões, recuados 12 px pela margem da página, nunca chegavam nesses cantos e eram cortados
    /// retos embaixo — o efeito não aparecia em nenhum painel.
    ///
    /// Agora a área visível é um retângulo arredondado que acompanha o conteúdo de verdade:
    /// - nas laterais, recua a mesma margem que a página do conteúdo usa (lida do <c>Margin</c>/<c>Padding</c> dele);
    /// - embaixo, recua essa mesma medida (respiro igual ao das laterais);
    /// - os cantos têm o raio dos cartões (Tokens.Raio, 8), então o cartão que passa da borda some numa curva,
    ///   e o último cartão, no fim da rolagem, para exatamente no recorte, com o mesmo respiro das laterais.
    /// O recorte é refeito a cada mudança de tamanho (nada fixo) e a margem de baixo do conteúdo é ajustada sozinha para o
    /// fim da rolagem cair no recorte, sem que cada tela precise lembrar disso.
    ///
    /// Quando tudo cabe, não há recorte nenhum: a lista aparece inteira, com o respiro dela. O recorte só existe se há o que rolar.
    /// </summary>
    public sealed class RecorteArredondado : Decorator
    {
        public static readonly DependencyProperty RaioProperty =
            DependencyProperty.Register(nameof(Raio), typeof(double), typeof(RecorteArredondado),
                new FrameworkPropertyMetadata(8.0 /* Tokens.Raio */, FrameworkPropertyMetadataOptions.AffectsArrange));

        /// <summary>Raio dos cantos da área visível (o dos cartões).</summary>
        public double Raio { get => (double)GetValue(RaioProperty); set => SetValue(RaioProperty, value); }

        /// <summary>
        /// Posto na página que rola: a margem de cima dela também é respiro de dentro. O que rola some numa curva a essa distância da borda de cima, como já
        /// acontece embaixo, em vez de encostar no cabeçalho.
        /// </summary>
        public static readonly DependencyProperty EmCimaProperty = DependencyProperty.RegisterAttached("EmCima", typeof(bool), typeof(RecorteArredondado), new PropertyMetadata(false));
        public static bool GetEmCima(DependencyObject o) => (bool)o.GetValue(EmCimaProperty);
        public static void SetEmCima(DependencyObject o, bool v) => o.SetValue(EmCimaProperty, v);

        Size _tam;
        Thickness _recuo = new(-1);
        Geometry _forma;

        // só existe para receber o mouse no lugar do conteúdo enquanto ele rola (SmoothWheel)
        sealed class Tampa : FrameworkElement
        {
            protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        }
        Tampa _tampa;

        /// <summary>
        /// Rolando: o mouse para nesta tampa vazia e nenhum item troca de destaque. Um elemento só muda; desligar o conteúdo passaria por cada item dele.
        /// </summary>
        internal bool Tampado
        {
            set
            {
                if (_tampa == null)
                {
                    if (!value) return;
                    AddVisualChild(_tampa = new Tampa());
                    _tampa.Measure(RenderSize);
                    _tampa.Arrange(new Rect(RenderSize));
                }
                _tampa.IsHitTestVisible = value;
            }
        }

        protected override int VisualChildrenCount => base.VisualChildrenCount + (_tampa == null ? 0 : 1);
        protected override Visual GetVisualChild(int index) => _tampa != null && index == base.VisualChildrenCount ? _tampa : base.GetVisualChild(index);

        FrameworkElement _visto;
        ScrollViewer _dono;
        bool _rola;

        /// <summary>Passou a caber, ou deixou de caber: o recorte entra ou sai. No meio da rolagem só a posição muda, e nada acontece aqui.</summary>
        void Rolou(object sender, ScrollChangedEventArgs e)
        {
            if (e.OriginalSource == _dono && (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0) && _rola != _dono.ScrollableHeight > 0.5) InvalidateArrange();
        }

        protected override Size MeasureOverride(Size constraint)
        {
            if (_dono == null && TemplatedParent is ScrollViewer sv) { _dono = sv; sv.ScrollChanged += Rolou; }
            var c = Conteudo();
            if (c != _visto)
            {
                // os itens da página podem chegar depois (listas, páginas montadas aos poucos): reconfere quando ela muda de tamanho
                if (_visto != null) _visto.SizeChanged -= Mudou;
                _visto = c;
                if (c != null) c.SizeChanged += Mudou;
            }
            Ajustar();
            return base.MeasureOverride(constraint);
        }

        void Mudou(object sender, SizeChangedEventArgs e)
        {
            if (e.HeightChanged) Dispatcher.BeginInvoke(new Action(() => { Ajustar(); InvalidateArrange(); }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        protected override Size ArrangeOverride(Size arrangeSize)
        {
            var s = base.ArrangeOverride(arrangeSize);
            _tampa?.Arrange(new Rect(s));
            var r = Recuo();
            bool rola = _dono == null || _dono.ScrollableHeight > 0.5;
            if (!rola) { if (_rola || Clip != null) Clip = null; _rola = false; _forma = null; return s; }
            if (s != _tam || r != _recuo || !_rola || _forma == null)
            {
                _tam = s; _recuo = r; _rola = true;
                _forma = Forma(new Rect(r.Left, r.Top, s.Width - r.Left - r.Right, s.Height - r.Top - r.Bottom), Raio);
                Clip = _forma;
            }
            return s;
        }

        /// <summary>O que rola: o conteúdo do ScrollContentPresenter (a página, a lista).</summary>
        FrameworkElement Conteudo()
        {
            var c = (Child as ContentPresenter)?.Content as FrameworkElement;
            // página embrulhada num UserControl sem margem (ex.: editor das Notas): a margem que vale é a de dentro
            while (c is UserControl uc && uc.Margin.Left <= 0 && uc.Padding.Left <= 0 && uc.Content is FrameworkElement dentro) c = dentro;
            return c;
        }

        /// <summary>Margem lateral da página (Margin + Padding de uma Border que embrulha a página).</summary>
        static double Lado(FrameworkElement c, out bool porPadding)
        {
            porPadding = false;
            if (c == null) return 0;
            if (c.Margin.Left > 0) return c.Margin.Left;
            if (c is Border b && b.Padding.Left > 0) { porPadding = true; return b.Padding.Left; }
            return 0;
        }

        /// <summary>Recuo da área visível: laterais e embaixo iguais à margem da página; em cima, só com <see cref="EmCimaProperty"/>.</summary>
        Thickness Recuo()
        {
            var c = Conteudo();
            double l = Lado(c, out bool pad);
            if (l <= 0) return new Thickness(0);
            double r = pad ? ((Border)c).Padding.Right : c.Margin.Right;
            return new Thickness(l, GetEmCima(c) ? Math.Max(0, pad ? ((Border)c).Padding.Top : c.Margin.Top) : 0, Math.Max(0, r), l);
        }

        /// <summary>
        /// Faz o fim da rolagem cair no recorte: a margem de baixo da página vira (recuo − margem de baixo do último item),
        /// assim o último cartão termina exatamente onde a área visível termina, com o mesmo respiro das laterais.
        /// </summary>
        void Ajustar()
        {
            var c = Conteudo();
            double l = Lado(c, out bool pad);
            if (l <= 0) return;
            // uma camada só de respiro: a margem de baixo da página some no lugar do recuo do recorte, descontando a margem
            // de baixo do último cartão (6). Vale também para lista virtualizada (o painel rola sozinho e a margem do
            // ItemsPresenter fica parada): no fim, o último cartão para exatamente na borda arredondada do recorte
            double fim = Math.Max(0, l - Ultimo(c, pad));
            if (pad)
            {
                var b = (Border)c;
                if (Math.Abs(b.Padding.Bottom - fim) > 0.5) b.Padding = new Thickness(b.Padding.Left, b.Padding.Top, b.Padding.Right, fim);
            }
            else if (Math.Abs(c.Margin.Bottom - fim) > 0.5)
                c.Margin = new Thickness(c.Margin.Left, c.Margin.Top, c.Margin.Right, fim);
        }

        /// <summary>
        /// Quanto espaço vazio sobra embaixo do último item que aparece (margens e preenchimentos transparentes), descendo
        /// pela árvore até uma borda que desenha algo (o cartão). Os cartões têm 6 embaixo.
        /// </summary>
        static double Ultimo(FrameworkElement c, bool semPaddingProprio)
        {
            double t = Sobra(c, 0);
            // a Border que embrulha a página tem o Padding de baixo justamente como a margem que está sendo ajustada
            if (semPaddingProprio && c is Border b) t -= b.Padding.Bottom;
            return Math.Max(0, t);
        }

        static bool Desenha(Brush b) => b != null && !(b is SolidColorBrush s && s.Color.A == 0);

        /// <summary>Sobra de baixo dentro de <paramref name="el"/> (sem contar a margem do próprio el).</summary>
        static double Sobra(DependencyObject el, int nivel)
        {
            if (nivel > 10) return 0;
            if (el is Border b && (Desenha(b.Background) || (Desenha(b.BorderBrush) && b.BorderThickness.Bottom > 0))) return 0;
            if (el is Panel pn && Desenha(pn.Background)) return 0;
            // a linha em que se clica vai até o fim dela: parada é transparente, mas o fundo do mouse em cima ocupa tudo. Contar o respiro de dentro
            // dela como sobra encostava a última linha na borda, e o recorte comia o pé das letras
            if (el is Border { Background: not null, CornerRadius.BottomLeft: > 0 }) return 0;
            if (el is HoverBorder or System.Windows.Controls.Primitives.ButtonBase or ListBoxItem) return 0;
            double pad = el is Border bb ? bb.Padding.Bottom : el is Control k && !(el is ScrollViewer) ? k.Padding.Bottom : 0;
            int n = VisualTreeHelper.GetChildrenCount(el);
            if (n == 0) return 0;
            double melhor = double.MaxValue;
            bool pilha = el is StackPanel sp && sp.Orientation == Orientation.Vertical
                         || el is VirtualizingStackPanel vp && vp.Orientation == Orientation.Vertical;
            for (int i = n - 1; i >= 0; i--)
            {
                if (VisualTreeHelper.GetChild(el, i) is not FrameworkElement f || f.Visibility == Visibility.Collapsed) continue;
                double v = f.Margin.Bottom + Sobra(f, nivel + 1);
                if (pilha) { melhor = v; break; }          // numa pilha, o último é o de baixo
                melhor = Math.Min(melhor, v);              // sobrepostos (Grid): vale o que chega mais embaixo
            }
            return pad + (melhor == double.MaxValue ? 0 : melhor);
        }

        static Geometry Forma(Rect r, double raio)
        {
            if (r.Width <= 0 || r.Height <= 0) return null;
            raio = Math.Max(0, Math.Min(raio, Math.Min(r.Width, r.Height) / 2));
            var g = new RectangleGeometry(r, raio, raio);
            g.Freeze();
            return g;
        }
    }
}
