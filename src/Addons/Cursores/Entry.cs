using System;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.Cursores
{
    /// <summary>
    /// Extensão "Cursores": cursores do Windows no estilo do Windows 11 (seta sem cauda, cantos suaves, borda cinza
    /// fina e sombra leve), em 10 estilos, nas cores do tema (claro, escuro ou seguindo o Windows) ou numa cor
    /// escolhida. Os arquivos são desenhados na hora (nenhuma imagem pronta) e os cursores de antes ficam guardados.
    /// </summary>
    public static class Entry
    {
        static Dispatcher _ui;
        static PanelWindow _panel;
        static CursorView _view;
        static DispatcherTimer _soon;
        static bool _lastLight;

        /// <summary>Aplicando agora (a tela mostra "Aplicando...").</summary>
        public static bool Busy { get; private set; }
        public static event Action BusyChanged;

        public static void Start(string dir)
        {
            Shell.LogName = "cursores";
            _ui = Dispatcher.CurrentDispatcher;
            Settings.Load();
            _lastLight = ThemeKit.SystemLight();
            _soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _soon.Tick += (_, __) => { _soon.Stop(); ApplyNow(); };
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnTheme;
            var c = Settings.Current;
            // ligado: confere se o Windows ainda está com os nossos e com as cores certas (o tema pode ter mudado)
            if (c.Enabled && (!Aplicar.Active() || c.Applied != Signature())) ApplyNow();
            Shell.Log($"ativo ({(c.Enabled ? "ligado" : "desligado")}, {c.Style}, {c.Mode})");
        }

        public static void Stop()
        {
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnTheme;
            _soon?.Stop();
            Settings.Flush();
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _view?.Soltar();
            _panel = null; _view = null;
            // os cursores continuam no Windows (os arquivos ficam fora da pasta da extensão)
        }

        public static Palette CurrentPalette() => Palette.For(Settings.Current, ThemeKit.SystemLight());

        static string Signature()
        {
            var c = Settings.Current;
            var p = CurrentPalette();
            return $"{c.Style}|{Tint.Hex(p.Fill)}|{Tint.Hex(p.Border)}|{Tint.Hex(p.Accent)}|{c.Size}|{c.Outline}|v4";
        }

        /// <summary>Algo mudou nas opções: aplica pouco depois (arrastar pelas cores não gera um conjunto por passo).</summary>
        public static void Changed()
        {
            Settings.Touch();
            if (!Settings.Current.Enabled) return;
            _soon.Stop(); _soon.Start();
        }

        public static void SetEnabled(bool on)
        {
            var c = Settings.Current;
            if (c.Enabled == on) return;
            c.Enabled = on;
            Settings.Touch();
            if (on) ApplyNow();
            else
            {
                _soon.Stop();
                c.Applied = null;
                Task.Run(Aplicar.Restore);
            }
        }

        static async void ApplyNow()
        {
            var c = Settings.Current;
            if (!c.Enabled) return;
            string sig = Signature();
            SetBusy(true);
            bool ok = await Aplicar.ApplyAsync(c.Style, CurrentPalette(), c.Shrink, c.OutlineWidth);
            SetBusy(false);
            if (ok) { c.Applied = sig; Settings.Touch(); }
        }

        static void SetBusy(bool b)
        {
            Busy = b;
            BusyChanged?.Invoke();
        }

        // modo automático: o Windows trocou entre claro e escuro
        static void OnTheme(object s, Microsoft.Win32.UserPreferenceChangedEventArgs e)
        {
            if (e.Category != Microsoft.Win32.UserPreferenceCategory.General) return;
            _ui?.BeginInvoke(new Action(() =>
            {
                bool light = ThemeKit.SystemLight();
                if (light == _lastLight) return;
                _lastLight = light;
                _view?.Refresh();
                if (Settings.Current.Mode == "auto") Changed();
            }));
        }

        static void Ensure()
        {
            if (_panel != null) return;
            _panel = new PanelWindow { Title = "Cursores" };
            _view = new CursorView(_panel);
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
