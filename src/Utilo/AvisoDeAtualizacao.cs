using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Utilo.Addons;

namespace Utilo
{
    /// <summary>
    /// O aviso de versão nova: um cartão do próprio Utilo no canto de baixo, à direita, sem som e sem tirar o foco de ninguém. Só aparece na área de
    /// trabalho ou sobre janelas comuns (<see cref="TelaCheia"/>): com um jogo ou um vídeo em tela cheia ele espera, e se um deles abre depois, ele sai da
    /// frente e volta quando terminar.
    /// </summary>
    sealed class AvisoDeAtualizacao : Window
    {
        static readonly TimeSpan Espera = TimeSpan.FromSeconds(15), Vigia = TimeSpan.FromSeconds(1);

        readonly UpdateInfo _info;
        readonly Func<UpdateInfo, IProgress<double>, Task<string>> _atualizar;
        readonly Action _depois;
        readonly DispatcherTimer _relogio;
        readonly TranslateTransform _sobe = new();
        TextBlock _titulo, _texto;
        FrameworkElement _botoes;
        Border _cheio; Grid _trilho;
        double _feito;
        string _erro;
        bool _baixando, _pronto, _fechado;

        /// <param name="atualizar">Baixa (se ainda não baixou), confere e abre o instalador. Devolve null, com o Utilo já fechando, ou o que deu errado.</param>
        /// <param name="depois">"Instalar depois".</param>
        public AvisoDeAtualizacao(UpdateInfo info, Func<UpdateInfo, IProgress<double>, Task<string>> atualizar, Action depois)
        {
            _info = info; _atualizar = atualizar; _depois = depois;
            Title = "Atualização do Utilo";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; ShowActivated = false;
            Width = 360 + Tokens.Distancia; SizeToContent = SizeToContent.Height; UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = -32000; Opacity = 0;
            FontFamily = Ui.Font; FontSize = 13;
            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLongPtr(h, -20, new IntPtr(GetWindowLongPtr(h, -20).ToInt64() | 0x08000000 /*NOACTIVATE*/ | 0x80 /*TOOLWINDOW*/));
                SemSombra.Menu(h);
            };
            SizeChanged += (_, __) => Lugar();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += Telas;
            Closed += (_, __) => { _fechado = true; _relogio.Stop(); Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= Telas; };
            _relogio = new DispatcherTimer(DispatcherPriority.Background) { Interval = Espera };
            _relogio.Tick += (_, __) => Conferir();
            Pintar();
        }

        /// <summary>Aparece agora ou assim que nada estiver em tela cheia.</summary>
        public void Pedir() { _relogio.Start(); Conferir(); }

        void Conferir()
        {
            if (_fechado) return;
            bool livre = TelaCheia.Livre();
            if (livre && !_pronto) Aparecer(); else if (!livre && _pronto) Sumir();
        }

