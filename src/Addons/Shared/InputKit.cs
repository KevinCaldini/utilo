using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace Utilo.Addons
{
    /// <summary>
    /// Uma linha própria com fila de mensagens para os ganchos de teclado e a escuta da área de transferência.
    /// Assim, mesmo com a tela ocupada, digitar nunca fica lento.
    /// </summary>
    public sealed class WorkerThread : IDisposable
    {
        public Dispatcher Dispatcher { get; private set; }
        readonly Thread _thread;

        public WorkerThread(string name)
        {
            var ready = new ManualResetEventSlim();
            _thread = new Thread(() =>
            {
                Dispatcher = Dispatcher.CurrentDispatcher;
                ready.Set();
                Dispatcher.Run();
            }) { IsBackground = true, Name = name };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            ready.Wait();
        }

        public void Invoke(Action a) => Dispatcher.Invoke(a);

        public void Dispose()
        {
            try { Dispatcher?.InvokeShutdown(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }
    }

    /// <summary>Teclas e área de transferência para colar no programa da frente.</summary>
    public static class KeySender
    {
        public const int VK_BACK = 0x08, VK_CONTROL = 0x11, VK_SHIFT = 0x10, VK_MENU = 0x12, VK_V = 0x56, VK_LWIN = 0x5B, VK_RWIN = 0x5C;

        public static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        /// <summary>Solta as teclas que a pessoa ainda está segurando, para não virar outro atalho.</summary>
        public static void ReleaseModifiers()
        {
            var list = new List<INPUT>();
            foreach (var vk in new[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, VK_LWIN, VK_RWIN })
                if (IsDown(vk)) list.Add(Key(vk, false));
            if (list.Count > 0)
            {
                // soltar o Windows sozinho abriria o Iniciar: uma tecla "vazia" antes evita isso
                if (IsDown(VK_LWIN) || IsDown(VK_RWIN)) { list.Insert(0, Key(0xE8, true)); list.Insert(1, Key(0xE8, false)); }
                Send(list);
            }
        }

        /// <summary>Uma tecla "vazia": o Windows entende que outra tecla foi usada junto com a tecla Windows e não abre o Iniciar.</summary>
        public static void MaskKey() => Send(new List<INPUT> { Key(0xE8, true), Key(0xE8, false) });

        public static void CtrlV()
        {
            Send(new List<INPUT> { Key(VK_CONTROL, true), Key(VK_V, true), Key(VK_V, false), Key(VK_CONTROL, false) });
        }

        public static void Backspace(int n)
        {
            if (n <= 0) return;
            var list = new List<INPUT>();
            for (int i = 0; i < n; i++) { list.Add(Key(VK_BACK, true)); list.Add(Key(VK_BACK, false)); }
            Send(list);
        }

        static INPUT Key(int vk, bool down)
        {
            uint flags = down ? 0u : KEYEVENTF_KEYUP;
            if (vk is 0xA3 or 0xA5 or VK_RWIN or VK_LWIN) flags |= KEYEVENTF_EXTENDEDKEY;
            return new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = (ushort)vk, wScan = (ushort)MapVirtualKey((uint)vk, 0), dwFlags = flags } } };
        }

        static void Send(List<INPUT> list)
        {
            var arr = list.ToArray();
            SendInput((uint)arr.Length, arr, Marshal.SizeOf<INPUT>());
        }

        /// <summary>Nome do programa (sem .exe) dono da janela.</summary>
        public static string ProcessName(IntPtr hwnd)
        {
            try
            {
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == 0) return null;
                using var p = Process.GetProcessById((int)pid);
                return p.ProcessName;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        public static uint ProcessId(IntPtr hwnd) { GetWindowThreadProcessId(hwnd, out uint pid); return pid; }

        const uint KEYEVENTF_KEYUP = 0x2, KEYEVENTF_EXTENDEDKEY = 0x1;
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public InputUnion u; }
        [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public KEYBDINPUT ki; [FieldOffset(0)] public MOUSEINPUT mi; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    }

    /// <summary>Lê e grava a área de transferência com várias tentativas (outro programa pode estar com ela aberta).</summary>
    public static class ClipKit
    {
        /// <summary>Formato padrão do Windows: quem guarda histórico (o do Windows e o do Utilo) ignora este conteúdo.</summary>
        public const string ExcludeFormat = "ExcludeClipboardContentFromMonitorProcessing";
        /// <summary>Marca do Utilo: o histórico sabe que foi ele mesmo que colocou (só sobe o item para o topo).</summary>
        public const string UtiloFormat = "UtiloHistorico";

        public static bool Set(WF.DataObject data)
        {
            for (int i = 0; i < 8; i++)
            {
                try { WF.Clipboard.SetDataObject(data, true, 2, 50); return true; }
                catch (ExternalException) { Thread.Sleep(60); }
                catch (Exception ex) { Shell.Log("área de transferência: " + ex.Message); return false; }
            }
            return false;
        }

        /// <summary>Marca o conteúdo para ficar fora de qualquer histórico (o do Windows e o do Utilo).</summary>
        public static void MarkPrivate(WF.DataObject d)
        {
            d.SetData(ExcludeFormat, false, new MemoryStream(new byte[] { 0, 0, 0, 0 }));
            d.SetData("CanIncludeInClipboardHistory", false, new MemoryStream(new byte[] { 0, 0, 0, 0 }));
            d.SetData("CanUploadToCloudClipboard", false, new MemoryStream(new byte[] { 0, 0, 0, 0 }));
        }

        /// <summary>Guarda o que está copiado agora para pôr de volta depois.</summary>
        public static WF.DataObject Snapshot()
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    var src = WF.Clipboard.GetDataObject();
                    if (src == null) return null;
                    var copy = new WF.DataObject();
                    bool any = false;
                    foreach (var f in src.GetFormats(false))
                    {
                        if (f is "EnhancedMetafile" or "MetaFilePict" or "Bitmap" or "System.Drawing.Bitmap") continue;
                        try
                        {
                            var v = src.GetData(f, false);
                            if (v == null) continue;
                            if (v is Stream s) { var ms = new MemoryStream(); s.Position = 0; s.CopyTo(ms); ms.Position = 0; v = ms; }
                            copy.SetData(f, false, v);
                            any = true;
                        }
                        catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    }
                    return any ? copy : null;
                }
                catch (ExternalException) { Thread.Sleep(60); }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
            }
            return null;
        }

        public static bool Has(string format)
        {
            uint id = RegisterClipboardFormat(format);
            return id != 0 && IsClipboardFormatAvailable(id);
        }

        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
    }

    /// <summary>Gravação segura em disco: escreve num arquivo temporário e troca no fim (nunca fica pela metade).</summary>
    public static class Disk
    {
        /// <summary>Grava em .tmp e troca de uma vez, guardando a versão anterior em .bak.</summary>
        public static void WriteAtomic(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            if (File.Exists(path))
            {
                try { File.Replace(tmp, path, path + ".bak", true); return; }
                catch (IOException) { } // disco/antivírus segurando o .bak: troca sem ele
                catch (UnauthorizedAccessException) { }
            }
            File.Move(tmp, path, true);
        }

        /// <summary>
        /// Lê as opções: o arquivo, ou a cópia .bak se ele estiver faltando, vazio ou não passar em "valido"
        /// (gravação interrompida). Nulo se nenhum servir.
        /// </summary>
        public static string ReadWithBackup(string path, Func<string, bool> valido = null)
        {
            foreach (var p in new[] { path, path + ".bak" })
            {
                try
                {
                    if (!File.Exists(p)) continue;
                    var t = File.ReadAllText(p);
                    if (string.IsNullOrWhiteSpace(t)) continue;
                    if (valido != null && !valido(t)) continue;
                    return t;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return null;
        }

        public static string AppData(string sub)
        {
            var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", sub);
            Directory.CreateDirectory(d);
            return d;
        }
    }
}
