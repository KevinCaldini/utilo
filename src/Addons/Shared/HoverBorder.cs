using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons
{
    /// <summary>
    /// Borda cujo fundo muda sempre em transição suave (~150 ms, desacelerando), entrando e saindo do hover, do
    /// pressionado ou do selecionado. Os gatilhos do modelo continuam trocando o Background como sempre; a borda
    /// troca essa cor por um pincel próprio que anima da cor atual até a nova. Um pincel só por borda, reaproveitado
    /// (nada é criado a cada passagem do mouse além da animação).
    /// </summary>
    public class HoverBorder : Border
    {
        SolidColorBrush _brush;

        // Cor que vem de um recurso (as Bordas e as cores do Utilo Sound): o pincel animado posto por cima dela com SetCurrentValue ficava lá quando
        // o tema trocava o recurso, e o contorno continuava na cor do tema antigo. Nestas a animação entra na leitura do valor, que o WPF refaz a cada troca
        sealed class Lida { public SolidColorBrush Alvo, Meu; }
        Lida _risco, _fundo;

        static HoverBorder()
        {
            BorderBrushProperty.OverrideMetadata(typeof(HoverBorder), new FrameworkPropertyMetadata(null, (d, v) => ((HoverBorder)d).Ler(((HoverBorder)d)._risco, v)));
            BackgroundProperty.OverrideMetadata(typeof(HoverBorder), new FrameworkPropertyMetadata(null, (d, v) => ((HoverBorder)d).Ler(((HoverBorder)d)._fundo, v)));
        }

        object Ler(Lida l, object valor)
        {
            if (l == null || valor is not SolidColorBrush alvo || ReferenceEquals(alvo, l.Meu)) return valor;
            if (ReferenceEquals(alvo, l.Alvo)) return l.Meu;
            // um pincel novo a cada cor: é o que avisa quem acompanha a propriedade (AddonTheme)
            var meu = Hover.Animar(l.Meu == null ? null : new SolidColorBrush(l.Meu.Color), alvo.Color, IsLoaded);
            Hover.Pedido(meu, alvo);
            l.Alvo = alvo;
            return l.Meu = meu;
        }

        /// <summary>Anima também a cor da borda: o hover que clareia só o contorno (cartões, gavetas e camadas do Utilo PDF).</summary>
        public bool AnimaBorda { get => _risco != null; set { _risco = value ? new Lida() : null; CoerceValue(BorderBrushProperty); } }

        /// <summary>O fundo é um recurso (<c>Cores.Pintar</c>), que troca com o tema.</summary>
        public bool FundoPorRecurso { get => _fundo != null; set { _fundo = value ? new Lida() : null; CoerceValue(BackgroundProperty); } }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == BackgroundProperty && _fundo == null) Passar(e, ref _brush);
        }

        void Passar(DependencyPropertyChangedEventArgs e, ref SolidColorBrush meu)
        {
            if (e.NewValue is not SolidColorBrush novo || ReferenceEquals(novo, meu)) return;
            // no tema claro o Utilo já trocou esta cor pela clara, dentro do próprio aviso de mudança: vale a dela
            if (!ReferenceEquals(GetValue(e.Property), novo)) return;
            meu = Hover.Animar(meu ?? (e.OldValue is SolidColorBrush v ? new SolidColorBrush(v.Color) : null), novo.Color, IsLoaded);
            Hover.Pedido(meu, novo);
            SetCurrentValue(e.Property, meu);
        }
    }

    /// <summary>Transição suave de cor de fundo para quem troca o Background no código (MouseEnter/MouseLeave).</summary>
    public static class Hover
    {
        public static readonly Duration Duracao = new(TimeSpan.FromMilliseconds(150));
        static readonly IEasingFunction Ease = Congelar(new CubicEase { EasingMode = EasingMode.EaseOut });
        static readonly DependencyProperty PincelProperty =
            DependencyProperty.RegisterAttached("Pincel", typeof(SolidColorBrush), typeof(Hover), new PropertyMetadata(null));

        static IEasingFunction Congelar(CubicEase e) { e.Freeze(); return e; }

        /// <summary>
        /// Rolagem suave andando (SmoothWheel): o item que perde o mouse troca de cor direto. Uma transição ali animaria
        /// por 150 ms dentro da imagem em cache da lista, obrigando a placa a refazer a lista inteira a cada quadro (era o
        /// tranco no começo de cada giro da roda).
        /// </summary>
        public static bool Pausado => Rolagem.Atual != null;

        /// <summary>Anima o pincel (criado na primeira vez) da cor que mostra agora até "para".</summary>
        internal static SolidColorBrush Animar(SolidColorBrush b, Color para, bool animar)
        {
            if (b == null) return new SolidColorBrush(para);
            var atual = b.Color; // valor animado neste instante
            b.BeginAnimation(SolidColorBrush.ColorProperty, null);
            b.Color = atual;
            if (!animar || Pausado || atual == para) { b.Color = para; return b; }
            b.BeginAnimation(SolidColorBrush.ColorProperty, new Transicao { De = atual, Ate = para, Duration = Duracao, Curva = Ease });
            return b;
        }

        // o Utilo converte as cores das extensões no tema claro (AddonTheme) e precisa saber que cor foi pedida: a do pincel animado muda no
        // caminho, e guardá-la como a original deixava botões com o azul do tema claro depois de voltar ao escuro. Um só para o processo
        const string ChavePedidos = "Utilo.Hover.Pedidos", ChaveCor = "Utilo.Hover.Cor";
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Brush, Brush> Pedidos = Um();
        static System.Runtime.CompilerServices.ConditionalWeakTable<Brush, Brush> Um()
        {
            var d = AppDomain.CurrentDomain;
            lock (typeof(AppDomain))
            {
                if (d.GetData(ChavePedidos) is not System.Runtime.CompilerServices.ConditionalWeakTable<Brush, Brush> t) d.SetData(ChavePedidos, t = new());
                return t;
            }
        }

        internal static void Pedido(SolidColorBrush animado, Brush cor) => Pedidos.AddOrUpdate(animado, cor);
        /// <summary>A cor que foi pedida a um pincel animado; os outros pincéis, eles mesmos.</summary>
        internal static Brush Fonte(Brush b) => b != null && Pedidos.TryGetValue(b, out var cor) ? cor : b;
        /// <summary>Quem converte as cores de <see cref="Fundo"/> no tema claro (só o Utilo define).</summary>
        internal static void Converter(Func<DependencyObject, DependencyProperty, SolidColorBrush, SolidColorBrush> por) => AppDomain.CurrentDomain.SetData(ChaveCor, por);

        /// <summary>
        /// Troca a cor de um texto pelo código. Sem isto, no tema claro a cor nova ficaria sem converter: a varredura do Utilo não volta a um elemento
        /// que já passou por ela.
        /// </summary>
        public static void Texto(TextBlock t, Brush cor)
        {
            if (cor is SolidColorBrush c && AppDomain.CurrentDomain.GetData(ChaveCor) is Func<DependencyObject, DependencyProperty, SolidColorBrush, SolidColorBrush> converter) cor = converter(t, TextBlock.ForegroundProperty, c);
            t.Foreground = cor;
        }

        /// <summary>Troca o fundo de um elemento (Border, Panel ou Control) com a transição suave.</summary>
        public static void Fundo(FrameworkElement el, Brush alvo)
        {
            DependencyProperty p = el switch
            {
                Border => Border.BackgroundProperty,
                Panel => Panel.BackgroundProperty,
                Control => Control.BackgroundProperty,
                _ => null,
            };
            if (p == null) return;
            if (alvo is not SolidColorBrush to) { el.SetValue(p, alvo); return; }
            if (AppDomain.CurrentDomain.GetData(ChaveCor) is Func<DependencyObject, DependencyProperty, SolidColorBrush, SolidColorBrush> cor) to = cor(el, p, to);
            var b = (SolidColorBrush)el.GetValue(PincelProperty);
            if (b == null || !ReferenceEquals(el.GetValue(p), b))
            {
                var cur = el.GetValue(p) as SolidColorBrush;
                b = new SolidColorBrush(cur?.Color ?? Color.FromArgb(0, to.Color.R, to.Color.G, to.Color.B));
                el.SetValue(PincelProperty, b);
                Pedido(b, to);
                el.SetValue(p, b);
            }
            Pedido(b, to);
            Animar(b, to.Color, el.IsLoaded);
        }
    }

    /// <summary>
    /// Que lista está rolando agora, no processo inteiro (cada extensão tem a própria cópia destas classes, mas todas leem o mesmo estado). Rolar
    /// refaz o layout a cada quadro, e o WPF avisa disso todas as janelas: quem faz trabalho nesse aviso (o conversor de tema) olha aqui e deixa para o fim.
    /// </summary>
    public static class Rolagem
    {
        const string Chave = "Utilo.Rolagem";
        static readonly object[] Estado = Um();     // a lista, a hora do último quadro dela e o que fazer quando ela para
        static object[] Um()
        {
            var d = AppDomain.CurrentDomain;
            lock (typeof(AppDomain))
            {
                if (d.GetData(Chave) is not object[] e) d.SetData(Chave, e = new object[] { null, new long[1], null });
                return e;
            }
        }

        /// <summary>A lista que está rolando, ou nada. Sem quadro há 300 ms ela não conta mais: um desenho parado não pode prender ninguém.</summary>
        public static ScrollViewer Atual => Estado[0] is ScrollViewer s && Environment.TickCount64 - ((long[])Estado[1])[0] < 300 ? s : null;

        internal static void Andou(ScrollViewer s) { ((long[])Estado[1])[0] = Environment.TickCount64; Estado[0] = s; }

        internal static void Parou(ScrollViewer s)
        {
            if (s == null || !ReferenceEquals(Estado[0], s)) return;
            Estado[0] = null;
            (Estado[2] as Action)?.Invoke();
        }

        /// <summary>O que fazer quando uma lista para de rolar (só o Utilo define).</summary>
        internal static void AoParar(Action fazer) => Estado[2] = fazer;
    }

    /// <summary>
    /// De uma cor a outra passando pelo que se vê, com a transparência na conta. A ColorAnimation do WPF mistura os canais sem ela: de um branco
    /// quase transparente para um cinza escuro sólido, o meio do caminho é um clarão (era a piscada das caixas de texto ao ganhar o foco).
    /// </summary>
    sealed class Transicao : ColorAnimationBase
    {
        public static readonly DependencyProperty DeProperty = DependencyProperty.Register(nameof(De), typeof(Color), typeof(Transicao));
        public static readonly DependencyProperty AteProperty = DependencyProperty.Register(nameof(Ate), typeof(Color), typeof(Transicao));
        public static readonly DependencyProperty CurvaProperty = DependencyProperty.Register(nameof(Curva), typeof(IEasingFunction), typeof(Transicao));
        public Color De { get => (Color)GetValue(DeProperty); set => SetValue(DeProperty, value); }
        public Color Ate { get => (Color)GetValue(AteProperty); set => SetValue(AteProperty, value); }
        public IEasingFunction Curva { get => (IEasingFunction)GetValue(CurvaProperty); set => SetValue(CurvaProperty, value); }

        protected override Freezable CreateInstanceCore() => new Transicao();
        protected override Color GetCurrentValueCore(Color origem, Color destino, AnimationClock relogio) => Meio(De, Ate, Curva?.Ease(relogio.CurrentProgress ?? 0) ?? relogio.CurrentProgress ?? 0);

        internal static Color Meio(Color a, Color b, double t)
        {
            if (t <= 0) return a; if (t >= 1) return b;
            double alfa = a.A + (b.A - a.A) * t; if (alfa < 0.5) return Color.FromArgb(0, b.R, b.G, b.B);
            byte C(byte x, byte y) => (byte)Math.Clamp(Math.Round((x * a.A * (1 - t) + y * b.A * t) / alfa), 0, 255);
            return Color.FromArgb((byte)Math.Round(alfa), C(a.R, b.R), C(a.G, b.G), C(a.B, b.B));
        }
    }

    /// <summary>
    /// As gotas do ícone do Clima na Tela: paradas em repouso; ao entrar com o mouse (no ícone ou no que é clicável
    /// em volta dele: card, botão, linha), caem UMA vez, rápidas, cada uma um instante depois da outra, e voltam ao
    /// desenho parado (~430 ms no total, no ritmo dos gestos dos outros ícones). Ficar com o mouse parado em cima não
    /// repete; só uma entrada nova toca de novo. Fora do gesto, nenhuma animação roda.
    /// </summary>
    public static class NeveNoIcone
    {
        // gotas: caem reto para baixo e somem perto do fim; depois reaparecem no lugar, sem se mexer
        const double Queda = 3.2, AtrasoGotas = 80, EntreGotas = 70, Cair = 260, Reaparecer = 150;
        // nuvem: balança de leve para os lados (só X), assentando no lugar
        static readonly (double t, double x)[] Balanco = { (0, 0), (140, -1.0), (300, 0.9), (450, -0.5), (580, 0.2), (680, 0) };

        static KeyTime Ms(double ms) => KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms));

        /// <summary>Liga a animação do ícone do Clima: uma vez a cada entrada do mouse, a nuvem balança para os lados e as
        /// gotas caem. Nada roda parado: só animações de uma vez (FillBehavior.Stop), sem loop.</summary>
        public static void Ligar(FrameworkElement icone, System.Collections.Generic.IList<UIElement> flocos, System.Collections.Generic.IList<UIElement> nuvem = null)
        {
            var moves = new TranslateTransform[flocos.Count];
            for (int i = 0; i < flocos.Count; i++) { moves[i] = new TranslateTransform(); flocos[i].RenderTransform = moves[i]; }
            var lado = new TranslateTransform();
            if (nuvem != null) foreach (var n in nuvem) n.RenderTransform = lado;
            bool tocando = false;
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn }; ease.Freeze();
            var suave = new SineEase { EasingMode = EasingMode.EaseInOut }; suave.Freeze();
            void Tocar()
            {
                if (tocando || !icone.IsVisible) return;
                tocando = true;
                double fim = 0;
                if (nuvem != null && nuvem.Count > 0)
                {
                    var x = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                    foreach (var (t, v) in Balanco) x.KeyFrames.Add(new EasingDoubleKeyFrame(v, Ms(t), suave));
                    x.Freeze();
                    lado.BeginAnimation(TranslateTransform.XProperty, x);
                    fim = Balanco[^1].t;
                }
                for (int i = 0; i < flocos.Count; i++)
                {
                    double d = AtrasoGotas + i * EntreGotas; // uma gota depois da outra
                    double chao = d + Cair, volta = chao + Reaparecer;
                    var y = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                    y.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, Ms(0)));
                    y.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, Ms(d)));
                    y.KeyFrames.Add(new EasingDoubleKeyFrame(Queda, Ms(chao), ease));   // cai reto, acelerando
                    y.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, Ms(chao + 1)));       // já invisível, volta ao lugar
                    y.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, Ms(volta)));
                    var o = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                    o.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, Ms(0)));
                    o.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, Ms(d + Cair * 0.45)));
                    o.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(chao)));             // some embaixo, enquanto cai
                    o.KeyFrames.Add(new LinearDoubleKeyFrame(1, Ms(volta)));            // reaparece parada, no lugar
                    y.Freeze(); o.Freeze();
                    moves[i].BeginAnimation(TranslateTransform.YProperty, y);
                    flocos[i].BeginAnimation(UIElement.OpacityProperty, o);
                    fim = Math.Max(fim, volta);
                }
                var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(fim + 20) };
                tm.Tick += (_, __) => { tm.Stop(); tocando = false; };
                tm.Start();
            }
            void Parar()
            {
                for (int i = 0; i < flocos.Count; i++) { moves[i].BeginAnimation(TranslateTransform.YProperty, null); flocos[i].BeginAnimation(UIElement.OpacityProperty, null); }
                lado.BeginAnimation(TranslateTransform.XProperty, null);
                tocando = false;
            }
            FrameworkElement host = null;
            void Entrou(object s, System.Windows.Input.MouseEventArgs e) => Tocar();
            icone.Loaded += (_, __) =>
            {
                // o mesmo alvo do gesto dos outros ícones: o que é clicável em volta (card, botão, linha) ou o próprio ícone
                FrameworkElement alvo = icone;
                DependencyObject d = icone;
                for (int i = 0; i < 8 && d != null; i++)
                {
                    d = VisualTreeHelper.GetParent(d);
                    if (d is System.Windows.Controls.Primitives.ButtonBase || d is ListBoxItem || (d is FrameworkElement fe && fe.Cursor == System.Windows.Input.Cursors.Hand))
                    { alvo = (FrameworkElement)d; break; }
                }
                if (host == alvo) return;
                if (host != null) host.MouseEnter -= Entrou;
                host = alvo;
                host.MouseEnter += Entrou;
            };
            icone.Unloaded += (_, __) => Parar();
            icone.IsVisibleChanged += (_, __) => { if (!icone.IsVisible) Parar(); };
        }
    }
}
