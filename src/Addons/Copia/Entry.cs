using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Threading;

namespace Utilo.Addons.Copia
{
    /// <summary>Complemento "Cópia confiável": Ctrl+Shift+V numa pasta do Explorador cola os arquivos copiados com o Utilo.</summary>
    public static class Entry
    {
        static KeyboardHook _hook;
        static WorkerThread _keys;
        static Dispatcher _ui;

        public static void Start(string dir)
        {
            Shell.LogName = "copia";
            _ui = Dispatcher.CurrentDispatcher;
            // o gancho de teclado fica numa linha própria: se a tela do Utilo travar um instante, o teclado do PC não atrasa
            _keys = new WorkerThread("Utilo.Copia.Teclas");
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
            if (vk != 0x56 /*V*/ || !down) return false;
            if (!KeyboardHook.Ctrl || !KeyboardHook.Shift || KeyboardHook.Alt || KeyboardHook.Win) return false;
            var kind = Shell.ForegroundFileList(out IntPtr top);
            if (kind == ExplorerKind.None) return false;
            if (repeat) return true;
            _ui.BeginInvoke(new Action(() => Paste(top, kind)), DispatcherPriority.Input);
            return true;
        }

        static void Paste(IntPtr top, ExplorerKind kind)
        {
            try
            {
                var data = System.Windows.Forms.Clipboard.GetDataObject();
                if (data == null || !data.GetDataPresent(System.Windows.Forms.DataFormats.FileDrop)) return;
                var files = (data.GetData(System.Windows.Forms.DataFormats.FileDrop) as string[])?.ToList() ?? new List<string>();
                if (files.Count == 0) return;
                bool move = false;
                if (data.GetData("Preferred DropEffect") is MemoryStream ms && ms.Length >= 4)
                {
                    var b = new byte[4]; ms.Read(b, 0, 4);
                    move = (BitConverter.ToInt32(b, 0) & 2) != 0 && (BitConverter.ToInt32(b, 0) & 1) == 0;
                }
                dynamic view = Shell.ActiveView(top, kind);
                string dest = kind == ExplorerKind.Desktop
                    ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                    : Shell.FolderPath(view);
                if (dest == null) return;
                var w = new CopyWindow(files, dest, move, top);
                w.Show();
                w.Activate();
                if (move) w.Completed += ok => { if (ok) try { System.Windows.Forms.Clipboard.Clear(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } };
            }
            catch (Exception ex) { Shell.Log("copia: " + ex); }
        }
    }
}
