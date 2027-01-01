using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using static Utilo.Addons.Animacoes.Native;

namespace Utilo.Addons.Animacoes
{
    /// <summary>
    /// O botão de uma janela na barra de tarefas, pela acessibilidade: no Windows 11 cada botão traz o id do app
    /// ("Appid: ...") e o nome ("Título - 1 janela em execução"). O id que a barra usa sai, nesta ordem, da própria janela,
    /// do pacote do processo (apps da Loja, como o WhatsApp e o Claude, não marcam a janela) ou do id fixo do Explorador;
    /// só sem nenhum deles valem o nome do executável e a descrição. Com vários botões do mesmo app, decide o título.
    /// O último lugar achado de cada janela fica guardado, para quando a barra demora a responder.
    /// </summary>
    static class BotaoDaBarra
    {
        sealed class Btn { public string Id, Name; public RECT R; }
        static List<Btn> _list;
        static IntPtr _listBar;
        static DateTime _at = DateTime.MinValue;
        static readonly Dictionary<IntPtr, (RECT Tela, RECT Botao)> _ultimo = new();
        static readonly object _lock = new();

        /// <summary>O último lugar do botão desta janela neste monitor, se já foi achado alguma vez.</summary>
        public static RECT? Ultimo(IntPtr h, Monitor mon)
        {
            lock (_lock) return _ultimo.TryGetValue(h, out var u) && u.Tela.Equals(mon.Full) ? u.Botao : null;
        }

        public static void Esquecer(IntPtr h) { lock (_lock) _ultimo.Remove(h); }

        public static Task<RECT?> Procurar(IntPtr h, Monitor mon) => Task.Run<RECT?>(() =>
        {
            try
            {
                var list = Botoes(mon);
                if (list == null) return null;
                var (id, exe, desc) = Identificar(h);
                string titulo = Titulo(h);
                Btn best = null; int score = 0;
                foreach (var b in list)
                {
                    int s = 0;
                    if (!string.IsNullOrEmpty(id) && b.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) s = 10;
                    else if (!string.IsNullOrEmpty(id) && (b.Id.Contains(id, StringComparison.OrdinalIgnoreCase) || MesmoPacote(b.Id, id))) s = 8;
                    else if (exe != null && b.Id.EndsWith("\\" + exe, StringComparison.OrdinalIgnoreCase)) s = 6;
                    else if (!string.IsNullOrWhiteSpace(desc) && b.Name.StartsWith(desc.Trim(), StringComparison.OrdinalIgnoreCase)) s = 4;
                    // "nunca combinar": um botão por janela, com o título dela no nome
                    if (s > 0 && titulo.Length > 0 && b.Name.StartsWith(titulo, StringComparison.OrdinalIgnoreCase)) s++;
                    if (s > score) { score = s; best = b; }
                }
                if (best == null)
                {
                    Shell.Log($"botão da barra não achado ({exe}, {(string.IsNullOrEmpty(id) ? "sem id" : id)})");
                    return null;
                }
                lock (_lock) _ultimo[h] = (mon.Full, best.R);
                return best.R;
            }
            catch (Exception ex) { Shell.Log("botão da barra: " + ex.Message); return null; }
        });

        /// <summary>O id com que a barra conhece a janela, o nome do executável e a descrição dele.</summary>
        static (string id, string exe, string desc) Identificar(IntPtr h)
        {
            string id = AppId(h), exe = null, desc = null;
            if (GetWindowThreadProcessId(h, out uint pid) == 0) return (id, null, null);
            var p = OpenProcess(0x1000 /*PROCESS_QUERY_LIMITED_INFORMATION*/, false, pid);
            if (p == IntPtr.Zero) return (id, null, null);
            try
            {
                var sb = new StringBuilder(1024);
                int n = sb.Capacity;
                string caminho = QueryFullProcessImageName(p, 0, sb, ref n) ? sb.ToString() : null;
                if (caminho != null) exe = Path.GetFileName(caminho);
                if (string.IsNullOrEmpty(id))
                {
                    // app da Loja (MSIX): o id vem do pacote do processo
                    var aumid = new StringBuilder(256);
                    int len = aumid.Capacity;
                    if (GetApplicationUserModelId(p, ref len, aumid) == 0) id = aumid.ToString();
                    else if (string.Equals(exe, "explorer.exe", StringComparison.OrdinalIgnoreCase)) id = "Microsoft.Windows.Explorer";
                }
                if (caminho != null && string.IsNullOrEmpty(id) && File.Exists(caminho)) desc = FileVersionInfo.GetVersionInfo(caminho).FileDescription;
            }
            finally { CloseHandle(p); }
            return (id, exe, desc);
        }

