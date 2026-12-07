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

        public static void Start(string dir)
        {
            Shell.LogName = "microfone";
            _flyout = new MicFlyout();
            _flyout.MuteChanged += UpdateIcon;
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
            UpdateIcon();
            // mudo trocado por outro programa (Teams, Discord...): atualiza o ícone
            _watch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            _watch.Tick += (s, e) => UpdateIcon();
            _watch.Start();
            Shell.Log("ativo");
        }

        public static void Stop()
        {
            _watch?.Stop();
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
            if (_tray == null) return;
            bool has = false, mute = false; float vol = 0;
            try { has = Audio.Get(out vol, out mute); } catch { }
            bool state = !has || mute;
            string tip = !has ? "Sem microfone" : mute ? "Microfone desligado" : $"Microfone: {Math.Round(vol * 100)}%";
            try { _tray.Text = tip.Length > 63 ? tip[..63] : tip; } catch { }
            if (_lastMute == state && _icon != null) return;
            _lastMute = state;
            var old = _icon;
            _icon = Draw(state);
            _tray.Icon = _icon;
            old?.Dispose();
        }

        /// <summary>Desenha o ícone do microfone (branco na barra escura, preto na clara; riscado quando desligado).</summary>
        static Icon Draw(bool muted)
        {
            int size = Forms.SystemInformation.SmallIconSize.Width;
            if (size < 16) size = 16;
            bool light = false;
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                light = k?.GetValue("SystemUsesLightTheme") is int v && v == 1;
            }
            catch { }
            var color = light ? Color.FromArgb(28, 28, 28) : Color.White;
            using var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(size / 16f, size / 16f);
                using var pen = new Pen(color, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                using (var body = new GraphicsPath())
                {
                    body.AddArc(5.5f, 1f, 5f, 5f, 180, 180);
                    body.AddLine(10.5f, 3.5f, 10.5f, 7.5f);
                    body.AddArc(5.5f, 5f, 5f, 5f, 0, 180);
                    body.CloseFigure();
                    g.DrawPath(pen, body);
                }
                g.DrawArc(pen, 3f, 3.5f, 10f, 9f, 0, 180);
                g.DrawLine(pen, 8f, 12.5f, 8f, 15f);
                if (muted)
                {
                    using var slash = new Pen(Color.FromArgb(255, 99, 99), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    g.DrawLine(slash, 2f, 2f, 14f, 14f);
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }
}
