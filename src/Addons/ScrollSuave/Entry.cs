using System;

namespace Utilo.Addons.ScrollSuave
{
    /// <summary>
    /// Extensão "Scroll Suave no Explorador": a roda do mouse no Explorador de Arquivos desliza com a mesma sensação das
    /// telas do Utilo (rápida no começo, freando no fim), em vez de saltar de 3 em 3 linhas. Roda por fora do Explorador
    /// (gancho do mouse do próprio Utilo); desligada, não deixa nada rodando.
    /// </summary>
    public static class Entry
    {
        static Motor _motor;
        static PanelWindow _panel;
        static ScrollView _view;

        public static void Start(string dir)
        {
            Shell.LogName = "scrollsuave";
            Settings.Load();
            Aplicar();
            Shell.Log("ativo (" + (Settings.Current.Ligado ? "ligado" : "desligado") + ")");
        }

        public static void Stop()
        {
            Settings.Flush();
            Desligar();
            try { _panel?.Close(); } catch (InvalidOperationException ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            _panel = null; _view = null;
        }

        /// <summary>Algo mudou nas opções: liga, desliga ou só passa os valores novos ao motor (sem refazer o gancho).</summary>
        public static void Aplicar()
        {
            var c = Settings.Current;
            if (!c.Ligado) { Desligar(); return; }
            var op = new Motor.Opcoes(c.Lista, c.Navegacao, c.Paineis, c.IgnorarCtrl, c.Distancia, c.Inercia);
            if (_motor == null) _motor = new Motor(op);
            else _motor.Atualizar(op);
        }

        static void Desligar()
        {
            if (_motor == null) return;
            try { _motor.Dispose(); } catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            _motor = null;
        }

        static void Ensure()
        {
            if (_panel != null) return;
            _panel = new PanelWindow { Title = "Scroll Suave no Explorador" };
            _view = new ScrollView(_panel);
            _panel.Body = _view;
            _panel.Hidden += Settings.Flush;
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): sobe da barra de tarefas.</summary>
        public static void Launch()
        {
            Ensure();
            _view.Prepare(null);
            _panel.ShowSliding(620);
        }

        public static void Options() => Launch();

        /// <summary>Aberto pelo card do Utilo: aparece no mesmo lugar e do mesmo tamanho da tela do Utilo (deslizando).</summary>
        public static void Open(int x, int y, int w, int h, Action back)
        {
            Ensure();
            _view.Prepare(back);
            _panel.ShowInPlace(x, y, w, h);
        }
    }
}
