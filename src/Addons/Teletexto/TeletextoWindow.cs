using System;
using System.Windows;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// As duas janelas com a mesma tela dentro: a acoplada, que sobe à direita da barra de tarefas no tamanho da Prévia de Dispositivos (460 por 680), e a solta, com
    /// botão próprio na barra. Nenhuma existe antes do primeiro uso. As duas têm cantos de 8 px, vidro e sombra nenhuma (PanelWindow).
    /// </summary>
    sealed class TeletextoWindow
    {
        sealed class Janela : PanelWindow
        {
            readonly NaBarraDeTarefas _barra;
            public Janela(bool solta) : base(solta) { Title = NaBarraDeTarefas.Nome; _barra = new NaBarraDeTarefas(this); }
            protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { base.OnClosing(e); if (!e.Cancel) _barra.Dispose(); }
        }

        static Ajustes P => TeletextoStore.Ajustes;
        Janela _acoplada, _solta;
        TeletextoView _v;
        bool _encerrando;

        public bool Solta => P.Solta;
        public PanelWindow Atual => Solta ? _solta : _acoplada;

        public void Abrir()
        {
            _v ??= new TeletextoView(this);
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
            if (Solta) w.ShowSolta(P.X, P.Y, Tokens.AlturaDoPainel); else w.ShowSliding(Tokens.AlturaDoPainel);
            _v.Focus();
        }

        void GuardarLugar()
        {
            if (_solta?.Canto is not { } c || !_solta.IsOpen || c.X <= -30000) return;
            P.X = c.X; P.Y = c.Y;
            TeletextoStore.GravarAjustes();
        }

        /// <summary>Acoplada: perder o foco não a fecha. Solta: fica por cima das outras.</summary>
        public void Fixar(bool sim)
        {
            if (_acoplada != null) _acoplada.Fixo = sim;
            if (_solta != null) _solta.Topmost = sim;
        }

        public void AlternarFixar() { P.Fixado = !P.Fixado; Fixar(P.Fixado); TeletextoStore.GravarAjustes(); _v.Janela(); }

        public void AlternarSolta()
        {
            MenuDeContexto.Fechar();
            Atual?.HideNow();
            P.Solta = !P.Solta;
            TeletextoStore.GravarAjustes();
            Mostrar(Garantir(Solta));
        }

        public void Minimizar() { if (Solta) _solta.Minimizar(); else _acoplada?.HidePanel(); }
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
