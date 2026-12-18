using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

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
        TextBlock _title;
        IntPtr _h;
        bool _hiding;

        public Flyout(DeviceWindow d)
        {
            _d = d;
            Title = "Opções do aparelho";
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
            Resources.MergedDictionaries.Clear();
            Resources.MergedDictionaries.Add(Tema.Estilos());
            Foreground = Tema.B("#F2F2F2");
            _card.Width = 312;
            _card.Margin = new Thickness(18);
            _card.Padding = new Thickness(16, 12, 16, 14);
            _card.CornerRadius = new CornerRadius(8);
            _card.Background = Tema.B("#F72C2C2C", "#FAF9F9F9");
            _card.BorderBrush = Tema.B("#1FFFFFFF", "#14000000");
            _card.BorderThickness = new Thickness(1);
            _card.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = Tema.Light ? 0.14 : 0.3 };

            var sp = new StackPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            head.ColumnDefinitions.Add(new ColumnDefinition()); head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _title = new TextBlock { Text = _d.M.Titulo, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 1) };
            head.Children.Add(_title);
            var close = Ui.Pill("Fechar tela", "\uE711", () => { Esconder(); Gerente.Fechar(_d.M); });
            Grid.SetColumn(close, 1); head.Children.Add(close);
            sp.Children.Add(head);
            _opts = new Opcoes(_d.M, true);
            sp.Children.Add(_opts);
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
            _move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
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
            double w = ActualWidth * k, h = ActualHeight * k, gap = 6 * k;
            double x = dev.Right + gap;
            if (x + w > mon.Work.R) x = dev.Left - gap - w;
            if (x < mon.Work.L) x = Math.Max(mon.Work.L, Math.Min(gear.X - w / 2, mon.Work.R - w));
            double y = gear.Y + 30 * k - h;
            y = Math.Clamp(y, mon.Work.T, Math.Max(mon.Work.T, mon.Work.B - h));
            Native.SetWindowPos(_h, IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y), 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }
    }
}
