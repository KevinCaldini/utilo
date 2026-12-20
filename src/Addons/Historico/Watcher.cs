using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Interop;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace Utilo.Addons.Historico
{
    /// <summary>
    /// Escuta a área de transferência e o Windows + V numa linha própria (nunca deixa o teclado lento).
    /// Cada coisa copiada vira um item salvo em disco; o resto da tela recebe pela linha principal.
    /// </summary>
    public sealed class Watcher : IDisposable
    {
        readonly Dispatcher _ui;
        readonly WorkerThread _worker;
        HwndSource _src;
        KeyboardHook _hook;
        DispatcherTimer _debounce;
        bool _swallowUp;
        IntPtr _fgHook;
        WinEventProc _fgProc;
        /// <summary>Última janela de programa que esteve na frente (para colar nela quando o histórico abre pelo Utilo).</summary>
        public volatile IntPtr LastTarget;
        public volatile bool ReplaceWinV;

        /// <summary>Windows + V apertado. Vem com a janela que estava na frente (para colar nela).</summary>
        public event Action<IntPtr> HotkeyPressed;

        public Watcher(Dispatcher ui, bool replaceWinV)
        {
            _ui = ui;
            ReplaceWinV = replaceWinV;
            _worker = new WorkerThread("Utilo.Historico");
            _worker.Invoke(() =>
            {
                _src = new HwndSource(new HwndSourceParameters("UtiloHistorico") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
                _src.AddHook(WndProc);
                if (!AddClipboardFormatListener(_src.Handle)) Shell.Log("não consegui escutar a área de transferência: " + Marshal.GetLastWin32Error());
                _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
                _debounce.Tick += (s, e) => { _debounce.Stop(); Capture(); };
                _hook = new KeyboardHook(OnKey);
                _fgProc = OnForeground;
                _fgHook = SetWinEventHook(3 /*EVENT_SYSTEM_FOREGROUND*/, 3, IntPtr.Zero, _fgProc, 0, 0, 0 /*WINEVENT_OUTOFCONTEXT*/);
                Remember(PanelWindow.GetForegroundWindow());
            });
        }

        public void Dispose()
        {
            try
            {
                _worker.Invoke(() =>
                {
                    _hook?.Dispose();
                    if (_fgHook != IntPtr.Zero) UnhookWinEvent(_fgHook);
                    if (_src != null) { RemoveClipboardFormatListener(_src.Handle); _src.Dispose(); }
                });
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _worker.Dispose();
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x031D /*WM_CLIPBOARDUPDATE*/) { _debounce.Stop(); _debounce.Start(); }
            return IntPtr.Zero;
        }

        // ---------------- quem está na frente ----------------

        static readonly string[] ShellClasses = { "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
            "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "Progman", "WorkerW", "ForegroundStaging", "MultitaskingViewFrame" };

        void OnForeground(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time) => Remember(hwnd);

        void Remember(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            if (KeySender.ProcessId(hwnd) == (uint)Environment.ProcessId) return;
            var cls = Shell.ClassOf(hwnd);
            if (cls != null && Array.IndexOf(ShellClasses, cls) >= 0) return;
            LastTarget = hwnd;
        }

        // ---------------- Windows + V ----------------

        bool OnKey(int vk, bool down, bool repeat)
        {
            if (vk != 0x56 /*V*/) return false;
            if (!down)
            {
                if (_swallowUp) { _swallowUp = false; return true; }
                return false;
            }
            if (!ReplaceWinV || !KeyboardHook.Win || KeyboardHook.Ctrl || KeyboardHook.Alt || KeyboardHook.Shift) return false;
            _swallowUp = true;
            if (!repeat)
            {
                KeySender.MaskKey(); // soltar a tecla Windows depois não abre o Iniciar
                var fg = PanelWindow.GetForegroundWindow();
                _ui.BeginInvoke(new Action(() => HotkeyPressed?.Invoke(fg)));
            }
            return true; // o Windows não vê o V: o histórico dele não abre
        }

        // ---------------- o que foi copiado ----------------

        static readonly Regex Url = new(@"^(https?://|www\.)\S+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        const int MaxText = 1_000_000;

        void Capture()
        {
            try
            {
                if (ClipKit.Has(ClipKit.ExcludeFormat) || ClipKit.Has("Clipboard Viewer Ignore")) return; // senhas e conteúdo marcado como privado
                WF.IDataObject d = null;
                for (int i = 0; i < 6 && d == null; i++)
                {
                    try { d = WF.Clipboard.GetDataObject(); }
                    catch (ExternalException) { Thread.Sleep(60); }
                }
                if (d == null) return;
                if (DwordIsZero(d, "CanIncludeInClipboardHistory")) return;

                if (d.GetDataPresent(ClipKit.UtiloFormat))
                {
                    // foi o próprio histórico que colocou: só sobe o item para o topo
                    var id = ReadString(d, ClipKit.UtiloFormat);
                    if (id != null) _ui.BeginInvoke(new Action(() => Store.Bump(id)));
                    return;
                }

                var item = new ClipItem { Id = Guid.NewGuid().ToString("N"), Time = DateTime.Now };

                if (d.GetDataPresent(WF.DataFormats.FileDrop) && d.GetData(WF.DataFormats.FileDrop) is string[] files && files.Length > 0)
                {
                    item.Kind = ClipKind.Files;
                    item.Files = files.ToList();
                    item.Text = string.Join("\n", files);
                    item.Hash = Hash("f:" + item.Text.ToLowerInvariant());
                }
                else if (d.GetData(WF.DataFormats.UnicodeText) is string text && text.Trim().Length > 0)
                {
                    if (text.Length > MaxText) text = text.Substring(0, MaxText);
                    item.Text = text;
                    item.Kind = Url.IsMatch(text.Trim()) ? ClipKind.Link : ClipKind.Text;
                    item.Hash = Hash("t:" + text);
                    try
                    {
                        if (d.GetData(WF.DataFormats.Html) is string html && html.Length < 4_000_000)
                        { Directory.CreateDirectory(Store.DataDir); File.WriteAllText(item.HtmlPath, html, Encoding.UTF8); item.HasHtml = true; }
                        if (d.GetData(WF.DataFormats.Rtf) is string rtf && rtf.Length < 4_000_000)
                        { Directory.CreateDirectory(Store.DataDir); File.WriteAllText(item.RtfPath, rtf, Encoding.UTF8); item.HasRtf = true; }
                    }
                    catch (Exception ex) { Shell.Log("formatação: " + ex.Message); }
                }
                else
                {
                    var png = ReadPng(d, out int w, out int h);
                    if (png == null) return;
                    item.Kind = ClipKind.Image;
                    item.ImageW = w; item.ImageH = h;
                    item.Hash = Hash(png);
                    Directory.CreateDirectory(Store.ImagesDir);
                    File.WriteAllBytes(item.ImagePath, png);
                }
                _ui.BeginInvoke(new Action(() => Store.Add(item)));
            }
            catch (Exception ex) { Shell.Log("capturar: " + ex.Message); }
        }

        static bool DwordIsZero(WF.IDataObject d, string fmt)
        {
            try
            {
                if (!d.GetDataPresent(fmt)) return false;
                if (d.GetData(fmt) is MemoryStream ms && ms.Length >= 4) { var b = ms.ToArray(); return BitConverter.ToInt32(b, 0) == 0; }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return false;
        }

        static string ReadString(WF.IDataObject d, string fmt)
        {
            try { if (d.GetData(fmt) is MemoryStream ms) return Encoding.UTF8.GetString(ms.ToArray()).TrimEnd('\0'); }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return null;
        }

        /// <summary>A imagem copiada como PNG (mantém a transparência quando o programa copiou em PNG).</summary>
        static byte[] ReadPng(WF.IDataObject d, out int w, out int h)
        {
            w = h = 0;
            try
            {
                if (d.GetDataPresent("PNG") && d.GetData("PNG") is MemoryStream ms && ms.Length > 8)
                {
                    var bytes = ms.ToArray();
                    using var img = System.Drawing.Image.FromStream(new MemoryStream(bytes));
                    w = img.Width; h = img.Height;
                    return bytes;
                }
                if (!d.GetDataPresent(WF.DataFormats.Bitmap) && !d.GetDataPresent(WF.DataFormats.Dib)) return null;
                using var bmp = WF.Clipboard.GetImage();
                if (bmp == null) return null;
                w = bmp.Width; h = bmp.Height;
                using var outMs = new MemoryStream();
                bmp.Save(outMs, System.Drawing.Imaging.ImageFormat.Png);
                return outMs.ToArray();
            }
            catch (Exception ex) { Shell.Log("imagem copiada: " + ex.Message); return null; }
        }

        static string Hash(string s) => Hash(Encoding.UTF8.GetBytes(s));
        static string Hash(byte[] b) => Convert.ToHexString(SHA1.HashData(b));

        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr h);
    }
}
