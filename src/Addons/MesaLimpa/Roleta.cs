using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// Roleta de números (horas ou minutos), como o seletor de horário do Windows 11: mostra o de cima, o escolhido
    /// no meio e o de baixo. Gira com a roda do mouse (devagar vai de um em um; rápido acelera), arrastando,
    /// pelas setinhas, clicando no número de cima ou de baixo, ou pelas setas do teclado. Dá a volta (59 → 00).
    /// </summary>
    sealed class TimeWheel : Grid
    {
        const double ItemH = 32;
        const int Shown = 7;
        readonly int _count;
        readonly Canvas _canvas = new() { ClipToBounds = true, Background = Brushes.Transparent };
        readonly TextBlock[] _items = new TextBlock[Shown];
        readonly Border _up, _down;
        double _pos, _target;
        bool _rendering;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        double _lastFrame, _lastWheel = -1000;
        readonly DispatcherTimer _snap;
        // arrastar
        bool _dragging, _moved;
        double _dragStartY, _dragStartPos, _vel, _lastY, _lastT;

        public event Action Changed;

        public TimeWheel(int count)
        {
            _count = count;
            Width = 56;
            Focusable = true;
            FocusVisualStyle = null;
            SmoothWheel.SetOwnWheel(this, true);
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(ItemH * 3) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });

            // faixa do escolhido
            var band = new Border
            {
                Height = ItemH, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(0x17, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 2, 0), IsHitTestVisible = false
            };
            SetRow(band, 1); Children.Add(band);
            for (int i = 0; i < Shown; i++)
            {
                _items[i] = new TextBlock
                {
                    Width = 56, TextAlignment = TextAlignment.Center, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
                    FontSize = 15, Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)), IsHitTestVisible = false
                };
                _canvas.Children.Add(_items[i]);
            }
            SetRow(_canvas, 1); Children.Add(_canvas);
            _up = Arrow("", -1); SetRow(_up, 0); Children.Add(_up);
            _down = Arrow("", 1); SetRow(_down, 2); Children.Add(_down);

            _snap = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            _snap.Tick += (_, __) => { _snap.Stop(); _target = Math.Round(_target); Animate(); };

            MouseEnter += (_, __) => Fade(1);
            MouseLeave += (_, __) => { if (!IsKeyboardFocusWithin) Fade(0); };
            LostKeyboardFocus += (_, __) => { if (!IsMouseOver) Fade(0); };
            MouseWheel += OnWheel;
            _canvas.MouseLeftButtonDown += OnDown;
            _canvas.MouseMove += OnMove;
            _canvas.MouseLeftButtonUp += OnUp;
            KeyDown += (_, e) =>
            {
                int step = e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0;
                if (step == 0) return;
                e.Handled = true;
                Step(step);
            };
            Loaded += (_, __) => Layout();
            Layout();
        }

        public int Value
        {
            get => Mod((int)Math.Round(_target));
            set { _pos = _target = Mod(value); Layout(); }
        }

        int Mod(int v) => ((v % _count) + _count) % _count;

        Border Arrow(string glyph, int dir)
        {
            var b = new Border
            {
                Background = Brushes.Transparent, Cursor = Cursors.Hand, Opacity = 0, CornerRadius = new CornerRadius(4), Margin = new Thickness(2, 0, 2, 0),
                Child = new TextBlock
                {
                    Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 9,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            b.MouseEnter += (_, __) => b.Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255));
            b.MouseLeave += (_, __) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonDown += (_, e) => { e.Handled = true; Focus(); Step(dir); };
            return b;
        }

        void Fade(double to)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(120));
            _up.BeginAnimation(OpacityProperty, a);
            _down.BeginAnimation(OpacityProperty, a);
        }

        public void Step(int n)
        {
            _target = Math.Round(_target) + n;
            Animate();
            Changed?.Invoke();
        }

        void OnWheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;
            double now = _clock.Elapsed.TotalMilliseconds, gap = now - _lastWheel;
            _lastWheel = now;
            // roda devagar: um por clique; girando rápido, cada clique anda mais (minutos aceleram mais que horas)
            double mult = gap < 35 ? 5 : gap < 70 ? 3 : gap < 120 ? 1.8 : 1;
            if (_count <= 24) mult = Math.Min(mult, 2.5);
            double notches = e.Delta / 120.0;
            _target -= notches * mult;
            if (Math.Abs(e.Delta) >= 120) _target = Math.Round(_target);
            else { _snap.Stop(); _snap.Start(); }
            Animate();
            Changed?.Invoke();
        }

        void OnDown(object sender, MouseButtonEventArgs e)
        {
            Focus();
            _dragging = true; _moved = false;
            _dragStartY = _lastY = e.GetPosition(this).Y;
            _dragStartPos = _pos; _vel = 0; _lastT = _clock.Elapsed.TotalMilliseconds;
            _target = _pos;
            _canvas.CaptureMouse();
            e.Handled = true;
        }

        void OnMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            double y = e.GetPosition(this).Y, t = _clock.Elapsed.TotalMilliseconds;
            if (Math.Abs(y - _dragStartY) > 3) _moved = true;
            if (!_moved) return;
            double dt = Math.Max(1, t - _lastT);
            _vel = 0.7 * _vel + 0.3 * (-(y - _lastY) / ItemH / dt); // itens por ms
            _lastY = y; _lastT = t;
            _pos = _target = _dragStartPos - (y - _dragStartY) / ItemH;
            Layout();
        }

        void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            _canvas.ReleaseMouseCapture();
            if (!_moved)
            {
                // clique no número de cima ou de baixo
                double y = e.GetPosition(_canvas).Y;
                if (y < ItemH) Step(-1); else if (y > ItemH * 2) Step(1);
                return;
            }
            // solta com embalo: quanto mais rápido arrastou, mais longe vai
            _target = Math.Round(_pos + _vel * 220);
            Animate();
            Changed?.Invoke();
        }

        void Animate()
        {
            if (_rendering) return;
            _rendering = true;
            _lastFrame = _clock.Elapsed.TotalMilliseconds;
            CompositionTarget.Rendering += OnFrame;
        }

        void OnFrame(object sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalMilliseconds, dt = Math.Min(50, now - _lastFrame);
            _lastFrame = now;
            _pos += (_target - _pos) * (1 - Math.Exp(-dt / 55.0));
            if (Math.Abs(_target - _pos) < 0.002) _pos = _target;
            Layout();
            if (_pos == _target)
            {
                CompositionTarget.Rendering -= OnFrame;
                _rendering = false;
                // mantém o número pequeno (dá a volta sem pular na tela)
                double k = Math.Floor(_target / _count) * _count;
                _pos -= k; _target -= k;
            }
        }

        void Layout()
        {
            int baseIdx = (int)Math.Floor(_pos);
            double frac = _pos - baseIdx;
            for (int i = 0; i < Shown; i++)
            {
                int k = i - Shown / 2;
                var tb = _items[i];
                tb.Text = Mod(baseIdx + k).ToString("00");
                double y = ItemH + (k - frac) * ItemH;          // linha do meio começa em ItemH
                Canvas.SetTop(tb, y + (ItemH - 21) / 2);
                double d = Math.Abs(k - frac);
                tb.Opacity = Math.Max(0, 1 - 0.55 * d);
                tb.FontWeight = d < 0.5 ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
    }

    /// <summary>
    /// Tempo para aparecer: duas roletas (minutos de 0 a 120 e segundos de 0 a 59), lado a lado num card de borda
    /// fina. A roda do mouse em cima de cada uma gira só ela (a lista de fora não rola). Nunca menos de 15 s.
    /// </summary>
    sealed class TempoPicker : Border
    {
        public const int Minimo = 15;
        readonly TimeWheel _m = new(121), _s = new(60);
        public event Action Changed;

        public TempoPicker()
        {
            CornerRadius = new CornerRadius(6);
            Background = new SolidColorBrush(Color.FromArgb(0x0F, 255, 255, 255));
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x17, 255, 255, 255));
            BorderThickness = new Thickness(1);
            Padding = new Thickness(4, 0, 8, 0);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(_m);
            row.Children.Add(Rotulo("min"));
            row.Children.Add(new TextBlock { Text = ":", FontSize = 15, Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 2, 3) });
            row.Children.Add(_s);
            row.Children.Add(Rotulo("seg"));
            Child = row;
            _m.Changed += Mudou;
            _s.Changed += Mudou;
        }

        static TextBlock Rotulo(string t) => new()
        {
            Text = t, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1)
        };

        void Mudou()
        {
            // 0 min com menos de 15 s: sobe para 15 s (a Mesa Limpa nunca aparece na hora)
            if (_m.Value == 0 && _s.Value < Minimo) _s.Value = Minimo;
            Changed?.Invoke();
        }

        /// <summary>Total em segundos.</summary>
        public int Segundos
        {
            get => Math.Max(Minimo, _m.Value * 60 + _s.Value);
            set { value = Math.Clamp(value, Minimo, 120 * 60 + 59); _m.Value = value / 60; _s.Value = value % 60; }
        }
    }
}
