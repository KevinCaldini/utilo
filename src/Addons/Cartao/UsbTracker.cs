using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Cartao
{
    /// <summary>
    /// O Windows não guarda de onde veio um arquivo copiado de um pendrive. Então, enquanto tem pendrive ou HD externo
    /// conectado, o Utilo conhece os nomes que estão nele e, quando um arquivo com o mesmo nome e tamanho aparece nas
    /// pastas da pessoa, anota a origem no próprio arquivo (fluxo ":Utilo.Origem").
    /// </summary>
    public sealed class UsbTracker : IDisposable
    {
        sealed class Item { public string Path; public long Size; public bool Dir; }
        sealed class Drive { public string Root, Label; public Dictionary<string, List<Item>> Names = new(StringComparer.OrdinalIgnoreCase); public bool Ready; }

        const int MaxEntries = 300_000;
        readonly ConcurrentDictionary<string, Drive> _drives = new(StringComparer.OrdinalIgnoreCase);
        readonly List<FileSystemWatcher> _watchers = new();
        readonly BlockingCollection<(string Path, DateTime At)> _queue = new(5000);
        readonly CancellationTokenSource _cts = new();
        Timer _poll;

        public void Start()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var roots = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
                Path.Combine(home, "Downloads"),
            }.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var r in roots)
            {
                try
                {
                    var w = new FileSystemWatcher(r) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName, InternalBufferSize = 64 * 1024 };
                    w.Created += (s, e) => { if (!_drives.IsEmpty) _queue.TryAdd((e.FullPath, DateTime.UtcNow)); };
                    w.EnableRaisingEvents = true;
                    _watchers.Add(w);
                }
                catch (Exception ex) { Shell.Log("pendrive: não deu para acompanhar " + r + ": " + ex.Message); }
            }
            new Thread(Worker) { IsBackground = true, Name = "Utilo.Cartao.Usb" }.Start();
            _poll = new Timer(_ => Scan(), null, 0, 5000);
        }

        // pendrives que entraram ou saíram
        void Scan()
        {
            try
            {
                var now = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Removable && SafeReady(d)).ToList();
                foreach (var gone in _drives.Keys.Where(k => !now.Any(d => d.RootDirectory.FullName.Equals(k, StringComparison.OrdinalIgnoreCase))).ToList())
                    _drives.TryRemove(gone, out _);
                foreach (var d in now)
                {
                    var root = d.RootDirectory.FullName;
                    if (_drives.ContainsKey(root)) continue;
                    string label;
                    try { label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Pendrive" : d.VolumeLabel; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); label = "Pendrive"; }
                    var drv = new Drive { Root = root, Label = label + " (" + root.TrimEnd('\\') + ")" };
                    _drives[root] = drv;
                    Task.Run(() => Index(drv));
                }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        static bool SafeReady(DriveInfo d) { try { return d.IsReady; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; } }

        void Index(Drive drv)
        {
            int n = 0;
            var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
            try
            {
                foreach (var fsi in new DirectoryInfo(drv.Root).EnumerateFileSystemInfos("*", opts))
                {
                    if (_cts.IsCancellationRequested || !_drives.ContainsKey(drv.Root)) return;
                    bool dir = (fsi.Attributes & FileAttributes.Directory) != 0;
                    var it = new Item { Path = fsi.FullName, Dir = dir, Size = dir ? 0 : ((FileInfo)fsi).Length };
                    lock (drv.Names)
                    {
                        if (!drv.Names.TryGetValue(fsi.Name, out var list)) drv.Names[fsi.Name] = list = new List<Item>(1);
                        if (list.Count < 20) list.Add(it);
                    }
                    if (++n >= MaxEntries) break;
                }
            }
            catch (Exception ex) { Shell.Log("pendrive " + drv.Root + ": " + ex.Message); }
            drv.Ready = true;
            Shell.Log($"pendrive {drv.Label}: {n} itens");
        }

        void Worker()
        {
            try
            {
                foreach (var (path, at) in _queue.GetConsumingEnumerable(_cts.Token))
                {
                    try { Handle(path, at); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                }
            }
            catch (OperationCanceledException) { }
        }

        void Handle(string path, DateTime at)
        {
            // a cópia ainda pode estar em andamento: espera um pouco
            var wait = at.AddSeconds(1.5) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) Thread.Sleep(wait);
            bool dir = Directory.Exists(path);
            if (!dir && !File.Exists(path)) return;
            var name = Path.GetFileName(path);
            Item best = null; Drive from = null;
            foreach (var d in _drives.Values)
            {
                lock (d.Names)
                {
                    if (!d.Names.TryGetValue(name, out var list)) continue;
                    foreach (var it in list)
                        if (it.Dir == dir) { best = it; from = d; if (dir) break; }
                }
                if (best != null) break;
            }
            if (best == null) return;
            if (!dir)
            {
                // confere o tamanho quando a cópia terminar (até 10 minutos para arquivos grandes)
                var until = DateTime.UtcNow.AddMinutes(10);
                long last = -1;
                while (DateTime.UtcNow < until && !_cts.IsCancellationRequested)
                {
                    long len;
                    try { len = new FileInfo(path).Length; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return; }
                    if (len == best.Size && len == last) break;
                    if (len > best.Size) return;
                    last = len;
                    Thread.Sleep(1000);
                }
                try { if (new FileInfo(path).Length != best.Size) return; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return; }
            }
            Origin.WriteUsb(path, from.Label, best.Path);
        }

        public void Dispose()
        {
            _cts.Cancel();
            _poll?.Dispose();
            foreach (var w in _watchers) { try { w.EnableRaisingEvents = false; w.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
            _watchers.Clear();
            _drives.Clear();
        }
    }
}
