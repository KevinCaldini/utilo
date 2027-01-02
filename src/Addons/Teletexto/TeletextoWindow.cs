using System;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// O painel que sobe à direita da barra de tarefas, no tamanho da Prévia de Dispositivos (460 por 680), com cantos de 8 px, vidro e sombra nenhuma (PanelWindow).
    /// Não existe antes do primeiro uso. Fecha com um clique fora, com o Esc ou pelo ícone que o abriu.
    /// </summary>
    sealed class TeletextoWindow
    {
        sealed class Janela : PanelWindow
        {
            readonly NaBarraDeTarefas _barra;
            public Janela() { Title = NaBarraDeTarefas.Nome; _barra = new NaBarraDeTarefas(this); }
            protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { base.OnClosing(e); if (!e.Cancel) _barra.Dispose(); }
        }

        Janela _w;
        TeletextoView _v;

        public PanelWindow Atual => _w;

        public void Abrir()
        {
            if (_w == null)
            {
                _v = new TeletextoView(this);
                _w = new Janela { Body = _v };
                _w.Hidden += () => _v?.Escondida();
            }
            if (_w.IsOpen) { _w.BringToFront(); return; }
            _w.ShowSliding(Tokens.AlturaDoPainel);
            _v.Focus();
        }

        public void Fechar() => _w?.HidePanel();

        public void Encerrar()
        {
            _v?.Soltar();
            try { _w?.HideNow(); _w?.Close(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); }
            _w = null; _v = null;
        }
    }
}