        void Aparecer()
        {
            _pronto = true; _relogio.Interval = Vigia;
            Show(); UpdateLayout(); Lugar();
            // só depois de desenhada: nada surge pela metade
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_pronto || _fechado) return;
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
                _sobe.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(32, 0, TimeSpan.FromMilliseconds(Tokens.Abrir)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }), DispatcherPriority.ContextIdle);
        }

        // um jogo ou um vídeo tomou a tela: sai na hora, sem animação
        void Sumir() { _pronto = false; _relogio.Interval = Espera; BeginAnimation(OpacityProperty, null); Opacity = 0; Hide(); }

        void Dispensar()
        {
            if (_fechado) return;
            _relogio.Stop(); IsHitTestVisible = false;
            var some = new DoubleAnimation(0, TimeSpan.FromMilliseconds(140));
            some.Completed += (_, __) => { if (!_fechado) Close(); };
            BeginAnimation(OpacityProperty, some);
        }

        void Telas(object s, EventArgs e) => Dispatcher.BeginInvoke(new Action(Lugar));

        void Lugar()
        {
            if (_fechado || !_pronto) return;
            var a = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            var h = new WindowInteropHelper(this).Handle;
            if (!GetWindowRect(h, out var r)) return;
            SetWindowPos(h, IntPtr.Zero, a.Right - (r.R - r.L), a.Bottom - (r.B - r.T), 0, 0, 0x1 | 0x4 | 0x10 /*NOSIZE, NOZORDER, NOACTIVATE*/);
        }

        /// <summary>Monta o cartão nas cores do tema da vez. O Utilo chama de novo quando o tema troca.</summary>
        public void Pintar()
        {
            bool claro = ThemeKit.Light;
            Foreground = Ui.B("#F2F2F2");

            var textos = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
            _titulo = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            _texto = Ui.Muted("", 12.5); _texto.Margin = new Thickness(0, 3, 0, 0);
            textos.Children.Add(_titulo); textos.Children.Add(_texto);
            _cheio = new Border { CornerRadius = new CornerRadius(1.5), Background = Ui.B("#4CC2FF"), HorizontalAlignment = HorizontalAlignment.Left };
            _trilho = new Grid { Height = 3, Margin = new Thickness(0, 12, 0, 2) };
            _trilho.Children.Add(new Border { CornerRadius = new CornerRadius(1.5), Background = Ui.B("#24FFFFFF") }); _trilho.Children.Add(_cheio);
            _trilho.SizeChanged += (_, __) => Encher();
            textos.Children.Add(_trilho);
            var dentro = new Grid();
            dentro.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); dentro.ColumnDefinitions.Add(new ColumnDefinition());
            var logo = Ui.Logo(28); logo.VerticalAlignment = VerticalAlignment.Top; logo.Margin = new Thickness(0, 2, 0, 0);
            dentro.Children.Add(logo); Grid.SetColumn(textos, 1); dentro.Children.Add(textos);

            var g = new Grid { Margin = new Thickness(0, Tokens.Respiro, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Tokens.Respiro) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var depois = Botao("Instalar depois", null, () => { _depois(); Dispensar(); });
            var agora = Botao(_erro == null ? "Atualizar agora" : "Tentar de novo", "accent", async () => await Atualizar());
            g.Children.Add(depois); Grid.SetColumn(agora, 2); g.Children.Add(agora);
            _botoes = g;

            var tudo = new StackPanel();
            tudo.Children.Add(new Border { Child = dentro, CornerRadius = Tokens.Raio, Background = Ui.B("#0FFFFFFF"), Borda = Bordas.Cartao, BorderThickness = new Thickness(1), Padding = new Thickness(14, 12, 14, 13) });
            tudo.Children.Add(_botoes);
            Content = new Border
            {
                Child = tudo, Margin = new Thickness(0, 0, Tokens.Distancia, Tokens.Distancia), Padding = new Thickness(Tokens.Respiro), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1),
                Borda = Bordas.Janela, RenderTransform = _sobe, Background = Tokens.Pincel(claro ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Tokens.SuperficieSolida),
            };
            Dizer();
        }

        static Button Botao(string texto, string tipo, Action clique)
        {
            var b = Ui.Button(texto, null, tipo, (_, __) => clique());
            b.Height = 34; b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Focusable = false;
            return b;
        }

        void Dizer()
        {
            _titulo.Text = _baixando ? $"Baixando o Utilo {_info.Version}" : _erro != null ? "O Utilo não foi atualizado" : "Atualização disponível do Utilo";
            _texto.Text = _baixando ? "Quando terminar, o Windows pede sua permissão e o Utilo abre de novo sozinho." : _erro ?? $"A versão {_info.Version} já pode ser instalada.\nDeseja atualizar?";
            _trilho.Visibility = _baixando ? Visibility.Visible : Visibility.Collapsed;
            _botoes.Visibility = _baixando ? Visibility.Collapsed : Visibility.Visible;
            Encher();
        }

        void Encher() => _cheio.Width = Math.Max(0, _trilho.ActualWidth * _feito);

        async Task Atualizar()
        {
            if (_baixando) return;
            _baixando = true; _erro = null; _feito = 0; Dizer();
            var erro = await _atualizar(_info, new Progress<double>(v => { _feito = v; Encher(); }));
            if (_fechado || erro == null) return;
            _baixando = false; _erro = erro; Pintar();
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int w, int a, uint f);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    }
}
