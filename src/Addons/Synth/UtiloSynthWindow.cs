using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// As duas janelas com a mesma tela dentro: a acoplada, que sobe no meio da barra de tarefas, e a solta, com botão próprio na barra.
    /// Nenhuma existe antes do primeiro uso.
    /// </summary>
    sealed class UtiloSynthWindow
    {
        const double Largura = 0.6, Altura = 0.68;      // da área de trabalho do monitor
        Janela _acoplada, _solta;
        UtiloSynthView _v;
        bool _encerrando;

        /// <summary>
        /// Igual à do Utilo Sound: Mica e cantos de 8 px do Windows (Tokens.CantosGrandes), que recorta o conteúdo e traz a sombra normal de
        /// janela. Nada dentro dela tem sombra.
        /// </summary>
        sealed class Janela : PanelWindow
        {
            readonly NaBarraDeTarefas _barra;
            public Janela(bool solta) : base(solta, mica: true)
            {
                Title = NaBarraDeTarefas.Nome; Centralizado = true;
                _barra = new NaBarraDeTarefas(this);
                Resources[Cores.Marca] = new Action(() => { Cores.Conferir(); Retemar(); });
                // a tela do plugin é de outro programa, mas faz parte daqui: clicar nela não fecha o painel
                Tolera = h => Body is UtiloSynthView v && v.Motor.PidDoPlugin is > 0 and var pid && GetWindowThreadProcessId(h, out uint dono) != 0 && dono == pid;
            }

            protected override void OnSourceInitialized(EventArgs e)
            {
                base.OnSourceInitialized(e);
                HwndSource.FromHwnd(Handle)?.AddHook(Aparelhos);
            }

            DispatcherTimer _espera; int _vez;

            /// <summary>
            /// Um cabo entrou ou saiu: uma leitura logo, e outra depois, porque o Windows avisa antes de o driver do teclado ficar pronto. O
            /// relógio só existe nesse intervalo.
            /// </summary>
            IntPtr Aparelhos(IntPtr h, int m, IntPtr w, IntPtr l, ref bool tratado)
            {
                if (m != 0x0219 /*WM_DEVICECHANGE*/ || !IsVisible) return IntPtr.Zero;
                if (_espera == null)
                {
                    _espera = new DispatcherTimer(DispatcherPriority.Background);
                    _espera.Tick += (_, _) => { if (++_vez >= 2) _espera.Stop(); else _espera.Interval = TimeSpan.FromMilliseconds(1200); (Body as UtiloSynthView)?.Motor.Reler(); };
                }
                _vez = 0; _espera.Stop(); _espera.Interval = TimeSpan.FromMilliseconds(300); _espera.Start();
                return IntPtr.Zero;
            }

            protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
            {
                base.OnClosing(e);
                if (!e.Cancel) { _espera?.Stop(); _barra.Dispose(); }
            }

            protected override void OnPreviewKeyDown(KeyEventArgs e)
            {
                base.OnPreviewKeyDown(e);
                if (!e.Handled && Keyboard.Modifiers == ModifierKeys.None && Keyboard.FocusedElement is not TextBoxBase && Body is UtiloSynthView v) e.Handled = v.Tecla(e.Key);
            }

            protected override Color? SolidaPropria => Cores.NoTema(Tokens.SuperficieSolida);
        }

        static Preferencias P => SynthSettings.Valor;
        public bool Solta => P.Solta;
        /// <summary>A janela fica por cima das outras, e a do plugin tem de ficar também.</summary>
        public bool PorCima => !P.Solta || P.Fixado;
        public PanelWindow Atual => Solta ? _solta : _acoplada;

        public void Abrir()
        {
            Cores.Conferir();
            _v ??= new UtiloSynthView(this);
            var w = Garantir(Solta);
            if (!Solta && w.IsOpen) { w.BringToFront(); return; }
            Mostrar(w);
        }

        Janela Garantir(bool solta)
        {
            var w = solta ? _solta : _acoplada;
            if (w == null)
            {
                w = new Janela(solta);
                if (solta)
                {
                    _solta = w;
                    // Alt+F4 e "Fechar" do botão da barra: esconde como o X, sem destruir a tela
                    w.Closing += (_, e) => { if (_encerrando) return; e.Cancel = true; Fechar(); };
                    w.LocationChanged += (_, __) => GuardarLugar();
                }
                else _acoplada = w;
                w.Hidden += () => _v?.Escondida();
            }
            var outra = solta ? _acoplada : _solta;
            if (outra != null && outra.Body == _v) outra.Body = null;
            if (w.Body != _v) w.Body = _v;
            Fixar(P.Fixado);
            _v.Janela();
            return w;
        }

        void Mostrar(Janela w)
        {
            var p = System.Windows.Forms.Cursor.Position;
            var area = System.Windows.Forms.Screen.FromPoint(p).WorkingArea;
            double sc = PanelWindow.Scale(new PanelWindow.POINT { X = p.X, Y = p.Y });
            double largo = Math.Round(area.Width * Largura / sc), alto = Math.Round(area.Height * Altura / sc);
            _v.Ajustar(largo, alto);
            w.Width = largo;
            if (Solta) w.ShowSolta(P.X, P.Y, alto); else w.ShowSliding(alto);
        }

        void GuardarLugar()
        {
            if (_solta?.Canto is not { } c || !_solta.IsOpen || c.X <= -30000) return;
            P.X = c.X; P.Y = c.Y;
            SynthSettings.Touch();
        }

        public void Fixar(bool sim)
        {
            if (_acoplada != null) _acoplada.Fixo = sim;
            if (_solta != null) _solta.Topmost = sim;
        }

        public void AlternarSolta()
        {
            Suspensa.Fechar();
            // o som, o teclado e a gravação não param na troca: a tela é a mesma
            _v.Trocando = true;
            try { Atual?.HideNow(); }
            finally { _v.Trocando = false; }
            P.Solta = !P.Solta;
            SynthSettings.Touch();
            Mostrar(Garantir(Solta));
        }

        public void Minimizar() { if (Solta) _solta.WindowState = WindowState.Minimized; else _acoplada?.HidePanel(); }
        public void Fechar() { if (Solta) _solta?.HideNow(); else _acoplada?.HidePanel(); }

        public void Encerrar()
        {
            _encerrando = true;
            _v?.Soltar();
            foreach (var w in new[] { _acoplada, _solta })
                try { w?.HideNow(); w?.Close(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); }
            _acoplada = _solta = null; _v = null;
        }
    }
}
