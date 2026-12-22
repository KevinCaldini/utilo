using System;
using System.Windows.Threading;

namespace Utilo.Addons.Historico
{
    /// <summary>
    /// Complemento "Histórico da área de transferência": guarda tudo o que é copiado (texto, links, imagens e arquivos),
    /// mesmo depois de desligar o PC. Windows + V abre o histórico do Utilo no lugar do Windows.
    /// </summary>
    public static class Entry
    {
        static Watcher _watcher;
        static PanelWindow _panel;
        static HistoryView _view;
        static DispatcherTimer _purge;
        internal static HistSettings Settings { get; private set; }

        public static void Start(string dir)
        {
            Shell.LogName = "historico";
            Settings = HistSettings.Load();
            Store.Load();
            _watcher = new Watcher(Dispatcher.CurrentDispatcher, Settings.ReplaceWinV);
            _watcher.HotkeyPressed += OnHotkey;
            _purge = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
            _purge.Tick += (s, e) => Store.Purge();
            _purge.Start();
            Shell.Log($"ativo ({Store.Items.Count} itens, Windows + V {(Settings.ReplaceWinV ? "ligado" : "desligado")})");
        }

        public static void Stop()
        {
            _purge?.Stop();
            _watcher?.Dispose();
            _watcher = null;
            Store.SaveNow(true);
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _view?.Soltar();
            _panel = null; _view = null;
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): sobe da barra de tarefas.</summary>
        public static void Launch()
        {
            Ensure();
            _view.Prepare(null, _watcher?.LastTarget ?? IntPtr.Zero);
            _panel.ShowSliding(Settings.PanelHeight > 0 ? Settings.PanelHeight : 640);
        }

        /// <summary>Opções da extensão (Meus Apps > três pontinhos > Mais opções).</summary>
        public static void Options()
        {
            Launch();
            _view.ShowSettings();
        }

        /// <summary>Aberto pelo card do Utilo: aparece no mesmo lugar e do mesmo tamanho da tela do Utilo.</summary>
        public static void Open(int x, int y, int w, int h, Action back)
        {
            Ensure();
            double sc = PanelWindow.Scale(new PanelWindow.POINT { X = x + w / 2, Y = y + h / 2 });
            if (Math.Abs(Settings.PanelHeight - h / sc) > 1) { Settings.PanelHeight = h / sc; Settings.Save(); }
            _view.Prepare(back, _watcher?.LastTarget ?? IntPtr.Zero);
            _panel.ShowInPlace(x, y, w, h);
        }

        internal static void ApplyWinV()
        {
            if (_watcher != null) _watcher.ReplaceWinV = Settings.ReplaceWinV;
        }

        static void OnHotkey(IntPtr foreground)
        {
            Ensure();
            if (_panel.IsOpen) { _panel.HidePanel(); return; }
            _view.Prepare(null, foreground);
            _panel.ShowSliding(Settings.PanelHeight > 0 ? Settings.PanelHeight : 640);
        }

        static void Ensure()
        {
            if (_panel != null) return;
            _panel = new PanelWindow { Title = "Área de transferência" };
            _view = new HistoryView(_panel);
            _panel.Body = _view;
        }
    }
}
