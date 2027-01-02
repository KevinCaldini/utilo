using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Utilo.Addons.DesligarPC;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// O teleprompter: uma faixa de texto no alto do monitor, embaixo da webcam, sempre por cima e fora de toda captura de tela (<see cref="CaptureShield"/>). Nada aqui abre
    /// outra janela: dica, lista ou menu apareceriam na gravação, então o nome de cada botão e as opções são desenhados dentro dela.
    /// O fundo e o texto são camadas separadas, cada uma com a própria transparência; os botões ficam sempre opacos.
    /// </summary>
    sealed class TeletextoOverlayWindow : Window
    {
        const double Vao = 8, LarguraDaGaveta = 332, AlturaComGaveta = 420;
        static Ajustes A => TeletextoStore.Ajustes;

        readonly TeleprompterText _texto;
        readonly Border _fundo, _aviso, _gaveta;
        readonly Grid _controles, _raiz = new();
        readonly TextBlock _dizer, _velocidade;
        readonly Button _tocar, _voz, _espelhar, _ajustes;
        readonly DispatcherTimer _some = new() { Interval = TimeSpan.FromMilliseconds(1500) };
        Action _cancelar; VoiceActivityService _ouvido;
        double? _alturaAntes; bool _tocando, _jaTocou, _visivelNaCaptura, _fechou;

        IntPtr H => new WindowInteropHelper(this).Handle;

        public TeletextoOverlayWindow(Roteiro r, Conteudo c)
        {
            Title = "Teletexto"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.Manual; UseLayoutRounding = true; SnapsToDevicePixels = true; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13; Foreground = Peca.Cor("#F2F2F2");
            MinWidth = Ajustes.MenorLargura; MinHeight = Ajustes.MenorAltura; Width = A.Largura; Height = A.Altura;
            Resources.MergedDictionaries.Add(TeletextoView.Tema());
            RenderKit.Marcar(this);

            _fundo = new Border { CornerRadius = new CornerRadius(SemMoldura.Raio), BorderThickness = new Thickness(1), Borda = Bordas.Janela, Background = Peca.Cor("#1F1F1F") };
            _texto = new TeleprompterText(c, TeletextoStore.Midia(r.Id)) { Margin = new Thickness(1) };
            _texto.Terminou += () => Tocar(false);

            // ---- controles: só com o mouse em cima ----
            var botoes = new StackPanel { Orientation = Orientation.Horizontal };
            Button B(string glifo, string nome, Action a, double t = 13)
            {
                var b = Peca.BotaoDeIcone(glifo, t, null, a); b.Width = b.Height = 32; b.Margin = new Thickness(botoes.Children.Count == 0 ? 0 : 2, 0, 0, 0);
                Nomear(b, nome); b.MouseEnter += (_, __) => Dizer(System.Windows.Automation.AutomationProperties.GetName(b), true); b.MouseLeave += (_, __) => Calar();
                botoes.Children.Add(b); return b;
            }
            void Risco() => botoes.Children.Add(new Border { Width = 1, Margin = new Thickness(6, 7, 4, 7), Risco = Bordas.Divisor });
            B("\uE892", "Voltar ao começo", () => _texto.AoComeco());
            _tocar = B("\uE768", "Começar (Espaço)", Alternar, 15);
            Risco();
            B(Simbolo.Menos, "Mais devagar", () => Acelerar(-1), 11);
            _velocidade = Peca.Texto("", 12, "#C8C8C8"); _velocidade.Width = 46; _velocidade.TextAlignment = TextAlignment.Center; botoes.Children.Add(_velocidade);
            B(Simbolo.Mais, "Mais rápido", () => Acelerar(1), 11);
            Risco();
            _voz = B("\uE720", "Modo inteligente (Microfone)", () => { A.Voz = !A.Voz; TeletextoStore.Ajustou(); Dizer(A.Voz ? "Anda enquanto você fala" : "Anda sozinho"); }, 14);
            _espelhar = B("\uE8AB", "Espelhar", () => { A.Espelhar = !A.Espelhar; TeletextoStore.Ajustou(); });
            _ajustes = B(Simbolo.Engrenagem, "Configurações", AbrirGaveta, 14);
            Risco();
            B(Simbolo.FecharJanela, "Fechar (Esc)", Close, 10);
            var barra = Caixa(botoes, new Thickness(3)); barra.VerticalAlignment = VerticalAlignment.Bottom; barra.Margin = new Thickness(0, 0, 0, Tokens.Respiro);
            _dizer = Peca.Texto("", 12);
            _aviso = Caixa(_dizer, new Thickness(10, 5, 10, 6)); _aviso.VerticalAlignment = VerticalAlignment.Bottom; _aviso.Margin = new Thickness(Tokens.Respiro, 0, Tokens.Respiro, Tokens.Respiro * 2 + 40); _aviso.Opacity = 0; _aviso.IsHitTestVisible = false;
            System.Windows.Automation.AutomationProperties.SetLiveSetting(_dizer, System.Windows.Automation.AutomationLiveSetting.Polite);
            _controles = new Grid { Children = { new Border { CornerRadius = new CornerRadius(SemMoldura.Raio), BorderThickness = new Thickness(1), Borda = Bordas.Destaque, IsHitTestVisible = false }, barra } };

            // ---- opções ----
            _gaveta = Caixa(null, new Thickness(0)); _gaveta.HorizontalAlignment = HorizontalAlignment.Right; _gaveta.Width = LarguraDaGaveta;
            _gaveta.Margin = new Thickness(Tokens.Respiro, Tokens.Respiro, Tokens.Respiro, Tokens.Respiro * 2 + 40);      // os botões continuam à vista embaixo dela
            _gaveta.Visibility = Visibility.Collapsed;
            _gaveta.RenderTransform = new TranslateTransform();
            // o que acontece na gaveta fica nela: a roda não muda a velocidade nem o clique arrasta a janela
            _gaveta.MouseWheel += (_, e) => e.Handled = true; _gaveta.MouseLeftButtonDown += (_, e) => e.Handled = true;
            SmoothWheel.Attach(_gaveta);

            foreach (UIElement e in new UIElement[] { _fundo, _texto, _controles, _gaveta, _aviso }) _raiz.Children.Add(e);
            _raiz.Background = Brushes.Transparent;
            Content = _raiz;

            _raiz.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); } };
            MouseWheel += (_, e) => { e.Handled = true; if (_tocando) Acelerar(Math.Sign(e.Delta)); else _texto.Rolar(-e.Delta * .5); };
            MouseEnter += (_, __) => Controles(); MouseLeave += (_, __) => Controles();
            PreviewKeyDown += Teclas;
            _some.Tick += (_, __) => Calar();
            SourceInitialized += (_, __) => NasceuAJanela();
            TeletextoStore.MudouAjuste += Aplicar;
            Aplicar();
        }

        static void Nomear(Button b, string nome) => System.Windows.Automation.AutomationProperties.SetName(b, nome);

        static Border Caixa(UIElement dentro, Thickness respiro) => new()
        {
            Child = dentro, Padding = respiro, CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Janela, Background = Peca.Cor("#2C2C2C"), HorizontalAlignment = HorizontalAlignment.Center,
        };

        // ---------------- janela ----------------

        void NasceuAJanela()
        {
            var h = H;
            RenderKit.AplicarModo(this);
            _ = new SemMoldura(this, false);
            // fora do Alt+Tab e da barra de tarefas
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 /*WS_EX_TOOLWINDOW*/);
            SemSombra.Painel(this, Tokens.Cantos);
            HwndSource.FromHwnd(h)?.AddHook(Avisos);
            _visivelNaCaptura = !CaptureShield.Esconder(h);
        }

        /// <summary>Cria a janela, ainda fora da tela, e a tira das capturas. Falso: o Windows não deixou.</summary>
        public bool Preparar() { new WindowInteropHelper(this).EnsureHandle(); return !_visivelNaCaptura; }

        /// <summary>Aparece no alto do monitor em que o painel estava, no meio, só depois de desenhado.</summary>
        public void Mostrar(Window painel)
        {
            var s = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(painel).Handle).WorkingArea;
            double e = PanelWindow.Scale(new PanelWindow.POINT { X = s.Left + s.Width / 2, Y = s.Top + s.Height / 2 });
            Width = Math.Max(MinWidth, Math.Min(Width, s.Width / e - 2 * Vao)); Height = Math.Max(MinHeight, Math.Min(Height, s.Height / e - 2 * Vao));
            RenderKit.Esconder(H, true);
            void Posicionar() => SetWindowPos(H, IntPtr.Zero, s.Left + (s.Width - (int)Math.Round(Width * e)) / 2, s.Top + (int)Math.Round(Vao * e), (int)Math.Round(Width * e), (int)Math.Round(Height * e), 0x0010 | 0x0004);
            Posicionar(); Show(); Posicionar();
            Controles();
            _cancelar = RenderKit.Revelar(this, H, false, null, null, () =>
            {
                // conferido de novo com a janela pronta e ainda invisível
                _visivelNaCaptura = !CaptureShield.Esconder(H);
                RenderKit.Frente(H); Activate(); Focus();
                // quem clicou no Play quer o texto andando; visível na captura, ele espera a pessoa ler o recado
                if (_visivelNaCaptura) Dizer("Este teleprompter aparece em gravações"); else Tocar(true);
            });
        }

        IntPtr Avisos(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool tratada)
        {
            switch (msg)
            {
                case 0x0084 /*WM_NCHITTEST*/:       // sem moldura, quem diz onde a janela estica é ela mesma
                    var p = PointFromScreen(new Point((short)(l.ToInt64() & 0xFFFF), (short)((l.ToInt64() >> 16) & 0xFFFF)));
                    const double b = 7;
                    int x = p.X < b ? 1 : p.X >= ActualWidth - b ? 2 : 0, y = p.Y < b ? 3 : p.Y >= ActualHeight - b ? 6 : 0;
                    tratada = true;
                    return new IntPtr(x + y > 0 ? 9 + x + y /*HTLEFT 10 … HTBOTTOMRIGHT 17*/ : 1);
                case 0x0232 /*WM_EXITSIZEMOVE*/:
                    if (_alturaAntes != null && Math.Abs(ActualHeight - AlturaComGaveta) > 1) _alturaAntes = null;     // esticada com a gaveta aberta: vale este tamanho
                    if (A.Largura != ActualWidth || _alturaAntes == null && A.Altura != ActualHeight) { A.Largura = ActualWidth; if (_alturaAntes == null) A.Altura = ActualHeight; TeletextoStore.GravarAjustes(); }
                    break;
            }
            return IntPtr.Zero;
        }

        protected override void OnClosed(EventArgs e)
        {
            _fechou = true; _tocando = false;
            TeletextoStore.MudouAjuste -= Aplicar;
            _cancelar?.Invoke(); _some.Stop(); _texto.Parar(); SoltarMicrofone();
            base.OnClosed(e);
        }

        // ---------------- tocar ----------------

        void Alternar() => Tocar(!_tocando);

        void Tocar(bool sim)
        {
            if (sim && _texto.NoFim && _texto.Pos > 0) _texto.AoComeco();
            _tocando = sim; _jaTocou |= sim;
            Seguir();
            ((TextBlock)_tocar.Content).Text = sim ? "\uE769" : "\uE768"; Nomear(_tocar, sim ? "Pausar (Espaço)" : "Continuar (Espaço)");
            if (_tocar.IsMouseOver) Dizer(System.Windows.Automation.AutomationProperties.GetName(_tocar), true);
            Controles();
        }

        /// <summary>O texto anda se está tocando e, no modo inteligente, se há alguém falando. O microfone só fica aberto enquanto toca.</summary>
        void Seguir()
        {
            if (_tocando && A.Voz)
            {
                if (_ouvido != null && _aparelho != A.Microfone) SoltarMicrofone();
                if (_ouvido == null) { _aparelho = A.Microfone; _ouvido = new VoiceActivityService(_aparelho, v => Dispatcher.BeginInvoke(() => Ouviu(v))); }
                _texto.Andar(_ouvido.Falando);
            }
            else { SoltarMicrofone(); _texto.Andar(_tocando); }
        }
        string _aparelho;

        void Ouviu(VoiceActivityService v)
        {
            if (v != _ouvido || _fechou) return;        // resposta atrasada de um microfone já solto
            if (v.Erro != null) { Tocar(false); Dizer(v.Erro); return; }
            _texto.Andar(_tocando && v.Falando);
        }

        void SoltarMicrofone() { _ouvido?.Dispose(); _ouvido = null; }

        void Acelerar(int lado)
        {
            A.Velocidade += lado; TeletextoStore.Ajustou();
            Dizer(Ritmo.PorMinuto(A.Velocidade));
        }

        void Teclas(object s, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Space: if (!e.IsRepeat) Alternar(); break;
                case Key.Escape: if (_gaveta.Visibility == Visibility.Visible) AbrirGaveta(); else Close(); break;
                case Key.Up: Acelerar(1); break;
                case Key.Down: Acelerar(-1); break;
                case Key.Home: _texto.AoComeco(); break;
                default: return;
            }
            e.Handled = true;
        }

        // ---------------- o que se vê ----------------

        void Aplicar()
        {
            _fundo.Opacity = A.VeFundo; _texto.Opacity = A.VeTexto;
            _texto.Aplicar(A);
            _velocidade.Text = Math.Round(A.Velocidade).ToString(Ritmo.Cultura) + "/min";
            Aceso(_voz, A.Voz); Aceso(_espelhar, A.Espelhar);
            if (_tocando) Seguir();
        }

        static void Aceso(Button b, bool sim) { var t = (TextBlock)b.Content; if (sim) Hover.Texto(t, Peca.Cor("#4CC2FF")); else t.ClearValue(TextBlock.ForegroundProperty); }

        /// <summary>Os botões aparecem com o mouse em cima, com a gaveta aberta e enquanto nada tocou ainda.</summary>
        void Controles()
        {
            bool sim = IsMouseOver || !_jaTocou || _gaveta.Visibility == Visibility.Visible;
            _controles.IsHitTestVisible = sim; Sumir(_controles, sim);
        }

        static void Sumir(UIElement e, bool aparece) => e.BeginAnimation(OpacityProperty, new DoubleAnimation(aparece ? 1 : 0, Hover.Duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

        /// <summary>O nome do botão sob o mouse ou um recado curto, em cima dos botões.</summary>
        void Dizer(string t, bool fica = false)
        {
            _dizer.Text = t; Sumir(_aviso, true);
            _some.Stop(); if (!fica) { _some.Interval = TimeSpan.FromMilliseconds(Math.Max(1500, t.Length * 70)); _some.Start(); }
        }
        void Calar() { _some.Stop(); Sumir(_aviso, false); }

        void AbrirGaveta()
        {
            bool abre = _gaveta.Visibility != Visibility.Visible;
            Aceso(_ajustes, abre);
            if (abre)
            {
                // baixa demais para as opções: cresce e volta ao fechar
                if (ActualHeight < AlturaComGaveta) { _alturaAntes = ActualHeight; Height = AlturaComGaveta; }
                var p = new StackPanel(); p.Children.Add(new OpcoesDoTeleprompter(true)); p.Children.Add(Aparencia.Secao());
                _gaveta.Child = Pecas.Rolagem(p, Tokens.Respiro); _gaveta.Visibility = Visibility.Visible;
            }
            else
            {
                _gaveta.Visibility = Visibility.Collapsed; _gaveta.Child = null;
                if (_alturaAntes is { } a) { _alturaAntes = null; Height = a; }
            }
            if (abre) _gaveta.RenderTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            Controles(); Focus();
        }

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int cx, int cy, uint f);
    }
}
