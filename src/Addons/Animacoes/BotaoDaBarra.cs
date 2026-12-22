using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using static Utilo.Addons.Animacoes.Native;

namespace Utilo.Addons.Animacoes
{
    /// <summary>
    /// O botão de uma janela na barra de tarefas, pela acessibilidade: no Windows 11 cada botão traz o id do app
    /// ("Appid: ...") e o nome. Comparamos com o id do app da janela, o nome do executável e a descrição dele.
    /// A lista de botões fica guardada por alguns segundos; sem achar, quem chama usa a beira da barra.
    /// </summary>
    static class BotaoDaBarra
    {
        sealed class Btn { public string Id, Name; public RECT R; }
        static List<Btn> _list;
        static IntPtr _listBar;
        static DateTime _at = DateTime.MinValue;
        static readonly object _lock = new();

        public static Task<RECT?> Procurar(IntPtr h, Monitor mon)
        {
            string aumid = AppId(h), exe = null, desc = null;
            try
            {
                GetWindowThreadProcessId(h, out uint pid);
                using var p = Process.GetProcessById((int)pid);
                exe = p.MainModule?.FileName;
                if (exe != null) desc = FileVersionInfo.GetVersionInfo(exe).FileDescription;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return Task.Run<RECT?>(() =>
            {
                try
                {
                    var list = Botoes(mon);
                    if (list == null) return null;
                    string exeName = exe != null ? Path.GetFileName(exe) : null;
                    Btn best = null; int score = 0;
                    foreach (var b in list)
                    {
                        int s = 0;
                        if (!string.IsNullOrEmpty(aumid) && b.Id.IndexOf(aumid, StringComparison.OrdinalIgnoreCase) >= 0) s = 3;
                        else if (exeName != null && b.Id.EndsWith(exeName, StringComparison.OrdinalIgnoreCase)) s = 2;
                        else if (!string.IsNullOrWhiteSpace(desc) && b.Name.StartsWith(desc.Trim(), StringComparison.OrdinalIgnoreCase)) s = 1;
                        if (s > score) { score = s; best = b; }
                    }
                    return best?.R;
                }
                catch (Exception ex) { Shell.Log("botão da barra: " + ex.Message); return null; }
            });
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
                if (_list != null && _listBar == bar && DateTime.UtcNow - _at < TimeSpan.FromSeconds(4)) return _list;
            var list = new List<Btn>();
            var root = AutomationElement.FromHandle(bar);
            var all = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            foreach (AutomationElement e in all)
            {
                try
                {
                    var c = e.Current;
                    var id = c.AutomationId ?? "";
                    if (!id.StartsWith("Appid:", StringComparison.OrdinalIgnoreCase)) continue;
                    var b = c.BoundingRectangle;
                    if (b.IsEmpty || b.Width < 4) continue;
                    list.Add(new Btn { Id = id.Substring(6).Trim(), Name = c.Name ?? "", R = new RECT((int)b.Left, (int)b.Top, (int)b.Right, (int)b.Bottom) });
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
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
    }
}
