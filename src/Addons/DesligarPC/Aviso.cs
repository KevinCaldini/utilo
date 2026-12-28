using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>
    /// O cartão do último minuto, no canto de baixo à direita: quanto falta, Adiar 10 min e Cancelar. Não toma o foco nem tem sombra. É o único aviso do Utilo que
    /// aparece também sobre a tela cheia: sem ele, o PC desligaria no meio de um jogo sem ninguém saber.
    /// </summary>
    sealed class Aviso : Window
    {
        public Marcado De { get; }
        readonly DateTimeOffset _hora;
        readonly double _inteiro;
        readonly DispatcherTimer _segundo;
        readonly TranslateTransform _sobe = new();
        TextBlock _falta;
        Border _cheio; Grid _trilho;
        bool _fechado;

        public Aviso(Marcado de, DateTimeOffset hora)
        {
            De = de; _hora = hora; _inteiro = Math.Max(1, (hora - DateTimeOffset.UtcNow).TotalSeconds);
            Title = "O PC vai desligar";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; ShowActivated = false;
            Width = 360 + Tokens.Distancia; SizeToContent = SizeToContent.Height; UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = -32000; Opacity = 0;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13; Foreground = Peca.Cor("#F2F2F2");
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.DesligarPC;component/Theme.xaml") });
            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLongPtr(h, -20, new IntPtr(GetWindowLongPtr(h, -20).ToInt64() | 0x08000000 /*NOACTIVATE*/ | 0x80 /*TOOLWINDOW*/));
                SemSombra.Menu(h);
            };
            SizeChanged += (_, __) => Lugar();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += Telas;
            Closed += (_, __) => { _fechado = true; _segundo.Stop(); Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= Telas; };
            _segundo = new DispatcherTimer(DispatcherPriority.Normal);
            _segundo.Tick += (_, __) => Passou();
            Content = Montar();
        }

        public void Mostrar()
        {
            Passou();
            if (_fechado) return;
            Show(); UpdateLayout(); Lugar();
            // num jogo em tela cheia de verdade o cartão pode ficar atrás: o som do Windows chama a atenção
            if (SHQueryUserNotificationState(out int q) == 0 && q is 2 or 3) System.Media.SystemSounds.Exclamation.Play();
            // só depois de desenhado (e já nas cores do tema): nada surge pela metade
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_fechado) return;
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
                _sobe.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(32, 0, TimeSpan.FromMilliseconds(Tokens.Abrir)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }), DispatcherPriority.ContextIdle);
        }

        public void Fechar()
        {
            if (_fechado) return;
            _fechado = true; _segundo.Stop(); IsHitTestVisible = false;
            var some = new DoubleAnimation(0, TimeSpan.FromMilliseconds(140));
            some.Completed += (_, __) => Close();
            BeginAnimation(OpacityProperty, some);
        }

        void Passou()
        {
            var falta = _hora - DateTimeOffset.UtcNow;
            // o PC dormiu no meio do minuto: acordar não é hora de desligar, a conta é refeita
            if (falta < TimeSpan.FromSeconds(-10)) { Dispatcher.BeginInvoke(new Action(Vigia.Conferir)); _segundo.Stop(); return; }
            if (falta <= TimeSpan.Zero) { _segundo.Stop(); Vigia.Desligar(De); return; }
            int s = (int)Math.Ceiling(falta.TotalSeconds);
            _falta.Text = s == 1 ? "1 segundo" : s + " segundos";
            Encher(falta.TotalSeconds);
            // acorda junto com a virada do segundo, e na hora certa no fim
            _segundo.Interval = falta - TimeSpan.FromSeconds(s - 1) + TimeSpan.FromMilliseconds(5);
            _segundo.Start();
        }

        void Encher(double falta) => _cheio.Width = Math.Max(0, _trilho.ActualWidth * Math.Min(1, falta / _inteiro));

        UIElement Montar()
        {
            var icone = PanelWindow.IconeDaLoja(); icone.Width = icone.Height = 28; icone.VerticalAlignment = VerticalAlignment.Top; icone.Margin = new Thickness(0, 2, 0, 0);
            var textos = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
            textos.Children.Add(new TextBlock { Text = "O PC vai desligar", FontSize = 14, FontWeight = FontWeights.SemiBold });
            var linha = new TextBlock { FontSize = 12.5, Foreground = Peca.Cor("#A8A8A8"), Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
            _falta = new TextBlock { Foreground = Peca.Cor("#F2F2F2"), FontWeight = FontWeights.SemiBold };
            linha.Inlines.Add($"{(De.Perfil == null ? "Timer" : "“" + De.Nome + "”")}: faltam "); linha.Inlines.Add(new InlineUIContainer(_falta) { BaselineAlignment = BaselineAlignment.TextBottom }); linha.Inlines.Add(". Salve o que estiver aberto.");
            textos.Children.Add(linha);
            _cheio = new Border { CornerRadius = new CornerRadius(1.5), Background = Peca.Cor("#4CC2FF"), HorizontalAlignment = HorizontalAlignment.Left };
            _trilho = new Grid { Height = 3, Margin = new Thickness(0, 12, 0, 2) };
            _trilho.Children.Add(new Border { CornerRadius = new CornerRadius(1.5), Background = Peca.Cor("#24FFFFFF") }); _trilho.Children.Add(_cheio);
            _trilho.SizeChanged += (_, __) => Encher((_hora - DateTimeOffset.UtcNow).TotalSeconds);
            textos.Children.Add(_trilho);
            var dentro = Peca.Colunas("Auto", "*");
            dentro.Children.Add(icone); dentro.Children.Add(Peca.Na(textos, 1));

            var botoes = Peca.Colunas("*", Tokens.Respiro.ToString(), "*"); botoes.Margin = new Thickness(0, Tokens.Respiro, 0, 0);
            botoes.Children.Add(Botao($"Adiar {Vigia.MinutosDeAdiar} min", "Pill", () => Vigia.Adiar(De)));
            botoes.Children.Add(Peca.Na(Botao("Cancelar", "AccentPill", () => Vigia.Cancelar(De)), 2));

            var tudo = new StackPanel();
            var cartao = PecasDoPainel.Cartao(dentro); cartao.Margin = new Thickness(0);
            tudo.Children.Add(cartao); tudo.Children.Add(botoes);
            return new Border
            {
                Child = tudo, Margin = new Thickness(0, 0, Tokens.Distancia, Tokens.Distancia), Padding = new Thickness(Tokens.Respiro), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1),
                Borda = Bordas.Janela, RenderTransform = _sobe, Background = Peca.Cor("#2B2B2B"),
            };
        }

        static Button Botao(string texto, string estilo, Action clique)
        {
            var b = PecasDoPainel.Botao(texto, null, clique, estilo);
            b.Height = 34; b.HorizontalAlignment = HorizontalAlignment.Stretch;
            return b;
        }

        void Telas(object s, EventArgs e) => Dispatcher.BeginInvoke(new Action(Lugar));

        void Lugar()
        {
            var h = new WindowInteropHelper(this).Handle;
            if (_fechado || h == IntPtr.Zero || !GetWindowRect(h, out var r)) return;
            var a = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            SetWindowPos(h, IntPtr.Zero, a.Right - (r.R - r.L), a.Bottom - (r.B - r.T), 0, 0, 0x1 | 0x4 | 0x10 /*NOSIZE, NOZORDER, NOACTIVATE*/);
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int estado);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int w, int a, uint f);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    }
}
