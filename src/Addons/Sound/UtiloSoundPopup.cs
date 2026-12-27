using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// As duas janelas do mixer com a mesma tela dentro: a acoplada, que sobe no meio da barra de tarefas, e a solta, que
    /// fica onde a pessoa quiser, com botão na barra para minimizar e restaurar. Nenhuma existe antes do primeiro uso.
    /// </summary>
    sealed class UtiloSoundPopup : IJanela
    {
        SoundWindow _acoplada, _solta;
        SoundView _v;

        /// <summary>O tipo próprio identifica a janela para o ícone do Utilo. As cores ela mesma troca com o tema (<see cref="Cores"/>).</summary>
        sealed class SoundWindow : PanelWindow
        {
            public SoundWindow(bool solta) : base(solta, mica: true)
            {
                Title = NaBarraDeTarefas.Nome; Centralizado = true;
                _barra = new NaBarraDeTarefas(this);
                Resources[Cores.Marca] = new Action(Tema);
            }

            readonly NaBarraDeTarefas _barra;

            protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
            {
                base.OnClosing(e);
                if (!e.Cancel) _barra.Dispose();
            }

            void Tema() { Cores.Conferir(); Retemar(); }
            protected override Color? SolidaPropria => Cores.NoTema(Tokens.SuperficieSolida);
        }

        public bool Solta => Store.Mesa.Solta;
        public PanelWindow Atual => Solta ? _solta : _acoplada;

        public void Abrir()
        {
            Cores.Conferir();
            _v ??= new SoundView(this);
            var w = Garantir(Solta);
            if (!Solta && w.IsOpen) { w.BringToFront(); return; }
            Mostrar(w);
        }

        SoundWindow Garantir(bool solta)
        {
            var w = solta ? _solta : _acoplada;
            if (w == null)
            {
                w = new SoundWindow(solta);
                if (solta)
                {
                    _solta = w;
                    // Alt+F4 e "Fechar" do botão da barra: esconde como o X, sem destruir a tela
                    w.Closing += (_, e) => { if (_encerrando) return; e.Cancel = true; Fechar(); };
                    w.LocationChanged += (_, __) => GuardarLugar();
                }
                else _acoplada = w;
            }
            var outra = solta ? _acoplada : _solta;
            if (outra != null && outra.Body == _v) outra.Body = null;
            if (w.Body != _v) w.Body = _v;
            Fixar(Store.Mesa.Fixado);
            _v.Janela();
            return w;
        }

        bool _encerrando;

        void Mostrar(SoundWindow w)
        {
            // 60% da largura e 75% da altura da área de trabalho do monitor onde está o mouse, na escala dele
            var p = System.Windows.Forms.Cursor.Position;
            var area = System.Windows.Forms.Screen.FromPoint(p).WorkingArea;
            double sc = PanelWindow.Scale(new PanelWindow.POINT { X = p.X, Y = p.Y });
            double largo = Math.Round(area.Width * 0.6 / sc), alto = Math.Round(area.Height * 0.75 / sc);
            _v.Ajustar(largo, alto);
            w.Width = largo;
            if (Solta) w.ShowSolta(Store.Mesa.X, Store.Mesa.Y, alto); else w.ShowSliding(alto);
        }

        void GuardarLugar()
        {
            if (_solta?.Canto is not { } c || !_solta.IsOpen || c.X <= -30000) return;
            Store.Mesa.X = c.X; Store.Mesa.Y = c.Y;
            Store.Touch();
        }

        public void Fixar(bool sim)
        {
            if (_acoplada != null) _acoplada.Fixo = sim;
            if (_solta != null) _solta.Topmost = sim;
        }

        public void AlternarSolta()
        {
            Suspensa.Fechar();
            Atual?.HideNow();
            Store.Mesa.Solta = !Store.Mesa.Solta;
            Store.Touch();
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
