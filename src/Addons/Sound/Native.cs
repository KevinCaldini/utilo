using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Utilo.Addons.Sound
{
    /// <summary>O que o mixer usa do Windows fora do WASAPI: prioridade de áudio, relógio fino, teclas e processos.</summary>
    static class Native
    {
        // ---------------- linhas de áudio ----------------

        /// <summary>Avisa o Windows que esta linha é de áudio profissional (MMCSS), sem precisar de administrador.</summary>
        public static IntPtr PrioridadeDeAudio()
        {
            uint i = 0;
            var h = AvSetMmThreadCharacteristicsW("Pro Audio", ref i);
            if (h == IntPtr.Zero) Thread.CurrentThread.Priority = ThreadPriority.Highest;
            return h;
        }

        public static void SoltarPrioridade(IntPtr h) { if (h != IntPtr.Zero) AvRevertMmThreadCharacteristics(h); }

        /// <summary>Relógio de alta resolução do Windows (sem mudar o relógio do sistema inteiro).</summary>
        public sealed class Relogio : WaitHandle
        {
            public Relogio(int ms)
            {
                var h = CreateWaitableTimerExW(IntPtr.Zero, null, 2 /*HIGH_RESOLUTION*/, 0x1F0003);
                if (h == IntPtr.Zero) h = CreateWaitableTimerExW(IntPtr.Zero, null, 0, 0x1F0003);
                if (h == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                SafeWaitHandle = new SafeWaitHandle(h, true);
                long quando = -ms * 10000L;
                if (!SetWaitableTimer(h, ref quando, ms, IntPtr.Zero, IntPtr.Zero, false)) throw new System.ComponentModel.Win32Exception();
            }
        }

        // ---------------- processos ----------------

        public readonly record struct Processo(uint Pid, uint Pai, string Exe);

        /// <summary>Todos os processos agora (nome do executável sem .exe).</summary>
        public static Dictionary<uint, Processo> Processos()
        {
            var r = new Dictionary<uint, Processo>();
            var snap = CreateToolhelp32Snapshot(2, 0);
            if (snap == new IntPtr(-1)) return r;
            try
            {
                var e = new PROCESSENTRY32W { dwSize = Marshal.SizeOf<PROCESSENTRY32W>() };
                for (bool ok = Process32FirstW(snap, ref e); ok; ok = Process32NextW(snap, ref e))
                {
                    var exe = e.szExeFile ?? "";
                    if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = exe[..^4];
                    r[e.th32ProcessID] = new Processo(e.th32ProcessID, e.th32ParentProcessID, exe);
                }
            }
            finally { CloseHandle(snap); }
            return r;
        }

        public static string Caminho(uint pid)
        {
            var h = OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int n = sb.Capacity;
                return QueryFullProcessImageNameW(h, 0, sb, ref n) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        /// <summary>
        /// "pai" abriu mesmo "pid"? O Windows guarda só o número do pai, e depois que ele fecha o número pode ir para outro
        /// programa: o de verdade nasceu antes do filho. Sem dar para saber, acredita no número.
        /// </summary>
        public static bool Filho(uint pid, uint pai) => Nasceu(pid) is not { } f || Nasceu(pai) is not { } p || p <= f;

        static long? Nasceu(uint pid)
        {
            var h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try { return GetProcessTimes(h, out long quando, out _, out _, out _) ? quando : null; }
            finally { CloseHandle(h); }
        }

        // ---------------- janelas ----------------

        /// <summary>Uma janela que a pessoa vê na barra de tarefas. "App" é o identificador dela lá (nulo: o do próprio programa).</summary>
        public readonly record struct Janela(uint Pid, string Titulo, string App);

        public static List<Janela> Janelas()
        {
            var r = new List<Janela>();
            var sb = new StringBuilder(256);
            string Classe(IntPtr h) { sb.Clear(); GetClassNameW(h, sb, sb.Capacity); return sb.ToString(); }
            EnumWindows((h, _) =>
            {
                long estilo = GetWindowLongPtrW(h, -20 /*GWL_EXSTYLE*/);
                bool naBarra = (estilo & 0x40000 /*APPWINDOW*/) != 0 || (estilo & 0x80 /*TOOLWINDOW*/) == 0 && GetWindow(h, 4 /*GW_OWNER*/) == IntPtr.Zero;
                if (!IsWindowVisible(h) || !naBarra) return true;
                sb.Clear(); GetWindowTextW(h, sb, sb.Capacity);
                string titulo = sb.ToString().Trim();
                if (titulo.Length == 0) return true;
                GetWindowThreadProcessId(h, out uint pid);
                if (Classe(h) is "ApplicationFrameWindow" or "Windows.UI.Core.CoreWindow")
                {
                    // app da Loja: a moldura é do Windows, e a janela de dentro é a do programa. Suspenso em segundo plano, fica escondida
                    if (DwmGetWindowAttribute(h, 14 /*CLOAKED*/, out int oculta, 4) == 0 && oculta != 0) return true;
                    uint moldura = pid;
                    EnumChildWindows(h, (f, _) => { GetWindowThreadProcessId(f, out uint d); if (d == moldura) return true; pid = d; return false; }, IntPtr.Zero);
                    if (pid == moldura) return true;
                }
                r.Add(new Janela(pid, titulo, NaBarraDeTarefas.IdDe(h)));
                return true;
            }, IntPtr.Zero);
            return r;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32W
        {
            public int dwSize; public uint cntUsage, th32ProcessID; public IntPtr th32DefaultHeapID;
            public uint th32ModuleID, cntThreads, th32ParentProcessID; public int pcPriClassBase; public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }

        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristicsW(string tarefa, ref uint indice);
        [DllImport("avrt.dll")] static extern bool AvRevertMmThreadCharacteristics(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWaitableTimerExW(IntPtr attr, string nome, uint flags, uint acesso);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetWaitableTimer(IntPtr h, ref long quando, int periodo, IntPtr rotina, IntPtr arg, bool acordar);
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr h, ref PROCESSENTRY32W e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr h, ref PROCESSENTRY32W e);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint acesso, bool herda, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder nome, ref int n);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long criado, out long saiu, out long nucleo, out long usuario);

        delegate bool CadaJanela(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumWindows(CadaJanela f, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr pai, CadaJanela f, IntPtr p);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint qual);
        [DllImport("user32.dll")] static extern long GetWindowLongPtrW(IntPtr h, int i);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int o, out int v, int n);
    }
}
