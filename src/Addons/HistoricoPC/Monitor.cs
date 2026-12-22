using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace Utilo.Addons.HistoricoPC
{
    /// <summary>
    /// Acompanha os discos com os avisos de mudança do próprio Windows (o mesmo que o Explorador usa):
    /// não fica varrendo pastas, só recebe o que mudou. Junta os avisos de alguns segundos e decide o que
    /// aconteceu de verdade (salvar um arquivo no Word, por exemplo, não vira "apagou" + "criou").
    /// </summary>
    public sealed class Monitor : IDisposable
    {
        enum RawKind { Created, Deleted, Renamed }
        sealed class Raw { public RawKind Kind; public string Path, Old; public DateTime At; }

        readonly Dispatcher _ui;
        readonly List<FileSystemWatcher> _watchers = new();
        readonly ConcurrentQueue<Raw> _queue = new();
        readonly List<Raw> _held = new();
        readonly Timer _timer;
        readonly Dictionary<string, DateTime> _newDirs = new(StringComparer.OrdinalIgnoreCase);
        readonly string[] _own;
        volatile PcSettings _st;
        volatile string[] _ignored = Array.Empty<string>();
        volatile bool _disposed;

        static readonly TimeSpan Hold = TimeSpan.FromSeconds(2.5);

        public Monitor(Dispatcher ui, PcSettings st)
        {
            _ui = ui;
            _st = st;
            var app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _own = new[] { Path.Combine(app, "Utilo") + "\\", Path.Combine(local, "Utilo") + "\\" };
            Restart(st);
            _timer = new Timer(_ => Pump(), null, 800, 800);
        }

        /// <summary>Discos que dá para acompanhar (fixos, prontos).</summary>
        public static List<DriveInfo> Drives()
        {
            try { return DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToList(); }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return new List<DriveInfo>(); }
        }

        public void Restart(PcSettings st)
        {
            _st = st;
            _ignored = st.IgnoredFolders.ToArray();
            lock (_watchers)
            {
                foreach (var w in _watchers) { try { w.EnableRaisingEvents = false; w.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
                _watchers.Clear();
                if (_disposed) return;
                foreach (var d in Drives())
                {
                    var root = d.RootDirectory.FullName;
                    if (st.OffDrives.Any(o => string.Equals(o, root, StringComparison.OrdinalIgnoreCase))) continue;
                    try
                    {
                        var w = new FileSystemWatcher(root)
                        {
                            IncludeSubdirectories = true,
                            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                            InternalBufferSize = 64 * 1024
                        };
                        w.Created += (s, e) => Push(RawKind.Created, e.FullPath, null);
                        w.Deleted += (s, e) => Push(RawKind.Deleted, e.FullPath, null);
                        w.Renamed += (s, e) => Push(RawKind.Renamed, e.FullPath, e.OldFullPath);
                        w.Error += (s, e) => Shell.Log("aviso perdido em " + root + ": " + e.GetException()?.Message);
                        w.EnableRaisingEvents = true;
                        _watchers.Add(w);
                    }
                    catch (Exception ex) { Shell.Log("acompanhar " + root + ": " + ex.Message); }
                }
                Shell.Log("acompanhando " + string.Join(", ", _watchers.Select(w => w.Path)));
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _timer.Dispose();
            lock (_watchers)
            {
                foreach (var w in _watchers) { try { w.EnableRaisingEvents = false; w.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
                _watchers.Clear();
            }
        }

        // ---------------- filtro (roda na linha dos avisos: precisa ser rápido) ----------------

        void Push(RawKind k, string path, string old)
        {
            try { PushCore(k, path, old); }
            catch (Exception ex) { Shell.Log("aviso: " + ex.Message); } // nunca derruba o Utilo
        }

        void PushCore(RawKind k, string path, string old)
        {
            if (_disposed || path == null) return;
            if (k == RawKind.Renamed)
            {
                bool toBin = InBin(path), fromBin = InBin(old);
                if (toBin && fromBin) return;
                if (!toBin && !fromBin && Hidden(path) && Hidden(old)) return;
                if (toBin && Hidden(old)) return;
                if (fromBin && Hidden(path)) return;
            }
            else if (Hidden(path)) return;
            _queue.Enqueue(new Raw { Kind = k, Path = path, Old = old, At = DateTime.Now });
        }

        static bool InBin(string p) => p != null && p.Length > 3 && p.IndexOf("\\$Recycle.Bin\\", 2, StringComparison.OrdinalIgnoreCase) == 2;

        static readonly HashSet<string> RootSystem = new(StringComparer.OrdinalIgnoreCase)
        {
            "Windows", "Program Files", "Program Files (x86)", "ProgramData", "$Recycle.Bin", "System Volume Information", "Recovery",
            "$WinREAgent", "$SysReset", "$Windows.~BT", "$Windows.~WS", "Config.Msi", "PerfLogs", "MSOCache", "OneDriveTemp", "Windows.old"
        };
        static readonly HashSet<string> AnySystem = new(StringComparer.OrdinalIgnoreCase)
        {
            "AppData", "$Recycle.Bin", "__pycache__", "Temp", "Temporary Internet Files", "INetCache", "WindowsApps"
        };
        static readonly Regex TempName = new(@"^(~\$.*|~.*\.tmp|\.~.*|.*\.(tmp|temp|crdownload|part|partial|download|opdownload|swp|swx|~[^.]*|lock|blf|regtrans-ms)|(?=[0-9]*[A-F])[0-9A-F]{8}|thumbs\.db|desktop\.ini|ntuser\..*|pagefile\.sys|hiberfil\.sys|swapfile\.sys|dumpstack\.log.*)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex DownloadExt = new(@"\.(crdownload|part|partial|download|opdownload)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsTempName(string path) => TempName.IsMatch(Path.GetFileName(path) ?? "");

        bool Hidden(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length < 4) return true;
            foreach (var o in _own) if (path.StartsWith(o, StringComparison.OrdinalIgnoreCase)) return true;
            var st = _st;
            var parts = path.Substring(3).Split('\\', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return true;
            for (int i = 0; i < parts.Length; i++)
            {
                var s = parts[i];
                bool last = i == parts.Length - 1;
                foreach (var ig in _ignored) if (string.Equals(s, ig, StringComparison.OrdinalIgnoreCase)) return true;
                if (!st.HideSystem) continue;
                if (i == 0 && (RootSystem.Contains(s) || (s.StartsWith("$") && !last))) return true;
                if (!last && (AnySystem.Contains(s) || s.StartsWith("."))) return true;
            }
            if (InBin(path)) return true;
            if (st.HideSystem && TempName.IsMatch(parts[^1])) return true;
            return false;
        }

        // ---------------- o que aconteceu de verdade ----------------

        int _pumping;

        void Pump()
        {
            if (Interlocked.Exchange(ref _pumping, 1) == 1) return;
            try
            {
                while (_queue.TryDequeue(out var r)) _held.Add(r);
                if (_held.Count == 0) return;
                var cut = DateTime.Now - Hold;
                // espera o último aviso ficar velho: os avisos de uma mesma ação ficam juntos
                if (_held[^1].At > cut && _held.Count < 5000 && DateTime.Now - _held[0].At < TimeSpan.FromSeconds(15)) return;
                var batch = _held.ToList();
                _held.Clear();
                var acts = Decide(batch);
                if (acts.Count > 0) _ui.BeginInvoke(new Action(() => Merge(acts)));
            }
            catch (Exception ex) { Shell.Log("histórico do PC: " + ex); }
            finally { Interlocked.Exchange(ref _pumping, 0); }
        }

        List<Activity> Decide(List<Raw> batch)
        {
            var now = DateTime.Now;
            foreach (var k in _newDirs.Where(p => now - p.Value > TimeSpan.FromMinutes(10)).Select(p => p.Key).ToList()) _newDirs.Remove(k);

            var created = new HashSet<string>(batch.Where(r => r.Kind == RawKind.Created).Select(r => r.Path), StringComparer.OrdinalIgnoreCase);
            var deleted = new HashSet<string>(batch.Where(r => r.Kind == RawKind.Deleted).Select(r => r.Path), StringComparer.OrdinalIgnoreCase);
            // criou e apagou o mesmo caminho em segundos: arquivo de passagem ou programa salvando (apaga e cria de novo)
            var transient = new HashSet<string>(created.Where(deleted.Contains), StringComparer.OrdinalIgnoreCase);
            // programa salvando: o original vira .tmp e um temporário ganha o nome do original
            var savedOver = new HashSet<string>(batch.Where(r => r.Kind == RawKind.Renamed && !InBin(r.Path) && IsTempName(r.Path)).Select(r => r.Old), StringComparer.OrdinalIgnoreCase);

            // pastas com alguma coisa apagada dentro (todas as de cima de cada item apagado)
            var comApagados = PastasDeCima(deleted);

            var outList = new List<Activity>();
            // linhas que saem no fim, de uma vez só (tirar uma a uma da lista custa a lista inteira por item)
            var descartadas = new HashSet<Activity>(ReferenceEqualityComparer.Instance);
            var pendingCreated = new Dictionary<string, Activity>(StringComparer.OrdinalIgnoreCase);

            foreach (var r in batch)
            {
                switch (r.Kind)
                {
                    case RawKind.Created:
                    {
                        if (transient.Contains(r.Path) || UnderNewDir(r.Path)) break;
                        bool dir = Directory.Exists(r.Path);
                        if (!dir && !File.Exists(r.Path)) break; // já sumiu
                        if (dir) _newDirs[r.Path] = now;
                        var a = New(dir ? ActKind.Criou : (Downloaded(r.Path) ? ActKind.Baixou : ActKind.Criou), r.Path, r.At, dir);
                        pendingCreated[r.Path] = a;
                        outList.Add(a);
                        break;
                    }
                    case RawKind.Deleted:
                    {
                        if (transient.Contains(r.Path)) break;
                        if (AlgumaDeCima(r.Path, deleted)) break; // a pasta de cima também foi apagada
                        bool dir = comApagados.Contains(r.Path) || _newDirs.Remove(r.Path) || !Path.HasExtension(r.Path);
                        outList.Add(New(ActKind.Apagou, r.Path, r.At, dir));
                        break;
                    }
                    case RawKind.Renamed:
                    {
                        if (InBin(r.Path))
                        {
                            // foi para a Lixeira
                            bool dir = Directory.Exists(r.Path);
                            var a = New(ActKind.Apagou, r.Old, r.At, dir);
                            a.BinPath = r.Path;
                            if (pendingCreated.Remove(r.Old, out var c)) descartadas.Add(c);
                            outList.Add(a);
                            break;
                        }
                        if (InBin(r.Old))
                        {
                            // voltou da Lixeira (restaurado pelo Explorador)
                            var bin = r.Old; var back = r.Path;
                            _ui.BeginInvoke(new Action(() => MarkRestored(bin, back)));
                            break;
                        }
                        if (DownloadExt.IsMatch(r.Old) && !IsTempName(r.Path))
                        {
                            if (pendingCreated.Remove(r.Path, out var ph)) descartadas.Add(ph); // o Firefox cria o arquivo vazio antes
                            var a = New(ActKind.Baixou, r.Path, r.At, false);
                            pendingCreated[r.Path] = a;
                            outList.Add(a);
                            break;
                        }
                        if (IsTempName(r.Old) || IsTempName(r.Path))
                        {
                            if (pendingCreated.Remove(r.Old, out var t)) descartadas.Add(t);
                            break;
                        }
                        if (savedOver.Contains(r.Path))
                        {
                            // um temporário com nome estranho (o Excel faz assim) virou o arquivo de sempre
                            if (pendingCreated.Remove(r.Old, out var t)) descartadas.Add(t);
                            break;
                        }
                        bool isDir = Directory.Exists(r.Path);
                        if (pendingCreated.Remove(r.Old, out var made))
                        {
                            // criou e já deu nome: fica só "criou" com o nome certo
                            made.Path = r.Path;
                            pendingCreated[r.Path] = made;
                            if (isDir && _newDirs.Remove(r.Old)) _newDirs[r.Path] = now;
                            break;
                        }
                        if (isDir && _newDirs.Remove(r.Old)) _newDirs[r.Path] = now;
                        bool sameDir = string.Equals(Path.GetDirectoryName(r.Old), Path.GetDirectoryName(r.Path), StringComparison.OrdinalIgnoreCase);
                        var act = New(sameDir ? ActKind.Renomeou : ActKind.Moveu, r.Path, r.At, isDir);
                        act.OldPath = r.Old;
                        outList.Add(act);
                        break;
                    }
                }
            }
            if (descartadas.Count > 0) outList.RemoveAll(descartadas.Contains);
            return outList;
        }

        /// <summary>Todas as pastas acima dos caminhos dados. Para de subir quando a pasta já está no conjunto.</summary>
        static HashSet<string> PastasDeCima(IEnumerable<string> caminhos)
        {
            var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in caminhos)
                for (int i = p.LastIndexOf('\\'); i > 0; i = p.LastIndexOf('\\', i - 1))
                    if (!r.Add(p.Substring(0, i))) break;
            return r;
        }

        /// <summary>Alguma pasta acima deste caminho está no conjunto? (sobe o caminho, sem percorrer o conjunto)</summary>
        static bool AlgumaDeCima(string p, HashSet<string> pastas)
        {
            if (pastas.Count == 0) return false;
            var busca = pastas.GetAlternateLookup<ReadOnlySpan<char>>();
            for (int i = p.LastIndexOf('\\'); i > 0; i = p.LastIndexOf('\\', i - 1))
                if (busca.Contains(p.AsSpan(0, i))) return true;
            return false;
        }

        bool UnderNewDir(string p)
        {
            var d = Path.GetDirectoryName(p);
            while (!string.IsNullOrEmpty(d) && d.Length > 3)
            {
                if (_newDirs.ContainsKey(d)) return true;
                d = Path.GetDirectoryName(d);
            }
            return false;
        }

        static Activity New(ActKind k, string path, DateTime t, bool dir) =>
            new() { Id = Guid.NewGuid().ToString("N"), Kind = k, Path = path, Time = t, IsDir = dir };

        /// <summary>Veio da internet: o navegador marca o arquivo (a mesma marca que faz o Windows avisar ao abrir).</summary>
        static bool Downloaded(string path)
        {
            try
            {
                // a maioria dos arquivos não tem a marca: abrir pelo Windows devolve um código, sem exceção
                var alvo = path + ":Zone.Identifier";
                if (alvo.Length >= 260) alvo = @"\\?\" + alvo;
                using var h = CreateFile(alvo, 0x80000000 /*GENERIC_READ*/, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
                if (h.IsInvalid)
                {
                    int erro = Marshal.GetLastWin32Error();
                    // sem marca, arquivo que já sumiu, ou disco sem fluxos (FAT32/exFAT): normal
                    if (erro is not (2 or 3 or 123)) global::Utilo.Addons.Falha.Registrar(new System.ComponentModel.Win32Exception(erro));
                    return false;
                }
                using var fs = new FileStream(h, FileAccess.Read);
                using var r = new StreamReader(fs);
                var txt = r.ReadToEnd();
                return txt.Contains("ZoneId=3") || txt.Contains("ZoneId=4") || txt.Contains("HostUrl=");
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
        static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

        // ---------------- linha da interface: junta com o que já está no histórico ----------------

        static void Merge(List<Activity> acts)
        {
            var now = DateTime.Now;
            if (Entry.Settings?.SmartSearch == true)
                foreach (var a in acts)
                {
                    if ((a.Kind == ActKind.Criou || a.Kind == ActKind.Baixou) && !a.IsDir) TextIndex.Add(a.Path);
                    else if (a.Kind == ActKind.Renomeou || a.Kind == ActKind.Moveu) TextIndex.Moved(a.OldPath, a.Path);
                }
            var add = new List<Activity>();
            Dictionary<string, List<Activity>> criados = null; // só montado se algo foi apagado sem ir para a Lixeira
            foreach (var a in acts)
            {
                if (a.Kind == ActKind.Renomeou)
                {
                    // acabou de criar e deu nome (a "Nova pasta" que virou "Projetos"): atualiza a linha
                    var made = Recent(now, TimeSpan.FromMinutes(5)).FirstOrDefault(i => (i.Kind == ActKind.Criou || i.Kind == ActKind.Baixou)
                        && string.Equals(i.Path, a.OldPath, StringComparison.OrdinalIgnoreCase));
                    if (made != null) { made.Path = a.Path; if (criados != null) Indexar(criados, made); continue; }
                }
                if (a.Kind == ActKind.Baixou)
                {
                    // o navegador criou o arquivo vazio antes de terminar de baixar: fica só "baixou"
                    Store.Items.RemoveAll(i => i.Kind == ActKind.Criou && now - i.Time < TimeSpan.FromHours(2)
                        && string.Equals(i.Path, a.Path, StringComparison.OrdinalIgnoreCase));
                    if (criados != null && criados.TryGetValue(Path.GetFileName(a.Path) ?? "", out var mesmos))
                        mesmos.RemoveAll(i => string.Equals(i.Path, a.Path, StringComparison.OrdinalIgnoreCase));
                }
                if (a.Kind == ActKind.Apagou && a.BinPath == null)
                {
                    // apagou daqui logo depois de aparecer em outro disco com o mesmo nome: foi movido
                    if (criados == null)
                    {
                        criados = new(StringComparer.OrdinalIgnoreCase);
                        foreach (var i in Recent(now, TimeSpan.FromMinutes(3))) if (i.Kind == ActKind.Criou && i.OldPath == null) Indexar(criados, i);
                    }
                    var name = Path.GetFileName(a.Path) ?? "";
                    var copy = criados.TryGetValue(name, out var iguais) ? iguais.FirstOrDefault(i => i.Kind == ActKind.Criou && i.OldPath == null
                        && string.Equals(Path.GetFileName(i.Path), name, StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(Path.GetPathRoot(i.Path), Path.GetPathRoot(a.Path), StringComparison.OrdinalIgnoreCase)
                        && (File.Exists(i.Path) || Directory.Exists(i.Path))) : null;
                    if (copy != null) { copy.Kind = ActKind.Moveu; copy.OldPath = a.Path; iguais.Remove(copy); continue; }
                }
                add.Add(a);
            }
            TirarDeDentro(add, now);
            if (add.Count > 0) Store.AddRange(add); else Store.Touch();
        }

        static void Indexar(Dictionary<string, List<Activity>> porNome, Activity a)
        {
            var nome = Path.GetFileName(a.Path) ?? "";
            if (!porNome.TryGetValue(nome, out var l)) porNome[nome] = l = new();
            l.Add(a);
        }

        /// <summary>
        /// Pastas apagadas neste lote: as linhas dos arquivos de dentro, de agora há pouco, saem do histórico e do próprio
        /// lote. Uma passada só em cada lista, subindo as pastas de cada linha num conjunto, por mais itens que o lote tenha.
        /// </summary>
        static void TirarDeDentro(List<Activity> add, DateTime now)
        {
            // caminho apagado -> última posição dele no lote (uma pasta só leva o que foi apagado antes dela)
            var apagados = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < add.Count; i++) if (add[i].Kind == ActKind.Apagou) apagados[add[i].Path] = i;
            if (apagados.Count == 0) return;
            var busca = apagados.GetAlternateLookup<ReadOnlySpan<char>>();

            var comLinhas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Store.Items.RemoveAll(i =>
            {
                if (i.Kind != ActKind.Apagou || now - i.Time >= TimeSpan.FromMinutes(2)) return false;
                bool dentro = false;
                for (int c = i.Path.LastIndexOf('\\'); c > 0; c = i.Path.LastIndexOf('\\', c - 1))
                    if (busca.ContainsKey(i.Path.AsSpan(0, c))) { dentro = true; comLinhas.Add(i.Path.Substring(0, c)); }
                return dentro;
            });

            var fica = new List<Activity>(add.Count);
            for (int i = 0; i < add.Count; i++)
            {
                var a = add[i];
                bool dentro = false;
                if (a.Kind == ActKind.Apagou)
                {
                    if (comLinhas.Contains(a.Path)) a.IsDir = true; // tinha arquivos dentro: era uma pasta
                    for (int c = a.Path.LastIndexOf('\\'); c > 0 && !dentro; c = a.Path.LastIndexOf('\\', c - 1))
                        dentro = busca.TryGetValue(a.Path.AsSpan(0, c), out int pos) && pos > i;
                }
                if (!dentro) fica.Add(a);
            }
            if (fica.Count == add.Count) return;
            add.Clear();
            add.AddRange(fica);
        }

        static IEnumerable<Activity> Recent(DateTime now, TimeSpan span) => Store.Items.TakeWhile(i => now - i.Time < span);

        static void MarkRestored(string bin, string back)
        {
            var a = Store.Items.FirstOrDefault(i => i.BinPath != null && string.Equals(i.BinPath, bin, StringComparison.OrdinalIgnoreCase));
            if (a == null) return;
            a.Restored = true;
            a.Path = back;
            Store.Touch();
        }
    }
}
