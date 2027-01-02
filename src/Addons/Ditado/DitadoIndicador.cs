using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo.Addons.Ditado
{
    /// <summary>
    /// O círculo do microfone no alto da tela, enquanto o Ditado ouve. Desce da borda de cima e assenta com um balanço leve; com voz, ganha um anel azul;
    /// com o mouse em cima, o microfone vira um × que para. Nunca toma o foco: a caixa de texto continua com o cursor. É escuro nos dois temas, para o
    /// microfone branco se ler sobre qualquer janela, e não tem sombra: a luz em volta é um degradê desenhado.
    /// </summary>
    sealed class DitadoIndicador : Window
    {
        const double Lado = 72, Circulo = 44, Luz = 64;
        static readonly Brush Azul = Tokens.Pincel(Color.FromRgb(0x4C, 0xC2, 0xFF));
        readonly TranslateTransform _desce = new(0, -Lado);
        readonly ScaleTransform _pulso = new(1, 1);
        readonly Ellipse _luz, _anel, _claro;
        readonly FrameworkElement _mic, _x;
        readonly System.Drawing.Rectangle _tela;
        bool _saindo, _falando;

        public DitadoIndicador(IntPtr janela, Action parar)
        {
            _tela = System.Windows.Forms.Screen.FromHandle(janela).Bounds;
            Title = "Ditado"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false; Width = Height = Lado;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = -32000;

            var degrade = new RadialGradientBrush { GradientStops = { new(Color.FromArgb(0x90, 0x4C, 0xC2, 0xFF), Circulo / Luz - 0.06), new(Color.FromArgb(0, 0x4C, 0xC2, 0xFF), 1) } };
            degrade.Freeze();
            _luz = new Ellipse { Width = Luz, Height = Luz, Fill = degrade, Opacity = 0, IsHitTestVisible = false, RenderTransform = _pulso, RenderTransformOrigin = new Point(0.5, 0.5) };
            var fundo = new Ellipse { Fill = Tokens.Pincel(Color.FromRgb(0x2B, 0x2B, 0x2B)), Stroke = Tokens.Pincel(Color.FromArgb(0x1A, 255, 255, 255)), StrokeThickness = 1 };
            _claro = new Ellipse { Fill = Tokens.Pincel(Color.FromArgb(0x1A, 255, 255, 255)), Opacity = 0, IsHitTestVisible = false };
            _anel = new Ellipse { Stroke = Azul, StrokeThickness = 1.5, Opacity = 0, IsHitTestVisible = false };
            _mic = Desenho("M10,2.2 A2.9,2.9 0 0 1 12.9,5.1 V9.4 A2.9,2.9 0 0 1 7.1,9.4 V5.1 A2.9,2.9 0 0 1 10,2.2 Z", "M4.7,9.2 A5.3,5.3 0 0 0 15.3,9.2 M10,14.6 V17.6");
            _x = Desenho(null, "M5.2,5.2 L14.8,14.8 M14.8,5.2 L5.2,14.8");
            _x.Opacity = 0; ((RotateTransform)_x.RenderTransform).Angle = -90;

            var botao = new Grid { Width = Circulo, Height = Circulo, Background = null, Cursor = Cursors.Hand, Children = { fundo, _claro, _anel, _mic, _x } };
            AutomationProperties.SetName(botao, "Parar o Ditado");
            botao.MouseEnter += (_, __) => Mouse_(true);
            botao.MouseLeave += (_, __) => Mouse_(false);
            botao.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (!_saindo) parar(); };
            Content = new Grid { Tag = "cor-fixa", RenderTransform = _desce, Children = { _luz, botao } };

            SourceInitialized += (_, __) => Assentar();
            ContentRendered += (_, __) =>
            {
                Centralizar();
                if (!_saindo) _desce.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-Lado, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.55 } });
            };
        }

        /// <summary>Cheio e traço, no quadro de 20 dos ícones do Utilo.</summary>
        static FrameworkElement Desenho(string cheio, string traco)
        {
            var c = new Canvas { Width = 20, Height = 20, IsHitTestVisible = false, RenderTransform = new RotateTransform(), RenderTransformOrigin = new Point(0.5, 0.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (cheio != null) c.Children.Add(new Path { Data = Geometry.Parse(cheio), Fill = Brushes.White });
            c.Children.Add(new Path { Data = Geometry.Parse(traco), Stroke = Brushes.White, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            return c;
        }

        static void Ir(IAnimatable alvo, DependencyProperty p, double v, double ms = 150) =>
            alvo.BeginAnimation(p, new DoubleAnimation(v, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

        void Mouse_(bool dentro)
        {
            Ir(_claro, OpacityProperty, dentro ? 1 : 0);
            Ir(_mic, OpacityProperty, dentro ? 0 : 1); Ir(_mic.RenderTransform, RotateTransform.AngleProperty, dentro ? 90 : 0);
            Ir(_x, OpacityProperty, dentro ? 1 : 0); Ir(_x.RenderTransform, RotateTransform.AngleProperty, dentro ? 0 : -90);
        }

        /// <summary>A voz começou ou parou: o anel azul e a luz em volta, que respira devagar enquanto a pessoa fala.</summary>
        public void Falando(bool sim)
        {
            if (_falando == sim || _saindo) return;
            _falando = sim;
            Ir(_anel, OpacityProperty, sim ? 1 : 0, sim ? 150 : 320); Ir(_luz, OpacityProperty, sim ? 1 : 0, sim ? 150 : 320);
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                if (sim) _pulso.BeginAnimation(p, new DoubleAnimation(0.92, 1.1, TimeSpan.FromMilliseconds(700)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
                else Ir(_pulso, p, 1, 320);
        }

        /// <summary>Volta para dentro da borda e some.</summary>
        public void Sair()
        {
            if (_saindo) return;
            _saindo = true;
            IsHitTestVisible = false;
            var sobe = new DoubleAnimation(-Lado, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            sobe.Completed += (_, __) => Close();
            _desce.BeginAnimation(TranslateTransform.YProperty, sobe);
        }

        /// <summary>No monitor da janela da pessoa, sem nunca ser ativada, nem no clique.</summary>
        void Assentar()
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(h, -20, (nint)(GetWindowLongPtr(h, -20) | 0x08000000 /*NOACTIVATE*/ | 0x80 /*TOOLWINDOW*/));
            HwndSource.FromHwnd(h).AddHook((IntPtr j, int msg, IntPtr w, IntPtr l, ref bool tratada) =>
            {
                if (msg != 0x21 /*WM_MOUSEACTIVATE*/) return IntPtr.Zero;
                tratada = true;
                return new IntPtr(3 /*MA_NOACTIVATE*/);
            });
            SemSombra.Menu(h);
            // primeiro vai para o monitor, e o Windows refaz o tamanho na escala dele; o meio só se sabe depois
            SetWindowPos(h, new IntPtr(-1), _tela.Left + _tela.Width / 2, _tela.Top, 0, 0, 1 /*NOSIZE*/ | 0x10 /*NOACTIVATE*/);
        }

        void Centralizar()
        {
            var h = new WindowInteropHelper(this).Handle;
            GetWindowRect(h, out var r);
            SetWindowPos(h, new IntPtr(-1), _tela.Left + (_tela.Width - (r.Direita - r.Esquerda)) / 2, _tela.Top, 0, 0, 1 | 0x10);
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Esquerda, Topo, Direita, Base; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int cx, int cy, uint marcas);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern nint SetWindowLongPtr(IntPtr h, int i, nint v);
    }
}
