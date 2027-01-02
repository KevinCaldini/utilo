using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;

namespace Utilo.Addons.Microfone
{
    /// <summary>Complemento "Microfone na bandeja": ícone ao lado do relógio que abre o painel do microfone.</summary>
    public static class Entry
    {
        static MicFlyout _flyout;
        static Icon _icon;
        static bool? _lastMute, _lastLight;
        static System.Windows.Threading.DispatcherTimer _watch;

        static TaskbarMicButton _button;
        static System.Windows.Threading.Dispatcher _ui;

        public static void Start(string dir)
        {
            Shell.LogName = "microfone";
            _ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            _flyout = new MicFlyout();
            _flyout.MuteChanged += UpdateIcon;

            // ícone próprio na área de notificação, separado do ícone do Utilo (dá para arrastar para perto do microfone do Windows)
            UseTray();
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

        static GuidTrayIcon _tray;

        static void UseTray()
        {
            _tray = new GuidTrayIcon(GuidTrayIcon.MicGuid, "Microfone", visible: true);
            _tray.Clicked += b =>
            {
                if (b == 0) _flyout?.Toggle();
                else if (b == 1) ToggleMute();
                else
                {
                    bool muted = false; try { Audio.Get(out _, out muted); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    TrayMenu.Show(new[]
                    {
                        new TrayMenu.Item { Glyph = muted ? "\uE720" : "\uF781", Text = muted ? "Ligar o microfone" : "Desligar o microfone", Act = ToggleMute },
                        new TrayMenu.Item { Glyph = Simbolo.Engrenagem, Text = "Configurações de som", Act = () => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:sound") { UseShellExecute = true }); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } } },
                    });
                }
            };
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        public static void Stop()
        {
            _watch?.Stop();
            _button?.Stop(); _button = null;
            if (_tray != null) { _tray.Dispose(); _tray = null; }
            try { _flyout?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _flyout = null;
            _icon?.Dispose(); _icon = null;
        }

        static void ToggleMute()
        {
            try { if (Audio.Get(out _, out bool m)) Audio.SetMute(!m); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            UpdateIcon();
        }

        static void UpdateIcon()
        {
            bool has = false, mute = false; float vol = 0;
            try { has = Audio.Get(out vol, out mute); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            bool state = !has || mute;
            if (_button != null) { _button.Muted = state; return; }
            if (_tray == null) return;
            string tip = !has ? "Sem microfone" : mute ? "Microfone desligado" : $"Microfone: {Math.Round(vol * 100)}%";
            bool light = false;
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                light = k?.GetValue("SystemUsesLightTheme") is int v && v == 1;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            // redesenha quando muda o mudo ou o tema da barra (no claro, cinza bem escuro em vez de branco)
            if (_lastMute == state && _lastLight == light && _icon != null) { _tray.Update(null, tip); return; }
            _lastMute = state; _lastLight = light;
            var old = _icon;
            _icon = MicIcon.TrayIcon(Math.Max(16, Forms.SystemInformation.SmallIconSize.Width), light ? System.Windows.Media.Color.FromRgb(0x3A, 0x3A, 0x3A) : System.Windows.Media.Colors.White, state);
            _tray.Update(_icon, tip);
            old?.Dispose();
        }
    }
}
