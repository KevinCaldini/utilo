using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Lista suspensa no padrão do Utilo: fecha ao escolher ou clicar fora, rola suave, nunca passa do monitor. Sombra nenhuma.
    ///
    /// A curta é uma janelinha com transparência, que não ganha sombra do Windows. A comprida, que rola, é opaca: com transparência o
    /// WPF copia a lista inteira da placa de vídeo para a memória a cada quadro, e rolar perdia um quadro em cada três. Nela a sombra
    /// sai junto com a moldura do Windows (<see cref="RenderKit.Opaco"/>) e os cantos são recortados.
    /// </summary>
    sealed class Suspensa
    {
        static Suspensa _aberta;
        static UIElement _fechouDe;
        static long _fechou, _apertou;
        readonly Popup _p;
        readonly FrameworkElement _alvo;
        /// <summary>O espaço da borda da lista até as linhas. Cada extensão tem o seu: 8 nas telas da regra dos 8 px (CLAUDE.md).</summary>
        public static double Borda { get; set; } = 4;
        readonly StackPanel _itens = new() { Margin = new Thickness(Borda) };
        readonly Border _caixa, _borda;

        /// <summary>A lista vai crescer depois de aberta: já nasce opaca, para rolar lisa.</summary>
        public bool Comprida { get; set; }
        /// <summary>Num botão do rodapé: embaixo dele, a lista cairia em cima da barra de tarefas.</summary>
        public void ParaCima() { _p.Placement = PlacementMode.Top; _p.VerticalOffset = -4; }

        Suspensa(FrameworkElement alvo, double largura, bool direita)
        {
            _alvo = alvo;
            alvo.PreviewMouseLeftButtonDown -= Apertou; alvo.PreviewMouseLeftButtonDown += Apertou;
            var rolagem = Kit.Estilo(new ScrollViewer { Content = _itens, MaxHeight = Maior, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, Borda == Tokens.Respiro ? "OverlayScroll8" : "OverlayScroll");
            var borda = _borda = Cores.Pintar(new Border { CornerRadius = new CornerRadius(Raio), BorderThickness = new Thickness(1), Child = rolagem }, Border.BorderBrushProperty, Bordas.Janela);
            var caixa = _caixa = new Border { Width = largura, Child = borda, UseLayoutRounding = true, SnapsToDevicePixels = true };
            Cores.Vestir(caixa);      // fica fora da árvore da janela
            System.Windows.Documents.TextElement.SetFontFamily(caixa, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            System.Windows.Documents.TextElement.SetFontSize(caixa, 12);
            SmoothWheel.Attach(caixa);
            Kit.FecharDicas(caixa);
            _p = new Popup
            {
                PlacementTarget = alvo, Placement = PlacementMode.Bottom, VerticalOffset = 4, AllowsTransparency = true, StaysOpen = false, Child = caixa,
            };
            if (direita) _p.HorizontalOffset = alvo.ActualWidth - largura;
            _p.Closed += (_, __) => { _fechou = Environment.TickCount64; _fechouDe = alvo; if (_aberta == this) _aberta = null; Fechou?.Invoke(); };
        }

        const double Raio = 8, Maior = 330;
        static readonly Color Fundo = Color.FromRgb(0x2C, 0x2C, 0x2C);

        /// <summary>Com as linhas montadas: a que cabe inteira é transparente e a que rola, opaca. O Popup só aceita a escolha antes de abrir.</summary>
        void Decidir()
        {
            _itens.Measure(new Size(_caixa.Width - 2, double.PositiveInfinity));
            bool opaca = Comprida || _itens.DesiredSize.Height > Maior;
            // na opaca o fundo vai até o fim da janela, e o recorte é que dá a curva
            Cores.Pintar(opaca ? _caixa : _borda, Border.BackgroundProperty, Fundo);
            if (opaca) { RenderKit.Opaco(_p, Raio); return; }
            _borda.Child.Opacity = 0;
            SemSombra.Vestir(_p).Opened += (_, __) => _borda.Child.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        public event Action Fechou;
        public bool Aberta => _p.IsOpen;

        static void Apertou(object s, MouseButtonEventArgs e) => _apertou = Environment.TickCount64;

        /// <summary>
        /// Abre embaixo de "alvo"; nulo se o clique é no botão de uma lista aberta: aí ele só a fecha. A lista já some quando o
        /// botão do mouse desce, e o clique só chega quando ele sobe; por isso vale a hora do aperto, não a do clique (um clique
        /// demorado passava do prazo e a lista abria de novo).
        /// </summary>
        public static Suspensa Abrir(FrameworkElement alvo, double largura, Action<Suspensa> montar, bool direita = false)
        {
            if (_aberta?._alvo == alvo) { Fechar(); return null; }
            if (_fechouDe == alvo && _fechou >= _apertou - 100) { _fechouDe = null; return null; }
            Fechar();
            var s = new Suspensa(alvo, largura, direita);
            montar(s);
            s.Decidir();
            _aberta = s;
            s._p.IsOpen = true;
            return s;
        }

        public static void Fechar() { if (_aberta != null) _aberta._p.IsOpen = false; }

        /// <summary>Tira as linhas para pôr outras no lugar. A rolagem fica onde estava.</summary>
        public void Limpar() => _itens.Children.Clear();

        /// <summary>As mesmas linhas, montadas de novo com o estado de agora. A lista não fecha.</summary>
        public void Refazer(Action<Suspensa> montar) => _caixa.Dispatcher.BeginInvoke(() => { if (!Aberta) return; Limpar(); montar(this); });

        static TextBlock Fraco(TextBlock t) => Cores.Pintar(t, TextBlock.ForegroundProperty, Tokens.TextoFraco);

        /// <summary>O nome de um grupo de linhas, com um botão opcional na ponta direita.</summary>
        public void Titulo(string t, Button botao = null)
        {
            var x = Fraco(new TextBlock { Text = t, FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var m = new Thickness(10, _itens.Children.Count == 0 ? 6 : 10, 10, 4);
            if (botao == null) { x.Margin = m; _itens.Children.Add(x); return; }
            var g = Kit.Colunas("*", "Auto"); g.Margin = new Thickness(m.Left, m.Top - 6, 4, 0);
            g.Children.Add(x); g.Children.Add(Kit.Em(botao, 1));
            _itens.Children.Add(g);
        }

        public void Nota(string t) => _itens.Children.Add(Fraco(new TextBlock { Text = t, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 4, 10, 8) }));

        /// <summary>O botão que a abriu tem letra grossa: a lista não herda.</summary>
        public void LetraNormal() => System.Windows.Documents.TextElement.SetFontWeight(_caixa, FontWeights.Normal);

        /// <summary>Qualquer outra peça no meio das linhas.</summary>
        public void Por(UIElement peca) => _itens.Children.Add(peca);

        /// <summary>Linha de leitura, em duas colunas: o nome na tela e o que ele é no Windows.</summary>
        public void Par(string de, string para)
        {
            var g = Kit.Colunas("148", "*"); g.Margin = new Thickness(10, 3, 10, 3);
            g.Children.Add(new TextBlock { Text = de, FontWeight = FontWeights.SemiBold });
            g.Children.Add(Kit.Em(Fraco(new TextBlock { Text = para }), 1));
            _itens.Children.Add(g);
        }

        /// <summary>Uma linha de escolher. "Fica": o clique não fecha a lista.</summary>
        public void Item(string texto, bool escolhido, Action acao, string sub = null, FrameworkElement icone = null, bool fica = false)
        {
            var g = Kit.Colunas("Auto", "*");
            if (icone != null) { icone.Margin = new Thickness(0, 0, 10, 0); icone.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(icone); }
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(new TextBlock { Text = texto, TextTrimming = TextTrimming.CharacterEllipsis });
            if (sub != null) t.Children.Add(Fraco(new TextBlock { Text = sub, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) }));
            g.Children.Add(Kit.Em(t, 1));
            var b = Kit.Estilo(new Button { Content = g, Tag = escolhido ? "on" : null }, "LinhaMenu");
            b.Click += (_, __) => { if (!fica) _p.IsOpen = false; acao(); };
            _itens.Children.Add(b);
        }

        /// <summary>
        /// Linha de marcar vários: não fecha a lista. "Id" nulo: só o nome. Sem "pode", fica apagada, com o porquê em "sub".
        /// </summary>
        public void Marcar(string id, string nome, bool marcado, Action<bool> mudou, string sub = null, bool pode = true)
        {
            var g = Kit.Colunas("Auto", "*");
            if (id != null) g.Children.Add(new TextBlock { Text = id, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 7, 0) });
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = nome, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = pode ? 1 : 0.5 });
            if (sub != null) t.Children.Add(Fraco(new TextBlock { Text = sub, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) }));
            g.Children.Add(Kit.Em(t, 1));
            var c = Kit.Estilo(new CheckBox { Content = g, IsChecked = marcado, IsEnabled = pode, ToolTip = nome }, "LinhaMarcar");
            c.Click += (_, __) => mudou(c.IsChecked == true);
            _itens.Children.Add(c);
        }
    }
}
