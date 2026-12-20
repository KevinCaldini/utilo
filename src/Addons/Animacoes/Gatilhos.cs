using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static Utilo.Addons.Animacoes.Native;

namespace Utilo.Addons.Animacoes
{
    /// <summary>
    /// Mover para a lixeira: o Windows grava um arquivo "$I..." na pasta da lixeira de cada disco para cada item
    /// que entra nela. Só isso dispara a animação: excluir de vez (Shift+Delete), esvaziar a lixeira, apagar ou
    /// restaurar itens de dentro dela não criam esse arquivo. Nada é atrasado: só observamos depois que o Windows moveu.
    /// </summary>
    sealed class TrashWatch : IDisposable
    {
        readonly Dispatcher _ui;
        readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
        readonly DispatcherTimer _batch, _drives;
        readonly object _lock = new();
        readonly List<string> _pending = new();
        POINT _cursor;
        IntPtr _fg;
        string _sid;

        public TrashWatch()
        {
            _ui = Dispatcher.CurrentDispatcher;
            try { _sid = WindowsIdentity.GetCurrent().User?.Value; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _batch = new DispatcherTimer(DispatcherPriority.Normal, _ui) { Interval = TimeSpan.FromMilliseconds(140) };
            _batch.Tick += (_, __) => { _batch.Stop(); Flush(); };
            // discos novos (ou lixeira criada agora): confere de vez em quando, sem custo parado
            _drives = new DispatcherTimer(DispatcherPriority.Background, _ui) { Interval = TimeSpan.FromSeconds(90) };
            _drives.Tick += (_, __) => Refresh();
            _drives.Start();
            Refresh();
        }

        void Refresh()
        {
            if (string.IsNullOrEmpty(_sid)) return;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    var dir = Path.Combine(d.RootDirectory.FullName, "$Recycle.Bin", _sid);
                    if (!Directory.Exists(dir)) continue;
                    seen.Add(dir);
                    if (_watchers.ContainsKey(dir)) continue;
                    var w = new FileSystemWatcher(dir, "$I*") { NotifyFilter = NotifyFilters.FileName, IncludeSubdirectories = false, InternalBufferSize = 8192 };
                    w.Created += OnCreated;
                    w.Error += (_, e) => _ui.BeginInvoke(new Action(() => Drop(dir)));
                    w.EnableRaisingEvents = true;
                    _watchers[dir] = w;
                }
                catch (Exception ex) { Shell.Log("lixeira " + d.Name + ": " + ex.Message); }
            }
            foreach (var dir in _watchers.Keys.Where(k => !seen.Contains(k)).ToList()) Drop(dir);
        }

