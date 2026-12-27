using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// As duas janelas com a mesma tela dentro: a acoplada, que sobe no meio da barra de tarefas, e a solta, com botão próprio na barra. 5 % maior que o
    /// Utilo Sound. Nenhuma existe antes do primeiro uso.
    /// </summary>
    sealed class UtiloRecordWindow
    {
        const double Largura = 0.60 * 1.05, Altura = 0.75 * 1.05;     // da área de trabalho do monitor: 5 % maior que o Utilo Sound, nos dois lados
        Janela _acoplada, _solta;
        UtiloRecordView _v;
        bool _encerrando;

        /// <summary>Igual à do Utilo Sound: Mica e cantos de 8 px do Windows (Tokens.CantosGrandes). Nada dentro dela tem sombra.</summary>
        sealed class Janela : PanelWindow
        {
            readonly NaBarraDeTarefas _barra;
            public Janela(bool solta) : base(solta, mica: true)
            {
                Title = NaBarraDeTarefas.Nome; Centralizado = true;
                _barra = new NaBarraDeTarefas(this);
                Resources[Cores.Marca] = new Action(() => { Cores.Conferir(); Retemar(); });
                SourceInitialized += (_, __) => Esconder();
            }

            /// <summary>A própria janela não sai na gravação (se a pessoa quiser). Ela continua à vista na tela.</summary>
            public void Esconder() => Janelas.Esconder(new WindowInteropHelper(this).Handle, Escolhas.A.Esconder);

            protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
            {
                base.OnClosing(e);
                if (!e.Cancel) _barra.Dispose();
            }

            // as teclas valem com a janela em foco, onde quer que ele esteja, menos dentro de uma caixa de texto
            protected override void OnPreviewKeyDown(KeyEventArgs e)
            {
                base.OnPreviewKeyDown(e);
                if (!e.Handled && Keyboard.Modifiers == ModifierKeys.None && Keyboard.FocusedElement is not TextBoxBase && Body is UtiloRecordView v) e.Handled = v.Tecla(e.Key);
            }

            protected override Color? SolidaPropria => Cores.NoTema(Tokens.SuperficieSolida);
        }

        public bool Solta => Escolhas.A.Solta;
        public PanelWindow Atual => Solta ? _solta : _acoplada;
        public bool AVista => _v?.AVista == true;

        public void Abrir()
        {
            Cores.Conferir();
            _v ??= new UtiloRecordView(this);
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
                w.StateChanged += (_, __) => _v?.Minimizada(w.WindowState == WindowState.Minimized);
            }
            var outra = solta ? _acoplada : _solta;
            if (outra != null && outra.Body == _v) outra.Body = null;
            if (w.Body != _v) w.Body = _v;
            Fixar(Escolhas.A.Fixado);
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
            var s = Escolhas.A;
            if (Solta) w.ShowSolta(s.X, s.Y, alto); else w.ShowSliding(alto);
        }

        void GuardarLugar()
        {
            if (_solta?.Canto is not { } c || !_solta.IsOpen || c.X <= -30000) return;
            Escolhas.A.X = c.X; Escolhas.A.Y = c.Y;
            Escolhas.Guardar();
        }

        public void Fixar(bool sim)
        {
            if (_acoplada != null) _acoplada.Fixo = sim;
            if (_solta != null) _solta.Topmost = sim;
        }

        public void Esconder() { _acoplada?.Esconder(); _solta?.Esconder(); }

        /// <summary>Enquanto uma janela de escolher arquivo ou a escolha de região está aberta, perder o foco não fecha o painel.</summary>
        public T Segurar<T>(Func<T> faz)
        {
            var w = Atual; w.Hold++;
            try { return faz(); } finally { w.Hold--; }
        }

        public void AlternarSolta()
        {
            Suspensa.Fechar();
            // a prévia e a gravação não param na troca: a tela é a mesma
            _v.Trocando = true;
            try { Atual?.HideNow(); }
            finally { _v.Trocando = false; }
            Escolhas.A.Solta = !Escolhas.A.Solta;
            Escolhas.Guardar();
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
