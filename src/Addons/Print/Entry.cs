using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.Print
{
    /// <summary>
    /// Extensão "Print efêmero": recorta um pedaço da tela, permite marcar com setas, destaques e recorte,
    /// e copia a imagem já pronta para colar. O arquivo é temporário: some depois de colado ou quando passa o tempo limite.
    /// </summary>
    public static class Entry
    {
        static KeyboardHook _hook;
        static WorkerThread _keys;
        static Dispatcher _ui;
        static DispatcherTimer _sweep;
        static bool _capturing;
        static Editor _editor;
        static OptionsWindow _options;

        public static void Start(string dir)
        {
            Shell.LogName = "print";
            _ui = Dispatcher.CurrentDispatcher;
            Config.Load();
            Temp.SweepAll(startup: true);
            _sweep = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            _sweep.Tick += (_, __) => Temp.SweepAll(false);
            _sweep.Start();
            _keys = new WorkerThread("Utilo.Print.Teclas");
            _keys.Invoke(() => _hook = new KeyboardHook(OnKey));
        }

        public static void Stop()
        {
            try { _keys?.Invoke(() => _hook?.Dispose()); } catch { }
            _keys?.Dispose();
            _hook = null; _keys = null;
            _sweep?.Stop();
            try { _editor?.Close(); } catch { }
            try { _options?.Close(); } catch { }
            Temp.SweepAll(false);
        }

        /// <summary>Atalho, favorito ou clique em Meus Apps: começa a seleção da tela.</summary>
        public static void Launch() => Capture();

        public static void Options()
        {
            if (_options == null) { _options = new OptionsWindow(); _options.Closed += (_, __) => _options = null; }
            _options.BringUp();
        }

        static void Capture()
        {
            if (_capturing) return;
            _capturing = true;
            bool hadEditor = _editor != null && _editor.IsVisible;
            if (hadEditor) _editor.Hide();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(hadEditor ? 180 : 30) };
            t.Tick += (_, __) =>
            {
                t.Stop();
                try
                {
                    new ScreenSelector().Start(img =>
                    {
                        _capturing = false;
                        if (img == null) { if (hadEditor) _editor.BringUp(); return; }
                        try { _editor?.Close(); } catch { }
                        var ed = new Editor(img);
                        ed.NewRequested += Capture;
                        ed.Closed += (_, ___) => { if (_editor == ed) _editor = null; };
                        _editor = ed;
                        ed.BringUp();
                    });
                }
                catch (Exception ex) { _capturing = false; Shell.Log("capturar: " + ex); }
            };
            t.Start();
        }

        // Ctrl+V (ou Shift+Insert) com o print ainda copiado: conta como colado.
        static bool OnKey(int vk, bool down, bool repeat)
        {
            if (!down || repeat) return false;
            bool paste = (vk == 0x56 && KeyboardHook.Ctrl && !KeyboardHook.Alt) || (vk == 0x2D && KeyboardHook.Shift && !KeyboardHook.Ctrl);
            if (paste) _ui?.BeginInvoke(new Action(Temp.OnPaste));
            return false;
        }
    }

    /// <summary>Opções guardadas em %APPDATA%\Utilo\Print\config.json.</summary>
    public sealed class Config
    {
        public int Minutes { get; set; } = 10;
        public bool DeleteAfterPaste { get; set; } = true;
        public int PasteDelaySeconds { get; set; } = 20;
        public int Color { get; set; }

        public static Config D { get; private set; } = new();
        static string File_ => Path.Combine(Disk.AppData("Print"), "config.json");

        public static void Load()
        {
            try { if (File.Exists(File_)) D = JsonSerializer.Deserialize<Config>(File.ReadAllText(File_)) ?? new(); }
            catch (Exception ex) { Shell.Log("config: " + ex.Message); D = new(); }
        }

        public static void Save()
        {
            try { Disk.WriteAtomic(File_, JsonSerializer.Serialize(D, new JsonSerializerOptions { WriteIndented = true })); }
            catch (Exception ex) { Shell.Log("config: " + ex.Message); }
        }
    }

    /// <summary>
    /// Os arquivos temporários. Cada print copiado vira um PNG em %TEMP%\Utilo\Print. Ele é apagado
    /// alguns segundos depois de colado (tempo para o programa de destino ler ou enviar) ou quando vence o tempo limite.
    /// </summary>
    public static class Temp
    {
        sealed class Item { public string Path; public DateTime Expires; public uint Seq; }
        static readonly List<Item> _items = new();

        public static string Dir
        {
            get
            {
                var d = Path.Combine(Path.GetTempPath(), "Utilo", "Print");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        /// <summary>Grava o PNG, põe imagem + arquivo na área de transferência e passa a vigiar o arquivo.</summary>
        public static bool Copy(BitmapSource img)
        {
            string path = Path.Combine(Dir, "Print " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ".png");
            try
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(img));
                byte[] png;
                using (var ms = new MemoryStream()) { enc.Save(ms); png = ms.ToArray(); }
                File.WriteAllBytes(path, png);

                var d = new DataObject();
                d.SetImage(img);
                d.SetData("PNG", new MemoryStream(png));
                d.SetFileDropList(new System.Collections.Specialized.StringCollection { path });
                // fora do histórico da área de transferência: é um print descartável
                d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
                d.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
                d.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
                bool ok = false;
                for (int i = 0; i < 8 && !ok; i++)
                {
                    try { Clipboard.SetDataObject(d, true); ok = true; }
                    catch (COMException) { System.Threading.Thread.Sleep(60); }
                }
                if (!ok) { TryDelete(path); return false; }
                _items.Add(new Item { Path = path, Expires = DateTime.Now.AddMinutes(Math.Max(1, Config.D.Minutes)), Seq = GetClipboardSequenceNumber() });
                return true;
            }
            catch (Exception ex) { Shell.Log("copiar: " + ex); TryDelete(path); return false; }
        }

        /// <summary>Colou com o print ainda na área de transferência: apaga daqui a pouco.</summary>
        public static void OnPaste()
        {
            if (!Config.D.DeleteAfterPaste || _items.Count == 0) return;
            uint seq = GetClipboardSequenceNumber();
            var it = _items.LastOrDefault(i => i.Seq == seq);
            if (it == null) return;
            var soon = DateTime.Now.AddSeconds(Math.Max(5, Config.D.PasteDelaySeconds));
            if (soon < it.Expires) it.Expires = soon;
        }

        public static void SweepAll(bool startup)
        {
            var now = DateTime.Now;
            foreach (var it in _items.Where(i => i.Expires <= now).ToList())
            {
                if (TryDelete(it.Path)) { _items.Remove(it); ForgetClipboard(it); }
            }
            // sobras de uma sessão anterior (Utilo fechado antes do tempo)
            try
            {
                foreach (var f in Directory.EnumerateFiles(Dir, "*.png"))
                {
                    if (_items.Any(i => string.Equals(i.Path, f, StringComparison.OrdinalIgnoreCase))) continue;
                    if (startup || File.GetLastWriteTime(f) < now.AddMinutes(-Math.Max(1, Config.D.Minutes))) TryDelete(f);
                }
            }
            catch { }
        }

        /// <summary>Apagou o arquivo e o print ainda está copiado: limpa para não colar um arquivo que não existe mais.</summary>
        static void ForgetClipboard(Item it)
        {
            try { if (GetClipboardSequenceNumber() == it.Seq) Clipboard.Clear(); } catch { }
        }

        static bool TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); return true; }
            catch { return false; }
        }

        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    }
}
