using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>
    /// Opções de um aparelho (botão da engrenagem): painel no estilo dos menus do Windows 11, ao lado do aparelho,
    /// sempre por cima dele e da página. Fecha com Esc ou clicando fora.
    /// </summary>
    sealed class Flyout : Window
    {
        readonly DeviceWindow _d;
        readonly Border _card = new();
        readonly TranslateTransform _move = new();
        Opcoes _opts;
        ResourceDictionary _estilos;
        TextBlock _title;
        IntPtr _h;
        bool _hiding;
        const double Sobe = 12;     // o espaço embaixo em que o painel entra

        public Flyout(DeviceWindow d)
        {
            _d = d;
            Title = "Opções do aparelho";
            Tema.Propria(this);
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 12;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            Left = -32000; Top = -32000;
            _card.RenderTransform = _move;
            Content = _card;
            SourceInitialized += (_, __) => { _h = new WindowInteropHelper(this).Handle; Native.AddExStyle(_h, Native.WS_EX_TOOLWINDOW); };
            Deactivated += (_, __) => Esconder();
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Esconder(); } };
            SizeChanged += (_, __) => { if (IsVisible && !_hiding) Posicionar(); };
            SmoothWheel.Attach(this);
            Reconstruir();
        }

        public void Reconstruir()
        {
            Resources.MergedDictionaries.Remove(_estilos);      // só eles: as bordas no tema daqui também moram aí
            Resources.MergedDictionaries.Add(_estilos = Tema.Estilos());
            Foreground = Tema.B("#F2F2F2");
            _card.Width = 312;
            _card.Margin = new Thickness(0, 0, 0, Sobe);
            _card.Padding = new Thickness(16, 12, 16, 14);
            _card.CornerRadius = new CornerRadius(8);
            _card.Background = Tema.B("#F72C2C2C", "#FAF9F9F9");
            _card.Borda = Bordas.Janela;
            _card.BorderThickness = new Thickness(1);

            var sp = new StackPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            head.ColumnDefinitions.Add(new ColumnDefinition()); head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _title = new TextBlock { Text = _d.M.Titulo, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 1) };
            head.Children.Add(_title);
            var close = Ui.Pill("Fechar tela", Simbolo.Tirar, () => { Esconder(); Gerente.Fechar(_d.M); });
            Grid.SetColumn(close, 1); head.Children.Add(close);
            sp.Children.Add(head);
            _opts = new Opcoes(_d.M, true);
            sp.Children.Add(_opts);
            sp.Children.Add(Ui.Divider());
            var tema = Ui.OptionRow("\uE790", "Tema", null, out var temaHost);
            temaHost.Child = Ui.Segment(ThemeKit.Temas, Tema.Escolha, Tema.AoClicar, 28);
            sp.Children.Add(tema);
            _card.Child = sp;
        }

        public void Atualizar()
        {
            if (!IsVisible) return;
            _title.Text = _d.M.Titulo;
            _opts?.Atualizar();
        }

        public void Abrir()
        {
            _hiding = false;
            _opts?.Atualizar();
            _title.Text = _d.M.Titulo;
            if (!IsVisible)
            {
                new WindowInteropHelper(this).Owner = _d.WebHandle != IntPtr.Zero ? _d.WebHandle : _d.Handle;
                Opacity = 0;
                Show();
            }
            UpdateLayout();
            Posicionar();
            Activate();
            // sobe um pouquinho e aparece, como os menus do Windows 11
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(Sobe, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        }

        public void Esconder()
        {
            if (!IsVisible || _hiding) return;
            _hiding = true;
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(110));
            a.Completed += (_, __) => { if (_hiding) { Hide(); _hiding = false; } };
            BeginAnimation(OpacityProperty, a);
        }

        /// <summary>O aparelho andou: o painel vai junto.</summary>
        public void Seguir() { if (IsVisible && !_hiding) Posicionar(); }

        // ao lado do aparelho (direita; se não couber, esquerda), alinhado com a engrenagem e sempre dentro do monitor
        void Posicionar()
        {
            if (_h == IntPtr.Zero) return;
            var dev = _d.DeviceRectPx();
            var gear = _d.GearPx();
            var mon = Native.MonitorAt(gear.X, gear.Y);
            double k = mon.Scale;
            double w = ActualWidth * k, h = ActualHeight * k, gap = 24 * k;
            double x = dev.Right + gap;
            if (x + w > mon.Work.R) x = dev.Left - gap - w;
            if (x < mon.Work.L) x = Math.Max(mon.Work.L, Math.Min(gear.X - w / 2, mon.Work.R - w));
            double y = gear.Y + (12 + Sobe) * k - h;
            y = Math.Clamp(y, mon.Work.T, Math.Max(mon.Work.T, mon.Work.B - h));
            Native.SetWindowPos(_h, IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y), 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }
    }
}
