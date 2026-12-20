using System;
using System.Windows;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// Extensão "Clima na Tela": neve em pixels ou chuva com poça caindo pela tela, acumulando na beira de cima da
    /// barra de tarefas. Não pega clique nem foco. Escondida (pelo modo escolhido) ou desligada, o laço para.
    /// </summary>
    public static class Entry
    {
        static PanelWindow _panel;
        static ClimaView _view;

        public static void Start(string dir)
        {
            Shell.LogName = "clima";
            Settings.Load();
            try { Clima.Start(); } catch (Exception ex) { Shell.Log("iniciar: " + ex.Message); }
            var c = Settings.Current;
            Shell.Log($"ativo ({(c.Ligado ? c.Efeito : "desligado")}, {c.Visibilidade})");
        }

        public static void Stop()
        {
            Settings.Flush();
            try { Clima.Stop(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _panel = null; _view = null;
        }

        /// <summary>Acionar (ícone no menu da barra, botão de abrir no Utilo): abre o painel com as opções.</summary>
        public static void Launch() => Options();

        /// <summary>Configurações no painel que sobe da barra de tarefas.</summary>
        public static void Options()
        {
            if (_panel == null)
            {
                _panel = new PanelWindow { Title = "Clima na Tela" };
                _view = new ClimaView(_panel);
                _panel.Body = _view;
                _panel.Hidden += Settings.Flush;
            }
            _view.Prepare(null);
            _panel.ShowSliding(600);
        }

        /// <summary>Configurações dentro da tela da extensão no Utilo.</summary>
        public static FrameworkElement Embed() => new ClimaView(null);
    }
}
