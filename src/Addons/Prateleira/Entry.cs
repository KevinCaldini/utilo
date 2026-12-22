using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.Prateleira
{
    /// <summary>
    /// Complemento "Prateleira": chacoalhe o mouse arrastando um arquivo e uma prateleira flutuante aparece
    /// para guardar arquivos, prints, links e textos para depois. Ctrl + Shift + Espaço abre e minimiza.
    /// O que fica esquecido some sozinho depois de alguns dias.
    /// </summary>
    public static class Entry
    {
        enum State { Hidden, Open, Minimized, OnEdge }

        internal static ShelfSettings Settings { get; private set; }
        static Dispatcher _ui;
        static WorkerThread _mouseThread;
        static MouseShake _shake;
        static ShelfWindow _win;
        static HandleWindow _handle;
        static HwndSource _hotkeyWnd;
        static DispatcherTimer _purge;
        static FileSystemWatcher _prints;
        static PanelWindow _panel;
        static SettingsView _view;
        static State _state = State.Hidden;
        static State _beforeShake;
        static bool _shakeSession;

        const int HotkeyId = 0x5052;

        public static void Start(string dir)
        {
            Shell.LogName = "prateleira";
            _ui = Dispatcher.CurrentDispatcher;
            Settings = ShelfSettings.Load();
            Store.Load();
            Store.Purge(Settings.ForgetDays);
            Store.Changed += OnStoreChanged;

            try
            {
                _mouseThread = new WorkerThread("Utilo.Prateleira");
                _mouseThread.Invoke(() =>
                {
                    _shake = new MouseShake { Strength = Settings.Strength };
                    _shake.Shaken += (x, y) => _ui.BeginInvoke(new Action(() => OnShake(x, y)));
                    _shake.Released += () => _ui.BeginInvoke(new Action(OnReleased));
                });
            }
            catch (Exception ex) { Shell.Log("chacoalho: " + ex); }

            // Ctrl + Shift + Espaço
            try
            {
                _hotkeyWnd = new HwndSource(new HwndSourceParameters("Utilo.Prateleira.Atalho") { ParentWindow = new IntPtr(-3) /*HWND_MESSAGE*/ });
                _hotkeyWnd.AddHook(HotkeyProc);
                if (!RegisterHotKey(_hotkeyWnd.Handle, HotkeyId, 0x2 | 0x4 | 0x4000 /*CTRL|SHIFT|NOREPEAT*/, 0x20))
                    Shell.Log("Ctrl + Shift + Espaço já está em uso por outro programa");
            }
            catch (Exception ex) { Shell.Log("atalho: " + ex); }

            _purge = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
            _purge.Tick += (s, e) => { Store.Purge(Settings.ForgetDays); _win?.Refresh(); };
            _purge.Start();
            try { ApplyPrints(); } catch (Exception ex) { Shell.Log("prints: " + ex); }
            Shell.Log($"ativa ({Store.Items.Count} itens)");
        }

        public static void Stop()
        {
            _purge?.Stop();
            Store.Changed -= OnStoreChanged;
            try { _mouseThread?.Invoke(() => _shake?.Dispose()); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _mouseThread?.Dispose();
            _mouseThread = null; _shake = null;
            if (_hotkeyWnd != null) { UnregisterHotKey(_hotkeyWnd.Handle, HotkeyId); _hotkeyWnd.Dispose(); _hotkeyWnd = null; }
            _prints?.Dispose(); _prints = null;
            SavePosition();
            var w = _win; var hw = _handle; var pn = _panel;
            _win = null; _handle = null; _panel = null; _view = null;
            w?.Soltar();
            try { w?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { hw?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { pn?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Visuals.Shutdown();
            _state = State.Hidden;
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): abre a prateleira.</summary>
        public static void Launch() => OpenShelf();

        /// <summary>Opções da extensão (Meus Apps > três pontinhos > Mais opções): sobe da barra de tarefas.</summary>
        public static void Options()
        {
            if (_panel == null)
            {
                _panel = new PanelWindow { Title = "Prateleira" };
                _view = new SettingsView(_panel);
                _panel.Body = _view;
            }
            _view.Prepare(null);
            _panel.ShowSliding(600);
        }

        /// <summary>Aberto pelo card do Utilo: as configurações aparecem no lugar da tela do Utilo.</summary>
        public static void Open(int x, int y, int w, int h, Action back)
        {
            try
            {
                if (_panel == null)
                {
                    _panel = new PanelWindow { Title = "Prateleira" };
                    _view = new SettingsView(_panel);
                    _panel.Body = _view;
                }
                _view.Prepare(back);
                _panel.ShowInPlace(x, y, w, h);
            }
            catch (Exception ex)
            {
                Shell.Log("abrir configurações: " + ex);
                try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                _panel = null; _view = null;
                // sem a tela de configurações, pelo menos abre a prateleira
                OpenShelf();
            }
        }

        // ---------------- janela ----------------

        static ShelfWindow Win()
        {
            if (_win != null) return _win;
            _win = new ShelfWindow();
            _win.SetTaskbarMode(Settings.MinimizeTo == "barra");
            _win.MinimizeRequested += Minimize;
            _win.CloseRequested += CloseShelf;
            _win.Emptied += () => { if (!Settings.Pinned) CloseShelf(); };
            _win.Moved += SavePosition;
            _win.Closing += (s, e) => { if (_win != null) { e.Cancel = true; CloseShelf(); } };
            _win.StateChanged += (s, e) =>
            {
                if (_win.WindowState == WindowState.Minimized) _state = State.Minimized;
                else if (_win.IsVisible) _state = State.Open;
            };
            return _win;
        }

        static HandleWindow Handle()
        {
            if (_handle != null) return _handle;
            _handle = new HandleWindow();
            _handle.Opened += () => { if (_state == State.OnEdge) OpenShelf(); };
            return _handle;
        }

        /// <summary>Abre a prateleira (atalho, alça, barra de tarefas ou botão "Abrir" do Utilo).</summary>
        internal static void OpenShelf()
        {
            _handle?.Hide();
            Win().ShowAtHome();
            _state = State.Open;
        }

        static void Minimize()
        {
            SavePosition();
            if (Store.Items.Count == 0) { CloseShelf(); return; }   // vazia, ela nem aparece
            if (Settings.MinimizeTo == "barra")
            {
                Win().SetTaskbarMode(true);
                _win.WindowState = WindowState.Minimized;
                _state = State.Minimized;
            }
            else
            {
                _win?.Hide();
                Handle().ShowAt(Settings.MinimizeTo);
                _state = State.OnEdge;
            }
        }

        /// <summary>O X: fecha de vez, sem deixar nada na tela (os itens continuam guardados).</summary>
        static void CloseShelf()
        {
            SavePosition();
            _win?.Hide();
            _handle?.Hide();
            _state = State.Hidden;
        }

        static void SavePosition()
        {
            if (_win == null || !_win.IsVisible || _win.WindowState != WindowState.Normal) return;
            if (_win.PixelPos(out int x, out int y)) { Settings.Left = x; Settings.Top = y; Settings.Save(); }
        }

        static void OnStoreChanged()
        {
            _ui.BeginInvoke(new Action(() =>
            {
                _handle?.Refresh();
                if (_state == State.OnEdge && Store.Items.Count == 0) CloseShelf();
            }));
        }

        // ---------------- chacoalhar ----------------

        static void OnShake(int x, int y)
        {
            if (!Settings.Shake) return;
            // só com um item de verdade na mão (o Windows mostra a imagem do arraste) e nunca com jogo ou vídeo em tela cheia
            if (!Drag.ItemInHand() || Drag.FullscreenApp()) return;
            var w = Win();
            if (_state == State.Open && w.IsVisible && w.WindowState == WindowState.Normal) { _shakeSession = false; return; } // já está aberta
            _beforeShake = _state;
            _handle?.Hide();
            w.ShowNear(x, y);
            _state = State.Open;
            _shakeSession = true;
            Shell.Log("chacoalhou: prateleira aberta");
        }

        static void OnReleased()
        {
            if (!_shakeSession) return;
            _shakeSession = false;
            // o soltar chega um pouquinho depois do botão; se nada caiu aqui, volta como estava
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                if (_win == null || _win.DroppedSinceShow || _state != State.Open) return;
                if (_win.IsMouseOver) return; // a pessoa ficou com o mouse em cima: deixa aberta
                switch (_beforeShake)
                {
                    case State.Minimized:
                    case State.OnEdge: Minimize(); break;
                    default: CloseShelf(); break;
                }
            };
            t.Start();
        }

        // ---------------- Ctrl + Shift + Espaço ----------------

        static IntPtr HotkeyProc(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0312 /*WM_HOTKEY*/ && w.ToInt32() == HotkeyId)
            {
                handled = true;
                if (_state == State.Open && _win != null && _win.IsVisible && _win.IsActive) Minimize();
                else OpenShelf();
            }
            return IntPtr.Zero;
        }

        // ---------------- configurações ----------------

        internal static void ApplySettings()
        {
            Settings.Save();
            if (_shake != null) _shake.Strength = Settings.Strength;
            if (_win != null)
            {
                bool bar = Settings.MinimizeTo == "barra";
                if (_state == State.Minimized && !bar) { _win.WindowState = WindowState.Normal; _win.Hide(); Handle().ShowAt(Settings.MinimizeTo); _state = State.OnEdge; }
                else if (_state == State.OnEdge && bar) { _handle?.Hide(); _win.SetTaskbarMode(true); _win.ShowActivated = false; _win.Show(); _win.WindowState = WindowState.Minimized; _state = State.Minimized; }
                else if (_state == State.OnEdge) Handle().ShowAt(Settings.MinimizeTo);
                _win.SetTaskbarMode(bar);
                _win.Refresh();
            }
            ApplyPrints();
        }

        /// <summary>Prints salvos em Imagens\Capturas de Tela entram sozinhos.</summary>
        static void ApplyPrints()
        {
            _prints?.Dispose(); _prints = null;
            if (!Settings.AutoPrints) return;
            try
            {
                var dir = ScreenshotsFolder();
                Directory.CreateDirectory(dir);
                _prints = new FileSystemWatcher(dir) { IncludeSubdirectories = false, EnableRaisingEvents = true };
                _prints.Filters.Add("*.png"); _prints.Filters.Add("*.jpg");
                _prints.Created += (s, e) =>
                {
                    var path = e.FullPath;
                    _ui.BeginInvoke(new Action(async () =>
                    {
                        await System.Threading.Tasks.Task.Delay(700); // espera o Windows terminar de gravar
                        if (!File.Exists(path)) return;
                        Store.Add(new ShelfItem { Kind = ItemKind.Image, Paths = { path } });
                        if (_state == State.Hidden) Minimize();
                    }));
                };
                Shell.Log("prints entram sozinhos: " + dir);
            }
            catch (Exception ex) { Shell.Log("pasta de prints: " + ex.Message); }
        }

        static string ScreenshotsFolder()
        {
            try
            {
                var id = new Guid("b7bede81-df94-4682-a7d8-57a52620b86f"); // FOLDERID_Screenshots
                if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var p) == 0)
                {
                    var s = Marshal.PtrToStringUni(p);
                    Marshal.FreeCoTaskMem(p);
                    if (!string.IsNullOrEmpty(s)) return s;
                }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        }

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    }

    /// <summary>Confere se a chacoalhada é mesmo de alguém arrastando um arquivo, imagem ou texto.</summary>
    static class Drag
    {
        /// <summary>
        /// Arrastando um item, o Windows desenha a imagem dele numa janela "SysDragImage" que segue o mouse
        /// (Explorador, Área de Trabalho, navegadores). Segurar o botão e mexer sem item não cria essa janela.
        /// </summary>
        public static bool ItemInHand()
        {
            IntPtr w = IntPtr.Zero;
            while ((w = FindWindowEx(IntPtr.Zero, w, "SysDragImage", null)) != IntPtr.Zero)
                if (IsWindowVisible(w)) return true;
            return false;
        }

        /// <summary>Programa em tela cheia na frente (jogo, vídeo, apresentação).</summary>
        public static bool FullscreenApp()
        {
            var fg = Shell.GetForegroundWindow();
            if (fg == IntPtr.Zero || Shell.ClassOf(fg) is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
            if (!GetWindowRect(fg, out var r)) return false;
            var s = System.Windows.Forms.Screen.FromHandle(fg).Bounds;
            return r.L <= s.Left && r.T <= s.Top && r.R >= s.Right && r.B >= s.Bottom;
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    }
}
