using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace Utilo.Addons.Colar
{
    /// <summary>Complemento "Colar print como arquivo": Ctrl+V numa pasta do Explorador com uma imagem copiada cria um .png.</summary>
    public static class Entry
    {
        static KeyboardHook _hook;
        static WorkerThread _keys;
        static Dispatcher _ui;
        static uint CF_PNG;

        public static void Start(string dir)
        {
            Shell.LogName = "colar";
            CF_PNG = RegisterClipboardFormat("PNG");
            _ui = Dispatcher.CurrentDispatcher;
            // o gancho de teclado fica numa linha própria: se a tela do Utilo travar um instante, o teclado do PC não atrasa
            _keys = new WorkerThread("Utilo.Colar.Teclas");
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
            if (vk != 0x56 /*V*/ || !down || repeat) return false;
            if (!KeyboardHook.Ctrl || KeyboardHook.Alt || KeyboardHook.Shift || KeyboardHook.Win) return false;
            var kind = Shell.ForegroundFileList(out IntPtr top);
            if (kind == ExplorerKind.None) return false;
            if (!HasImageOnly()) return false; // arquivos copiados: o Explorador cola normalmente
            // não segura a tecla: com só imagem na área de transferência o Explorador não faz nada
            _ui.BeginInvoke(new Action(() => Paste(top, kind)), DispatcherPriority.Input);
            return false;
        }

        static bool HasImageOnly()
        {
            const uint CF_BITMAP = 2, CF_DIB = 8, CF_DIBV5 = 17, CF_HDROP = 15;
            if (IsClipboardFormatAvailable(CF_HDROP)) return false;
            uint fgd = RegisterClipboardFormat("FileGroupDescriptorW");
            if (fgd != 0 && IsClipboardFormatAvailable(fgd)) return false;
            return IsClipboardFormatAvailable(CF_DIB) || IsClipboardFormatAvailable(CF_DIBV5) || IsClipboardFormatAvailable(CF_BITMAP)
                || (CF_PNG != 0 && IsClipboardFormatAvailable(CF_PNG));
        }

        static void Paste(IntPtr top, ExplorerKind kind)
        {
            try
            {
                dynamic view = Shell.ActiveView(top, kind);
                string folder = kind == ExplorerKind.Desktop
                    ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                    : Shell.FolderPath(view);
                if (folder == null) return; // "Este Computador", "Acesso rápido"...

                byte[] png = ReadPng();
                if (png == null) { Shell.Log("sem imagem na área de transferência"); return; }

                var name = "Print " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture);
                var file = Path.Combine(folder, name + ".png");
                for (int i = 2; File.Exists(file); i++) file = Path.Combine(folder, $"{name} ({i}).png");
                File.WriteAllBytes(file, png);
                Shell.Log("colado: " + file);

                if (kind == ExplorerKind.Window && view != null)
                {
                    // seleciona o arquivo novo assim que ele aparecer na lista
                    var fn = Path.GetFileName(file);
                    int tries = 0;
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                    t.Tick += (s, e) => { if (Shell.Select(view, fn) || ++tries > 12) t.Stop(); };
                    t.Start();
                }
            }
            catch (Exception ex) { Shell.Log("colar: " + ex); }
        }

        /// <summary>Lê a imagem da área de transferência como PNG (mantém a transparência quando o programa copiou em PNG).</summary>
        static byte[] ReadPng()
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    var data = System.Windows.Forms.Clipboard.GetDataObject();
                    if (data == null) return null;
                    if (data.GetDataPresent("PNG") && data.GetData("PNG") is MemoryStream ms && ms.Length > 8)
                        return ms.ToArray();
                    var img = System.Windows.Forms.Clipboard.GetImage();
                    if (img == null) return null;
                    using (img)
                    using (var outMs = new MemoryStream())
                    {
                        img.Save(outMs, System.Drawing.Imaging.ImageFormat.Png);
                        return outMs.ToArray();
                    }
                }
                catch (ExternalException) { Thread.Sleep(60); } // outro programa está com a área de transferência aberta
            }
            return null;
        }

        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
    }
}
