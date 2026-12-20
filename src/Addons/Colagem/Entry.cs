using System;
using System.Collections.Generic;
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
    /// Planilhas (Excel, Planilhas Google, LibreOffice Calc) recebem tabelas separadas em colunas: texto de PDF alinhado
    /// com espaços, CSV com ponto e vírgula, barra ou vírgula, tabelas em Markdown e listas "Nome: valor".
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
            try { _keys?.Invoke(() => _hook?.Dispose()); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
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
            var fg = GetForegroundWindow();
            var kind = Destination.Of(fg);
            if (kind == Destination.Kind.Sheet)
            {
                // planilha: só texto solto (não mexe no que veio do próprio Excel, de tabelas da web ou de arquivos)
                if (!IsClipboardFormatAvailable(13) || ClipKit.Has("XML Spreadsheet") || ClipKit.Has("Biff12") || ClipKit.Has("Biff8") || ClipKit.Has("HTML Format") || IsClipboardFormatAvailable(15 /*CF_HDROP*/)) return false;
                _busy = true;
                _swallowUp = true;
                _ui.BeginInvoke(new Action(() => _ = PasteWith(Table.ToColumns)), DispatcherPriority.Input);
                return true;
            }
            if (!HasFormatting()) return false;
            if (kind != Destination.Kind.Plain) return false;
            _busy = true;
            _swallowUp = true;
            _ui.BeginInvoke(new Action(() => _ = PasteWith(Clean)), DispatcherPriority.Input);
            return true; // o programa não recebe este Ctrl+V: o Utilo cola o texto limpo
        }

        /// <summary>Tem texto com formatação (HTML ou RTF) copiado?</summary>
        static bool HasFormatting()
        {
            const uint CF_UNICODETEXT = 13;
            if (!IsClipboardFormatAvailable(CF_UNICODETEXT)) return false;
            return ClipKit.Has("HTML Format") || ClipKit.Has("Rich Text Format");
        }

        /// <summary>Troca o texto copiado pelo convertido, cola e devolve o que estava copiado. Sem conversão, cola o original.</summary>
        static async Task PasteWith(Func<string, string> convert)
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
                string conv = null;
                try { conv = convert(text); } catch (Exception ex) { Shell.Log("converter: " + ex.Message); }
                if (conv == null || conv == text) { KeySender.CtrlV(); return; }
                var saved = ClipKit.Snapshot();
                var d = new WF.DataObject();
                d.SetData(WF.DataFormats.UnicodeText, false, conv);
                ClipKit.MarkPrivate(d);
                if (!ClipKit.Set(d)) { KeySender.CtrlV(); return; }
                await Task.Delay(20);
                KeySender.CtrlV();
                await Task.Delay(300); // o programa termina de colar antes de devolver o que estava copiado
                if (saved != null) { ClipKit.MarkPrivate(saved); ClipKit.Set(saved); }
            }
            catch (Exception ex) { Shell.Log("colar: " + ex.Message); try { KeySender.CtrlV(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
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
        public enum Kind { Keep, Plain, Sheet }

        static readonly string[] SheetPages = { "planilhas google", "google sheets", "excel" };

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
            if (proc == "excel" || proc == "scalc" || proc == "et" || (proc == "soffice.bin" && Title(fg).Contains("Calc"))) return Kind.Sheet;
            if (RichApps.Contains(proc)) return Kind.Keep;
            if (PlainApps.Contains(proc)) return Kind.Plain;
            if (Browsers.Contains(proc))
            {
                var title = Title(fg).ToLowerInvariant();
                foreach (var p in SheetPages)
                    if (title.Contains(" - " + p) || title.Contains(" – " + p) || title.Contains("| " + p)) return Kind.Sheet;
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

    /// <summary>Texto que é uma tabela "achatada" vira linhas com tabulação, que a planilha separa em colunas.</summary>
    public static class Table
    {
        static readonly System.Text.RegularExpressions.Regex Spaces = new(@"\s{2,}");
        static readonly System.Text.RegularExpressions.Regex KeyValue = new(@"^\s*([^:\t]{1,40}?)\s*:\s+(.+?)\s*$");
        static readonly System.Text.RegularExpressions.Regex MdRule = new(@"^\s*\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?\s*$");

        /// <summary>Devolve o texto em colunas (separadas por tabulação) ou null se não parecer uma tabela.</summary>
        public static string ToColumns(string text)
        {
            if (text.IndexOf('\t') >= 0) return null; // já vem em colunas
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
            while (lines.Count > 0 && lines[^1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
            var full = lines.Where(l => l.Trim().Length > 0).ToList();
            if (full.Count == 0) return null;

            // tabela em Markdown: | a | b |
            if (full.All(l => l.TrimStart().StartsWith("|")))
            {
                var md = lines.Where(l => !MdRule.IsMatch(l)).ToList();
                return Join(md, l => l.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToList());
            }

            // CSV: o mesmo número de separadores em todas as linhas (ponto e vírgula e barra primeiro; vírgula é comum em números)
            foreach (var d in new[] { ';', '|', ',' })
            {
                var rows = full.Select(l => SplitCsv(l, d)).ToList();
                int n = rows[0].Count;
                if (n < 2 || rows.Any(r => r.Count != n)) continue;
                if (d == ',' && full.Count < 2) continue;
                if (d == ',' && n < 3 && full.Count < 3) continue;
                return Join(lines, l => SplitCsv(l, d));
            }

            if (full.Count < 2) return null;

            // colunas alinhadas com espaços (tabelas copiadas de PDF, relatórios em texto)
            var counts = full.Select(l => Spaces.Split(l.Trim()).Length).ToList();
            int mode = counts.GroupBy(c => c).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).First().Key;
            if (mode >= 2 && counts.Count(c => c == mode) >= Math.Max(2, full.Count * 0.7))
                return Join(lines, l => Spaces.Split(l.Trim()).ToList());

            // listas "Nome: valor"
            if (full.All(l => KeyValue.IsMatch(l)))
                return Join(lines, l => { var m = KeyValue.Match(l); return m.Success ? new List<string> { m.Groups[1].Value, m.Groups[2].Value } : new List<string> { l.Trim() }; });

            return null;
        }

        static string Join(List<string> lines, Func<string, List<string>> split)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) sb.Append("\r\n");
                if (lines[i].Trim().Length == 0) continue;
                sb.Append(string.Join("\t", split(lines[i]).Select(c => c.Replace("\t", " "))));
            }
            return sb.ToString();
        }

        /// <summary>Divide uma linha de CSV respeitando aspas ("a;b" fica numa célula só).</summary>
        public static List<string> SplitCsv(string line, char d)
        {
            var cells = new List<string>();
            var cur = new StringBuilder();
            bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (q)
                {
                    if (c == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; } else q = false; }
                    else cur.Append(c);
                }
                else if (c == '"' && cur.ToString().Trim().Length == 0) { cur.Clear(); q = true; }
                else if (c == d) { cells.Add(cur.ToString().Trim()); cur.Clear(); }
                else cur.Append(c);
            }
            cells.Add(cur.ToString().Trim());
            return cells;
        }
    }
}
