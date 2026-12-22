using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static Utilo.Addons.Animacoes.Native;

namespace Utilo.Addons.Animacoes
{
    /// <summary>
    /// Palco de uma animação: janela transparente do tamanho de um monitor, sempre por cima, que deixa o clique
    /// passar (WS_EX_TRANSPARENT), nunca pega o foco (WS_EX_NOACTIVATE) e não aparece na barra nem no Alt+Tab.
    /// Existe só enquanto a animação roda: no fim a janela fecha e libera tudo (nada fica desenhando parado).
    /// </summary>
    sealed class Stage : Window
    {
        const int GWL_EXSTYLE = -20;
        const long WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOPMOST = 0x8;

        readonly RECT _px;
        readonly Func<Stage, Func<double, bool>> _build;
        Func<double, bool> _frame;
        TimeSpan _t0, _ultimo = TimeSpan.MinValue;
        double _prazo = 6, _sair = -1;
        DispatcherTimer _guard;
        bool _done, _first = true;
        Action _shown, _end;

        public readonly Canvas Layer = new() { IsHitTestVisible = false };
        /// <summary>Pixels da tela por DIP neste monitor.</summary>
        public double Scale { get; private set; } = 1;
        public Monitor Mon { get; }
        /// <summary>Tamanho do monitor em DIPs.</summary>
        public Size Area => new(_px.W / Scale, _px.H / Scale);

        Stage(Monitor mon, Func<Stage, Func<double, bool>> build)
        {
            Mon = mon;
            _px = mon.Full;
            _build = build;
            Title = "Utilo Animações";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Focusable = false;
            IsHitTestVisible = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -32000; Top = -32000; Width = 16; Height = 16;
            Content = Layer;
            SourceInitialized += (_, __) => Prepare();
            Loaded += (_, __) => Begin();
            Closed += (_, __) => Finish(false);
        }

        /// <summary>Toca uma animação no monitor indicado. O construtor monta o desenho e devolve o quadro (t em segundos; falso encerra).</summary>
        public static Stage Play(Monitor mon, Func<Stage, Func<double, bool>> build) => Play(mon, build, null, null);

