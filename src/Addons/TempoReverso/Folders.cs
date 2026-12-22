using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace Utilo.Addons.TempoReverso
{
    /// <summary>
    /// Pastas do Explorador (janelas e abas): a cada instante guarda qual pasta cada aba mostra.
    /// Uma aba a menos numa janela, ou uma janela a menos, vira "pasta fechada". Navegar dentro da aba não conta.
    ///
    /// Quem é dono do quê: a consulta ao Explorador (COM) é feita inteira numa linha STA própria. Todo objeto COM nasce,
    /// é usado e é solto nela; para a linha da interface só vai a lista pronta do que fechou. Se o Explorador não responder
    /// (pasta de rede fora do ar), quem espera é essa linha, e a chamada é cancelada depois de um tempo.
    /// </summary>
    public sealed class FolderTracker
    {
        readonly record struct Aba(long Hwnd, string Path);
        sealed record Fechada(string Path, int L, int T, int W, int H, DateTime Quando);

        const int IntervaloMs = 1500, LimiteMs = 5000, DescansoMs = 15000;
        const int RPC_E_CALL_CANCELED = unchecked((int)0x80010002), RPC_E_CALL_REJECTED = unchecked((int)0x80010001), RPC_E_SERVERCALL_RETRYLATER = unchecked((int)0x8001010A);

        readonly ManualResetEvent _parar = new(false);
        Dispatcher _ui;
        // linha que está dentro de uma chamada ao Explorador (0: nenhuma), para quem precisar cancelar
        volatile uint _consultando;
        volatile bool _parado;

        public void Start()
        {
            _ui = Dispatcher.CurrentDispatcher;
            var th = new Thread(Laco) { IsBackground = true, Name = "Utilo.TempoReverso.Pastas" };
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
        }

        /// <summary>Não espera a linha terminar: se ela estiver presa no Explorador, a chamada é cancelada e ela sai sozinha.</summary>
        public void Stop()
        {
            if (_parado) return;
            _parar.Set(); // antes de _parado: quem fecha o aviso é a linha, e só depois de vê-lo
            _parado = true;
            Cancelar();
        }

        void Cancelar()
        {
            uint t = _consultando;
            if (t != 0) CoCancelCall(t, 0);
        }

        // ---------------- linha STA ----------------

        void Laco()
        {
            CoEnableCallCancellation(IntPtr.Zero);
            var last = new List<Aba>();
            var rects = new Dictionary<long, Native.RECT>();
            try
            {
                bool primeira = true;
                do
                {
                    int espera = IntervaloMs;
                    try
                    {
                        var now = Consultar(out bool cancelada);
                        if (cancelada) espera = DescansoMs; // Explorador preso: não insiste a cada instante
                        if (now != null && !_parado)
                        {
                            if (!primeira) Comparar(last, now, rects);
                            primeira = false;
                            last = now;
                        }
                    }
                    catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
                    if (_parar.WaitOne(espera)) break;
                } while (!_parado);
            }
            finally
            {
                CoDisableCallCancellation(IntPtr.Zero);
                _parar.Dispose();
            }
        }

        void Comparar(List<Aba> last, List<Aba> now, Dictionary<long, Native.RECT> rects)
        {
            var fechadas = new List<Fechada>();
            foreach (var g in last.GroupBy(x => x.Hwnd))
            {
                var cur = now.Where(x => x.Hwnd == g.Key).ToList();
                if (cur.Count >= g.Count()) continue; // mesma quantidade de abas: só navegou
                var gone = g.Select(x => x.Path).ToList();
                foreach (var c in cur) gone.Remove(c.Path);
                if (gone.Count == 0) gone.Add(g.Last().Path);
                rects.TryGetValue(g.Key, out var r);
                foreach (var p in gone.Take(g.Count() - cur.Count))
                    fechadas.Add(new Fechada(p, r.L, r.T, r.R - r.L, r.B - r.T, DateTime.Now));
            }
            var abertas = now.Select(x => x.Hwnd).ToHashSet();
            foreach (var h in rects.Keys.Where(k => !abertas.Contains(k)).ToList()) rects.Remove(h);
            foreach (var h in abertas)
                if (Native.GetWindowRect(new IntPtr(h), out var r) && !Native.IsIconic(new IntPtr(h))) rects[h] = r;

            if (fechadas.Count > 0) _ui.BeginInvoke(new Action(() => { if (!_parado) Registrar(fechadas); }));
        }

        /// <summary>
        /// As abas abertas agora. Nulo: não deu para saber (o que estava anotado continua valendo). cancelada: o Explorador
        /// passou do tempo.
        /// </summary>
        List<Aba> Consultar(out bool cancelada)
        {
            cancelada = false;
            // nenhuma janela do Explorador: nem chama o COM
            if (FindWindowEx(IntPtr.Zero, IntPtr.Zero, "CabinetWClass", null) == IntPtr.Zero && FindWindowEx(IntPtr.Zero, IntPtr.Zero, "ExploreWClass", null) == IntPtr.Zero)
                return new List<Aba>();

            object shell = null, windows = null;
            _consultando = GetCurrentThreadId();
            // o vigia só existe durante a consulta; repete para o caso de a próxima chamada também prender
            using var vigia = new Timer(_ => Cancelar(), null, LimiteMs, 1000);
            try
            {
                if (_parado) return null;
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true));
                windows = ((dynamic)shell).Windows();
                var list = new List<Aba>();
                int n = ((dynamic)windows).Count;
                for (int i = 0; i < n; i++)
                {
                    if (_parado) return null;
                    object w = null, doc = null, folder = null, self = null;
                    try
                    {
                        w = ((dynamic)windows).Item(i);
                        if (w == null) continue;
                        long hwnd = (long)((dynamic)w).HWND;
                        string path = null;
                        try
                        {
                            doc = ((dynamic)w).Document;
                            folder = ((dynamic)doc)?.Folder;
                            self = ((dynamic)folder)?.Self;
                            path = (string)((dynamic)self)?.Path;
                        }
                        catch (Exception falha) when (!SemResposta(falha)) { global::Utilo.Addons.Falha.Registrar(falha); }
                        if (!string.IsNullOrEmpty(path)) list.Add(new Aba(hwnd, path));
                    }
                    // sem resposta sai do laço: uma lista pela metade viraria "pasta fechada" de mentira
                    catch (Exception falha) when (!SemResposta(falha)) { global::Utilo.Addons.Falha.Registrar(falha); }
                    finally { Soltar(self); Soltar(folder); Soltar(doc); Soltar(w); }
                }
                return list;
            }
            catch (Exception falha)
            {
                cancelada = Cancelada(falha);
                if (cancelada) { if (!_parado) Shell.Log("o Explorador não respondeu em " + LimiteMs / 1000 + " s; tentando de novo mais tarde"); }
                else if (!SemResposta(falha)) global::Utilo.Addons.Falha.Registrar(falha);
                return null;
            }
            finally
            {
                Soltar(windows); Soltar(shell);
                _consultando = 0;
            }
        }

        static bool Cancelada(Exception ex) => ex.HResult == RPC_E_CALL_CANCELED;
        /// <summary>Cancelada, ou o Explorador recusou por estar ocupado.</summary>
        static bool SemResposta(Exception ex) => Cancelada(ex) || ex.HResult is RPC_E_CALL_REJECTED or RPC_E_SERVERCALL_RETRYLATER;

        /// <summary>Solta o objeto COM agora, sem esperar a coleta (só esta linha o usa).</summary>
        static void Soltar(object o)
        {
            if (o != null && Marshal.IsComObject(o)) Marshal.FinalReleaseComObject(o);
        }

        // ---------------- linha da interface ----------------

        static void Registrar(List<Fechada> fechadas)
        {
            foreach (var f in fechadas)
                History.Add(new Ev { Kind = "pasta", Title = FolderName(f.Path), Path = f.Path, App = "Explorador de Arquivos", Time = f.Quando, L = f.L, T = f.T, W = f.W, H = f.H });
        }

        static string FolderName(string p)
        {
            if (p.StartsWith("::")) return "Este Computador";
            var n = System.IO.Path.GetFileName(p.TrimEnd('\\'));
            return string.IsNullOrEmpty(n) ? p : n;
        }

        public static bool Reopen(Ev e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + e.Path + "\"") { UseShellExecute = true });
                return true;
            }
            catch (Exception ex) { Shell.Log("pasta: " + ex.Message); return false; }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("ole32.dll")] static extern int CoEnableCallCancellation(IntPtr reserved);
        [DllImport("ole32.dll")] static extern int CoDisableCallCancellation(IntPtr reserved);
        [DllImport("ole32.dll")] static extern int CoCancelCall(uint thread, uint timeout);
    }
}
