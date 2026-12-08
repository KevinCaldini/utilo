using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace Utilo.Addons.Atalhos
{
    /// <summary>
    /// Acompanha o que é digitado (numa linha própria, sem deixar o teclado lento) e, quando aparece um código,
    /// apaga o código e cola o texto do atalho no lugar. A área de transferência volta a ser o que era.
    /// </summary>
    public sealed class Expander : IDisposable
    {
        readonly Dispatcher _ui;
        readonly WorkerThread _worker;
        readonly HookProc _kbProc, _mouseProc;
        IntPtr _kbHook, _mouseHook;
        readonly StringBuilder _buf = new();
        IntPtr _lastFg;
        volatile (string code, string id)[] _codes = Array.Empty<(string, string)>();
        volatile HashSet<string> _blocked = new(StringComparer.OrdinalIgnoreCase);
        bool _busy;

        public Expander(Dispatcher ui)
        {
            _ui = ui;
            _kbProc = OnKeyboard;
            _mouseProc = OnMouse;
            _worker = new WorkerThread("Utilo.Atalhos");
            _worker.Invoke(() =>
            {
                var mod = GetModuleHandle(null);
                _kbHook = SetWindowsHookEx(13 /*WH_KEYBOARD_LL*/, _kbProc, mod, 0);
                _mouseHook = SetWindowsHookEx(14 /*WH_MOUSE_LL*/, _mouseProc, mod, 0);
                if (_kbHook == IntPtr.Zero) Shell.Log("gancho de teclado falhou: " + Marshal.GetLastWin32Error());
            });
            Reload();
        }

        /// <summary>Pega de novo os códigos e os programas onde não funciona.</summary>
        public void Reload()
        {
            _codes = Store.Items.Where(s => !string.IsNullOrEmpty(s.Code)).Select(s => (s.Code.ToLowerInvariant(), s.Id)).ToArray();
            _blocked = new HashSet<string>(Store.Settings.Blocked.Select(b => b.Process).Where(p => !string.IsNullOrEmpty(p)), StringComparer.OrdinalIgnoreCase);
        }

        public void Dispose()
        {
            try
            {
                _worker.Invoke(() =>
                {
                    if (_kbHook != IntPtr.Zero) UnhookWindowsHookEx(_kbHook);
                    if (_mouseHook != IntPtr.Zero) UnhookWindowsHookEx(_mouseHook);
                    _kbHook = _mouseHook = IntPtr.Zero;
                });
            }
            catch { }
            _worker.Dispose();
        }

        // ---------------- o que está sendo digitado ----------------

        IntPtr OnMouse(int code, IntPtr w, IntPtr l)
        {
            int msg = w.ToInt32();
            if (code >= 0 && (msg == 0x201 || msg == 0x204 || msg == 0x207)) _buf.Clear(); // clicou: o cursor do texto pode ter mudado de lugar
            return CallNextHookEx(_mouseHook, code, w, l);
        }

        IntPtr OnKeyboard(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                try
                {
                    int msg = w.ToInt32();
                    if (msg == 0x100 || msg == 0x104)
                    {
                        var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(l);
                        if ((k.flags & 0x10) == 0) OnKeyDown(k.vkCode, k.scanCode);
                    }
                }
                catch (Exception ex) { Shell.Log("teclado: " + ex.Message); }
            }
            return CallNextHookEx(_kbHook, code, w, l);
        }

        void OnKeyDown(int vk, int scan)
        {
            if (_codes.Length == 0) return;
            switch (vk)
            {
                case 0x10: case 0x11: case 0x12: case 0x14: case 0x5B: case 0x5C:
                case 0xA0: case 0xA1: case 0xA2: case 0xA3: case 0xA4: case 0xA5:
                    return; // só as teclas de apoio
                case 0x08: // Backspace
                    if (_buf.Length > 0) _buf.Length--;
                    return;
            }
            bool ctrl = KeySender.IsDown(0x11), alt = KeySender.IsDown(0x12), win = KeySender.IsDown(0x5B) || KeySender.IsDown(0x5C);
            bool altGr = ctrl && alt;
            if (win || (ctrl && !altGr) || (alt && !altGr)) { _buf.Clear(); return; } // atalhos de teclado
            if (vk is 0x09 or 0x0D or 0x1B or (>= 0x21 and <= 0x28) or 0x2D or 0x2E) { _buf.Clear(); return; } // Tab, Enter, Esc, setas...

            var fg = GetForegroundWindow();
            if (fg != _lastFg) { _buf.Clear(); _lastFg = fg; }

            var ch = Translate(vk, scan, fg, ctrl, alt);
            if (ch == null) return; // acento esperando a próxima letra
            _buf.Append(ch);
            if (_buf.Length > 80) _buf.Remove(0, _buf.Length - 80);

            var typed = _buf.ToString().ToLowerInvariant();
            foreach (var (c, id) in _codes)
            {
                if (!typed.EndsWith(c, StringComparison.Ordinal)) continue;
                int start = typed.Length - c.Length;
                if (start > 0 && char.IsLetterOrDigit(typed[start - 1])) continue; // no meio de uma palavra não vale
                _buf.Clear();
                if (_busy) return;
                var proc = KeySender.ProcessName(fg);
                if (KeySender.ProcessId(fg) == (uint)Environment.ProcessId) return; // na própria tela dos atalhos
                if (proc != null && _blocked.Contains(proc)) return;
                _ui.BeginInvoke(new Action(() => _ = Expand(id, c.Length)));
                return;
            }
        }

        static string Translate(int vk, int scan, IntPtr fg, bool ctrl, bool alt)
        {
            var state = new byte[256];
            if (KeySender.IsDown(0x10)) { state[0x10] = 0x80; state[0xA0] = 0x80; }
            if (ctrl && alt) { state[0x11] = 0x80; state[0x12] = 0x80; state[0xA2] = 0x80; state[0xA5] = 0x80; }
            if ((GetKeyState(0x14) & 1) != 0) state[0x14] = 1;
            var layout = GetKeyboardLayout(GetWindowThreadProcessId(fg, IntPtr.Zero));
            var sb = new StringBuilder(8);
            // 0x4: não mexe no estado do teclado (os acentos continuam funcionando no programa)
            int n = ToUnicodeEx((uint)vk, (uint)scan, state, sb, sb.Capacity, 0x4, layout);
            if (n <= 0) return null;
            var s = sb.ToString(0, Math.Min(n, sb.Length));
            return s.Length > 0 && !char.IsControl(s[0]) ? s : null;
        }

        // ---------------- trocar o código pelo texto ----------------

        async Task Expand(string id, int codeLength)
        {
            var sn = Store.Items.FirstOrDefault(s => s.Id == id);
            if (sn == null || _busy) return;
            _busy = true;
            try
            {
                await Task.Delay(40); // deixa a última letra chegar no programa
                var saved = ClipKit.Snapshot();
                KeySender.ReleaseModifiers();
                KeySender.Backspace(codeLength);
                await Task.Delay(40);

                var text = (sn.Text ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
                if (text.Length > 0)
                {
                    var d = new WF.DataObject();
                    d.SetData(WF.DataFormats.UnicodeText, false, text);
                    ClipKit.MarkPrivate(d);
                    if (ClipKit.Set(d)) { await Task.Delay(30); KeySender.CtrlV(); await Task.Delay(200); }
                }
                if (sn.HasImage && File.Exists(sn.ImagePath))
                {
                    var bytes = File.ReadAllBytes(sn.ImagePath);
                    var d = new WF.DataObject();
                    d.SetData("PNG", false, new MemoryStream(bytes));
                    d.SetImage(new System.Drawing.Bitmap(new MemoryStream(bytes)));
                    ClipKit.MarkPrivate(d);
                    if (ClipKit.Set(d)) { await Task.Delay(30); KeySender.CtrlV(); await Task.Delay(300); }
                }

                await Task.Delay(250); // o programa termina de colar antes de devolver o que estava copiado
                if (saved != null) { ClipKit.MarkPrivate(saved); ClipKit.Set(saved); }
                else try { WF.Clipboard.Clear(); } catch { }
                Shell.Log("atalho usado: " + sn.Code);
            }
            catch (Exception ex) { Shell.Log("usar atalho: " + ex.Message); }
            finally { _busy = false; }
        }

        delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public int vkCode, scanCode, flags, time; public IntPtr extra; }
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")] static extern short GetKeyState(int vk);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder buf, int size, uint flags, IntPtr layout);
    }
}