        /// <summary>"Pacote_autor!App" com outro App do mesmo pacote (o programa abre a janela por um segundo executável).</summary>
        static bool MesmoPacote(string a, string b)
        {
            int i = a.IndexOf('!'), j = b.IndexOf('!');
            return i > 0 && i == j && string.Compare(a, 0, b, 0, i, StringComparison.OrdinalIgnoreCase) == 0;
        }

        static string Titulo(IntPtr h)
        {
            // InternalGetWindowText lê sem mandar mensagem: um programa travado não segura a busca
            var sb = new StringBuilder(256);
            InternalGetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        static List<Btn> Botoes(Monitor mon)
        {
            // a barra deste monitor (a principal ou a de outro monitor)
            IntPtr bar = IntPtr.Zero;
            var main = FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero && GetWindowRect(main, out var mr) && mon.Full.Contains(new POINT((mr.L + mr.R) / 2, (mr.T + mr.B) / 2))) bar = main;
            for (IntPtr s = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_SecondaryTrayWnd", null); bar == IntPtr.Zero && s != IntPtr.Zero; s = FindWindowEx(IntPtr.Zero, s, "Shell_SecondaryTrayWnd", null))
                if (GetWindowRect(s, out var sr) && mon.Full.Contains(new POINT((sr.L + sr.R) / 2, (sr.T + sr.B) / 2))) bar = s;
            if (bar == IntPtr.Zero) bar = main;
            if (bar == IntPtr.Zero) return null;
            lock (_lock)
                if (_list != null && _listBar == bar && DateTime.UtcNow - _at < TimeSpan.FromSeconds(1.5)) return _list;
            var list = new List<Btn>();
            var root = AutomationElement.FromHandle(bar);
            // tudo numa chamada só (id, nome e lugar vêm junto): perguntar botão por botão passava do prazo da animação
            var pedido = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            pedido.Add(AutomationElement.AutomationIdProperty);
            pedido.Add(AutomationElement.NameProperty);
            pedido.Add(AutomationElement.BoundingRectangleProperty);
            AutomationElementCollection all;
            using (pedido.Activate()) all = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            foreach (AutomationElement e in all)
            {
                var c = e.Cached;
                var id = c.AutomationId ?? "";
                if (!id.StartsWith("Appid:", StringComparison.OrdinalIgnoreCase)) continue;
                var b = c.BoundingRectangle;
                if (b.IsEmpty || b.Width < 4) continue;
                list.Add(new Btn { Id = id.Substring(6).Trim(), Name = c.Name ?? "", R = new RECT((int)b.Left, (int)b.Top, (int)b.Right, (int)b.Bottom) });
            }
            lock (_lock) { _list = list; _listBar = bar; _at = DateTime.UtcNow; }
            return list;
        }

        static string AppId(IntPtr h)
        {
            try
            {
                var iid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
                if (SHGetPropertyStoreForWindow(h, ref iid, out var store) != 0 || store == null) return null;
                try
                {
                    var key = new PROPERTYKEY { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
                    if (store.GetValue(ref key, out var pv) != 0) return null;
                    string s = pv.vt == 31 && pv.p != IntPtr.Zero ? Marshal.PtrToStringUni(pv.p) : null;
                    PropVariantClear(ref pv);
                    return s;
                }
                finally { Marshal.ReleaseComObject(store); }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            int GetCount(out uint c);
            int GetAt(uint i, out PROPERTYKEY k);
            int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
            int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            int Commit();
        }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p; public IntPtr p2; }
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT pv);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")] static extern bool QueryFullProcessImageName(IntPtr p, uint flags, StringBuilder s, ref int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr p, ref int n, StringBuilder s);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int InternalGetWindowText(IntPtr h, StringBuilder s, int n);
    }
}
