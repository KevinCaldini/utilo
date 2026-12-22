using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Threading;

namespace Utilo.Addons.Cartao
{
    /// <summary>
    /// Descobre sozinho o arquivo sob o mouse no Explorador e na Área de Trabalho, mesmo quando outra janela está com o foco
    /// (o calendário do Windows aberto, por exemplo). A dica do Explorador só chega com ele na frente e depois de meio segundo;
    /// aqui o cartão sai com uma espera bem curta.
    /// </summary>
    sealed class HoverWatch : IDisposable
    {
        readonly WorkerThread _thread;
        readonly Action<string, PanelWindow.POINT, CardWindow.RECT> _found;
        readonly Func<bool> _cardShown;
        DispatcherTimer _timer;
        // rápido só quando há o que acompanhar; parado há um tempo, acorda bem menos (o cartão espera 600 ms mesmo)
        static readonly TimeSpan Active = TimeSpan.FromMilliseconds(30), Idle = TimeSpan.FromMilliseconds(100), Asleep = TimeSpan.FromMilliseconds(200);
        PanelWindow.POINT _last;
        DateTime _stillSince;
        bool _done;
        IntPtr _folderOf; string _folderTitle, _folder; DateTime _folderAt;

        public HoverWatch(Action<string, PanelWindow.POINT, CardWindow.RECT> found, Func<bool> cardShown)
        {
            _found = found;
            _cardShown = cardShown;
            _thread = new WorkerThread("Utilo.Cartao.Mouse");
            _thread.Invoke(() =>
            {
                _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Active };
                _timer.Tick += (s, e) => { Tick(); Pace(); };
                _timer.Start();
            });
        }

        PanelWindow.POINT _resolvedAt;
        string _lastPath;

        /// <summary>Intervalo até a próxima olhada no mouse.</summary>
        void Pace()
        {
            // esperando o mouse parar tempo bastante, ou acompanhando com o cartão aberto
            var next = !_done || _cardShown() ? Active : (DateTime.UtcNow - _stillSince).TotalSeconds < 5 ? Idle : Asleep;
            if (_timer.Interval != next) _timer.Interval = next;
        }

        void Tick()
        {
            if (!GetCursorPos(out var p)) return;
            bool open = _cardShown();
            // clicou (botão direito, por exemplo) antes do cartão aparecer: desiste até o mouse mudar de lugar
            if (!open && ((GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0 || (GetAsyncKeyState(0x04) & 0x8000) != 0))
            { _done = true; _last = p; return; }
            if (!open) _lastPath = null;
            if (Math.Abs(p.X - _last.X) > 3 || Math.Abs(p.Y - _last.Y) > 3)
            {
                _last = p; _stillSince = DateTime.UtcNow; _done = false;
                // cartão aberto: acompanha o mouse enquanto ele anda, sem esperar parar
                if (!open || (Math.Abs(p.X - _resolvedAt.X) <= 6 && Math.Abs(p.Y - _resolvedAt.Y) <= 6)) return;
            }
            else
            {
                if (_done) return;
                // primeiro cartão: espera o mouse ficar parado um pouco (não briga com o botão direito)
                if (!open && (DateTime.UtcNow - _stillSince).TotalMilliseconds < Entry.FirstDelayMs) return;
            }
            _done = true;
            _resolvedAt = p;
            if ((GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0) return;
            try { Resolve(p); } catch (Exception ex) { Shell.Log("mouse: " + ex.Message); }
        }

        void Resolve(PanelWindow.POINT p)
        {
            var hwnd = WindowFromPoint(p);
            if (hwnd == IntPtr.Zero) return;
            bool inList = false;
            for (var h = hwnd; h != IntPtr.Zero; h = GetParent(h))
                if (Shell.ClassOf(h) == "SHELLDLL_DefView") { inList = true; break; }
            if (!inList) return;
            var root = GetAncestor(hwnd, 2 /*GA_ROOT*/);
            var cls = Shell.ClassOf(root);
            bool desktop = cls == "Progman" || cls == "WorkerW";
            if (!desktop && cls != "CabinetWClass" && cls != "ExploreWClass") return;

            // o item sob o mouse (ícone ou linha da lista)
            var el = AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y));
            AutomationElement item = null;
            var walker = TreeWalker.ControlViewWalker;
            for (int i = 0; el != null && i < 5; i++)
            {
                var ct = el.Current.ControlType;
                if (ct == ControlType.ListItem || ct == ControlType.DataItem) { item = el; break; }
                if (ct == ControlType.List || ct == ControlType.Window || ct == ControlType.Pane) break;
                el = walker.GetParent(el);
            }
            if (item == null) return;
            var name = item.Current.Name;
            if (string.IsNullOrWhiteSpace(name)) return;
            var r = item.Current.BoundingRectangle;
            var zone = r.IsEmpty ? new CardWindow.RECT() : new CardWindow.RECT { Left = (int)r.Left, Top = (int)r.Top, Right = (int)r.Right, Bottom = (int)r.Bottom };

            string path = null;
            if (desktop)
            {
                foreach (var dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) })
                    if ((path = Match(dir, name)) != null) break;
            }
            else
            {
                var folder = FolderOf(root);
                if (folder != null) path = Match(folder, name);
            }
            if (path == null || string.Equals(path, _lastPath, StringComparison.OrdinalIgnoreCase)) return;
            _lastPath = path;
            _found(path, p, zone);
        }

        /// <summary>Pasta aberta na aba ativa da janela (guardada por 2 segundos enquanto o título não muda).</summary>
        string FolderOf(IntPtr root)
        {
            var title = Title(root);
            if (root == _folderOf && title == _folderTitle && (DateTime.UtcNow - _folderAt).TotalSeconds < 2) return _folder;
            var view = Shell.ActiveView(root, ExplorerKind.Window);
            _folder = Shell.FolderPath(view);
            _folderOf = root; _folderTitle = title; _folderAt = DateTime.UtcNow;
            return _folder;
        }

        /// <summary>O nome que o Explorador mostra pode vir sem a extensão (e atalhos nunca mostram .lnk).</summary>
        static string Match(string dir, string name)
        {
            if (string.IsNullOrEmpty(dir) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            var full = Path.Combine(dir, name);
            if (File.Exists(full) || Directory.Exists(full)) return full;
            try
            {
                var hits = Directory.EnumerateFileSystemEntries(dir, name + ".*").Where(f => Path.GetFileNameWithoutExtension(f) == name).Take(3).ToList();
                if (hits.Count == 1) return hits[0];
                return hits.FirstOrDefault(h => h.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) ?? hits.FirstOrDefault();
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        static string Title(IntPtr h)
        {
            var sb = new StringBuilder(260);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        public void Dispose()
        {
            try { _thread.Invoke(() => _timer?.Stop()); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _thread.Dispose();
        }

        [DllImport("user32.dll")] static extern bool GetCursorPos(out PanelWindow.POINT p);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(PanelWindow.POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    }
}
