using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Utilo.Addons.HistoricoPC
{
    /// <summary>
    /// Busca inteligente: lê o texto escrito nas imagens com o leitor de texto do próprio Windows (sem internet).
    /// Prints são lidos na hora; as outras imagens novas e as das pastas escolhidas, quando o PC está parado.
    /// </summary>
    public static class TextIndex
    {
        public sealed class Entry_ { public string T { get; set; } public long M { get; set; } }

        static readonly object _lock = new();
        static Dictionary<string, Entry_> _map = new(StringComparer.OrdinalIgnoreCase);
        static readonly ConcurrentQueue<string> _now = new(), _idle = new();
        static readonly ConcurrentDictionary<string, byte> _queued = new(StringComparer.OrdinalIgnoreCase);
        static Thread _thread;
        static volatile bool _running;
        static readonly AutoResetEvent _wake = new(false);
        static Process _ps;
        static DateTime _lastScan = DateTime.MinValue;
        static volatile bool _dirty;
        static DateTime _lastSave = DateTime.Now;

        /// <summary>O Windows não tem o leitor de texto para o idioma do PC.</summary>
        public static volatile bool NoEngine;
        public static event Action CountChanged;

        static string FilePath => Path.Combine(Store.Root, "textos.json");
        static readonly CompareInfo Cmp = new CultureInfo("pt-BR").CompareInfo;

        public static readonly HashSet<string> ImageExt = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic" };
        public static bool IsImage(string p) => ImageExt.Contains(Path.GetExtension(p ?? ""));

        public static int Count { get { lock (_lock) return _map.Count(e => !string.IsNullOrWhiteSpace(e.Value.T)); } }
        public static int Pending => _now.Count + _idle.Count;

        public static void Start()
        {
            if (_running) return;
            lock (_lock)
            {
                try { if (File.Exists(FilePath)) _map = JsonSerializer.Deserialize<Dictionary<string, Entry_>>(File.ReadAllText(FilePath)) ?? new(); }
                catch (Exception ex) { Shell.Log("ler textos: " + ex.Message); }
                _map = new Dictionary<string, Entry_>(_map, StringComparer.OrdinalIgnoreCase);
            }
            _running = true;
            _startFailures = 0;
            _lastScan = DateTime.MinValue;
            _thread = new Thread(Loop) { IsBackground = true, Name = "Utilo.LeitorDeTexto", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }

        public static void Stop()
        {
            _running = false;
            _wake.Set();
            KillReader();
            Save();
        }

        /// <summary>Desliga e apaga tudo o que foi lido.</summary>
        public static void Forget()
        {
            Stop();
            lock (_lock) _map.Clear();
            while (_now.TryDequeue(out _)) { }
            while (_idle.TryDequeue(out _)) { }
            _queued.Clear();
            try { File.Delete(FilePath); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            CountChanged?.Invoke();
        }

        /// <summary>Uma imagem nova apareceu (prints na hora, o resto quando o PC estiver parado).</summary>
        public static void Add(string path)
        {
            if (!_running || !IsImage(path) || !_queued.TryAdd(path, 0)) return;
            if (IsScreenshot(path)) _now.Enqueue(path); else _idle.Enqueue(path);
            _wake.Set();
        }

        public static void Moved(string from, string to)
        {
            if (from == null || to == null) return;
            lock (_lock)
            {
                if (_map.Remove(from, out var e)) { _map[to] = e; _dirty = true; }
                else
                {
                    // pasta movida: tudo o que estava dentro acompanha
                    var pre = from.TrimEnd('\\') + "\\";
                    foreach (var k in _map.Keys.Where(k => k.StartsWith(pre, StringComparison.OrdinalIgnoreCase)).ToList())
                    { var v = _map[k]; _map.Remove(k); _map[to.TrimEnd('\\') + "\\" + k.Substring(pre.Length)] = v; _dirty = true; }
                }
            }
        }

        public static void Rescan() { _lastScan = DateTime.MinValue; _wake.Set(); }

        static bool IsScreenshot(string p)
        {
            var n = Path.GetFileName(p);
            return p.Contains("\\Screenshots\\", StringComparison.OrdinalIgnoreCase) || p.Contains("\\Capturas de Tela\\", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Screenshot", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Captura de tela", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Print", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Texto lido na imagem, se tiver.</summary>
        public static string TextOf(string path)
        {
            if (path == null) return null;
            lock (_lock) return _map.TryGetValue(path, out var e) ? e.T : null;
        }

        /// <summary>Imagens cujo texto tem o que foi pesquisado (mais novas primeiro).</summary>
        public static List<string> Search(string q, int max = 300)
        {
            var res = new List<(string P, long M)>();
            lock (_lock)
                foreach (var kv in _map)
                    if (!string.IsNullOrEmpty(kv.Value.T) && Cmp.IndexOf(kv.Value.T, q, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
                        res.Add((kv.Key, kv.Value.M));
            return res.OrderByDescending(r => r.M).Take(max).Select(r => r.P).ToList();
        }

        /// <summary>O pedaço do texto em volta do que foi pesquisado.</summary>
        public static string Snippet(string text, string q)
        {
            if (string.IsNullOrEmpty(text)) return null;
            int i = Cmp.IndexOf(text, q, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
            if (i < 0) return null;
            int s = Math.Max(0, i - 24), e = Math.Min(text.Length, i + q.Length + 40);
            return (s > 0 ? "…" : "") + text.Substring(s, e - s).Trim() + (e < text.Length ? "…" : "");
        }

        // ---------------- leitura ----------------

        static void Loop()
        {
            while (_running)
            {
                try
                {
                    if (DateTime.Now - _lastScan > TimeSpan.FromHours(6) && IdleFor() > TimeSpan.FromSeconds(60)) { _lastScan = DateTime.Now; ScanFolders(); }

                    string next = null;
                    if (_now.TryDequeue(out var a)) next = a;
                    else if (!_idle.IsEmpty && IdleFor() > TimeSpan.FromSeconds(30) && _idle.TryDequeue(out var b)) next = b;

                    if (next == null)
                    {
                        if (_dirty && DateTime.Now - _lastSave > TimeSpan.FromSeconds(10)) Save();
                        if (_now.IsEmpty && _idle.IsEmpty) KillReaderLater();
                        _wake.WaitOne(TimeSpan.FromSeconds(_idle.IsEmpty ? 30 : 5));
                        continue;
                    }
                    _queued.TryRemove(next, out _);
                    Read(next);
                    if (_dirty && DateTime.Now - _lastSave > TimeSpan.FromSeconds(30)) Save();
                }
                catch (Exception ex) { Shell.Log("leitor de texto: " + ex.Message); Thread.Sleep(2000); }
            }
        }

        static void ScanFolders()
        {
            var folders = HistoricoPC.Entry.Settings?.OcrFolders?.ToList() ?? new List<string>();
            foreach (var f in folders)
            {
                if (!_running || !Directory.Exists(f)) continue;
                try
                {
                    var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System | FileAttributes.Hidden };
                    foreach (var p in Directory.EnumerateFiles(f, "*", opt))
                    {
                        if (!_running) return;
                        if (!IsImage(p)) continue;
                        long m;
                        try { m = File.GetLastWriteTimeUtc(p).Ticks; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); continue; }
                        lock (_lock) if (_map.TryGetValue(p, out var e) && e.M == m) continue;
                        if (_queued.TryAdd(p, 0)) _idle.Enqueue(p);
                    }
                }
                catch (Exception ex) { Shell.Log("procurar imagens em " + f + ": " + ex.Message); }
            }
        }

        static void Read(string path)
        {
            FileInfo fi;
            try { fi = new FileInfo(path); if (!fi.Exists || fi.Length < 1024 || fi.Length > 40L * 1024 * 1024) return; }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return; }
            long m = fi.LastWriteTimeUtc.Ticks;
            lock (_lock) if (_map.TryGetValue(path, out var old) && old.M == m) return;

            var text = Ocr(path, out bool failed);
            if (failed) return;
            lock (_lock) _map[path] = new Entry_ { T = text ?? "", M = m };
            _dirty = true;
            if (!string.IsNullOrWhiteSpace(text)) CountChanged?.Invoke();
        }

        static void Save()
        {
            string json;
            lock (_lock) json = JsonSerializer.Serialize(_map);
            try { Disk.WriteAtomic(FilePath, json); _dirty = false; _lastSave = DateTime.Now; }
            catch (Exception ex) { Shell.Log("salvar textos: " + ex.Message); }
        }

        // O leitor fica num Windows PowerShell escondido, que já sabe usar o leitor de texto do Windows.
        // Recebe um caminho por linha e devolve o texto. Fecha sozinho quando não tem nada para ler.
        const string Script = @"
$ErrorActionPreference='Stop'
$enc=New-Object System.Text.UTF8Encoding($false)
$in=New-Object System.IO.StreamReader([Console]::OpenStandardInput(),$enc)
$out=New-Object System.IO.StreamWriter([Console]::OpenStandardOutput(),$enc)
$out.AutoFlush=$true
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null=[Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
$null=[Windows.Storage.Streams.IRandomAccessStream,Windows.Storage.Streams,ContentType=WindowsRuntime]
$null=[Windows.Media.Ocr.OcrEngine,Windows.Foundation,ContentType=WindowsRuntime]
$null=[Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics,ContentType=WindowsRuntime]
$asTask=([System.WindowsRuntimeSystemExtensions].GetMethods()|?{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'})[0]
function Await($op,$t){$task=$asTask.MakeGenericMethod($t).Invoke($null,@($op));$null=$task.Wait(-1);$task.Result}
$engine=[Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
if($engine -eq $null){$out.WriteLine('NOENGINE');$out.Flush();exit}
$out.WriteLine('READY');$out.Flush()
while(($line=$in.ReadLine()) -ne $null){
 $stream=$null
 try{
  $file=Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($line)) ([Windows.Storage.StorageFile])
  $stream=Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
  $dec=Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
  $max=[Windows.Media.Ocr.OcrEngine]::MaxImageDimension
  if($dec.PixelWidth -gt $max -or $dec.PixelHeight -gt $max){
   $sc=[Math]::Min($max/$dec.PixelWidth,$max/$dec.PixelHeight)
   $tr=[Windows.Graphics.Imaging.BitmapTransform]::new()
   $tr.ScaledWidth=[uint32]($dec.PixelWidth*$sc);$tr.ScaledHeight=[uint32]($dec.PixelHeight*$sc)
   $bmp=Await ($dec.GetSoftwareBitmapAsync([Windows.Graphics.Imaging.BitmapPixelFormat]::Bgra8,[Windows.Graphics.Imaging.BitmapAlphaMode]::Premultiplied,$tr,[Windows.Graphics.Imaging.ExifOrientationMode]::RespectExifOrientation,[Windows.Graphics.Imaging.ColorManagementMode]::DoNotColorManage)) ([Windows.Graphics.Imaging.SoftwareBitmap])
  } else {
   $bmp=Await ($dec.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
  }
  $res=Await ($engine.RecognizeAsync($bmp)) ([Windows.Media.Ocr.OcrResult])
  $t=($res.Lines|%{$_.Text}) -join ' '
  $out.WriteLine('OK'+[char]9+($t -replace '[\r\n\t]',' '))
 }catch{
  $out.WriteLine('ERR'+[char]9+($_.Exception.Message -replace '[\r\n\t]',' '))
 }finally{ if($stream -ne $null){$stream.Dispose()} }
 $out.Flush()
}
";

        static DateTime _lastUse;

        /// <summary>Depois de tantas falhas seguidas ao abrir, o leitor desiste (até ser ligado de novo ou o Utilo reabrir).</summary>
        const int MaxStartFailures = 3;
        static volatile int _startFailures;

        static string Ocr(string path, out bool failed)
        {
            failed = true;
            if (NoEngine || _startFailures >= MaxStartFailures) return null;
            if (!EnsureReader()) return null;
            _lastUse = DateTime.Now;
            try
            {
                _ps.StandardInput.WriteLine(path);
                _ps.StandardInput.Flush();
                var task = _ps.StandardOutput.ReadLineAsync();
                if (!task.Wait(TimeSpan.FromSeconds(60))) { Shell.Log("leitor demorou demais: " + path); KillReader(); return null; }
                var line = task.Result;
                if (line == null) { KillReader(); return null; }
                if (line.StartsWith("OK\t")) { failed = false; return line.Substring(3).Trim(); }
                if (line.StartsWith("ERR\t")) { failed = false; Shell.Log("ler " + Path.GetFileName(path) + ": " + line.Substring(4)); return ""; }
                return null;
            }
            catch (Exception ex) { Shell.Log("leitor: " + ex.Message); KillReader(); return null; }
        }

        static bool EnsureReader()
        {
            if (_ps != null && !_ps.HasExited) return true;
            KillReader();
            try
            {
                var ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
                var psi = new ProcessStartInfo(ps, "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " +
                    Convert.ToBase64String(Encoding.Unicode.GetBytes(Script)))
                {
                    UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = new UTF8Encoding(false), StandardInputEncoding = new UTF8Encoding(false)
                };
                _ps = Process.Start(psi);
                try { _ps.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                _ps.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Shell.Log("leitor (erro): " + e.Data); };
                _ps.BeginErrorReadLine();
                var t = _ps.StandardOutput.ReadLineAsync();
                if (!t.Wait(TimeSpan.FromSeconds(45))) { Shell.Log("leitor não abriu"); return StartFailed(); }
                if (t.Result == "NOENGINE") { NoEngine = true; Shell.Log("o Windows não tem leitor de texto para o idioma do PC"); KillReader(); CountChanged?.Invoke(); return false; }
                if (t.Result != "READY") { Shell.Log("leitor não abriu: " + (t.Result ?? "o processo fechou")); return StartFailed(); }
                _startFailures = 0;
                return true;
            }
            catch (Exception ex) { Shell.Log("abrir leitor: " + ex.Message); return StartFailed(); }
        }

        static bool StartFailed()
        {
            KillReader();
            // Stop() no meio da abertura também derruba o processo: não conta como falha do leitor
            if (_running && ++_startFailures == MaxStartFailures)
                Shell.Log($"leitor de texto desligado: não abriu {MaxStartFailures} vezes seguidas");
            return false;
        }

        static void KillReaderLater()
        {
            if (_ps != null && DateTime.Now - _lastUse > TimeSpan.FromMinutes(2)) KillReader();
        }

        static void KillReader()
        {
            var p = _ps; _ps = null;
            if (p == null) return;
            try { p.StandardInput.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { if (!p.WaitForExit(1500)) p.Kill(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { p.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        // ---------------- PC parado ----------------

        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        static TimeSpan IdleFor()
        {
            var li = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (!GetLastInputInfo(ref li)) return TimeSpan.Zero;
            return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - li.dwTime));
        }
    }
}
