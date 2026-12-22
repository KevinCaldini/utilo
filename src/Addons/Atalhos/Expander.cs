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
        // o gancho roda a cada tecla do Windows inteiro: nada é alocado ali, tudo é reaproveitado
        readonly StringBuilder _buf = new(512);
        readonly byte[] _state = new byte[256];
        readonly char[] _chars = new char[8];
        IntPtr _lastFg;
        volatile (string code, string id, int slots)[] _codes = Array.Empty<(string, string, int)>();
        // código com [] digitado: esperando as palavras que vão preencher cada par de colchetes
        string _pendingId; int _pendingSlots, _pendingStart;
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
            _codes = Store.Items.Where(s => !string.IsNullOrEmpty(s.Code)).Select(s => (s.Code.ToLowerInvariant(), s.Id, Slots.Count(s.Text))).ToArray();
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
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _worker.Dispose();
        }

        // ---------------- o que está sendo digitado ----------------

        IntPtr OnMouse(int code, IntPtr w, IntPtr l)
        {
            int msg = w.ToInt32();
            if (code >= 0 && (msg == 0x201 || msg == 0x204 || msg == 0x207)) { _buf.Clear(); _pendingId = null; } // clicou: o cursor do texto pode ter mudado de lugar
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
                        // KBDLLHOOKSTRUCT: vkCode, scanCode, flags (lidos um a um, sem criar o objeto a cada tecla)
                        if ((Marshal.ReadInt32(l, 8) & 0x10) == 0 && OnKeyDown(Marshal.ReadInt32(l), Marshal.ReadInt32(l, 4))) return (IntPtr)1; // Enter/Tab que fecharam um atalho com []
                    }
                }
                catch (Exception ex) { Shell.Log("teclado: " + ex.Message); }
            }
            return CallNextHookEx(_kbHook, code, w, l);
        }

        /// <summary>Devolve true quando a tecla deve ser engolida (Enter ou Tab que fecharam um atalho com []).</summary>
        bool OnKeyDown(int vk, int scan)
        {
            if (_codes.Length == 0) return false;
            switch (vk)
            {
                case 0x10: case 0x11: case 0x12: case 0x14: case 0x5B: case 0x5C:
                case 0xA0: case 0xA1: case 0xA2: case 0xA3: case 0xA4: case 0xA5:
                    return false; // só as teclas de apoio
                case 0x08: // Backspace
                    if (_buf.Length > 0) _buf.Length--;
                    if (_pendingId != null && _buf.Length < _pendingStart + 1) _pendingId = null; // apagou o código
                    return false;
            }
            bool ctrl = KeySender.IsDown(0x11), alt = KeySender.IsDown(0x12), win = KeySender.IsDown(0x5B) || KeySender.IsDown(0x5C);
            bool altGr = ctrl && alt;
            if (win || (ctrl && !altGr) || (alt && !altGr)) { Reset(); return false; } // atalhos de teclado

            // Enter ou Tab depois de pelo menos uma palavra: completa o atalho com [] (a tecla não chega no programa)
            if ((vk == 0x0D || vk == 0x09) && _pendingId != null)
            {
                var words = Slots.Words(_buf.ToString(_pendingStart, _buf.Length - _pendingStart));
                var target = GetForegroundWindow();
                if (words.Count > 0 && !_busy && !Blocked(target))
                {
                    var id = _pendingId; int len = _buf.Length - _pendingStart;
                    Reset();
                    Queue(id, len, words, target);
                    return true;
                }
                Reset();
                return false;
            }
            if (vk is 0x09 or 0x0D or 0x1B or (>= 0x21 and <= 0x28) or 0x2D or 0x2E) { Reset(); return false; } // Tab, Enter, Esc, setas...

            var fg = GetForegroundWindow();
            if (fg != _lastFg) { Reset(); _lastFg = fg; }

            int n = Translate(vk, scan, fg, ctrl, alt);
            if (n == 0) return false; // acento esperando a próxima letra
            _buf.Append(_chars, 0, n);
            bool space = n == 1 && _chars[0] == ' ';
            int max = _pendingId != null ? 400 : 80;
            if (_buf.Length > max)
            {
                int cut = _buf.Length - max;
                if (_pendingId != null && cut > _pendingStart) { Reset(); return false; }
                _buf.Remove(0, cut);
                if (_pendingId != null) _pendingStart -= cut;
            }

            if (_pendingId != null)
            {
                int after = _pendingStart + _pendingCode.Length;
                if (_buf.Length > after && _buf[after] != ' ') _pendingId = null; // o código não veio seguido de espaço: era outra palavra
                else
                {
                    if (space && Slots.Complete(_buf, after, _pendingSlots))
                    {
                        // a última palavra terminou com espaço: troca tudo pelo texto preenchido
                        var words = Slots.Words(_buf.ToString(after, _buf.Length - after));
                        var id = _pendingId; int len = _buf.Length - _pendingStart;
                        Reset();
                        if (!_busy && !Blocked(fg)) Queue(id, len, words, fg);
                    }
                    return false;
                }
            }

            foreach (var (c, id, slots) in _codes)
            {
                if (!BufferEndsWith(c)) continue;
                int start = _buf.Length - c.Length;
                if (start > 0 && char.IsLetterOrDigit(_buf[start - 1])) continue; // no meio de uma palavra não vale
                if (_busy || Blocked(fg)) { _buf.Clear(); return false; }
                if (slots > 0)
                {
                    // tem []: espera as palavras ("/tdm José geladeira")
                    _pendingId = id; _pendingSlots = slots; _pendingStart = start; _pendingCode = c;
                    return false;
                }
                _buf.Clear();
                Queue(id, c.Length, null, fg);
                return false;
            }
            return false;
        }

        // separado do gancho para a captura das variáveis só criar objetos quando um atalho dispara
        void Queue(string id, int codeLength, List<string> words, IntPtr target) =>
            _ui.BeginInvoke(new Action(() => _ = Expand(id, codeLength, words, target)));

        /// <summary>O que foi digitado termina no código? (os códigos já estão em minúsculas)</summary>
        bool BufferEndsWith(string code)
        {
            int start = _buf.Length - code.Length;
            if (start < 0) return false;
            for (int i = 0; i < code.Length; i++)
                if (char.ToLowerInvariant(_buf[start + i]) != code[i]) return false;
            return true;
        }

        string _pendingCode = "";

        void Reset() { _buf.Clear(); _pendingId = null; }

        bool Blocked(IntPtr fg)
        {
            if (KeySender.ProcessId(fg) == (uint)Environment.ProcessId) return true; // na própria tela dos atalhos
            var proc = KeySender.ProcessName(fg);
            return proc != null && _blocked.Contains(proc);
        }

        /// <summary>Escreve em _chars o que a tecla digita e devolve quantos caracteres (0 = nada ainda).</summary>
        int Translate(int vk, int scan, IntPtr fg, bool ctrl, bool alt)
        {
            var state = _state;
            Array.Clear(state);
            if (KeySender.IsDown(0x10)) { state[0x10] = 0x80; state[0xA0] = 0x80; }
            if (ctrl && alt) { state[0x11] = 0x80; state[0x12] = 0x80; state[0xA2] = 0x80; state[0xA5] = 0x80; }
            if ((GetKeyState(0x14) & 1) != 0) state[0x14] = 1;
            var layout = GetKeyboardLayout(GetWindowThreadProcessId(fg, IntPtr.Zero));
            // 0x4: não mexe no estado do teclado (os acentos continuam funcionando no programa)
            int n = ToUnicodeEx((uint)vk, (uint)scan, state, _chars, _chars.Length, 0x4, layout);
            if (n <= 0 || char.IsControl(_chars[0])) return 0;
            return Math.Min(n, _chars.Length);
        }

        // ---------------- trocar o código pelo texto ----------------

        /// <summary>Só mexe na janela em que o código foi digitado: se outra veio para a frente, desiste.</summary>
        static bool Left(IntPtr target)
        {
            if (GetForegroundWindow() == target) return false;
            Shell.Log("atalho cancelado: outra janela veio para a frente");
            return true;
        }

        async Task Expand(string id, int codeLength, List<string> words, IntPtr target)
        {
            var sn = Store.Items.FirstOrDefault(s => s.Id == id);
            if (sn == null || _busy) return;
            _busy = true;
            try
            {
                await Task.Delay(40); // deixa a última letra chegar no programa
                if (Left(target)) return;
                var saved = ClipKit.Snapshot();
                if (Left(target)) return;
                KeySender.ReleaseModifiers();
                KeySender.Backspace(codeLength);
                await Task.Delay(40);

                bool used = false, gone = false;
                var text = Slots.Fill(sn.Text ?? "", words).Replace("\r\n", "\n").Replace("\n", "\r\n");
                if (text.Length > 0 && !(gone = Left(target)))
                {
                    var d = new WF.DataObject();
                    d.SetData(WF.DataFormats.UnicodeText, false, text);
                    ClipKit.MarkPrivate(d);
                    if (ClipKit.Set(d))
                    {
                        used = true;
                        await Task.Delay(30);
                        if (!(gone = Left(target))) { KeySender.CtrlV(); await Task.Delay(200); }
                    }
                }
                if (!gone && sn.HasImage && File.Exists(sn.ImagePath) && !(gone = Left(target)))
                {
                    var bytes = File.ReadAllBytes(sn.ImagePath);
                    var d = new WF.DataObject();
                    d.SetData("PNG", false, new MemoryStream(bytes));
                    d.SetImage(new System.Drawing.Bitmap(new MemoryStream(bytes)));
                    ClipKit.MarkPrivate(d);
                    if (ClipKit.Set(d))
                    {
                        used = true;
                        await Task.Delay(30);
                        if (!(gone = Left(target))) { KeySender.CtrlV(); await Task.Delay(300); }
                    }
                }

                if (used)
                {
                    await Task.Delay(250); // o programa termina de colar antes de devolver o que estava copiado
                    if (saved != null) { ClipKit.MarkPrivate(saved); ClipKit.Set(saved); }
                    else try { WF.Clipboard.Clear(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                }
                if (!gone) Shell.Log("atalho usado: " + sn.Code);
            }
            catch (Exception ex) { Shell.Log("usar atalho: " + ex.Message); }
            finally { _busy = false; }
        }

        delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")] static extern short GetKeyState(int vk);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, [Out] char[] buf, int size, uint flags, IntPtr layout);
    }

    /// <summary>
    /// Pares de colchetes vazios [] no texto são preenchidos na ordem pelas palavras digitadas depois do código:
    /// "/tdm José geladeira" troca o primeiro [] por José e o segundo por geladeira. Entre aspas vale como uma palavra só.
    /// </summary>
    public static class Slots
    {
        public static int Count(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int n = 0, i = 0;
            while ((i = text.IndexOf("[]", i, StringComparison.Ordinal)) >= 0) { n++; i += 2; }
            return n;
        }

        public static List<string> Words(string s)
        {
            var list = new List<string>();
            var cur = new StringBuilder();
            bool quoted = false, any = false;
            foreach (var ch in s)
            {
                if (ch == '"' || ch == '\u201C' || ch == '\u201D') { quoted = !quoted; any = true; continue; }
                if (ch == ' ' && !quoted) { if (any) { list.Add(cur.ToString()); cur.Clear(); any = false; } continue; }
                cur.Append(ch); any = true;
            }
            if (any && !quoted) list.Add(cur.ToString());
            return list;
        }

        /// <summary>
        /// A partir de "start": já tem todas as palavras e a última acabou de ganhar o espaço? (mesmas regras de Words,
        /// sem montar textos: roda dentro do gancho de teclado)
        /// </summary>
        public static bool Complete(StringBuilder typed, int start, int slots)
        {
            if (start >= typed.Length || typed[typed.Length - 1] != ' ') return false;
            int words = 0;
            bool quoted = false, any = false;
            for (int i = start; i < typed.Length; i++)
            {
                char ch = typed[i];
                if (ch == '"' || ch == '\u201C' || ch == '\u201D') { quoted = !quoted; any = true; continue; }
                if (ch == ' ' && !quoted) { if (any) { words++; any = false; } continue; }
                any = true;
            }
            // dentro de aspas o espaço faz parte da palavra
            return !quoted && words >= slots;
        }

        public static string Fill(string text, List<string> words)
        {
            if (words == null || Count(text) == 0) return text;
            var sb = new StringBuilder();
            int i = 0, w = 0, j;
            while ((j = text.IndexOf("[]", i, StringComparison.Ordinal)) >= 0)
            {
                sb.Append(text, i, j - i);
                sb.Append(w < words.Count ? words[w] : "");
                w++; i = j + 2;
            }
            sb.Append(text, i, text.Length - i);
            return sb.ToString();
        }
    }
}
