using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace Utilo.Addons.Colagem
{
    /// <summary>
    /// Extensão "Colagem inteligente": no Ctrl+V olha para onde vai o texto. Campo simples, chat, e-mail ou formulário
    /// da web recebem o texto limpo, sem formatação; editores de documento (Word, Google Docs...) recebem como foi copiado.
    /// A área de transferência volta a ser o que era logo depois.
    /// </summary>
    public static class Entry
    {
        static KeyboardHook _hook;
        static WorkerThread _keys;
        static Dispatcher _ui;
        static bool _busy, _swallowUp;

        public static void Start(string dir)
        {
            Shell.LogName = "colagem";
            _ui = Dispatcher.CurrentDispatcher;
            _keys = new WorkerThread("Utilo.Colagem.Teclas");
            _keys.Invoke(() => _hook = new KeyboardHook(OnKey));
            Shell.Log("ativo");
        }

        public static void Stop()
        {
            try { _keys?.Invoke(() => _hook?.Dispose()); } catch { }
            _keys?.Dispose();
            _hook = null; _keys = null;
        }

        static bool OnKey(int vk, bool down, bool repeat)
        {
            if (vk != 0x56 /*V*/) return false;
            if (!down) { if (_swallowUp) { _swallowUp = false; return true; } return false; }
            if (!KeyboardHook.Ctrl || KeyboardHook.Alt || KeyboardHook.Shift || KeyboardHook.Win) return false;
            if (_busy) return true; // colando agora: segura o segundo Ctrl+V
            if (repeat) return false;
            if (!HasFormatting()) return false;
            var fg = GetForegroundWindow();
            if (Destination.Of(fg) != Destination.Kind.Plain) return false;
            _busy = true;
            _swallowUp = true;
            _ui.BeginInvoke(new Action(() => _ = PastePlain()), DispatcherPriority.Input);
            return true; // o programa não recebe este Ctrl+V: o Utilo cola o texto limpo
        }

        /// <summary>Tem texto com formatação (HTML ou RTF) copiado?</summary>
        static bool HasFormatting()
        {
            const uint CF_UNICODETEXT = 13;
            if (!IsClipboardFormatAvailable(CF_UNICODETEXT)) return false;
            return ClipKit.Has("HTML Format") || ClipKit.Has("Rich Text Format");
        }

        static async Task PastePlain()
        {
            try
            {
                string text = null;
                for (int i = 0; i < 5 && text == null; i++)
                {
                    try { text = WF.Clipboard.GetText(WF.TextDataFormat.UnicodeText); }
                    catch (ExternalException) { await Task.Delay(50); }
                }
                if (string.IsNullOrEmpty(text)) { KeySender.CtrlV(); return; }
                var saved = ClipKit.Snapshot();
                var d = new WF.DataObject();
                d.SetData(WF.DataFormats.UnicodeText, false, Clean(text));
                ClipKit.MarkPrivate(d);
                if (!ClipKit.Set(d)) { KeySender.CtrlV(); return; }
                await Task.Delay(20);
                KeySender.CtrlV();
                await Task.Delay(300); // o programa termina de colar antes de devolver o que estava copiado
                if (saved != null) { ClipKit.MarkPrivate(saved); ClipKit.Set(saved); }
            }
            catch (Exception ex) { Shell.Log("colar limpo: " + ex.Message); }
            finally { _busy = false; }
        }

        /// <summary>Texto limpo: sem espaços invisíveis e com quebras de linha do Windows.</summary>
        static string Clean(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var ch in s)
            {
                if (ch is '​' or '‌' or '‍' or '﻿') continue;
                sb.Append(ch == ' ' ? ' ' : ch);
            }
            return sb.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n");
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
    }

    /// <summary>Decide se o destino quer texto limpo ou formatado, pelo programa, pelo título e pelo campo com foco.</summary>
    public static class Destination
    {
        public enum Kind { Keep, Plain }

        // editores de documento completos: mantém a formatação
        static readonly string[] RichApps = { "winword", "powerpnt", "excel", "onenote", "onenoteim", "soffice.bin", "swriter", "wordpad", "acrord32", "acrobat", "notion", "obsidian", "figma", "canva" };
        // chats, e-mail e afins: texto limpo
        static readonly string[] PlainApps = { "whatsapp", "whatsapp.root", "telegram", "slack", "discord", "teams", "ms-teams", "signal", "skype", "outlook", "olk", "thunderbird", "hxoutlook", "notepad", "notepad++", "code", "windowsterminal", "cmd", "powershell", "pwsh", "devenv", "zoom" };
        static readonly string[] Browsers = { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "zen" };
        // dentro do navegador: páginas que são editores de documento
        static readonly string[] RichPages = { "google docs", "documentos google", "google slides", "apresentações google", "word", "powerpoint", "notion", "confluence", "canva", "figma", "dropbox paper", "onenote" };

        public static Kind Of(IntPtr fg)
        {
            var proc = (KeySender.ProcessName(fg) ?? "").ToLowerInvariant();
            if (proc.Length == 0) return Kind.Keep;
            if (RichApps.Contains(proc)) return Kind.Keep;
            if (PlainApps.Contains(proc)) return Kind.Plain;
            if (Browsers.Contains(proc))
            {
                var title = Title(fg).ToLowerInvariant();
                foreach (var p in RichPages)
                    if (title.Contains(" - " + p) || title.Contains(" – " + p) || title.StartsWith(p + " ") || title.Contains("| " + p)) return Kind.Keep;
                return Kind.Plain; // formulários, chats e e-mail da web
            }
            // outros programas: campo de texto simples (Edit) recebe limpo; o resto fica como está
            var cls = FocusedClass(fg).ToLowerInvariant();
            if (cls == "edit" || cls.StartsWith("windowsforms10.edit")) return Kind.Plain;
            return Kind.Keep;
        }

        static string Title(IntPtr h)
        {
            var sb = new StringBuilder(512);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        static string FocusedClass(IntPtr fg)
        {
            var gti = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
            uint tid = GetWindowThreadProcessId(fg, IntPtr.Zero);
            if (!GetGUIThreadInfo(tid, ref gti) || gti.hwndFocus == IntPtr.Zero) return "";
            var sb = new StringBuilder(256);
            GetClassName(gti.hwndFocus, sb, sb.Capacity);
            return sb.ToString();
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        struct GUITHREADINFO { public int cbSize; public uint flags; public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO info);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    }
}
