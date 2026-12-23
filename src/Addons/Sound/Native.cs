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

        // ---------------- apertar para falar ----------------

        public static bool Apertada(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        /// <summary>Mods no formato do HotkeyKit (Alt 1, Ctrl 2, Shift 4, Win 8).</summary>
        public static bool Combinacao(int mods, int vk) =>
            Apertada(vk) &&
            ((mods & 1) == 0 || Apertada(0x12)) && ((mods & 2) == 0 || Apertada(0x11)) &&
            ((mods & 4) == 0 || Apertada(0x10)) && ((mods & 8) == 0 || Apertada(0x5B) || Apertada(0x5C));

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
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr h, ref PROCESSENTRY32W e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr h, ref PROCESSENTRY32W e);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint acesso, bool herda, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder nome, ref int n);
    }
}
