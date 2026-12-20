using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Threading;
using Utilo.Addons;

namespace Utilo
{
    /// <summary>
    /// Percebe quando o Explorador mostra o aviso "Arquivo em Uso" / "Pasta em Uso" e descobre de qual arquivo se trata
    /// (o que estava selecionado no Explorador, conferido com o nome que aparece no aviso).
    /// Não dá para colocar um botão dentro do aviso do Windows; o Utilo aparece do lado dele.
    /// </summary>
    public sealed class FileInUseWatcher
    {
        public event Action<IntPtr, List<string>> Detected;

        static readonly string[] Titles = { "Arquivo em Uso", "Pasta em Uso", "File In Use", "Folder In Use" };

        readonly Dispatcher _disp = Dispatcher.CurrentDispatcher;
        readonly List<IntPtr> _hooks = new();
        readonly HashSet<IntPtr> _seen = new();
        WinEventDelegate _proc;
        IntPtr _lastExplorer;
        DateTime _lastExplorerAt;
        bool _enabled;

        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (value == _enabled) return;
                _enabled = value;
                if (value) Start(); else Stop();
            }
        }

        void Start()
        {
            _proc = OnEvent;
            foreach (var ev in new[] { EVENT_SYSTEM_FOREGROUND, EVENT_OBJECT_SHOW, EVENT_OBJECT_NAMECHANGE })
            {
                var h = SetWinEventHook(ev, ev, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                if (h != IntPtr.Zero) _hooks.Add(h);
            }
            Log.Write("aviso de arquivo em uso: ligado");
        }

        void Stop()
        {
            foreach (var h in _hooks) UnhookWinEvent(h);
            _hooks.Clear();
        }

        void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (hwnd == IntPtr.Zero || idObject != 0 || idChild != 0) return;
            try
            {
                if (ev == EVENT_SYSTEM_FOREGROUND)
                {
                    var cls = Shell.ClassOf(hwnd);
                    if (cls == "CabinetWClass" || cls == "ExploreWClass" || cls == "Progman" || cls == "WorkerW")
                    {
                        _lastExplorer = hwnd;
                        _lastExplorerAt = DateTime.Now;
                    }
                }
                if (GetAncestor(hwnd, GA_ROOT) != hwnd || !IsInUseTitle(hwnd)) return;
                if (_seen.Contains(hwnd)) return;
                if (!IsExplorer(hwnd)) return;
                if (_seen.Count > 64) _seen.RemoveWhere(w => !IsWindow(w));
                _seen.Add(hwnd);
                var src = SourceWindow(hwnd);
                _disp.BeginInvoke(new Action(async () =>
                {
                    await Task.Delay(150); // o aviso termina de montar o texto
                    Handle(hwnd, src);
                }));
            }
            catch (Exception ex) { Log.Write("aviso: " + ex.Message); }
        }

        static bool IsInUseTitle(IntPtr h)
        {
            var sb = new StringBuilder(128);
            GetWindowText(h, sb, sb.Capacity);
            var t = sb.ToString().Trim();
            return Titles.Any(x => string.Equals(x, t, StringComparison.OrdinalIgnoreCase));
        }

        static bool IsExplorer(IntPtr h)
        {
            try
            {
                GetWindowThreadProcessId(h, out int pid);
                using var p = Process.GetProcessById(pid);
                return string.Equals(p.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }

        // a janela do Explorador de onde saiu a operação (dona do aviso, ou a última que esteve na frente)
        IntPtr SourceWindow(IntPtr dlg)
        {
            for (var w = GetWindow(dlg, GW_OWNER); w != IntPtr.Zero; w = GetWindow(w, GW_OWNER))
            {
                var cls = Shell.ClassOf(w);
                if (cls == "CabinetWClass" || cls == "ExploreWClass") return w;
            }
            if (_lastExplorer != IntPtr.Zero && IsWindow(_lastExplorer) && (DateTime.Now - _lastExplorerAt).TotalMinutes < 10) return _lastExplorer;
            return IntPtr.Zero;
        }

        void Handle(IntPtr dlg, IntPtr src)
        {
            if (!IsWindow(dlg)) return;
            string text = DialogText(dlg);
            var paths = new List<string>();
            if (src != IntPtr.Zero)
            {
                var cls = Shell.ClassOf(src);
                var kind = cls == "Progman" || cls == "WorkerW" ? ExplorerKind.Desktop : ExplorerKind.Window;
                object view = Shell.ActiveView(src, kind);
                List<string> sel = Shell.SelectedPaths(view);
                string folder = Shell.FolderPath(view);
                var named = sel.Where(p => Mentions(text, p)).ToList();
                if (named.Count > 0) paths = named;
                else if (folder != null && Directory.Exists(folder))
                {
                    try
                    {
                        paths = Directory.EnumerateFileSystemEntries(folder).Take(5000)
                            .Where(p => Mentions(text, p)).OrderByDescending(p => Path.GetFileName(p).Length).Take(3).ToList();
                    }
                    catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    if (paths.Count == 0) paths = sel;
                }
                else paths = sel;
            }
            Log.Write($"aviso de arquivo em uso: {paths.Count} item(ns)");
            if (paths.Count == 0) return;
            Detected?.Invoke(dlg, paths);
        }

        static bool Mentions(string text, string path)
        {
            if (string.IsNullOrEmpty(text)) return false;
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
            if (name.Length >= 3 && text.Contains(name, StringComparison.OrdinalIgnoreCase)) return true;
            var bare = Path.GetFileNameWithoutExtension(name);
            return bare.Length >= 3 && text.Contains(bare, StringComparison.OrdinalIgnoreCase);
        }

        static string DialogText(IntPtr dlg)
        {
            try
            {
                var root = AutomationElement.FromHandle(dlg);
                var sb = new StringBuilder();
                foreach (AutomationElement el in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                {
                    try { var n = el.Current.Name; if (!string.IsNullOrEmpty(n)) sb.Append(n).Append('\n'); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    if (sb.Length > 8000) break;
                }
                return sb.ToString();
            }
            catch (Exception ex) { Log.Write("texto do aviso: " + ex.Message); return ""; }
        }

        /// <summary>Aperta "Tentar Novamente" no aviso do Windows.</summary>
        public static void PressRetry(IntPtr dlg)
        {
            if (dlg == IntPtr.Zero) return;
            Task.Run(() =>
            {
                try
                {
                    if (!IsWindow(dlg)) return;
                    var root = AutomationElement.FromHandle(dlg);
                    var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
                    foreach (AutomationElement b in root.FindAll(TreeScope.Descendants, cond))
                    {
                        var n = (b.Current.Name ?? "").Replace("&", "");
                        if (n.StartsWith("Tentar", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Try", StringComparison.OrdinalIgnoreCase))
                        {
                            if (b.TryGetCurrentPattern(InvokePattern.Pattern, out var p)) { ((InvokePattern)p).Invoke(); return; }
                        }
                    }
                    Log.Write("aviso: botão Tentar Novamente não encontrado");
                }
                catch (Exception ex) { Log.Write("tentar de novo: " + ex.Message); }
            });
        }

        delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);
        const uint EVENT_SYSTEM_FOREGROUND = 0x0003, EVENT_OBJECT_SHOW = 0x8002, EVENT_OBJECT_NAMECHANGE = 0x800C;
        const uint WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
        const uint GA_ROOT = 2, GW_OWNER = 4;
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr hmod, WinEventDelegate proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    }
}
