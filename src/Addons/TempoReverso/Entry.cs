using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Threading;

namespace Utilo.Addons.TempoReverso
{
    /// <summary>
    /// Extensão "Tempo Reverso": Ctrl+Shift+T fora do navegador abre a linha do tempo do que acabou de sumir.
    /// Janelas, programas e pastas fechadas reabrem no mesmo lugar; notificações dispensadas aparecem de novo
    /// (o Utilo guarda uma cópia de cada uma); renomear, mover e excluir arquivos podem ser desfeitos.
    /// Dentro dos navegadores o Ctrl+Shift+T continua sendo o do navegador.
    /// </summary>
    public static class Entry
    {
        static Dispatcher _ui;
        static KeyboardHook _hook;
        static WorkerThread _keys;
        static bool _swallowT;
        static PanelWindow _panel;
        static TempoView _view;
        static WindowTracker _windows;
        static FolderTracker _folders;
        static NotificationTracker _notes;
        static FileTracker _files;

        public static void Start(string dir)
        {
            Shell.LogName = "temporeverso";
            _ui = Dispatcher.CurrentDispatcher;
            History.Load();
            _windows = new WindowTracker(); _windows.Start();
            _folders = new FolderTracker(); _folders.Start();
            _notes = new NotificationTracker(); _notes.Start();
            _files = new FileTracker(); _files.Start();
            _keys = new WorkerThread("Utilo.TempoReverso.Teclas");
            _keys.Invoke(() => _hook = new KeyboardHook(OnKey));
        }

        public static void Stop()
        {
            try { _keys?.Invoke(() => _hook?.Dispose()); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _keys?.Dispose(); _hook = null; _keys = null;
            _windows?.Stop(); _folders?.Stop(); _notes?.Stop(); _files?.Stop();
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _panel = null; _view = null;
            History.Save();
        }

        public static void Launch() => Show(false);
        public static void Options() => Show(false);

        static void Show(bool fromKey)
        {
            if (_panel == null)
            {
                _panel = new PanelWindow { Title = "Tempo Reverso" };
                _view = new TempoView(_panel);
                _panel.Body = _view;
            }
            if (fromKey && _panel.IsOpen) { _view.Next(); return; }
            _view.Prepare();
            _panel.ShowSliding(600);
        }

        static readonly string[] Browsers = { "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "arc", "iexplore", "librewolf", "waterfox", "zen", "thorium", "yandex", "floorp" };

        static bool OnKey(int vk, bool down, bool repeat)
        {
            if (vk != 0x54 /*T*/) return false;
            if (!down) { if (_swallowT) { _swallowT = false; return true; } return false; }
            if (!KeyboardHook.Ctrl || !KeyboardHook.Shift || KeyboardHook.Alt || KeyboardHook.Win) return false;
            if (repeat) return _swallowT;
            var fg = Shell.GetForegroundWindow();
            var proc = KeySender.ProcessName(fg)?.ToLowerInvariant();
            if (proc != null && Browsers.Contains(proc)) return false; // no navegador continua o "reabrir aba"
            _swallowT = true;
            _ui.BeginInvoke(new Action(() => Show(true)));
            return true;
        }
    }

    /// <summary>Uma coisa que sumiu e pode voltar.</summary>
    public sealed class Ev
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        /// <summary>janela, pasta, notificacao, renomeado, movido, excluido.</summary>
        public string Kind { get; set; }
        public DateTime Time { get; set; } = DateTime.Now;
        public string Title { get; set; }
        public string Body { get; set; }
        public string App { get; set; }
        public string Exe { get; set; }
        public string Args { get; set; }
        public string Aumid { get; set; }
        public string Path { get; set; }
        public string OldPath { get; set; }
        public int L { get; set; }
        public int T { get; set; }
        public int W { get; set; }
        public int H { get; set; }
        public bool Maximized { get; set; }
        /// <summary>Notificação: chave de identificação no banco do Windows.</summary>
        public string Key { get; set; }
    }

    public static class History
    {
        const int Max = 80;
        public static List<Ev> Items { get; private set; } = new();
        public static event Action Changed;
        static string File_ => System.IO.Path.Combine(Disk.AppData("TempoReverso"), "historico.json");
        static DispatcherTimer _save;

        public static void Load()
        {
            try { if (File.Exists(File_)) Items = JsonSerializer.Deserialize<List<Ev>>(File.ReadAllText(File_)) ?? new(); }
            catch (Exception ex) { Shell.Log("ler: " + ex.Message); Items = new(); }
            Items.RemoveAll(e => e.Time < DateTime.Now.AddDays(-3));
        }

        public static void Save()
        {
            try { Disk.WriteAtomic(File_, JsonSerializer.Serialize(Items)); }
            catch (Exception ex) { Shell.Log("gravar: " + ex.Message); }
        }

        public static void Add(Ev e)
        {
            if (e.Kind == "janela")
            {
                // um programa que fecha várias janelas juntas (barras, sobreposições) vira um item só: a maior janela;
                // e a mesma janela de novo substitui a anterior em vez de repetir
                var twin = Items.FirstOrDefault(x => x.Kind == "janela" && string.Equals(x.Exe, e.Exe, StringComparison.OrdinalIgnoreCase)
                    && ((e.Time - x.Time).TotalSeconds < 3 || x.Title == e.Title));
                if (twin != null)
                {
                    if ((e.Time - twin.Time).TotalSeconds < 3 && (long)twin.W * twin.H >= (long)e.W * e.H) return;
                    Items.Remove(twin);
                }
            }
            Items.Insert(0, e);
            if (Items.Count > Max) Items.RemoveRange(Max, Items.Count - Max);
            Touch();
        }

        public static void Remove(Ev e) { Items.Remove(e); Touch(); }

        static void Touch()
        {
            Changed?.Invoke();
            if (_save == null)
            {
                _save = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                _save.Tick += (_, __) => { _save.Stop(); Save(); };
            }
            _save.Stop(); _save.Start();
        }
    }
}
