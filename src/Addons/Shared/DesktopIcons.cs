using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace Utilo.Addons
{
    /// <summary>
    /// Os ícones da Área de Trabalho (a lista SysListView32 dentro do Explorer). Usado pelas Camadas e pelas Pastas.
    /// Guarda e devolve a posição de cada ícone por camada: o Windows rearruma os ícones quando a pasta troca.
    /// Tudo aqui conversa com o Explorer e pode esperar por ele: chame sempre de uma linha de fundo, nunca da interface.
    /// </summary>
    public static class DesktopIcons
    {
        const int LVM_GETITEMCOUNT = 0x1004, LVM_GETITEMPOSITION = 0x1010, LVM_SETITEMPOSITION32 = 0x1031, LVM_GETITEMTEXTW = 0x1073, LVM_GETITEMRECT = 0x100E;

        public static IntPtr ListView()
        {
            var v = DefView();
            return v == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(v, IntPtr.Zero, "SysListView32", null);
        }

        /// <summary>A janela da Área de Trabalho que guarda a lista de ícones (dentro de Progman ou de um WorkerW).</summary>
        public static IntPtr DefView()
        {
            var progman = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null);
            var v = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (v != IntPtr.Zero) return v;
            IntPtr w = IntPtr.Zero;
            while ((w = FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
            {
                v = FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (v != IntPtr.Zero) return v;
            }
            return IntPtr.Zero;
        }

        /// <summary>O Explorer não respondeu a tempo.</summary>
        sealed class SemResposta : Exception { public SemResposta() : base("o Explorer não respondeu") { } }

        const uint EsperaMs = 500;

        /// <summary>SendMessage com limite: volta na hora se o Explorer estiver travado e desiste depois de meio segundo.</summary>
        static IntPtr Enviar(IntPtr h, int msg, IntPtr w, IntPtr l)
        {
            if (SendMessageTimeout(h, msg, w, l, 0x0002 /*SMTO_ABORTIFHUNG*/, EsperaMs, out var r) == IntPtr.Zero) throw new SemResposta();
            return r;
        }

        /// <summary>Onde está (em pixels da tela) o ícone com este nome, ou nulo.</summary>
        public static System.Drawing.Rectangle? Find(params string[] names)
        {
            foreach (var it in Snapshot() ?? new())
                foreach (var n in names)
                    if (string.Equals(it.Name, n, StringComparison.OrdinalIgnoreCase))
                        return it.Icon.Width >= 8 ? it.Icon : it.Label;
            return null;
        }

        /// <summary>Distância entre os ícones na grade da Área de Trabalho (pixels): largura e altura de uma "vaga" de ícone.</summary>
        public static (int x, int y) Spacing()
        {
            var lv = ListView();
            if (lv == IntPtr.Zero) return (0, 0);
            long v;
            try { v = (long)Enviar(lv, 0x1033 /*LVM_GETITEMSPACING*/, IntPtr.Zero, IntPtr.Zero); }
            catch (SemResposta) { return (0, 0); }
            return ((int)(v & 0xFFFF), (int)((v >> 16) & 0xFFFF));
        }

        /// <summary>Onde fica, na tela, o canto (0,0) da lista de ícones, e o tamanho dela (pixels).</summary>
        public static System.Drawing.Rectangle Client()
        {
            var lv = ListView();
            if (lv == IntPtr.Zero) return System.Drawing.Rectangle.Empty;
            var p = new POINT();
            ClientToScreen(lv, ref p);
            GetClientRect(lv, out var r);
            return new System.Drawing.Rectangle(p.X, p.Y, r.R - r.L, r.B - r.T);
        }

        [StructLayout(LayoutKind.Sequential)] struct CRECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out CRECT r);

        /// <summary>Se a Área de Trabalho estiver renomeando um ícone (caixa de texto aberta), cancela.</summary>
        public static bool CancelRename()
        {
            var lv = ListView();
            if (lv == IntPtr.Zero) return false;
            try
            {
                if (Enviar(lv, 0x1018 /*LVM_GETEDITCONTROL*/, IntPtr.Zero, IntPtr.Zero) == IntPtr.Zero) return false;
                Enviar(lv, 0x10B3 /*LVM_CANCELEDITLABEL*/, IntPtr.Zero, IntPtr.Zero);
                return true;
            }
            catch (SemResposta) { return false; }
        }

        /// <summary>Avisa o Explorador que o arquivo sumiu, para o ícone não ficar "fantasma" na Área de Trabalho.</summary>
        public static void NotifyDeleted(string path, string folder)
        {
            try
            {
                var p = Marshal.StringToHGlobalUni(path);
                var f = Marshal.StringToHGlobalUni(folder);
                try
                {
                    SHChangeNotify(0x00000004 /*SHCNE_DELETE*/, 0x0005 /*SHCNF_PATHW*/, p, IntPtr.Zero);
                    SHChangeNotify(0x00001000 /*SHCNE_UPDATEDIR*/, 0x0005 | 0x1000 /*FLUSH*/, f, IntPtr.Zero);
                }
                finally { Marshal.FreeHGlobal(p); Marshal.FreeHGlobal(f); }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int ev, uint flags, IntPtr a, IntPtr b);

        /// <summary>Quantos ícones há, ou -1 se não deu para saber.</summary>
        public static int Count(IntPtr lv)
        {
            if (lv == IntPtr.Zero) return -1;
            try { return (int)Enviar(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero); }
            catch (SemResposta) { return -1; }
        }

        public static void Show(bool on)
        {
            var lv = ListView();
            if (lv != IntPtr.Zero) ShowWindow(lv, on ? 8 /*SW_SHOWNA*/ : 0);
        }

        /// <summary>Põe cada ícone de volta onde estava. Ícones novos ficam onde o Windows colocou.</summary>
        public static void Apply(Dictionary<string, int[]> pos)
        {
            if (pos == null || pos.Count == 0 || !Environment.Is64BitProcess) return;
            var lv = ListView();
            int n = Count(lv);
            if (n <= 0) return;
            var names = Names(lv, n);
            if (names == null) return;
            WithRemote(lv, (hp, mem) =>
            {
                var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < n; i++)
                {
                    var name = names[i];
                    seen[name] = seen.TryGetValue(name, out var c) ? c + 1 : 1;
                    var key = seen[name] == 1 ? name : name + "#" + seen[name];
                    if (!pos.TryGetValue(key, out var p) || p.Length < 2) continue;
                    var pt = new byte[8];
                    BitConverter.GetBytes(p[0]).CopyTo(pt, 0);
                    BitConverter.GetBytes(p[1]).CopyTo(pt, 4);
                    WriteProcessMemory(hp, mem, pt, 8, out _);
                    Enviar(lv, LVM_SETITEMPOSITION32, new IntPtr(i), mem);
                }
            });
        }

        public sealed class Item
        {
            public string Name;
            /// <summary>Retângulos do ícone e do nome, em pixels da tela.</summary>
            public System.Drawing.Rectangle Icon, Label;
            /// <summary>Posição dentro da lista (a mesma medida que Apply usa).</summary>
            public int X, Y;
        }

        /// <summary>Cada ícone como está na tela agora: nome, onde fica o desenho e onde fica o nome. Nulo se não deu para ler.</summary>
        public static List<Item> Snapshot()
        {
            var list = new List<Item>();
            if (!Environment.Is64BitProcess) return null;
            var lv = ListView();
            int n = Count(lv);
            if (n <= 0) return n == 0 ? list : null;
            var names = Names(lv, n);
            if (names == null) return null;
            var origin = new POINT();
            ClientToScreen(lv, ref origin);
            bool ok = WithRemote(lv, (hp, mem) =>
            {
                System.Drawing.Rectangle Rect(int i, int code)
                {
                    var r = new byte[16];
                    BitConverter.GetBytes(code).CopyTo(r, 0);
                    WriteProcessMemory(hp, mem, r, 16, out _);
                    Enviar(lv, LVM_GETITEMRECT, new IntPtr(i), mem);
                    ReadProcessMemory(hp, mem, r, 16, out _);
                    int l = BitConverter.ToInt32(r, 0), t = BitConverter.ToInt32(r, 4), rr = BitConverter.ToInt32(r, 8), b = BitConverter.ToInt32(r, 12);
                    return new System.Drawing.Rectangle(l + origin.X, t + origin.Y, rr - l, b - t);
                }
                var pt = new byte[8];
                for (int i = 0; i < n; i++)
                {
                    var it = new Item { Name = names[i], Icon = Rect(i, 1 /*LVIR_ICON*/), Label = Rect(i, 2 /*LVIR_LABEL*/) };
                    Enviar(lv, LVM_GETITEMPOSITION, new IntPtr(i), mem);
                    ReadProcessMemory(hp, mem, pt, 8, out _);
                    it.X = BitConverter.ToInt32(pt, 0); it.Y = BitConverter.ToInt32(pt, 4);
                    list.Add(it);
                }
            });
            return ok ? list : null;
        }

        static string[] Names(IntPtr lv, int n)
        {
            var r = new string[n];
            bool ok = WithRemote(lv, (hp, mem) =>
            {
                var buf = new byte[520];
                for (int i = 0; i < n; i++)
                {
                    var item = new byte[88];
                    BitConverter.GetBytes(1).CopyTo(item, 0);
                    BitConverter.GetBytes((long)(mem + 512)).CopyTo(item, 24);
                    BitConverter.GetBytes(260).CopyTo(item, 32);
                    WriteProcessMemory(hp, mem + 16, item, item.Length, out _);
                    int len = (int)Enviar(lv, LVM_GETITEMTEXTW, new IntPtr(i), mem + 16);
                    ReadProcessMemory(hp, mem + 512, buf, buf.Length, out _);
                    r[i] = Encoding.Unicode.GetString(buf, 0, Math.Clamp(len, 0, 259) * 2);
                }
            });
            return ok ? r : null;
        }

        /// <summary>
        /// Espera o Explorer terminar de carregar a pasta nova (a contagem de ícones para de mudar),
        /// devolve as posições guardadas e chama <paramref name="done"/>. Desiste em ~2,5 s.
        /// </summary>
        public static void RestoreWhenReady(Dictionary<string, int[]> pos, Action done)
        {
            int tries = 0, last = -2, stable = 0;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
            t.Tick += (_, __) =>
            {
                tries++;
                int c = Count(ListView());
                stable = c == last && c >= 0 ? stable + 1 : 0;
                last = c;
                if ((tries >= 3 && stable >= 2) || tries >= 28)
                {
                    t.Stop();
                    try { Apply(pos); } catch (Exception ex) { Shell.Log("posições: " + ex.Message); }
                    done?.Invoke();
                }
            };
            t.Start();
        }

        static bool WithRemote(IntPtr lv, Action<IntPtr, IntPtr> work)
        {
            GetWindowThreadProcessId(lv, out var pid);
            var hp = OpenProcess(0x0008 | 0x0010 | 0x0020 | 0x0400, false, pid);
            if (hp == IntPtr.Zero) return false;
            var mem = VirtualAllocEx(hp, IntPtr.Zero, new IntPtr(4096), 0x3000, 0x04);
            bool pendente = false;
            try
            {
                if (mem == IntPtr.Zero) return false;
                work(hp, mem);
                return true;
            }
            // a mensagem que passou do tempo ainda pode ser atendida mais tarde, escrevendo neste espaço dentro do Explorer:
            // soltar agora derrubaria o Explorer. Ficam 4 KB para trás, só nesse caso
            catch (SemResposta ex) { pendente = true; global::Utilo.Addons.Falha.Registrar(ex); return false; }
            catch (Exception ex) { Shell.Log("ícones: " + ex.Message); return false; }
            finally
            {
                if (mem != IntPtr.Zero && !pendente) VirtualFreeEx(hp, mem, IntPtr.Zero, 0x8000);
                CloseHandle(hp);
            }
        }

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true)]
        static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr VirtualAllocEx(IntPtr hp, IntPtr addr, IntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll")] static extern bool VirtualFreeEx(IntPtr hp, IntPtr addr, IntPtr size, uint type);
        [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr hp, IntPtr addr, byte[] buf, int size, out IntPtr read);
        [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(IntPtr hp, IntPtr addr, byte[] buf, int size, out IntPtr written);
    }
}
