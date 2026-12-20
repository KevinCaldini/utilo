using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Utilo.Addons.Espiar
{
    /// <summary>Complemento "Espiar com a barra de espaço". O Utilo chama Start(pasta) e Stop().</summary>
    public static class Entry
    {
        static KeyboardHook _hook;
        static WorkerThread _keys;
        static Dispatcher _ui;
        static PreviewWindow _win;
        static volatile IntPtr _winHandle;
        static string _dir;

        public static void Start(string dir)
        {
            _dir = dir;
            Shell.LogName = "espiar";
            try { Microsoft.Web.WebView2.Core.CoreWebView2Environment.SetLoaderDllFolderPath(dir); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _ui = Dispatcher.CurrentDispatcher;
            // o gancho de teclado fica numa linha própria: se a tela do Utilo travar um instante, o teclado do PC não atrasa
            _keys = new WorkerThread("Utilo.Espiar.Teclas");
            _keys.Invoke(() => _hook = new KeyboardHook(OnKey));
            Shell.Log("ativo");
        }

        public static void Stop()
        {
            try { _keys?.Invoke(() => _hook?.Dispose()); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _keys?.Dispose();
            _hook = null; _keys = null;
            try { _win?.CloseForGood(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _win = null; _winHandle = IntPtr.Zero;
        }

        const int VK_SPACE = 0x20;

        static bool OnKey(int vk, bool down, bool repeat)
        {
            if (!down) return vk == VK_SPACE && OnSpaceUp();
            // prévia na frente: Espaço/Esc fecham, setas trocam de arquivo, Enter abre
            var wh = _winHandle;
            if (wh != IntPtr.Zero && IsWindowVisible(wh) && Shell.GetForegroundWindow() == wh)
            {
                if (KeyboardHook.Ctrl || KeyboardHook.Alt || KeyboardHook.Win) return false;
                switch (vk)
                {
                    case VK_SPACE: case 0x1B: if (!repeat) Post(() => _win?.HidePreview(true)); return true;
                    case 0x25: Post(() => _win?.Step(-1)); return true;
                    case 0x27: Post(() => _win?.Step(1)); return true;
                    case 0x0D: if (!repeat) Post(() => _win?.OpenCurrent()); return true;
                }
                return false;
            }
            if (vk != VK_SPACE) return false;
            if (KeyboardHook.Ctrl || KeyboardHook.Alt || KeyboardHook.Shift || KeyboardHook.Win) return false;
            var kind = Shell.ForegroundFileList(out IntPtr top);
            if (kind == ExplorerKind.None) return false;
            // Só um toque abre (apertar e soltar rápido). Segurar o Espaço não faz nada.
            if (!repeat) { _spaceAt = DateTime.Now; _spaceHeld = false; _spaceTop = top; _spaceKind = kind; }
            else _spaceHeld = true;
            return true;
        }

        static DateTime _spaceAt;
        static bool _spaceHeld;
        static IntPtr _spaceTop;
        static ExplorerKind _spaceKind;

        // soltou o Espaço: se foi um toque rápido no Explorador, abre (ou fecha, se a prévia já estava aberta)
        static bool OnSpaceUp()
        {
            if (_spaceTop == IntPtr.Zero) return false;
            var top = _spaceTop; var kind = _spaceKind;
            _spaceTop = IntPtr.Zero;
            if (_spaceHeld || (DateTime.Now - _spaceAt).TotalMilliseconds > 350) return false;
            if (_winHandle != IntPtr.Zero && IsWindowVisible(_winHandle)) { Post(() => _win?.HidePreview(false)); return false; }
            Post(() => Open(top, kind));
            return false;
        }

        static void Post(Action a) => _ui.BeginInvoke(a, DispatcherPriority.Input);

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);

        static void Open(IntPtr top, ExplorerKind kind)
        {
            try
            {
                var view = Shell.ActiveView(top, kind);
                var sel = Shell.SelectedPaths(view);
                if (sel.Count == 0) return;
                List<string> order;
                if (sel.Count > 1) order = sel;
                else
                {
                    order = File.Exists(sel[0]) ? Shell.ViewOrder(view) : new List<string>();
                    if (!order.Contains(sel[0])) order = new List<string> { sel[0] };
                }
                _win ??= new PreviewWindow(_dir);
                _win.ShowFor(sel[0], order, top);
                _winHandle = _win.Handle;
            }
            catch (Exception ex) { Shell.Log("abrir: " + ex); }
        }
    }
}
