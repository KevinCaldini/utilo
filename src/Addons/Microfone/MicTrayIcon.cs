using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Utilo.Addons.Microfone
{
    /// <summary>
    /// Ícone do microfone na área de notificação, com identidade própria (GUID): o Windows trata ele
    /// separado do ícone do Utilo, então cada um pode ficar visível ou na setinha sem arrastar o outro.
    /// </summary>
    sealed class MicTrayIcon : Forms.NativeWindow, IDisposable
    {
        static readonly Guid IconGuid = new Guid("6E2B7C1A-3F4D-4B8E-9A51-0C7D2E8F4A13");
        const int CallbackMsg = 0x8000 + 0x4D; // WM_APP + 'M'
        readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        bool _useGuid = true, _added;
        IntPtr _hIcon;
        string _tip = "Microfone";

        public event Action<int> Clicked; // 0 esquerdo, 1 meio, 2 direito

        public MicTrayIcon()
        {
            CreateHandle(new Forms.CreateParams { Caption = "Utilo.MicTray" });
        }

        public void Update(System.Drawing.Icon icon, string tip)
        {
            if (icon != null) _hIcon = icon.Handle;
            if (tip != null) _tip = tip.Length > 120 ? tip[..120] : tip;
            if (!_added) Add(); else Modify();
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

        void Add()
        {
            var d = Data();
            bool ok = Shell_NotifyIcon(NIM_ADD, ref d);
            if (!ok && _useGuid)
            {
                // o GUID ficou preso a um caminho antigo do programa: remove e tenta de novo; se não der, sem GUID
                Shell_NotifyIcon(NIM_DELETE, ref d);
                ok = Shell_NotifyIcon(NIM_ADD, ref d);
                if (!ok) { _useGuid = false; d = Data(); ok = Shell_NotifyIcon(NIM_ADD, ref d); }
            }
            if (!ok) { Shell.Log("ícone do microfone: NIM_ADD falhou"); return; }
            _added = true;
            d.uTimeoutOrVersion = 4; // NOTIFYICON_VERSION_4
            Shell_NotifyIcon(NIM_SETVERSION, ref d);
            PromoteOnce();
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
                if (ev == WM_LBUTTONUP || ev == NIN_SELECT || ev == NIN_KEYSELECT) Clicked?.Invoke(0);
                else if (ev == WM_MBUTTONUP) Clicked?.Invoke(1);
                else if (ev == WM_CONTEXTMENU) Clicked?.Invoke(2);
                return;
            }
            if (_taskbarCreated != 0 && m.Msg == (int)_taskbarCreated) { _added = false; Add(); return; }
            base.WndProc(ref m);
        }

        // Na primeira vez, deixa o microfone visível na barra (o do Utilo continua na setinha).
        void PromoteOnce()
        {
            var flag = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", "mic-visible");
            if (File.Exists(flag)) return;
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            int tries = 0;
            t.Tick += (s, e) =>
            {
                if (TryPromote(flag) || ++tries >= 10) t.Stop();
            };
            t.Start();
        }

        bool TryPromote(string flag)
        {
            try
            {
                var exe = Environment.ProcessPath ?? "";
                using var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
                if (root == null) return false;
                foreach (var name in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(name, true);
                    if (k == null) continue;
                    var path = k.GetValue("ExecutablePath") as string ?? "";
                    if (!path.EndsWith(Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase)) continue;
                    var tip = k.GetValue("InitialTooltip") as string ?? "";
                    var guid = k.GetValue("IconGuid") as string ?? "";
                    bool mine = guid.Contains(IconGuid.ToString(), StringComparison.OrdinalIgnoreCase) || tip.Contains("icrofone", StringComparison.OrdinalIgnoreCase);
                    if (!mine) continue;
                    k.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                    Directory.CreateDirectory(Path.GetDirectoryName(flag));
                    File.WriteAllText(flag, DateTime.Now.ToString("o"));
                    return true;
                }
            }
            catch (Exception ex) { Shell.Log("mostrar microfone: " + ex.Message); }
            return false;
        }

        public void Dispose()
        {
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
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string s);
    }
}
