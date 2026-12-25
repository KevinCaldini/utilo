using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Utilo.Addons
{
    /// <summary>
    /// Ícone da área de notificação com identidade própria (GUID). O Utilo e o microfone usam GUIDs diferentes,
    /// então o Windows trata cada um separado: um pode ficar visível e o outro na setinha.
    /// </summary>
    public sealed class GuidTrayIcon : Forms.NativeWindow, IDisposable
    {
        public static readonly Guid UtiloGuid = new Guid("B3A1D6E2-5C47-4F0B-8E29-7D1C4A9F6B20");
        public static readonly Guid MicGuid = new Guid("6E2B7C1A-3F4D-4B8E-9A51-0C7D2E8F4A13");
        readonly Guid IconGuid;
        readonly bool _visible;
        readonly string _tipHint;
        const int CallbackMsg = 0x8000 + 0x4D; // WM_APP + 'M'
        readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        bool _useGuid = true, _added;
        IntPtr _hIcon;
        string _tip;
        DateTime _dblAt = DateTime.MinValue;
        System.Windows.Threading.DispatcherTimer _espera;
        (string Titulo, string Texto, bool Mudo)? _aviso;

        public event Action<int> Clicked; // 0 esquerdo, 1 meio, 2 direito
        public event Action BalloonClicked;

        /// <summary>Aviso do Windows saindo do ícone (vira uma notificação no Windows 11).</summary>
        public void ShowBalloon(string title, string text, bool silent = false)
        {
            if (!_added) { _aviso = (title, text, silent); return; } // logo no logon: sai quando o ícone entrar
            var d = Data();
            d.uFlags |= 0x10; // NIF_INFO
            d.szInfoTitle = title.Length > 63 ? title[..63] : title;
            d.szInfo = text.Length > 255 ? text[..255] : text;
            d.dwInfoFlags = silent ? 0x10 : 0; // NIIF_NOSOUND: quem chamou toca o próprio som
            Shell_NotifyIcon(NIM_MODIFY, ref d);
        }

        /// <param name="visible">Como nasce: visível na barra (true) ou dentro da setinha (false).</param>
        public GuidTrayIcon(Guid guid, string tip, bool visible)
        {
            IconGuid = guid; _tip = tip; _tipHint = tip; _visible = visible;
            CreateHandle(new Forms.CreateParams { Caption = "Utilo.Tray." + guid.ToString("N")[..8] });
        }

        public void Update(System.Drawing.Icon icon, string tip)
        {
            if (icon != null) _hIcon = icon.Handle;
            if (tip != null) _tip = tip.Length > 120 ? tip[..120] : tip;
            // esperando a barra de tarefas: quem tenta é o relógio, para não pedir mais vezes que o combinado
            if (_added) Modify(); else if (_espera?.IsEnabled != true) Add();
        }

        NOTIFYICONDATA Data()
        {
            var d = new NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = Handle,
                uID = 1,
                uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP,
                uCallbackMessage = CallbackMsg,
                hIcon = _hIcon,
                szTip = _tip,
                szInfo = "", szInfoTitle = "",
            };
            if (_useGuid) { d.uFlags |= NIF_GUID; d.guidItem = IconGuid; }
            return d;
        }

        /// <summary>
        /// No logon o Utilo costuma chegar antes da barra de tarefas (ou com ela ocupada): tenta de novo em 0,2 s, espaçando
        /// até 15 s. O aviso TaskbarCreated do Explorer chama na hora, se vier antes.
        /// </summary>
        void Esperar()
        {
            if (_espera == null)
            {
                _espera = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                _espera.Tick += (_, __) => { _espera.Stop(); if (!_added) Add(); };
            }
            else _espera.Interval = TimeSpan.FromMilliseconds(Math.Min(15000, _espera.Interval.TotalMilliseconds * 1.5));
            _espera.Start();
        }

        void Add()
        {
            _useGuid = true;
            if (FindWindow("Shell_TrayWnd", null) == IntPtr.Zero) { Esperar(); return; }
            var d = Data();
            bool ok = Shell_NotifyIcon(NIM_ADD, ref d);
            if (!ok && _useGuid)
            {
                // o GUID ficou preso a um caminho antigo do programa: remove e tenta de novo; se não der, sem GUID
                Shell_NotifyIcon(NIM_DELETE, ref d);
                ok = Shell_NotifyIcon(NIM_ADD, ref d);
                if (!ok) { _useGuid = false; d = Data(); ok = Shell_NotifyIcon(NIM_ADD, ref d); }
            }
            if (!ok) { if (_espera == null) Shell.Log("ícone " + _tipHint + ": a barra de tarefas ainda não aceitou, tentando de novo"); Esperar(); return; }
            _espera?.Stop(); _espera = null;
            _added = true;
            d.uTimeoutOrVersion = 4; // NOTIFYICON_VERSION_4
            Shell_NotifyIcon(NIM_SETVERSION, ref d);
            PromoteOnce();
            if (_aviso is { } a) { _aviso = null; ShowBalloon(a.Titulo, a.Texto, a.Mudo); }
        }

        void Modify()
        {
            var d = Data();
            if (!Shell_NotifyIcon(NIM_MODIFY, ref d)) { _added = false; Add(); }
        }

        protected override void WndProc(ref Forms.Message m)
        {
            if (m.Msg == CallbackMsg)
            {
                int ev = (int)((long)m.LParam & 0xFFFF);
                if (ev == 0x405) { BalloonClicked?.Invoke(); return; } // NIN_BALLOONUSERCLICK
                if (ev != 0x200) Shell.Log($"ícone {_tipHint}: evento 0x{ev:X}");
                // Com NOTIFYICON_VERSION_4 um clique chega como WM_LBUTTONUP *e* NIN_SELECT.
                // Só o NIN_SELECT vale; tratar os dois abria e já fechava o painel (o "abre até a metade e some").
                // o segundo clique de um clique duplo (0x203) não conta: senão o painel fecha e abre de novo
                if (ev == 0x203) { _dblAt = DateTime.Now; return; }
                if (ev == NIN_SELECT || ev == NIN_KEYSELECT) { if ((DateTime.Now - _dblAt).TotalMilliseconds > 600) Clicked?.Invoke(0); }
                else if (ev == WM_MBUTTONUP) Clicked?.Invoke(1);
                else if (ev == WM_CONTEXTMENU) Clicked?.Invoke(2);
                return;
            }
            if (_taskbarCreated != 0 && m.Msg == (int)_taskbarCreated) { _added = false; Add(); return; }
            base.WndProc(ref m);
        }

        // Na primeira vez, coloca o ícone onde ele deve nascer (visível ou na setinha). Depois, vale o que a pessoa escolher.
        void PromoteOnce()
        {
            var flag = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", "icone-" + IconGuid.ToString("N")[..8]);
            if (File.Exists(flag)) return;
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            int tries = 0;
            t.Tick += (s, e) => { tries++; if (TryPlace(flag, byTip: tries > 6) || tries >= 20) t.Stop(); };
            t.Start();
        }

        bool TryPlace(string flag, bool byTip)
        {
            try
            {
                var exe = Path.GetFileName(Environment.ProcessPath ?? "Utilo.exe");
                using var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
                if (root == null) return false;
                string g = IconGuid.ToString();
                foreach (var name in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(name, true);
                    if (k == null) continue;
                    var path = k.GetValue("ExecutablePath") as string ?? "";
                    if (!path.EndsWith(exe, StringComparison.OrdinalIgnoreCase)) continue;
                    bool mine = false;
                    foreach (var vn in k.GetValueNames())
                        if ((k.GetValue(vn)?.ToString() ?? "").Contains(g, StringComparison.OrdinalIgnoreCase)) { mine = true; break; }
                    if (!mine && byTip)
                    {
                        var tip = k.GetValue("InitialTooltip") as string ?? "";
                        mine = _tipHint == "Utilo" ? tip == "Utilo" : tip.Contains("icrofone", StringComparison.OrdinalIgnoreCase);
                    }
                    if (!mine) continue;
                    k.SetValue("IsPromoted", _visible ? 1 : 0, RegistryValueKind.DWord);
                    Directory.CreateDirectory(Path.GetDirectoryName(flag));
                    File.WriteAllText(flag, DateTime.Now.ToString("o"));
                    Shell.Log($"ícone {_tipHint}: {(_visible ? "visível" : "na setinha")} ({name})");
                    return true;
                }
            }
            catch (Exception ex) { Shell.Log("posição do ícone: " + ex.Message); }
            return false;
        }

        public void Dispose()
        {
            _espera?.Stop();
            if (_added) { var d = Data(); Shell_NotifyIcon(NIM_DELETE, ref d); _added = false; }
            DestroyHandle();
        }

        const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
        const int NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_GUID = 0x20, NIF_SHOWTIP = 0x80;
        const int WM_LBUTTONUP = 0x202, WM_MBUTTONUP = 0x208, WM_CONTEXTMENU = 0x7B, NIN_SELECT = 0x400, NIN_KEYSELECT = 0x401;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NOTIFYICONDATA
        {
            public int cbSize; public IntPtr hWnd; public int uID; public int uFlags; public int uCallbackMessage; public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public int dwState, dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public int uTimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public int dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(int msg, ref NOTIFYICONDATA d);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string s);
    }
}
