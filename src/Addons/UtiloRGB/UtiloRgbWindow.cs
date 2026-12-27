using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// As duas janelas com a mesma tela dentro: a acoplada, que sobe no meio da barra de tarefas, e a solta, com botão próprio na barra.
    /// Nenhuma existe antes do primeiro uso.
    /// </summary>
    sealed class UtiloRgbWindow
    {
        const double Largura = 0.66, Altura = 0.75;     // da área de trabalho do monitor
        Janela _acoplada, _solta;
        UtiloRgbView _v;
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
            }

            protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
            {
                base.OnClosing(e);
                if (!e.Cancel) _barra.Dispose();
            }

            // as teclas valem com a janela em foco, onde quer que ele esteja, menos dentro de uma caixa de texto
            protected override void OnPreviewKeyDown(KeyEventArgs e)
            {
                base.OnPreviewKeyDown(e);
                if (!e.Handled && Keyboard.Modifiers == ModifierKeys.None && Keyboard.FocusedElement is not TextBoxBase && Body is UtiloRgbView v) e.Handled = v.Tecla(e.Key);
            }

            protected override Color? SolidaPropria => Cores.NoTema(Tokens.SuperficieSolida);
        }

        public bool Solta => RgbProfileStorage.Valor.Solta;
        public PanelWindow Atual => Solta ? _solta : _acoplada;

        public void Abrir()
        {
            Cores.Conferir();
            _v ??= new UtiloRgbView(this);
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
            Fixar(RgbProfileStorage.Valor.Fixado);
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
            var s = RgbProfileStorage.Valor;
            if (Solta) w.ShowSolta(s.X, s.Y, alto); else w.ShowSliding(alto);
        }

        void GuardarLugar()
        {
            if (_solta?.Canto is not { } c || !_solta.IsOpen || c.X <= -30000) return;
            RgbProfileStorage.Valor.X = c.X; RgbProfileStorage.Valor.Y = c.Y;
            RgbProfileStorage.Touch();
        }

        public void Fixar(bool sim)
        {
            if (_acoplada != null) _acoplada.Fixo = sim;
            if (_solta != null) _solta.Topmost = sim;
        }

        public void AlternarSolta()
        {
            Suspensa.Fechar();
            // a conexão não cai na troca: a tela é a mesma
            _v.Trocando = true;
            try { Atual?.HideNow(); }
            finally { _v.Trocando = false; }
            RgbProfileStorage.Valor.Solta = !RgbProfileStorage.Valor.Solta;
            RgbProfileStorage.Touch();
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