        void Drop(string dir)
        {
            if (_watchers.Remove(dir, out var w)) { try { w.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
        }

        void OnCreated(object s, FileSystemEventArgs e)
        {
            // posição do mouse e janela da frente no instante em que o item entrou na lixeira
            var cur = Cursor();
            var fg = GetForegroundWindow();
            lock (_lock)
            {
                if (_pending.Count == 0) { _cursor = cur; _fg = fg; }
                if (_pending.Count < 200) _pending.Add(e.FullPath);
            }
            _ui.BeginInvoke(new Action(() => { _batch.Stop(); _batch.Start(); }));
        }

        async void Flush()
        {
            List<string> items; POINT cur; IntPtr fg;
            lock (_lock) { items = _pending.ToList(); _pending.Clear(); cur = _cursor; fg = _fg; }
            if (items.Count == 0 || !Settings.Current.Trash) return;
            var origin = await Origin(fg, cur);
            var icons = new List<BitmapSource>();
            foreach (var i in items.Take(3))
            {
                try
                {
                    // o item em si fica ao lado, com "$R" no lugar de "$I"
                    var r = Path.Combine(Path.GetDirectoryName(i), "$R" + Path.GetFileName(i).Substring(2));
                    var img = (File.Exists(r) || Directory.Exists(r)) ? ShellImage.Get(r, 96) : null;
                    if (img != null) icons.Add(img);
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            Efeitos.Trash(origin, icons, items.Count, Settings.Current.TrashPreset);
        }

        /// <summary>
        /// De onde o item saiu: no Explorador ou na Área de Trabalho, o item que ficou com o foco depois da exclusão
        /// (ele ocupa o lugar do que saiu); sem isso, onde o mouse estava na hora.
        /// </summary>
        static async Task<POINT> Origin(IntPtr fg, POINT cursor)
        {
            var cls = ClassOf(fg);
            if (cls is not ("CabinetWClass" or "ExploreWClass" or "Progman" or "WorkerW")) return cursor;
            var task = Task.Run<POINT?>(() =>
            {
                try
                {
                    var el = AutomationElement.FocusedElement;
                    if (el == null) return null;
                    var ct = el.Current.ControlType;
                    if (ct != ControlType.ListItem && ct != ControlType.DataItem) return null;
                    var b = el.Current.BoundingRectangle;
                    if (b.IsEmpty || b.Width < 4 || b.Height < 4) return null;
                    if (!GetWindowRect(fg, out var wr)) return null;
                    var p = new POINT((int)(b.Left + Math.Min(b.Width / 2, 60)), (int)(b.Top + Math.Min(b.Height / 2, 40)));
                    return wr.Contains(p) ? p : null;
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
            });
            var done = await Task.WhenAny(task, Task.Delay(220));
            return done == task && task.Result is POINT pt ? pt : cursor;
        }

        public void Dispose()
        {
            _drives.Stop(); _batch.Stop();
            foreach (var w in _watchers.Values) { try { w.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
            _watchers.Clear();
        }
    }

    /// <summary>
    /// Captura de tela (Print Screen, Win+Shift+S, Win+Print Screen): a área de transferência avisa quando muda
    /// (sem nenhum gancho de mouse ou teclado). Só conta imagem pura colocada pela Ferramenta de Captura ou pelo próprio
    /// Windows; imagem copiada de navegador, editor ou Office (que vem junto com HTML, texto ou arquivos) não anima.
    /// </summary>
    sealed class ShotWatch : IDisposable
    {
        static readonly string[] Capturers = { "snippingtool", "screenclippinghost", "screensketch", "explorer", "shellexperiencehost", "sharex", "greenshot", "lightshot", "flameshot", "picpick" };
        readonly HwndSource _src;
        readonly DispatcherTimer _wait;
        readonly uint _html, _rtf;
        POINT _cursor;
        DateTime _last = DateTime.MinValue;

        public ShotWatch()
        {
            _html = RegisterClipboardFormat("HTML Format");
            _rtf = RegisterClipboardFormat("Rich Text Format");
            _src = new HwndSource(new HwndSourceParameters("UtiloAnimacoes") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
            _src.AddHook(WndProc);
            if (!AddClipboardFormatListener(_src.Handle)) Shell.Log("não consegui escutar a área de transferência");
            _wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            _wait.Tick += (_, __) => { _wait.Stop(); Check(); };
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x031D /*WM_CLIPBOARDUPDATE*/)
            {
                _cursor = Cursor(); // onde o mouse está no momento da captura
                _wait.Stop(); _wait.Start();
            }
            return IntPtr.Zero;
        }

        bool LooksLikeCapture()
        {
            if (!(IsClipboardFormatAvailable(8 /*CF_DIB*/) || IsClipboardFormatAvailable(2 /*CF_BITMAP*/) || IsClipboardFormatAvailable(17 /*CF_DIBV5*/))) return false;
            if (IsClipboardFormatAvailable(15 /*CF_HDROP*/) || IsClipboardFormatAvailable(13 /*CF_UNICODETEXT*/)) return false;
            if (_html != 0 && IsClipboardFormatAvailable(_html)) return false;
            if (_rtf != 0 && IsClipboardFormatAvailable(_rtf)) return false;
            var owner = GetClipboardOwner();
            if (owner == IntPtr.Zero) return true; // Print Screen clássico: o próprio Windows
            GetWindowThreadProcessId(owner, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false;
            return Capturers.Contains(ProcessName(pid));
        }

        async void Check()
        {
            try
            {
                if (!Settings.Current.Shot || !LooksLikeCapture()) return;
                if (DateTime.UtcNow - _last < TimeSpan.FromMilliseconds(900)) return; // a mesma captura avisa mais de uma vez
                var at = _cursor;
                BitmapSource img = null;
                for (int i = 0; i < 3 && img == null; i++)
                {
                    img = ReadImage();
                    if (img == null) await Task.Delay(50);
                }
                if (img == null) return;
                _last = DateTime.UtcNow;
                Efeitos.Screenshot(at, img, Settings.Current.ShotPreset);
            }
            catch (Exception ex) { Shell.Log("captura: " + ex.Message); }
        }

        /// <summary>A imagem da área de transferência, já reduzida para a prévia (nada de segurar a tela inteira).</summary>
        static BitmapSource ReadImage()
        {
            try
            {
                using var raw = System.Windows.Forms.Clipboard.GetImage();
                return raw == null ? null : Shrink(raw, 720);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        public static BitmapSource Shrink(System.Drawing.Image raw, int max)
        {
            double k = Math.Min(1.0, max / (double)Math.Max(raw.Width, raw.Height));
            int w = Math.Max(1, (int)Math.Round(raw.Width * k)), h = Math.Max(1, (int)Math.Round(raw.Height * k));
            using var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(raw, 0, 0, w, h);
            }
            var hb = bmp.GetHbitmap();
            try
            {
                var src = Imaging.CreateBitmapSourceFromHBitmap(hb, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally { DeleteObject(hb); }
        }

        public void Dispose()
        {
            _wait.Stop();
            try { RemoveClipboardFormatListener(_src.Handle); _src.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }
    }
}