        /// <summary>shown: chamado logo depois do primeiro quadro na tela; end: sempre chamado uma vez quando o palco fecha.</summary>
        public static Stage Play(Monitor mon, Func<Stage, Func<double, bool>> build, Action shown, Action end)
        {
            try
            {
                var st = new Stage(mon, build) { _shown = shown, _end = end };
                st.Show();
                return st;
            }
            catch (Exception ex)
            {
                Shell.Log("animação: " + ex.Message);
                try { shown?.Invoke(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                try { end?.Invoke(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                return null;
            }
        }

        /// <summary>Tempo máximo (segundos, a partir de agora) até o palco fechar sozinho se a animação travar. Quem monta
        /// uma animação de duração escolhida pelo usuário informa um prazo maior que ela.</summary>
        public void Prazo(double segundos)
        {
            _prazo = segundos;
            if (_guard == null) return;
            _guard.Stop();
            _guard.Interval = TimeSpan.FromSeconds(_prazo);
            _guard.Start();
        }

        /// <summary>Some rápido e fecha antes da hora (outra animação vai tomar o lugar desta).</summary>
        public void Dispensar()
        {
            if (!_done && _sair < 0) _sair = Math.Max(0, (_ultimo - _t0).TotalSeconds);
        }

        void Prepare()
        {
            var h = new WindowInteropHelper(this).Handle;
            long ex = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
            SetWindowLongPtr(h, GWL_EXSTYLE, new IntPtr(ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOPMOST));
            HwndSource.FromHwnd(h)?.AddHook(Hook);
            // Uma janela "sempre por cima" do tamanho exato do monitor parece um programa em tela cheia para o
            // Windows: a barra de tarefas sai da frente e, se houver um jogo em tela cheia atrás, ela não volta
            // sozinha quando a animação acaba (só depois de um clique). O palco avisa que não é tela cheia
            // (NonRudeHWND) e fica 1 pixel mais baixo que o monitor, então o Windows nunca o conta como tela cheia.
            SetProp(h, "NonRudeHWND", new IntPtr(1));
            SetWindowPos(h, new IntPtr(-1) /*HWND_TOPMOST*/, _px.L, _px.T, _px.W, _px.H - 1, 0x0010 /*SWP_NOACTIVATE*/);
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0046 /*WM_WINDOWPOSCHANGING*/)
            {
                var wp = Marshal.PtrToStructure<WINDOWPOS>(l);
                wp.x = _px.L; wp.y = _px.T; wp.cx = _px.W; wp.cy = _px.H - 1;
                wp.flags &= ~0x3u; // tira SWP_NOSIZE e SWP_NOMOVE
                Marshal.StructureToPtr(wp, l, false);
            }
            else if (msg == 0x0021 /*WM_MOUSEACTIVATE*/) { handled = true; return new IntPtr(3); /*MA_NOACTIVATE*/ }
            return IntPtr.Zero;
        }

        void Begin()
        {
            try
            {
                Scale = Math.Max(0.5, VisualTreeHelper.GetDpi(this).DpiScaleX);
                Layer.Width = Area.Width; Layer.Height = Area.Height;
                _frame = _build(this);
            }
            catch (Exception ex) { Shell.Log("animação (montar): " + ex.Message); }
            if (_frame == null) { Close(); return; }
            _guard = new DispatcherTimer { Interval = TimeSpan.FromSeconds(_prazo) };
            _guard.Tick += (_, __) => Close();
            _guard.Start();
            _frame(0);
            CompositionTarget.Rendering += OnRender;
        }

        void OnRender(object s, EventArgs e)
        {
            // o relógio é o do próprio quadro que vai para a tela: passos iguais, sem tremer em durações longas. O WPF pode
            // avisar mais de uma vez pelo mesmo quadro; só o primeiro aviso desenha
            var agora = ((RenderingEventArgs)e).RenderingTime;
            if (agora == _ultimo) return;
            if (_first) _t0 = agora;
            _ultimo = agora;
            double t = (agora - _t0).TotalSeconds;
            bool more;
            try { more = _frame(t); }
            catch (Exception ex) { Shell.Log("animação: " + ex.Message); more = false; }
            if (_first)
            {
                _first = false;
                var a = _shown; _shown = null;
                if (a != null) Dispatcher.BeginInvoke(a, DispatcherPriority.Background);
            }
            if (_sair >= 0)
            {
                double fora = (t - _sair) / 0.15;
                Layer.Opacity = Math.Clamp(1 - fora, 0, 1);
                if (fora >= 1) more = false;
            }
            if (!more) Close();
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetProp(IntPtr h, string name, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr h, string name);

        void Finish(bool close)
        {
            if (_done) return;
            _done = true;
            CompositionTarget.Rendering -= OnRender;
            _guard?.Stop();
            Layer.Children.Clear();
            try { var h = new WindowInteropHelper(this).Handle; if (h != IntPtr.Zero) RemoveProp(h, "NonRudeHWND"); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            var s = _shown; _shown = null;
            var e = _end; _end = null;
            try { s?.Invoke(); } catch (Exception ex) { Shell.Log("animação (fim): " + ex.Message); }
            try { e?.Invoke(); } catch (Exception ex) { Shell.Log("animação (fim): " + ex.Message); }
            if (close) Close();
        }

        /// <summary>Ponto da tela (pixels) em DIPs dentro deste palco.</summary>
        public Point Dip(POINT p) => new((p.X - _px.L) / Scale, (p.Y - _px.T) / Scale);
        public Point Dip(double x, double y) => new((x - _px.L) / Scale, (y - _px.T) / Scale);
        public Rect Dip(RECT r) => new(Dip(r.L, r.T), Dip(r.R, r.B));
    }
}
