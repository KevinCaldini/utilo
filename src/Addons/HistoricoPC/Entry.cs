using System;
using System.Windows.Threading;

namespace Utilo.Addons.HistoricoPC
{
    /// <summary>
    /// Complemento "Histórico do PC": o que foi criado, baixado, renomeado, movido ou apagado nos discos,
    /// com busca, filtros e atalho para abrir cada item. Windows + H abre (no lugar da digitação por voz).
    /// </summary>
    public static class Entry
    {
        static Monitor _monitor;
        static WorkerThread _keys;
        static KeyboardHook _hook;
        static PanelWindow _panel;
        static ActivityView _view;
        static DispatcherTimer _purge;
        static Dispatcher _ui;
        static volatile bool _replaceWinH;
        static bool _swallowUp;
        internal static PcSettings Settings { get; private set; }

        public static void Start(string dir)
        {
            Shell.LogName = "historicopc";
            _ui = Dispatcher.CurrentDispatcher;
            Settings = PcSettings.Load();
            Store.Load();
            _monitor = new Monitor(_ui, Settings);
            _replaceWinH = Settings.ReplaceWinH;
            _keys = new WorkerThread("Utilo.HistoricoPC");
            _keys.Invoke(() => _hook = new KeyboardHook(OnKey));
            if (Settings.SmartSearch) TextIndex.Start();
            _purge = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
            _purge.Tick += (s, e) => Store.Purge();
            _purge.Start();
            Shell.Log($"ativo ({Store.Items.Count} itens, Windows + H {(Settings.ReplaceWinH ? "ligado" : "desligado")})");
        }

        public static void Stop()
        {
            _purge?.Stop();
            TextIndex.Stop();
            _monitor?.Dispose();
            _monitor = null;
            try { _keys?.Invoke(() => _hook?.Dispose()); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _keys?.Dispose();
            _keys = null; _hook = null;
            Store.SaveNow(true);
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _view?.Soltar();
            _panel = null; _view = null;
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): sobe da barra de tarefas.</summary>
        public static void Launch()
        {
            Ensure();
            _view.Prepare(null);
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
            _view.Prepare(back);
            _panel.ShowInPlace(x, y, w, h);
        }

        internal static void ApplySettings(bool restartMonitor)
        {
            Settings.Save();
            _replaceWinH = Settings.ReplaceWinH;
            if (restartMonitor) _monitor?.Restart(Settings);
        }

        /// <summary>Liga ou desliga a busca inteligente. Desligando, apaga o que foi lido.</summary>
        internal static void SetSmartSearch(bool on)
        {
            Settings.SmartSearch = on;
            Settings.Save();
            if (on)
            {
                TextIndex.Start();
                // as imagens que já estão no histórico entram na fila
                foreach (var a in Store.Items)
                    if ((a.Kind == ActKind.Criou || a.Kind == ActKind.Baixou || a.Kind == ActKind.Renomeou || a.Kind == ActKind.Moveu) && !a.IsDir)
                        TextIndex.Add(a.Path);
                TextIndex.Rescan();
            }
            else TextIndex.Forget();
        }

        // ---------------- Windows + H ----------------

        static bool OnKey(int vk, bool down, bool repeat)
        {
            if (vk != 0x48 /*H*/) return false;
            if (!down)
            {
                if (_swallowUp) { _swallowUp = false; return true; }
                return false;
            }
            if (!_replaceWinH || !KeyboardHook.Win || KeyboardHook.Ctrl || KeyboardHook.Alt || KeyboardHook.Shift) return false;
            _swallowUp = true;
            if (!repeat)
            {
                KeySender.MaskKey(); // soltar a tecla Windows depois não abre o Iniciar
                _ui.BeginInvoke(new Action(Toggle));
            }
            return true; // o Windows não vê o H: a digitação por voz não abre
        }

        static void Toggle()
        {
            Ensure();
            if (_panel.IsOpen) { _panel.HidePanel(); return; }
            _view.Prepare(null);
            _panel.ShowSliding(Settings.PanelHeight > 0 ? Settings.PanelHeight : 640);
        }

        static void Ensure()
        {
            if (_panel != null) return;
            _panel = new PanelWindow { Title = "Histórico do PC" };
            _view = new ActivityView(_panel);
            _panel.Body = _view;
        }
    }
}
