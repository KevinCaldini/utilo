using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// A direita da janela. No modo comum, um cartão com uma página só; no Modo avançado, entre ele e a beirada entra a barra de ícones, um para cada aba. Embaixo do
    /// cartão, sempre no mesmo lugar, o botão de gravar, que vira Pausar e Parar.
    /// </summary>
    sealed class PainelDeControle : Grid
    {
        static readonly (string Glifo, string Nome)[] Nome = { ("\uE7F4", "Captura"), ("\uE714", "Vídeo"), (Icone.Som, "Áudio"), ("\uE81E", "Cenas"), ("\uE74E", "Saída") };
        public const int AbaDeCenas = 3, AbaDeSaida = 4;
        readonly UtiloRecordView _v; readonly Folhas _folhas = new(); readonly Border _trilho; readonly Grid _beira = new() { ClipToBounds = true }; readonly StackPanel _titulo; readonly RadioButton[] _botoes = new RadioButton[5];
        readonly Pagina[] _avancadas; readonly Pagina _comum; BlocoDaCena _cena; Pagina _atual; double _largura = -1;
        readonly Button _gravar; readonly Grid _andando; readonly Button _pausar;

        public PainelDeControle(UtiloRecordView v)
        {
            _v = v; ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var fila = new StackPanel { Margin = new Thickness(Tokens.Respiro - 1) };
            for (int i = 0; i < 5; i++)
            {
                int qual = i; var r = _botoes[i] = Kit.Estilo(new RadioButton { Content = Kit.Glifo(Nome[i].Glifo, 16), GroupName = "Record.Abas", ToolTip = Nome[i].Nome, Margin = new Thickness(0, i == 0 ? 0 : Tokens.Respiro, 0, 0) }, "BotaoDoTrilho");
                ToolTipService.SetPlacement(r, PlacementMode.Left); ToolTipService.SetInitialShowDelay(r, 250); r.Click += (_, __) => Aba(qual); fila.Children.Add(r);
            }
            _trilho = Caixa(fila); _trilho.Margin = new Thickness(Tokens.Respiro, 0, 0, 0); _trilho.HorizontalAlignment = HorizontalAlignment.Left; _beira.Children.Add(_trilho);

            _comum = new Pagina(() => new BlocoDaFonte(v), () => new BlocoDoSom(v, true, false), () => new BlocoDoSom(v, false, false), () => new BlocoDaQualidade(), () => new BlocoDaWebcam(v, false), () => new BlocoDosEfeitos());
            _avancadas = new[]
            {
                new Pagina(() => new BlocoDaFonte(v), () => new BlocoDaImagem(v)),
                new Pagina(() => new BlocoDaQualidade(), () => new BlocoDoCodificador(), () => new BlocoDoArquivo()),
                new Pagina(() => new BlocoDoSom(v, true, true), () => new BlocoDoSom(v, false, true), () => new BlocoDasTrilhas()),
                new Pagina(() => _cena = new BlocoDaCena(v), () => new BlocoDaWebcam(v, true), () => new BlocoDasCamadas(v)),
                new Pagina(() => new BlocoDaPasta(v), () => new BlocoDoReplay(), () => new BlocoDosAtalhos()),
            };

            _gravar = Kit.Botao("BotaoPrincipal", Peca.ComIcone(Icone.Gravar, "Iniciar gravação", 15), null, Motor.Gravar); _gravar.Height = 40; _gravar.FontSize = 13.5;
            _pausar = Kit.Botao("BotaoLargo", null, null, Motor.Pausar); _pausar.Height = 40; _pausar.FontSize = 13;
            var parar = Kit.Botao("BotaoParar", Pecas.ComDesenho(Pecas.Quadrado(), "Parar"), "Para e salva a gravação", Motor.Parar); parar.Height = 40; parar.FontSize = 13;
            _andando = Kit.Colunas("*", "8", "*"); _andando.Children.Add(_pausar); _andando.Children.Add(Kit.Em(parar, 2)); _andando.Visibility = Visibility.Collapsed;
            var pe = new Grid { Margin = new Thickness(Tokens.Respiro - 1), Children = { _gravar, _andando } };

            _titulo = Peca.ComIcone(Nome[0].Glifo, Nome[0].Nome, 16); _titulo.Margin = new Thickness(Tokens.Respiro + 12, 12, 12, 0); _titulo.RenderTransform = new TranslateTransform();
            var t = (TextBlock)_titulo.Children[1]; t.FontSize = 14; t.FontWeight = FontWeights.SemiBold; ((FrameworkElement)_titulo.Children[0]).Margin = new Thickness(0, 0, 10, 0);
            var tudo = new Grid(); foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) tudo.RowDefinitions.Add(new RowDefinition { Height = h });
            _folhas.Margin = new Thickness(0, Tokens.Respiro, 0, 0);
            tudo.Children.Add(_titulo); tudo.Children.Add(Kit.Em(_folhas, 0, 1)); tudo.Children.Add(Kit.Em(pe, 0, 2));
            Children.Add(Caixa(tudo)); Children.Add(Kit.Em(_beira, 1));
            Modo(false);
        }

        static Border Caixa(UIElement dentro)
        {
            var b = new Border { CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Child = dentro };
            Cores.Pintar(b, Border.BackgroundProperty, Color.FromArgb(0x07, 0xFF, 0xFF, 0xFF)); return Cores.Pintar(b, Border.BorderBrushProperty, Bordas.Cartao);
        }

        /// <summary>
        /// Monta as páginas que faltam, um cartão por vez, com a interface parada: quando a pessoa liga o Modo avançado ou troca de aba, tudo já existe. Montadas no
        /// clique, elas prendiam a janela e o mouse por um terço de segundo. Falso: não falta nada.
        /// </summary>
        public bool Adiantar()
        {
            foreach (var p in _avancadas.Prepend(_comum)) if (p.Montar()) return true;
            foreach (var p in _avancadas.Prepend(_comum)) if (_folhas.Adiantar(p.Tela)) return true;
            return false;
        }

        /// <summary>O Modo avançado foi ligado ou desligado.</summary>
        public void Modo(bool desliza = true)
        {
            bool av = Escolhas.A.Avancado; int i = Escolhas.A.Aba; Beira(av, desliza); _titulo.Visibility = Peca.Se(av);
            // entre as abas a nova entra sempre pela direita; sair do Modo avançado é voltar, e a página simples vem pela esquerda
            var p = av ? _avancadas[i] : _comum; bool outra = p != _atual; Ir(p, !desliza ? 0 : av ? 1 : -1);
            for (int k = 0; k < 5; k++) _botoes[k].IsChecked = k == i;
            if (!av || !outra) return;
            ((TextBlock)_titulo.Children[0]).Text = Nome[i].Glifo; ((TextBlock)_titulo.Children[1]).Text = Nome[i].Nome; if (!desliza) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; var t = TimeSpan.FromMilliseconds(Folhas.Tempo);
            _titulo.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, t) { EasingFunction = ease }); _titulo.RenderTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(36, 0, t) { EasingFunction = ease });
        }

        /// <summary>A barra de ícones entra e sai pela beirada, no mesmo tempo em que a prévia e as cenas trocam de lugar.</summary>
        void Beira(bool sim, bool desliza)
        {
            const double Toda = Tokens.Respiro + 2 + 2 * (Tokens.Respiro - 1) + 36; double ate = sim ? Toda : 0; if (_largura == ate) return;
            _largura = ate; if (!desliza || !IsVisible) { _beira.BeginAnimation(WidthProperty, null); _beira.Width = ate; _beira.Opacity = 1; return; }
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut }; double de = double.IsNaN(_beira.Width) ? Toda - ate : _beira.Width;
            _beira.BeginAnimation(WidthProperty, new DoubleAnimation(de, ate, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
        }

        public void Aba(int i) { if (!Escolhas.A.Avancado) return; Escolhas.A.Aba = i; Escolhas.Guardar(); Modo(); }

        /// <summary>A aba Saída, já rolada até os atalhos, o último cartão dela.</summary>
        public void AbrirAtalhos() { Aba(AbaDeSaida); _avancadas[AbaDeSaida].Mostrar(2); }

        /// <summary>Uma cena nova: o cursor já fica no nome dela.</summary>
        public void Nomear() { _atual.Tela.ScrollToTop(); _cena?.Nomear(); }

        void Ir(Pagina p, int dir)
        {
            if (p == _atual) return;
            Suspensa.Fechar(); p.Atualizar(); _folhas.Trocar(p.Tela, dir); _atual = p;
        }

        public void Atualizar()
        {
            _atual.Atualizar(); bool anda = Motor.Fase != Fase.Parado, pausada = Motor.Fase == Fase.Pausado;
            _gravar.IsEnabled = !Motor.Comecando; ((TextBlock)((StackPanel)_gravar.Content).Children[1]).Text = Motor.Comecando ? "Começando…" : "Iniciar gravação";
            if (!Equals(_pausar.Tag, pausada)) { _pausar.Tag = pausada; _pausar.Content = pausada ? Peca.ComIcone(Icone.Tocar, "Continuar") : Pecas.ComDesenho(Pecas.Barras(), "Pausar"); }
            if (anda == (_andando.Visibility == Visibility.Visible)) return;
            // um vira o outro: o que sai some e o que entra cresce do meio, no tempo das outras trocas
            var entra = anda ? (FrameworkElement)_andando : _gravar; var sai = anda ? (FrameworkElement)_gravar : _andando;
            sai.Visibility = Visibility.Collapsed; entra.Visibility = Visibility.Visible; entra.RenderTransformOrigin = new Point(0.5, 0.5); var k = new ScaleTransform(0.96, 1); entra.RenderTransform = k;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; var t = TimeSpan.FromMilliseconds(Tokens.TrocaDePagina);
            entra.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, t) { EasingFunction = ease }); k.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, t) { EasingFunction = ease });
        }

        public void Medir() => _atual.Medir();
    }

    /// <summary>
    /// As páginas do painel, todas guardadas aqui dentro: trocar só mostra uma e recolhe a outra. Tirar e pôr na tela a cada troca fazia o WPF procurar de novo
    /// todos os estilos e refazer a página inteira.
    /// </summary>
    sealed class Folhas : Grid
    {
        /// <summary>Em milissegundos.</summary>
        public const double Tempo = 240;
        UIElement _atual;
        public Folhas() => ClipToBounds = true;

        /// <summary>Põe a página aqui, escondida, para ela já ficar medida e desenhada. Verdadeiro: fez algo.</summary>
        public bool Adiantar(UIElement p)
        {
            if (Children.Contains(p)) { if (p == _atual || p.Visibility != Visibility.Hidden) return false; p.Visibility = Visibility.Collapsed; return true; }
            p.Visibility = Visibility.Hidden; Children.Add(p); return true;
        }

        public void Trocar(UIElement nova, int dir)
        {
            if (nova == _atual) return;
            var velha = _atual; _atual = nova; if (!Children.Contains(nova)) Children.Add(nova);
            // sobras de uma troca interrompida no meio
            foreach (UIElement x in Children) if (x != nova && x != velha && x.Visibility == Visibility.Visible) x.Visibility = Visibility.Collapsed;
            nova.Visibility = Visibility.Visible; nova.IsHitTestVisible = true; double w = ActualWidth;
            if (velha == null || dir == 0 || w < 1 || !IsVisible) { if (velha != null) velha.Visibility = Visibility.Collapsed; Mover(nova, 0, 0, null); return; }
            // a página nova é medida fora da vista, ao lado, e só com ela pronta as duas andam: medida já em movimento, ela gastava o tempo do deslize e parecia trocar num salto
            velha.IsHitTestVisible = false; Mover(nova, dir * w, dir * w, null);
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                if (_atual != nova) return;
                Mover(velha, 0, -dir * w, () => { if (_atual != velha) velha.Visibility = Visibility.Collapsed; }); Mover(nova, dir * w, 0, null);
            });
        }

        static void Mover(UIElement el, double de, double ate, Action fim)
        {
            if (el.RenderTransform is not TranslateTransform { IsFrozen: false } t) el.RenderTransform = t = new TranslateTransform();
            if (de == ate) { t.BeginAnimation(TranslateTransform.XProperty, null); t.X = ate; return; }
            var a = new DoubleAnimation(de, ate, TimeSpan.FromMilliseconds(Tempo)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            if (fim != null) a.Completed += (_, __) => fim();
            t.BeginAnimation(TranslateTransform.XProperty, a);
        }
    }
}
