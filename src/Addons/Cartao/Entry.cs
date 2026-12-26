using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Utilo.Addons.Cartao
{
    /// <summary>
    /// Complemento "Cartão do arquivo": ao parar o mouse sobre um arquivo ou pasta no Explorador (ou na Área de Trabalho),
    /// aparece um cartão com tipo, tamanho, autor, data, a nota com o prazo e de onde o arquivo veio.
    /// Quem avisa qual item está sob o mouse é a UtiloNotas.dll (dica do Explorador), pelo pipe abaixo.
    /// </summary>
    public static class Entry
    {
        public const string PipeName = "Utilo.Cartao.7A2D";
        /// <summary>Quanto tempo o mouse fica parado antes do primeiro cartão aparecer (a troca entre arquivos é na hora).</summary>
        public const int FirstDelayMs = 600;
        const string FlagKey = @"Software\Utilo\Cartao";

        static Dispatcher _ui;
        static CardWindow _card;
        static CancellationTokenSource _cts;
        static UsbTracker _usb;
        static DispatcherTimer _track;
        static string _path;
        static CardWindow.RECT _zone;
        static PanelWindow.POINT _at;
        static DateTime _shownAt, _outSince;
        static IntPtr _fgAtShow;
        static int _seq;
        static CancellationTokenSource _sizeCts;
        static HoverWatch _hover;
        static volatile bool _open;

        public static void Start(string dir)
        {
            Shell.LogName = "cartao";
            _ui = Dispatcher.CurrentDispatcher;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            new Thread(() => PipeLoop(token)) { IsBackground = true, Name = "Utilo.Cartao.Pipe" }.Start();
            Enabled = true;
            try { _usb = new UsbTracker(); _usb.Start(); } catch (Exception ex) { Shell.Log("pendrive: " + ex.Message); }
            try { _hover = new HoverWatch((path, pt, zone) => _ui.BeginInvoke(new Action(() => Hover(path, pt, zone))), () => _open); }
            catch (Exception ex) { Shell.Log("mouse: " + ex.Message); }
            Shell.Log("ativo");
        }

        public static void Stop()
        {
            _cts?.Cancel();
            try { using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out); c.Connect(200); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            // desligado pela pessoa (e não só fechando o Utilo): o Explorador volta a mostrar a dica normal
            if (Desligamento.PelaPessoa("cartao")) Enabled = false;
            _usb?.Dispose(); _usb = null;
            _hover?.Dispose(); _hover = null;
            _track?.Stop();
            try { _card?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _card = null;
            _seq++; // uma leitura em andamento não recria o cartão
        }

        /// <summary>HKCU\Software\Utilo\Cartao, Ativo = 1: a UtiloNotas.dll manda o item para cá em vez de mostrar a dica de texto.</summary>
        static bool Enabled
        {
            set
            {
                try { using var k = Registry.CurrentUser.CreateSubKey(FlagKey); k.SetValue("Ativo", value ? 1 : 0, RegistryValueKind.DWord); }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
        }

        static void PipeLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var s = new NamedPipeServerStream(PipeName, PipeDirection.In, 4, PipeTransmissionMode.Byte, PipeOptions.None);
                    s.WaitForConnection();
                    if (token.IsCancellationRequested) break;
                    using var r = new StreamReader(s, Encoding.UTF8);
                    var path = r.ReadToEnd().Split('\n').Select(l => l.Trim().Trim('"', '\0')).FirstOrDefault(l => l.Length > 0);
                    if (string.IsNullOrEmpty(path)) continue;
                    GetCursorPos(out var pt);
                    _ui.BeginInvoke(new Action(() => Hover(path, pt)));
                }
                catch (Exception ex) { Shell.Log("pipe: " + ex.Message); Thread.Sleep(300); }
            }
        }

        // ---------------- mostrar ----------------

        static void Hover(string path, PanelWindow.POINT pt, CardWindow.RECT? known = null)
        {
            // o mesmo item de novo, com o cartão aberto: nada a fazer
            if (_card != null && _card.IsShown && string.Equals(path, _path, StringComparison.OrdinalIgnoreCase)) return;
            // primeiro cartão: nada de menu do botão direito aberto nem botão apertado
            if (!_open && Busy()) return;
            // veio da dica do Explorador (sem esperar): garante o mesmo tempo parado antes do primeiro cartão
            if (known == null && !_open)
            {
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(0, FirstDelayMs - 450)) };
                t.Tick += (s, e) =>
                {
                    t.Stop();
                    GetCursorPos(out var now);
                    if (Math.Abs(now.X - pt.X) > 4 || Math.Abs(now.Y - pt.Y) > 4 || Busy()) return;
                    Load(path, pt, null);
                };
                t.Start();
                return;
            }
            Load(path, pt, known);
        }

        /// <summary>Algum botão do mouse apertado ou um menu de contexto aberto.</summary>
        static bool Busy()
        {
            if ((GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0 || (GetAsyncKeyState(0x04) & 0x8000) != 0) return true;
            var m = FindWindow("#32768", null);
            return m != IntPtr.Zero && IsWindowVisible(m);
        }

        static void Load(string path, PanelWindow.POINT pt, CardWindow.RECT? known)
        {
            int seq = ++_seq;
            // todo o disco (até conferir se o que já foi lido mudou) fica fora da linha da interface
            Task.Run(() =>
            {
                var facts = Read(path);
                var zone = known ?? ItemRect(pt);
                _ui.BeginInvoke(new Action(() =>
                {
                    if (seq != _seq || facts == null) return;
                    if (!_open && Busy()) return;
                    // a pessoa já saiu dali enquanto lia
                    GetCursorPos(out var now);
                    if (Math.Abs(now.X - pt.X) > 40 || Math.Abs(now.Y - pt.Y) > 40) { if (!Inside(now, zone)) return; }
                    Show(facts, pt, zone);
                }));
            });
        }

        /// <summary>Lido há pouco (e sem mudar) ou lido agora. Sempre em segundo plano.</summary>
        static FileFacts Read(string path)
        {
            if (Cached(path) is FileFacts hit) return hit;
            FileFacts facts = null;
            try { facts = FileFacts.Load(path); } catch (Exception ex) { Shell.Log("ler " + path + ": " + ex.Message); }
            if (facts != null) Remember(path, facts);
            return facts;
        }

        // ---------------- o que já foi lido (passar de um arquivo para outro e voltar fica instantâneo) ----------------

        static readonly object _cacheLock = new();
        static readonly System.Collections.Generic.Dictionary<string, (FileFacts F, DateTime Write, DateTime At)> _cache = new(StringComparer.OrdinalIgnoreCase);

        static DateTime WriteTime(string path)
        {
            try { return Directory.Exists(path) ? Directory.GetLastWriteTimeUtc(path) : File.GetLastWriteTimeUtc(path); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return DateTime.MinValue; }
        }

        static FileFacts Cached(string path)
        {
            lock (_cacheLock)
            {
                if (!_cache.TryGetValue(path, out var c)) return null;
                if ((DateTime.UtcNow - c.At).TotalSeconds > 60 || c.Write != WriteTime(path)) { _cache.Remove(path); return null; }
                // a nota não muda a data do arquivo: lê de novo (é rápido)
                try { if (NoteStream.Enabled) c.F.Note = NoteStream.Read(path); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                return c.F;
            }
        }

        static void Remember(string path, FileFacts f)
        {
            lock (_cacheLock)
            {
                if (_cache.Count > 300) _cache.Clear();
                _cache[path] = (f, WriteTime(path), DateTime.UtcNow);
            }
        }

        static void Show(FileFacts f, PanelWindow.POINT pt, CardWindow.RECT zone)
        {
            _card ??= new CardWindow();
            _path = f.Path; _zone = zone; _at = pt;
            var built = CardView.Build(f, () => Close(), () => { var p = _path; _path = null; Refresh(p); });
            _card.ShowAt(built.Root, pt, zone);
            _open = true;
            _shownAt = DateTime.UtcNow;
            _fgAtShow = PanelWindow.GetForegroundWindow();
            _outSince = DateTime.MinValue;
            StartTracking();

            _sizeCts?.Cancel();
            if (f.IsDir)
            {
                var cts = _sizeCts = new CancellationTokenSource();
                var text = built.SizeText;
                Task.Run(() =>
                {
                    var s = FileFacts.FolderSize(f.Path, cts.Token);
                    if (s != null) _ui.BeginInvoke(new Action(() => { if (!cts.IsCancellationRequested) { CardView.SetSize(text, s); _card?.Refit(); } }));
                });
            }
        }

        static void Refresh(string path)
        {
            if (path == null) return;
            int seq = ++_seq;
            Task.Run(() =>
            {
                // acabou de mudar (a nota): lê de novo, sem olhar o que estava guardado
                FileFacts f = null;
                try { f = FileFacts.Load(path); } catch (Exception ex) { Shell.Log("ler " + path + ": " + ex.Message); }
                if (f != null) Remember(path, f);
                _ui.BeginInvoke(new Action(() =>
                {
                    if (seq != _seq) return;
                    if (f == null) Close(); else Show(f, _at, _zone);
                }));
            });
        }

        static void Close()
        {
            _sizeCts?.Cancel();
            _track?.Stop();
            _path = null;
            _open = false;
            _card?.FadeOut();
        }

        // ---------------- sumir quando o mouse sai ----------------

        static void StartTracking()
        {
            if (_track == null)
            {
                _track = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
                _track.Tick += (s, e) => Track();
            }
            _track.Start();
        }

        static void Track()
        {
            if (_card == null || !_card.IsShown) { _track.Stop(); _open = false; return; }
            GetCursorPos(out var p);
            bool onCard = _card.Contains(p, 2) || Aparencia.Aberta;      // a janelinha da engrenagem sai por baixo do cartão
            // clicou fora do cartão (ou começou a arrastar): some na hora
            bool button = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0 || (GetAsyncKeyState(0x04) & 0x8000) != 0;
            if (button && !onCard) { Close(); return; }
            if ((GetAsyncKeyState(0x1B) & 0x8000) != 0) { Close(); return; }
            // outro programa veio para a frente
            var fg = PanelWindow.GetForegroundWindow();
            var cls = Shell.ClassOf(fg);
            if (fg != _fgAtShow && !onCard && !IsExplorerLike(fg, cls)) { Close(); return; }

            if (onCard || Inside(p, _zone)) { _outSince = DateTime.MinValue; return; }
            // fora do item e do cartão: dá um tempinho para a pessoa atravessar até o cartão
            if (_outSince == DateTime.MinValue) _outSince = DateTime.UtcNow;
            else if ((DateTime.UtcNow - _outSince).TotalMilliseconds > 160) Close();
        }

        static bool IsExplorerLike(IntPtr fg, string cls)
        {
            if (cls == "CabinetWClass" || cls == "ExploreWClass" || cls == "Progman" || cls == "WorkerW" || cls == "#32770" || cls == "Shell_TrayWnd") return true;
            PanelWindow.GetWindowThreadProcessId(fg, out uint pid);
            return pid == (uint)Environment.ProcessId;
        }

        static bool Inside(PanelWindow.POINT p, CardWindow.RECT r)
        {
            if (r.Right <= r.Left) return Math.Abs(p.X - _at.X) <= 6 && Math.Abs(p.Y - _at.Y) <= 6;
            return p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
        }

        /// <summary>O retângulo do item sob o mouse (linha da lista ou ícone), pela automação da interface. Vazio se não achar.</summary>
        static CardWindow.RECT ItemRect(PanelWindow.POINT pt)
        {
            var empty = new CardWindow.RECT();
            try
            {
                var t = Task.Run(() =>
                {
                    var el = System.Windows.Automation.AutomationElement.FromPoint(new System.Windows.Point(pt.X, pt.Y));
                    var walker = System.Windows.Automation.TreeWalker.ControlViewWalker;
                    for (int i = 0; el != null && i < 5; i++)
                    {
                        var ct = el.Current.ControlType;
                        if (ct == System.Windows.Automation.ControlType.ListItem || ct == System.Windows.Automation.ControlType.DataItem || ct == System.Windows.Automation.ControlType.TreeItem)
                        {
                            var r = el.Current.BoundingRectangle;
                            if (r.IsEmpty || r.Width <= 0) return empty;
                            return new CardWindow.RECT { Left = (int)r.Left, Top = (int)r.Top, Right = (int)r.Right, Bottom = (int)r.Bottom };
                        }
                        el = walker.GetParent(el);
                    }
                    return empty;
                });
                return t.Wait(350) ? t.Result : empty;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return empty; }
        }

        [DllImport("user32.dll")] static extern bool GetCursorPos(out PanelWindow.POINT p);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    }
}
