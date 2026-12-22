using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// Uma caixinha de número compacta (do tamanho de uma linha comum): parada, mostra só o valor. Girando a roda do
    /// mouse em cima dela (sem clicar antes; a lista de fora não rola), o número rola para cima ou para baixo e os
    /// vizinhos (o anterior acima, o próximo abaixo) aparecem por um instante, sumindo de novo ~500 ms depois que a
    /// roda para. Clicar abre a digitação (Enter confirma, Esc cancela). Dá a volta (59 → 00).
    /// </summary>
    sealed class Caixa : Grid
    {
        static readonly Brush Fundo = Congelar(new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)));
        static readonly Brush FundoHover = Congelar(new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)));
        static readonly Brush Borda = Congelar(new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)));
        static readonly Brush Acento = Congelar(new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF)));
        static readonly Brush Vizinho = Congelar(new SolidColorBrush(Color.FromRgb(0xB0, 0xB0, 0xB0)));

        readonly int _count;
        readonly Border _box;
        readonly TextBlock _txt, _ant, _prox;
        readonly TranslateTransform _rola = new();
        readonly DispatcherTimer _some;
        TextBox _edit;
        int _value;

        public event Action Changed;

        static Brush Congelar(Brush b) { b.Freeze(); return b; }

        public Caixa(int count)
        {
            _count = count;
            Width = 40; Height = 28;
            ClipToBounds = false;
            _box = new Border { CornerRadius = new CornerRadius(5), Background = Fundo, BorderBrush = Borda, BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            var clip = new Grid { ClipToBounds = true };
            _txt = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1), RenderTransform = _rola };
            clip.Children.Add(_txt);
            _box.Child = clip;
            // os vizinhos ficam fora da caixa (espiando por cima e por baixo), invisíveis até a roda girar
            _ant = Viz(-22); _prox = Viz(22);
            Children.Add(_ant); Children.Add(_prox); Children.Add(_box);

            _some = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _some.Tick += (_, __) => { _some.Stop(); Vizinhos(0, 220); };

            SmoothWheel.SetOwnWheel(this, true);
            _box.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(_box, FundoHover);
            _box.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(_box, Fundo);
            _box.MouseWheel += (_, e) => { e.Handled = true; if (_edit == null) Passo(e.Delta < 0 ? 1 : -1); };
            _box.MouseLeftButtonUp += (_, e) => { e.Handled = true; Editar(); };
            Mostrar();
        }

        TextBlock Viz(double y) => new()
        {
            FontSize = 12, Foreground = Vizinho, Opacity = 0, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = new TranslateTransform(0, y),
        };

        public int Value
        {
            get => _value;
            set { _value = ((value % _count) + _count) % _count; Mostrar(); }
        }

        void Mostrar()
        {
            _txt.Text = _value.ToString("00");
            _ant.Text = ((_value - 1 + _count) % _count).ToString("00");
            _prox.Text = ((_value + 1) % _count).ToString("00");
        }

        void Passo(int d)
        {
            Value = _value + d;
            // o número novo entra rolando do lado de onde veio
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _rola.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(d * 12, 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            Vizinhos(0.55, 120);
            _some.Stop(); _some.Start();
            Changed?.Invoke();
        }

        void Vizinhos(double a, int ms)
        {
            var anim = new DoubleAnimation(a, TimeSpan.FromMilliseconds(ms));
            _ant.BeginAnimation(OpacityProperty, anim);
            _prox.BeginAnimation(OpacityProperty, anim);
        }

        /// <summary>Digitação do número direto na caixa.</summary>
        void Editar()
        {
            if (_edit != null) return;
            _edit = new TextBox
            {
                Text = _value.ToString("00"), FontSize = 14, FontWeight = FontWeights.SemiBold, MaxLength = 3,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, CaretBrush = Acento,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(0),
            };
            _edit.PreviewTextInput += (_, e) => e.Handled = !int.TryParse(e.Text, out int _);
            _edit.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { Fechar(true); e.Handled = true; }
                else if (e.Key == Key.Escape) { Fechar(false); e.Handled = true; }
            };
            _edit.LostKeyboardFocus += (_, __) => Fechar(true);
            _box.BorderBrush = Acento;
            ((Grid)_box.Child).Children.Add(_edit);
            _txt.Visibility = Visibility.Hidden;
            Window.GetWindow(this)?.Activate();
            _edit.Focus();
            _edit.SelectAll();
        }

        void Fechar(bool salvar)
        {
            if (_edit == null) return;
            var e = _edit;
            _edit = null;
            if (salvar && int.TryParse(e.Text, out int v))
            {
                v = Math.Clamp(v, 0, _count - 1);
                if (v != _value) { _value = v; Mostrar(); Changed?.Invoke(); }
            }
            ((Grid)_box.Child).Children.Remove(e);
            _txt.Visibility = Visibility.Visible;
            _box.BorderBrush = Borda;
        }
    }

    /// <summary>Tempo em minutos (0 a 120) e segundos (0 a 59), compacto: [05] min : [00] seg. Mínimo de 15 s.</summary>
    sealed class TempoPicker : StackPanel
    {
        public const int Minimo = 15;
        readonly Caixa _m = new(121), _s = new(60);
        public event Action Changed;
        /// <summary>Aceita 0:00 ("não bloqueia"). Sem isso, o mínimo é 15 s.</summary>
        public bool PermiteZero { get; init; }
        int _antes;

        public TempoPicker()
        {
            Orientation = Orientation.Horizontal;
            Children.Add(_m);
            Children.Add(Rotulo("min"));
            Children.Add(new TextBlock { Text = ":", FontSize = 14, Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 2) });
            Children.Add(_s);
            Children.Add(Rotulo("seg"));
            _m.Changed += Mudou;
            _s.Changed += Mudou;
        }

        static TextBlock Rotulo(string t) => new()
        {
            Text = t, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 1)
        };

        void Mudou()
        {
            // 0 min com menos de 15 s: sobe para 15 s (a Tela de Descanso nunca aparece na hora)
            if (_m.Value == 0 && _s.Value < Minimo && !(PermiteZero && _s.Value == 0))
                // com o zero permitido, descer de 15 s vai direto a 0 (desligado); subir de 0 vai a 15 s
                _s.Value = PermiteZero && _antes >= Minimo ? 0 : Minimo;
            _antes = _m.Value * 60 + _s.Value;
            Changed?.Invoke();
        }

        /// <summary>Total em segundos.</summary>
        public int Segundos
        {
            get { int t = _m.Value * 60 + _s.Value; return PermiteZero && t == 0 ? 0 : Math.Max(Minimo, t); }
            set
            {
                value = PermiteZero && value <= 0 ? 0 : Math.Clamp(value, Minimo, 120 * 60 + 59);
                _antes = value;
                _m.Value = value / 60; _s.Value = value % 60;
            }
        }
    }
}
