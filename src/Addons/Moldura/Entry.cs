using System;

namespace Utilo.Addons.Moldura
{
    /// <summary>
    /// Extensão "Moldura e Bordas Arredondadas de Tela": uma moldura fina em volta da área de trabalho de cada monitor,
    /// com os 4 cantos de dentro arredondados. Fica acima do papel de parede e dos ícones, nunca sobre a barra de tarefas.
    /// As opções ficam só no Utilo (sem ícone na bandeja).
    /// </summary>
    public static class Entry
    {
        static PanelWindow _panel;
        static FrameView _view;

        public static void Start(string dir)
        {
            Shell.LogName = "moldura";
            Settings.Load();
            Overlay.Start();
            var c = Settings.Current;
            Shell.Log($"ativo ({c.Thickness} px, cantos {c.Radius} px, {c.Style}, {c.Scope})");
        }

        public static void Stop()
        {
            Settings.Flush();
            Overlay.Stop();
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _panel = null; _view = null;
        }

        static void Ensure()
        {
            if (_panel != null) return;
            _panel = new PanelWindow { Title = "Moldura de tela" };
            _view = new FrameView(_panel);
            _panel.Body = new PainelComConfiguracoes(_panel, _view);
            _panel.Hidden += Settings.Flush;
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): sobe da barra de tarefas.</summary>
        public static void Launch()
        {
            Ensure();
            _view.Prepare(null);
            _panel.ShowSliding(700);
        }

        /// <summary>Opções da extensão (Meus Apps > três pontinhos > Mais opções).</summary>
        public static void Options() => Launch();

        /// <summary>Aberto pelo card do Utilo: aparece no mesmo lugar e do mesmo tamanho da tela do Utilo.</summary>
        public static void Open(int x, int y, int w, int h, Action back)
        {
            Ensure();
            _view.Prepare(back);
            _panel.ShowInPlace(x, y, w, h);
        }
    }
}
