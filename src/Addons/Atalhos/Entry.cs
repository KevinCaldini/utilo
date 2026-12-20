using System;
using System.Windows.Threading;

namespace Utilo.Addons.Atalhos
{
    /// <summary>
    /// Complemento "Atalhos de texto": digitar um código (ex.: /mcd) em qualquer programa troca pelo texto salvo,
    /// com a formatação exata (espaços, linhas, tabulação) e a imagem, se tiver.
    /// </summary>
    public static class Entry
    {
        static Expander _expander;
        static PanelWindow _panel;
        static SnippetsView _view;

        public static void Start(string dir)
        {
            Shell.LogName = "atalhos";
            Store.Load();
            _expander = new Expander(Dispatcher.CurrentDispatcher);
            Store.Changed += OnChanged;
            Shell.Log($"ativo ({Store.Items.Count} atalhos)");
        }

        static void OnChanged() => _expander?.Reload();

        public static void Stop()
        {
            Store.Changed -= OnChanged;
            _expander?.Dispose();
            _expander = null;
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _panel = null; _view = null;
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): sobe da barra de tarefas.</summary>
        public static void Launch()
        {
            if (_panel == null)
            {
                _panel = new PanelWindow { Title = "Atalhos de texto" };
                _view = new SnippetsView(_panel);
                _panel.Body = _view;
            }
            _view.Prepare(null);
            _panel.ShowSliding(640);
        }

        /// <summary>Opções da extensão (Meus Apps > três pontinhos > Mais opções).</summary>
        public static void Options()
        {
            Launch();
            _view.ShowSettingsNow();
        }

        /// <summary>Aberto pelo card do Utilo: aparece no mesmo lugar e do mesmo tamanho da tela do Utilo.</summary>
        public static void Open(int x, int y, int w, int h, Action back)
        {
            if (_panel == null)
            {
                _panel = new PanelWindow { Title = "Atalhos de texto" };
                _view = new SnippetsView(_panel);
                _panel.Body = _view;
            }
            _view.Prepare(back);
            _panel.ShowInPlace(x, y, w, h);
        }
    }
}
