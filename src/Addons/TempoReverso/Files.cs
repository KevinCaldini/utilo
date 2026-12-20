using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Threading;

namespace Utilo.Addons.TempoReverso
{
    /// <summary>
    /// Mudanças de arquivos nas pastas do usuário (Área de Trabalho, Documentos, Downloads, Imagens, Vídeos, Músicas).
    /// Renomear, mover e excluir viram itens que podem ser desfeitos. Vários arquivos de uma vez viram um item só.
    /// Arquivos temporários de programas (~$, .tmp, downloads em andamento) são ignorados.
    /// </summary>
    public sealed class FileTracker
    {
        readonly List<FileSystemWatcher> _w = new();
        readonly List<(string path, DateTime t)> _deleted = new();
        readonly List<(string from, string to)> _moved = new();
        Dispatcher _ui;
        DispatcherTimer _flush;

        static IEnumerable<string> Roots()
        {
            var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var list = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Path.Combine(user, "Downloads"),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
                Path.Combine(user, "Camadas")
            };
            return list.Where(p => !string.IsNullOrEmpty(p) && Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        public void Start()
        {
            _ui = Dispatcher.CurrentDispatcher;
            _flush = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
            _flush.Tick += (_, __) => Flush();
            foreach (var r in Roots())
            {
                try
                {
                    var w = new FileSystemWatcher(r) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName, InternalBufferSize = 64 * 1024 };
                    w.Renamed += (_, e) => _ui.BeginInvoke(new Action(() => OnRenamed(e.OldFullPath, e.FullPath)));
                    w.Deleted += (_, e) => _ui.BeginInvoke(new Action(() => OnDeleted(e.FullPath)));
                    w.Created += (_, e) => _ui.BeginInvoke(new Action(() => OnCreated(e.FullPath)));
                    w.EnableRaisingEvents = true;
                    _w.Add(w);
                }
                catch (Exception ex) { Shell.Log("vigiar " + r + ": " + ex.Message); }
            }
        }

