using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;

namespace Utilo.Addons.Microfone
{
    /// <summary>Complemento "Microfone na bandeja": ícone ao lado do relógio que abre o painel do microfone.</summary>
    public static class Entry
    {
        static Forms.NotifyIcon _tray;
        static MicFlyout _flyout;
        static Icon _icon;
        static bool? _lastMute;
        static System.Windows.Threading.DispatcherTimer _watch;

        static TaskbarMicButton _button;
        static System.Windows.Threading.Dispatcher _ui;

        public static void Start(string dir)
        {
            Shell.LogName = "microfone";
            _ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            _flyout = new MicFlyout();
            _flyout.MuteChanged += UpdateIcon;

            // fica dentro da barra de tarefas, perto do relógio (separado do ícone do Utilo).
            // Logo depois de ligar o PC a barra pode ainda não estar pronta: tenta de novo por um tempo.
            if (!TryButton())
            {
                int tries = 0;
                var retry = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                retry.Tick += (s, e) =>
                {
                    if (_flyout == null) { retry.Stop(); return; }
                    if (TryButton()) { retry.Stop(); UpdateIcon(); return; }
                    if (++tries >= 10) { retry.Stop(); UseTray(); UpdateIcon(); }
                };
                retry.Start();
            }
            UpdateIcon();
            // mudo trocado por outro programa (Teams, Discord...): atualiza o ícone
            _watch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            _watch.Tick += (s, e) => UpdateIcon();
            _watch.Start();
            Shell.Log("ativo");
        }

        static bool TryButton()
        {
            var b = new TaskbarMicButton();
            b.Clicked += x => _ui.BeginInvoke(new Action(() => { if (x == 1) ToggleMute(); else _flyout?.Toggle(); }));
            if (!b.TryStart()) { Shell.Log("botão na barra ainda não deu"); return false; }
            _button = b;
            return true;
        }

        static void UseTray()
        {
            Shell.Log("sem botão na barra, usando a bandeja");
            _tray = new Forms.NotifyIcon { Visible = true };
            _tray.MouseUp += (s, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left) _flyout.Toggle();
                else if (e.Button == Forms.MouseButtons.Middle) ToggleMute();
            };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Ligar ou desligar o microfone", null, (s, e) => ToggleMute());
            menu.Items.Add("Configurações de som", null, (s, e) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:sound") { UseShellExecute = true }); } catch { }
            });
            _tray.ContextMenuStrip = menu;
        }

        public static void Stop()
        {
            _watch?.Stop();
            _button?.Stop(); _button = null;
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
            try { _flyout?.Close(); } catch { }
            _flyout = null;
            _icon?.Dispose(); _icon = null;
        }

        static void ToggleMute()
        {
            try { if (Audio.Get(out _, out bool m)) Audio.SetMute(!m); } catch { }
            UpdateIcon();
        }

        static void UpdateIcon()
        {
            bool has = false, mute = false; float vol = 0;
            try { has = Audio.Get(out vol, out mute); } catch { }
            bool state = !has || mute;
            if (_button != null) { _button.Muted = state; return; }
            if (_tray == null) return;
            string tip = !has ? "Sem microfone" : mute ? "Microfone desligado" : $"Microfone: {Math.Round(vol * 100)}%";
            try { _tray.Text = tip.Length > 63 ? tip[..63] : tip; } catch { }
            if (_lastMute == state && _icon != null) return;
            _lastMute = state;
            bool light = false;
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                light = k?.GetValue("SystemUsesLightTheme") is int v && v == 1;
            }
            catch { }
            var old = _icon;
            _icon = MicIcon.TrayIcon(Math.Max(16, Forms.SystemInformation.SmallIconSize.Width), light ? System.Windows.Media.Color.FromRgb(28, 28, 28) : System.Windows.Media.Colors.White, state);
            _tray.Icon = _icon;
            old?.Dispose();
        }
    }
}
