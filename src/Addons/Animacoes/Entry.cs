using System;

namespace Utilo.Addons.Animacoes
{
    /// <summary>
    /// Extensão "Animações": animações rápidas por cima da tela, que não pegam o foco nem o clique, ao mover itens
    /// para a lixeira e ao capturar a tela. Nada fica rodando parado: só a escuta da lixeira e da área de
    /// transferência (avisos do próprio Windows), e o palco da animação existe só enquanto ela toca.
    /// </summary>
    public static class Entry
    {
        static PanelWindow _panel;
        static AnimView _view;
        static TrashWatch _trash;
        static ShotWatch _shot;
        static MinWatch _min;

        public static void Start(string dir)
        {
            Shell.LogName = "animacoes";
            Settings.Load();
            try { _trash = new TrashWatch(); } catch (Exception ex) { Shell.Log("lixeira: " + ex.Message); }
            try { _shot = new ShotWatch(); } catch (Exception ex) { Shell.Log("captura: " + ex.Message); }
            try { _min = new MinWatch(); } catch (Exception ex) { Shell.Log("minimizar: " + ex.Message); }
            Taskbar.Refresh();
            var c = Settings.Current;
            Shell.Log($"ativo (lixeira {(c.Trash ? c.TrashPreset : "desligada")}, captura {(c.Shot ? c.ShotPreset : "desligada")}, minimizar {(c.MinRestore ? c.MinPreset + "/" + c.MinModo : "desligado")})");
        }

        public static void Stop()
        {
            Settings.Flush();
            _trash?.Dispose(); _trash = null;
            _shot?.Dispose(); _shot = null;
            _min?.Dispose(); _min = null;
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _panel = null; _view = null;
        }

        static void Ensure()
        {
            if (_panel != null) return;
            _panel = new PanelWindow { Title = "Animações" };
            _view = new AnimView(_panel);
            _panel.Body = new PainelComConfiguracoes(_panel, _view);
            _panel.Hidden += Settings.Flush;
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): sobe da barra de tarefas.</summary>
        public static void Launch()
        {
            Ensure();
            _view.Prepare(null);
            _panel.ShowSliding(560);
        }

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