        public void Stop()
        {
            foreach (var w in _w) { try { w.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
            _w.Clear();
            _flush?.Stop();
        }

        static bool Noise(string path)
        {
            var n = Path.GetFileName(path);
            if (string.IsNullOrEmpty(n)) return true;
            if (n.StartsWith("~") || n.StartsWith(".~") || n.StartsWith("$")) return true;
            var ext = Path.GetExtension(n).ToLowerInvariant();
            if (ext is ".tmp" or ".temp" or ".crdownload" or ".part" or ".partial" or ".download" or ".opdownload" or ".swp" or ".lock" or ".ldb" or ".laccdb") return true;
            if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || n.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase)) return true;
            if (path.Contains("\\AppData\\", StringComparison.OrdinalIgnoreCase) || path.Contains("\\.git\\", StringComparison.OrdinalIgnoreCase) || path.Contains("\\node_modules\\", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void OnRenamed(string from, string to)
        {
            if (Noise(from) || Noise(to)) return;
            // salvar de editores costuma trocar só a extensão por um instante; renomear de verdade muda o nome
            History.Add(new Ev { Kind = "renomeado", Title = Path.GetFileName(to), Body = Path.GetFileName(from), Path = to, OldPath = from, App = Path.GetDirectoryName(to) });
        }

        void OnDeleted(string path)
        {
            if (Noise(path)) return;
            _deleted.Add((path, DateTime.Now));
            _flush.Stop(); _flush.Start();
        }

        void OnCreated(string path)
        {
            if (Noise(path)) return;
            var name = Path.GetFileName(path);
            int i = _deleted.FindIndex(d => string.Equals(Path.GetFileName(d.path), name, StringComparison.OrdinalIgnoreCase) && (DateTime.Now - d.t).TotalSeconds < 3);
            if (i < 0) return;
            _moved.Add((_deleted[i].path, path));
            _deleted.RemoveAt(i);
            _flush.Stop(); _flush.Start();
        }

        void Flush()
        {
            _flush.Stop();
            foreach (var g in _moved.GroupBy(m => Path.GetDirectoryName(m.to)))
            {
                var items = g.ToList();
                History.Add(new Ev
                {
                    Kind = "movido", Title = items.Count == 1 ? Path.GetFileName(items[0].to) : items.Count + " itens",
                    Body = string.Join("\n", items.Select(x => x.from)), Path = string.Join("\n", items.Select(x => x.to)), OldPath = Path.GetDirectoryName(items[0].from), App = g.Key
                });
            }
            _moved.Clear();
            var gone = _deleted.Where(d => (DateTime.Now - d.t).TotalSeconds >= 1.4).ToList();
            foreach (var g in gone.GroupBy(d => Path.GetDirectoryName(d.path)))
            {
                var items = g.Select(x => x.path).ToList();
                // pasta excluída: os itens de dentro também aparecem; fica só a pasta
                items = items.Where(p => !items.Any(o => o != p && p.StartsWith(o + "\\", StringComparison.OrdinalIgnoreCase))).ToList();
                History.Add(new Ev
                {
                    Kind = "excluido", Title = items.Count == 1 ? Path.GetFileName(items[0]) : items.Count + " itens",
                    Path = string.Join("\n", items), App = g.Key
                });
            }
            _deleted.RemoveAll(d => gone.Contains(d));
            if (_deleted.Count > 0) _flush.Start();
        }

        // ---------------- desfazer ----------------

        /// <summary>Desfaz. Devolve null quando deu certo, ou o motivo de não dar.</summary>
        public static string Undo(Ev e)
        {
            try
            {
                switch (e.Kind)
                {
                    case "renomeado":
                        if (!Exists(e.Path)) return "O arquivo não está mais lá.";
                        if (Exists(e.OldPath)) return "Já existe um arquivo com o nome antigo.";
                        Move(e.Path, e.OldPath);
                        return null;
                    case "movido":
                        {
                            var to = e.Path.Split('\n'); var from = e.Body.Split('\n');
                            int ok = 0;
                            for (int i = 0; i < to.Length && i < from.Length; i++)
                                if (Exists(to[i]) && !Exists(from[i])) { Directory.CreateDirectory(Path.GetDirectoryName(from[i])); Move(to[i], from[i]); ok++; }
                            return ok == 0 ? "Os arquivos não estão mais lá." : null;
                        }
                    case "excluido":
                        {
                            int ok = 0;
                            foreach (var p in e.Path.Split('\n')) if (RecycleBin.Restore(p)) ok++;
                            return ok == 0 ? "Não está na Lixeira (pode ter sido excluído de vez)." : null;
                        }
                }
            }
            catch (Exception ex) { Shell.Log("desfazer: " + ex.Message); return "Não deu para desfazer."; }
            return "Não deu para desfazer.";
        }

        static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);
        static void Move(string a, string b) { if (Directory.Exists(a)) Directory.Move(a, b); else File.Move(a, b); }
    }

    /// <summary>Tira um item da Lixeira de volta para o lugar de origem.</summary>
    public static class RecycleBin
    {
        public static bool Restore(string original)
        {
            try
            {
                var type = Type.GetTypeFromProgID("Shell.Application");
                dynamic shell = Activator.CreateInstance(type);
                dynamic bin = shell.NameSpace(10);
                dynamic best = null;
                DateTime bestTime = DateTime.MinValue;
                string folder = Path.GetDirectoryName(original), name = Path.GetFileName(original);
                foreach (dynamic it in bin.Items())
                {
                    string from = null, path = null;
                    try { from = (string)it.ExtendedProperty("System.Recycle.DeletedFrom"); path = (string)it.Path; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    if (from == null || path == null || !string.Equals(from.TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                    string itName = null;
                    try { itName = (string)it.Name; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    bool same = string.Equals(itName, name, StringComparison.OrdinalIgnoreCase) || string.Equals(itName, Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase);
                    if (!same) continue;
                    DateTime when = DateTime.MinValue;
                    try { when = (DateTime)it.ExtendedProperty("System.Recycle.DateDeleted"); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    if (best == null || when > bestTime) { best = it; bestTime = when; }
                }
                if (best == null) return false;
                string r = best.Path;
                if (File.Exists(original) || Directory.Exists(original)) return false;
                if (Directory.Exists(r)) Directory.Move(r, original); else File.Move(r, original);
                // o arquivo $I guarda os dados da exclusão; sem o $R ele vira lixo
                var info = Path.Combine(Path.GetDirectoryName(r), "$I" + Path.GetFileName(r).Substring(2));
                try { if (File.Exists(info)) File.Delete(info); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                return true;
            }
            catch (Exception ex) { Shell.Log("lixeira: " + ex.Message); return false; }
        }
    }
}
