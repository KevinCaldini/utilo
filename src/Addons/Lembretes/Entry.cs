using System;
using System.Linq;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Utilo.Addons.Lembretes
{
    /// <summary>
    /// Complemento "Lembretes": avisa na hora marcada pela notificação do Windows (ou pelo aviso próprio quando o
    /// "Não incomodar" está ligado), e pode ler o lembrete em voz alta na saída de som escolhida.
    /// </summary>
    public static class Entry
    {
        static PanelWindow _panel;
        static RemindersView _view;
        static DispatcherTimer _timer;
        static Dispatcher _ui;

        public static void Start(string dir)
        {
            Shell.LogName = "lembretes";
            _ui = Dispatcher.CurrentDispatcher;
            Store.Load();
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _timer.Tick += (_, __) => Check();
            _timer.Start();
            SystemEvents.PowerModeChanged += OnPower;
            // o PC acabou de ligar: o que ficou para trás e ainda está dentro do "até" toca agora
            _ui.BeginInvoke(new Action(Check), DispatcherPriority.ApplicationIdle);
            Shell.Log($"ativo ({Store.Items.Count} lembretes)");
        }

        static void OnPower(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) _ui?.BeginInvoke(new Action(Check));
        }

        public static void Stop()
        {
            _timer?.Stop();
            _timer = null;
            SystemEvents.PowerModeChanged -= OnPower;
            Piper.Cancel();
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _view?.Soltar();
            _panel = null; _view = null;
        }

        static void Check()
        {
            var now = DateTime.Now;
            var due = Store.Items.Where(r => r.Due(now)).ToList();
            if (due.Count == 0) return;
            foreach (var r in due)
            {
                r.LastFired = now;
                r.SnoozeUntil = null;
            }
            Store.Save();
            foreach (var r in due)
            {
                try { Alert.Fire(r, () => Launch()); }
                catch (Exception ex) { Shell.Log("tocar: " + ex.Message); }
            }
        }

        /// <summary>"Adiar 10 min" do aviso.</summary>
        public static void Snooze(string id, int minutes)
        {
            var r = Store.Items.FirstOrDefault(x => x.Id == id);
            if (r == null) return;
            r.SnoozeUntil = DateTime.Now.AddMinutes(minutes);
            Store.Save();
        }

        static void Ensure()
        {
            if (_panel != null) return;
            _panel = new PanelWindow { Title = "Lembretes" };
            _view = new RemindersView(_panel);
            _panel.Body = new PainelComConfiguracoes(_panel, _view);
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): sobe da barra de tarefas.</summary>
        public static void Launch()
        {
            Ensure();
            _view.Prepare(null);
            _panel.ShowSliding(660);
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
