using System;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>
    /// Extensão "Desligar PC": desliga o computador em dias da semana, pela escala de trabalho ou num timer de até 30 dias. Com o painel fechado só existe um relógio,
    /// marcado para o próximo desligamento; sem nada agendado, nem ele.
    /// </summary>
    public static class Entry
    {
        static PanelWindow _painel;
        static PainelView _view;

        public static void Start(string dir)
        {
            Shell.LogName = "desligarpc";
            Vigia.Start();
        }

        public static void Stop()
        {
            _view?.Sair();
            Vigia.Stop();
            try { _painel?.Close(); } catch (Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _painel = null; _view = null;
        }

        static void Garantir()
        {
            if (_view != null) return;
            _painel = new PanelWindow { Title = "Desligar PC" };
            _painel.Body = _view = new PainelView(_painel);
        }

        /// <summary>Acionado pelo Utilo (menu rápido, Meus Apps ou favorito): sobe da barra de tarefas.</summary>
        public static void Launch()
        {
            Garantir();
            _view.Preparar(null);
            _painel.ShowSliding(Tokens.AlturaDoPainel);
        }

        public static void Options() => Launch();

        /// <summary>Aberto pelo card do Utilo: no mesmo lugar e do mesmo tamanho da tela dele.</summary>
        public static void Open(int x, int y, int w, int h, Action back)
        {
            Garantir();
            _view.Preparar(back);
            _painel.ShowInPlace(x, y, w, h);
        }
    }
}
