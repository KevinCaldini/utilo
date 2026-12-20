using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Copia
{
    public enum Conflict { Ask, Replace, Skip, KeepBoth }

    public sealed class CopyItem
    {
        public string Source, Dest;
        public long Size;
        public string Error;
        public bool Done, Skipped;
    }

    /// <summary>Copia (ou move) arquivos com pausa, cancelamento, erros que não param tudo e conferência por SHA-256.</summary>
    public sealed class CopyJob
    {
        public List<CopyItem> Items = new();
        public List<string> Folders = new();        // pastas a criar no destino
        public List<string> SourceRoots = new();     // para apagar no fim, quando é mover
        public bool Move, Verify = true;
        public Conflict OnConflict = Conflict.Ask;
        public string Destination;

        public long TotalBytes, DoneBytes;
        public int DoneFiles, Failed, SkippedCount;
        public string Current;
        public volatile bool Finished;

        readonly ManualResetEventSlim _run = new(true);
        CancellationTokenSource _cts = new();
        public bool Paused => !_run.IsSet;
        public bool Cancelled => _cts.IsCancellationRequested;
        public void Pause() => _run.Reset();
        public void Resume() => _run.Set();
        public void Cancel() { _cts.Cancel(); _run.Set(); }
        public void Reset() { if (_cts.IsCancellationRequested) _cts = new CancellationTokenSource(); _run.Set(); }

        /// <summary>Monta a lista de arquivos (entrando nas pastas).</summary>
        public static CopyJob Plan(IEnumerable<string> sources, string dest, bool move)
        {
            var job = new CopyJob { Destination = dest, Move = move };
            foreach (var s in sources)
            {
                var src = Path.TrimEndingDirectorySeparator(s);
                var name = Path.GetFileName(src);
                if (Directory.Exists(src))
                {
                    var target = Path.Combine(dest, name);
                    // não deixa copiar uma pasta para dentro dela mesma
                    if ((target + "\\").StartsWith(src + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                    job.SourceRoots.Add(src);
                    job.Folders.Add(target);
                    foreach (var d in SafeDirs(src)) job.Folders.Add(Path.Combine(target, Path.GetRelativePath(src, d)));
                    foreach (var f in SafeFiles(src)) job.Add(f, Path.Combine(target, Path.GetRelativePath(src, f)));
                }
                else if (File.Exists(src))
                {
                    job.SourceRoots.Add(src);
                    job.Add(src, Path.Combine(dest, name));
                }
            }
            job.TotalBytes = job.Items.Sum(i => i.Size);
            return job;
        }

        void Add(string src, string dst)
        {
            long size = 0;
            try { size = new FileInfo(src).Length; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Items.Add(new CopyItem { Source = src, Dest = dst, Size = size });
        }

        static IEnumerable<string> SafeDirs(string root)
        {
            var stack = new Stack<string>(); stack.Push(root);
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                string[] subs;
                try { subs = Directory.GetDirectories(d); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); continue; }
                foreach (var s in subs)
                {
                    try { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); continue; }
                    yield return s;
                    stack.Push(s);
                }
            }
        }

        static IEnumerable<string> SafeFiles(string root)
        {
            foreach (var d in new[] { root }.Concat(SafeDirs(root)))
            {
                string[] files;
                try { files = Directory.GetFiles(d); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); continue; }
                foreach (var f in files) yield return f;
            }
        }

        public int Conflicts => Items.Count(i => File.Exists(i.Dest) && !SamePath(i.Source, i.Dest));

        static bool SamePath(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

        public Task RunAsync(IEnumerable<CopyItem> only = null) => Task.Run(() => Run(only?.ToList() ?? Items));

        void Run(List<CopyItem> list)
        {
            Finished = false;
            foreach (var f in Folders) { try { Directory.CreateDirectory(f); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
            var buf = new byte[1 << 20];
            foreach (var it in list)
            {
                _run.Wait();
                if (_cts.IsCancellationRequested) break;
                if (it.Done) continue;
                it.Error = null;
                Current = it.Source;
                try
                {
                    var dest = it.Dest;
                    if (SamePath(it.Source, dest))
                    {
                        if (Move) { it.Skipped = true; SkippedCount++; DoneBytes += it.Size; continue; }
                        dest = it.Dest = FreeName(dest); // copiar na mesma pasta: "arquivo (2)"
                    }
                    else if (File.Exists(dest))
                    {
                        if (OnConflict == Conflict.Skip) { it.Skipped = true; it.Done = true; SkippedCount++; DoneBytes += it.Size; continue; }
                        if (OnConflict == Conflict.KeepBoth) dest = it.Dest = FreeName(dest);
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));

                    // mover no mesmo disco: só renomeia (instantâneo, nada para conferir)
                    if (Move && SameVolume(it.Source, dest))
                    {
                        File.Move(it.Source, dest, true);
                        it.Done = true; DoneFiles++; DoneBytes += it.Size;
                        continue;
                    }

                    CopyOne(it.Source, dest, it.Size, buf);
                    if (Move) File.Delete(it.Source);
                    it.Done = true; DoneFiles++;
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    it.Error = Friendly(ex);
                    Failed++;
                    DoneBytes += it.Size; // conta como andado para a barra não travar
                }
            }
            if (Move && !_cts.IsCancellationRequested && list.All(i => i.Done))
                foreach (var r in SourceRoots.Where(Directory.Exists)) { try { DeleteEmptyDirs(r); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
            Current = null;
            Finished = true;
        }

        void CopyOne(string src, string dst, long size, byte[] buf)
        {
            var tmp = dst + ".utilo-parcial";
            long startBytes = DoneBytes;
            byte[] srcHash;
            using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                using (var i = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
                using (var o = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                {
                    int n;
                    while ((n = i.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (!_run.IsSet) _run.Wait();
                        if (_cts.IsCancellationRequested) { o.Dispose(); TryDelete(tmp); throw new OperationCanceledException(); }
                        o.Write(buf, 0, n);
                        if (Verify) sha.AppendData(buf, 0, n);
                        DoneBytes += n;
                    }
                }
                srcHash = Verify ? sha.GetHashAndReset() : null;
            }
            try
            {
                File.SetLastWriteTimeUtc(tmp, File.GetLastWriteTimeUtc(src));
                File.SetAttributes(tmp, File.GetAttributes(src) & ~FileAttributes.ReadOnly);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }

            if (Verify)
            {
                // lê de volta o que foi gravado e compara
                byte[] dstHash;
                using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                using (var r = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan))
                {
                    int n;
                    while ((n = r.Read(buf, 0, buf.Length)) > 0) sha.AppendData(buf, 0, n);
                    dstHash = sha.GetHashAndReset();
                }
                if (!srcHash.AsSpan().SequenceEqual(dstHash))
                {
                    TryDelete(tmp);
                    DoneBytes = startBytes + size;
                    throw new IOException("A cópia veio diferente do original (conferência falhou).");
                }
            }
            if (File.Exists(dst)) File.SetAttributes(dst, FileAttributes.Normal);
            File.Move(tmp, dst, true);
            DoneBytes = startBytes + size;
        }

        static void TryDelete(string f) { try { File.Delete(f); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }

        static void DeleteEmptyDirs(string root)
        {
            foreach (var d in Directory.GetDirectories(root)) DeleteEmptyDirs(d);
            if (!Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root);
        }

        static bool SameVolume(string a, string b) =>
            string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

        static string FreeName(string path)
        {
            var dir = Path.GetDirectoryName(path);
            var name = Path.GetFileNameWithoutExtension(path);
            var ext = Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                var p = Path.Combine(dir, $"{name} ({i}){ext}");
                if (!File.Exists(p)) return p;
            }
        }

        static string Friendly(Exception ex) => ex switch
        {
            UnauthorizedAccessException => "Sem permissão.",
            PathTooLongException => "Caminho longo demais.",
            FileNotFoundException => "O arquivo sumiu.",
            DirectoryNotFoundException => "A pasta sumiu.",
            IOException io when (io.HResult & 0xFFFF) == 32 || (io.HResult & 0xFFFF) == 33 => "Está em uso por outro programa.",
            IOException io when (io.HResult & 0xFFFF) == 112 => "Sem espaço no destino.",
            _ => ex.Message
        };
    }
}
