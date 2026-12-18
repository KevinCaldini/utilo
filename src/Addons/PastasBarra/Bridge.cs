using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace Utilo.Addons.PastasBarra
{
    /// <summary>
    /// Conversa com a parte que roda dentro do Explorer (UtiloBarraTap.dll): pede o espaço na barra e recebe onde ele
    /// ficou. Também é a proteção: confere a barra antes de entrar e desliga tudo se o Explorer reiniciar duas vezes em
    /// 15 segundos depois de uma entrada.
    /// </summary>
    static class Bridge
    {
        [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
        public struct Shared
        {
            public int version, wantDip, animMs, utiloPid, utiloHwnd;
            public int tapPid, heartbeat, found, gapSeq;
            public int gapLeft, gapTop, gapWidth, gapHeight, scalePct, error;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string info;
            public int freeze, menuHooks, itemCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 24)] public Item[] items;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
        public struct Item
        {
            public int left, right;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 124)] public string id;
        }

        // nomes com versão: uma parte antiga que ainda esteja presa no Explorer não ouve a nova
        const string MapName = @"Local\UtiloPastasBarra4", WantName = @"Local\UtiloPastasBarraWant4", GapMessage = "UtiloPastasBarraGap4";
        static readonly Guid TapClsid = new("6B1F3C52-7E1A-4C0B-9C3E-2F7A51D0B7A4");

        static IntPtr _map, _view, _want;
        static Receiver _receiver;
        static string _dllSource;
        static readonly List<DateTime> _injections = new();
        static readonly List<DateTime> _restarts = new();

        /// <summary>O espaço na barra mudou (posição ou largura).</summary>
        public static event Action GapChanged;
        /// <summary>O Explorer reiniciou (a barra foi recriada).</summary>
        public static event Action ExplorerRestarted;
        /// <summary>"Nova pasta" escolhido no menu do botão direito da barra.</summary>
        public static event Action NewFolderRequested;
        /// <summary>A proteção desligou a extensão.</summary>
        public static event Action<string> Tripped;

        public static bool Ready => _view != IntPtr.Zero;

        public static void Start(string dir)
        {
            _dllSource = Path.Combine(dir ?? AppContext.BaseDirectory, "UtiloBarraTap.dll");
            _map = CreateFileMapping(new IntPtr(-1), IntPtr.Zero, 0x04 /*PAGE_READWRITE*/, 0, (uint)Marshal.SizeOf<Shared>(), MapName);
            if (_map == IntPtr.Zero) { Shell.Log("memória compartilhada: erro " + Marshal.GetLastWin32Error()); return; }
            _view = MapViewOfFile(_map, 0xF001F /*FILE_MAP_ALL_ACCESS*/, 0, 0, (UIntPtr)Marshal.SizeOf<Shared>());
            _want = CreateEvent(IntPtr.Zero, false, false, WantName);
            _receiver = new Receiver();
            Put(0, 2);
            Put(12, Environment.ProcessId);
            Put(16, (int)(long)_receiver.Handle);
        }

        public static void Stop()
        {
            // devolve a barra como era antes de soltar a memória (a parte do Explorer também percebe se o Utilo sumir)
            Want(0, 0);
            if (_view != IntPtr.Zero) { UnmapViewOfFile(_view); _view = IntPtr.Zero; }
            if (_map != IntPtr.Zero) { CloseHandle(_map); _map = IntPtr.Zero; }
            if (_want != IntPtr.Zero) { CloseHandle(_want); _want = IntPtr.Zero; }
            _receiver?.DestroyHandle();
            _receiver = null;
        }

        public static Shared Read() => _view == IntPtr.Zero ? default : Marshal.PtrToStructure<Shared>(_view);

        // escreve só os campos do Utilo (a parte do Explorer escreve os dela ao mesmo tempo)
        static void Put(int offset, int value)
        {
            if (_view != IntPtr.Zero) Marshal.WriteInt32(_view, offset, value);
        }

        /// <summary>Pede um espaço desta largura (DIPs) antes dos ícones da barra; 0 devolve a barra como era.</summary>
        public static void Want(int dip, int animMs)
        {
            if (_view == IntPtr.Zero) return;
            Put(4, Math.Max(0, dip));
            Put(8, animMs);
            Put(12, Environment.ProcessId);
            Put(16, _receiver != null ? (int)(long)_receiver.Handle : 0);
            if (_want != IntPtr.Zero) SetEvent(_want);
        }

        static readonly int FreezeOffset = (int)Marshal.OffsetOf<Shared>(nameof(Shared.freeze));

        /// <summary>Arrastar um ícone da própria barra: a parte do Explorer não mexe nos ícones até soltar.</summary>
        public static void Freeze(bool on)
        {
            Put(FreezeOffset, on ? 1 : 0);
            if (!on && _want != IntPtr.Zero) SetEvent(_want);
        }

        /// <summary>O ícone da barra neste ponto da tela (AutomationId, "Appid: ..." nos apps), ou nulo.</summary>
        public static string ItemAt(int x)
        {
            var s = Read();
            if (s.items == null) return null;
            for (int i = 0; i < Math.Min(s.itemCount, s.items.Length); i++)
                if (x >= s.items[i].left && x < s.items[i].right) return s.items[i].id;
            return null;
        }

        /// <summary>A parte do Explorer está carregada no Explorer de agora e respondendo.</summary>
        public static bool Alive()
        {
            var s = Read();
            if (s.tapPid == 0) return false;
            GetWindowThreadProcessId(FindWindow("Shell_TrayWnd", null), out uint pid);
            if (pid == 0 || s.tapPid != pid) return false;
            int hb = s.heartbeat;
            System.Threading.Thread.Sleep(1200);
            return Read().heartbeat != hb;
        }

        /// <summary>Confere se a barra é a do Windows 11 que a extensão conhece. Devolve o motivo quando não é.</summary>
        public static string Preflight()
        {
            if (Environment.OSVersion.Version.Build < 22000) return "precisa do Windows 11";
            var tray = FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero) return "barra de tarefas não encontrada";
            if (FindWindowEx(tray, IntPtr.Zero, "Windows.UI.Composition.DesktopWindowContentBridge", null) == IntPtr.Zero)
                return "esta barra de tarefas não é a do Windows 11 (outro programa pode estar trocando a barra)";
            if (!File.Exists(_dllSource)) return "arquivo da extensão faltando";
            return null;
        }

        /// <summary>Entra no Explorer (fora da tela do Utilo: pode levar um instante). Devolve o motivo quando não dá.</summary>
        public static string Inject()
        {
            try
            {
                var why = Preflight();
                if (why != null) return why;
                if (Alive()) return null; // já está lá (o Utilo reiniciou, o Explorer não)
                // cópia com nome próprio por versão: o Explorer prende o arquivo e a atualização da extensão não pode travar
                string hash;
                using (var f = File.OpenRead(_dllSource)) hash = Convert.ToHexString(SHA256.HashData(f))[..12];
                var dir = Disk.AppData(Path.Combine("PastasBarra", "explorer"));
                var dll = Path.Combine(dir, $"UtiloBarraTap-{hash}.dll");
                if (!File.Exists(dll)) File.Copy(_dllSource, dll, true);
                foreach (var old in Directory.GetFiles(dir, "UtiloBarraTap-*.dll").Where(p => !p.Equals(dll, StringComparison.OrdinalIgnoreCase)))
                    try { File.Delete(old); } catch { } // a que está presa no Explorer fica até ele fechar

                GetWindowThreadProcessId(FindWindow("Shell_TrayWnd", null), out uint pid);
                lock (_injections) { _injections.Add(DateTime.UtcNow); }
                // o Windows responde "não encontrado" (0x80070490) enquanto a barra ainda está montando ou com um nome de
                // conexão já usado: tenta de novo, com outro nome, por alguns segundos
                int hr = 0;
                for (int i = 0; i < 12; i++)
                {
                    string endpoint = i % 2 == 0 ? "VisualDiagConnection" + (i / 2 + 1) : "UtiloPastasBarra" + Environment.TickCount64;
                    hr = OnSta(() => InitializeXamlDiagnosticsEx(endpoint, pid, null, dll, TapClsid, null));
                    if (hr >= 0) break;
                    Shell.Log($"entrar na barra: tentativa {i + 1} 0x{hr:X8}");
                    if (Read().heartbeat != 0 && Read().tapPid == pid) { hr = 0; break; } // entrou mesmo assim
                    System.Threading.Thread.Sleep(500);
                }
                if (hr < 0) return $"o Windows recusou a entrada na barra (0x{hr:X8})";
                // espera a parte do Explorer achar a fileira de ícones
                for (int i = 0; i < 30; i++)
                {
                    System.Threading.Thread.Sleep(200);
                    if (Read().found != 0) return null;
                }
                return Read().heartbeat != 0 ? "a fileira de ícones da barra não foi reconhecida nesta versão do Windows" : "a barra não respondeu";
            }
            catch (Exception ex) { return "erro ao entrar na barra: " + ex.Message; }
        }

        /// <summary>Roda num fio STA próprio (o diagnóstico de XAML conversa por COM).</summary>
        static int OnSta(Func<int> f)
        {
            int r = unchecked((int)0x80004005);
            var t = new System.Threading.Thread(() => { try { r = f(); } catch (Exception ex) { Shell.Log("entrar na barra: " + ex.Message); } });
            t.SetApartmentState(System.Threading.ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
            t.Join(15000);
            return r;
        }

        /// <summary>
        /// Explorer reiniciou. Duas vezes em 15 segundos, com uma entrada nossa pouco antes: pode ser culpa nossa. Desliga
        /// tudo sem tentar de novo (nada de ciclo de reinícios).
        /// </summary>
        static void OnExplorerRestart()
        {
            var now = DateTime.UtcNow;
            _restarts.Add(now);
            _restarts.RemoveAll(t => now - t > TimeSpan.FromSeconds(15));
            bool ours;
            lock (_injections) { ours = _injections.Any(t => now - t < TimeSpan.FromSeconds(60)); }
            if (_restarts.Count >= 2 && ours)
            {
                _restarts.Clear();
                Tripped?.Invoke("o Explorer reiniciou duas vezes seguidas");
                return;
            }
            ExplorerRestarted?.Invoke();
        }

        sealed class Receiver : NativeWindow
        {
            readonly int _gap = RegisterWindowMessage(GapMessage);
            readonly int _taskbar = RegisterWindowMessage("TaskbarCreated");

            public Receiver() => CreateHandle(new CreateParams { Caption = "Utilo.PastasBarra", Style = unchecked((int)0x80000000) });

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == _gap && _gap != 0 && m.WParam == (IntPtr)1) { try { NewFolderRequested?.Invoke(); } catch (Exception ex) { Shell.Log("nova pasta: " + ex.Message); } return; }
                if (m.Msg == _gap && _gap != 0) { try { GapChanged?.Invoke(); } catch (Exception ex) { Shell.Log("espaço: " + ex.Message); } return; }
                if (m.Msg == _taskbar && _taskbar != 0) { try { OnExplorerRestart(); } catch (Exception ex) { Shell.Log("explorer: " + ex.Message); } return; }
                base.WndProc(ref m);
            }
        }

        [DllImport("Windows.UI.Xaml.dll", CharSet = CharSet.Unicode)]
        static extern int InitializeXamlDiagnosticsEx(string endPointName, uint pid, string wszDllXamlDiagnostics, string wszTAPDllName, Guid tapClsid, string wszInitializationData);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr CreateFileMapping(IntPtr file, IntPtr attr, uint protect, uint hi, uint lo, string name);
        [DllImport("kernel32.dll")] static extern IntPtr MapViewOfFile(IntPtr map, uint access, uint hi, uint lo, UIntPtr bytes);
        [DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(IntPtr view);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateEvent(IntPtr attr, bool manual, bool initial, string name);
        [DllImport("kernel32.dll")] static extern bool SetEvent(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    }
}
