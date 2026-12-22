using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Utilo.Addons.ScrollSuave
{
    /// <summary>Onde a roda girou dentro do Explorador.</summary>
    enum Superficie { Fora, Lista, Navegacao, Painel, Nativa }

    /// <summary>
    /// Rolagem suave no Explorador sem entrar no processo dele: um gancho de baixo nível do mouse (só enquanto a extensão
    /// está ligada) pega a roda girando sobre uma janela do Explorador (CabinetWClass do explorer.exe) e, em vez do salto
    /// de 3 linhas, entrega a mesma distância em pedacinhos (WM_MOUSEWHEEL com deltas pequenos, como faz um touchpad de
    /// precisão), rápidos no começo e freando no fim, com a mesma curva das telas do Utilo (SmoothWheel: ~30% do caminho
    /// já no clique e aproximação exponencial). Nada é instalado no Windows nem no Explorador.
    ///
    /// Duas linhas próprias: a do gancho (responde ao Windows na hora, nunca espera) e a da animação, que dorme num evento
    /// e só acorda enquanto há rolagem andando (parada: zero quadros, zero processador).
    /// </summary>
    sealed class Motor : IDisposable
    {
        /// <summary>Cópia imutável das opções (a linha do gancho lê sem trava).</summary>
        public sealed record Opcoes(bool Lista, bool Navegacao, bool Paineis, bool IgnorarCtrl, double Distancia, double Inercia);

        volatile Opcoes _op;
        readonly WorkerThread _linhaGancho;
        readonly Thread _linhaAnima;
        readonly AutoResetEvent _acordar = new(false);
        readonly object _trava = new();
        readonly Native.HookProc _proc;
        IntPtr _gancho;
        volatile bool _fim;

        // estado da rolagem (sob _trava)
        IntPtr _alvo;
        Native.POINT _pt;
        int _teclas;
        double _destino, _pos;
        int _enviado;
        bool _andando;
        readonly Stopwatch _relogio = new();
        double _ultimoMs;

        // explorer.exe por número de processo (relido a cada minuto: o Explorador pode ter reiniciado)
        readonly Dictionary<uint, bool> _ehExplorer = new();
        long _cacheDesde = Environment.TickCount64;

        static readonly HashSet<string> Xaml = new(StringComparer.Ordinal)
        {
            "Windows.UI.Input.InputSite.WindowClass", "InputSiteWindowClass", "Microsoft.UI.Content.DesktopChildSiteBridge",
            "Windows.UI.Composition.DesktopWindowContentBridge", "Microsoft.UI.Content.ContentWindowSiteBridge",
        };
        static readonly HashSet<string> Ignorar = new(StringComparer.Ordinal)
        {
            "ComboLBox", "#32768", "Edit", "ComboBox", "ComboBoxEx32", "ToolbarWindow32", "ReBarWindow32", "Breadcrumb Parent",
            "Address Band Root", "msctls_progress32", "UniversalSearchBand", "tooltips_class32", "SysHeader32", "ScrollBar",
        };

        public Motor(Opcoes op)
        {
            _op = op;
            _proc = Gancho;
            _linhaAnima = new Thread(Animar) { IsBackground = true, Name = "Utilo.ScrollSuave.Anima", Priority = ThreadPriority.AboveNormal };
            _linhaAnima.Start();
            _linhaGancho = new WorkerThread("Utilo.ScrollSuave.Gancho");
            _linhaGancho.Invoke(() =>
            {
                _gancho = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _proc, Native.GetModuleHandle(null), 0);
                if (_gancho == IntPtr.Zero) Shell.Log("gancho do mouse falhou: " + Marshal.GetLastWin32Error());
            });
        }

        public void Atualizar(Opcoes op) => _op = op;

        // ---------------- gancho (responde rápido, nunca espera) ----------------

        IntPtr Gancho(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0 && wParam.ToInt32() == Native.WM_MOUSEWHEEL)
            {
                try { if (Pegar(lParam)) return new IntPtr(1); }
                catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            }
            return Native.CallNextHookEx(_gancho, code, wParam, lParam);
        }

        /// <summary>Fica com este clique da roda? (só roda vertical, sem Alt/Shift, sobre o Explorador e no escopo ligado)</summary>
        bool Pegar(IntPtr lParam)
        {
            var info = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
            // rolagem enviada por outro programa (ou por nós mesmos): passa direto, nunca entra em laço
            if ((info.flags & (Native.LLMHF_INJECTED | Native.LLMHF_LOWER_IL_INJECTED)) != 0) return false;
            var op = _op;
            if (op == null) return false;
            // Alt e Shift + roda têm usos próprios (rolagem de lado em vários programas): ficam com o Windows
            if (Native.Apertada(Native.VK_MENU) || Native.Apertada(Native.VK_SHIFT)) return false;
            bool ctrl = Native.Apertada(Native.VK_CONTROL);
            if (ctrl && op.IgnorarCtrl) return false; // Ctrl + roda: o zoom dos ícones do Explorador
            // arrastando alguma coisa: não mexe
            if (Native.Apertada(Native.VK_LBUTTON) || Native.Apertada(Native.VK_RBUTTON) || Native.Apertada(Native.VK_MBUTTON)) return false;

            var h = Native.WindowFromPoint(info.pt);
            var sup = Classificar(h);
            bool pega = sup switch
            {
                Superficie.Lista => op.Lista,
                Superficie.Navegacao => op.Navegacao,
                Superficie.Painel => op.Paineis,
                _ => false,                         // fora do Explorador ou abas novas em XAML: rolagem do próprio Windows
            };
            if (!pega) return false;
            short delta = unchecked((short)(info.mouseData >> 16));
            if (delta == 0) return false;
            Somar(h, info.pt, delta * op.Distancia, ctrl ? 0x0008 /*MK_CONTROL*/ : 0);
            return true;
        }

        Superficie Classificar(IntPtr h)
        {
            if (h == IntPtr.Zero) return Superficie.Fora;
            var raiz = Native.GetAncestor(h, Native.GA_ROOT);
            if (raiz == IntPtr.Zero || Native.Classe(raiz) != "CabinetWClass") return Superficie.Fora;
            Native.GetWindowThreadProcessId(raiz, out uint pid);
            if (!EhExplorer(pid)) return Superficie.Fora;
            string cls = Native.Classe(h);
            if (Ignorar.Contains(cls)) return Superficie.Fora;
            bool defView = false, arvore = cls == "SysTreeView32";
            int n = 0;
            for (var p = h; p != IntPtr.Zero && p != raiz && n < 16; p = Native.GetParent(p), n++)
            {
                string c = p == h ? cls : Native.Classe(p);
                if (Xaml.Contains(c)) return Superficie.Nativa;   // Início, Galeria e outras partes em XAML: já rolam suave sozinhas
                if (c == "SHELLDLL_DefView") defView = true;
                else if (c == "SysTreeView32") arvore = true;
            }
            if (arvore) return Superficie.Navegacao;
            if (defView && cls == "DirectUIHWND") return Superficie.Lista;
            return Superficie.Painel;                             // painel de visualização ou de detalhes
        }

        bool EhExplorer(uint pid)
        {
            long agora = Environment.TickCount64;
            if (agora - _cacheDesde > 60_000) { _ehExplorer.Clear(); _cacheDesde = agora; }
            if (_ehExplorer.TryGetValue(pid, out bool sim)) return sim;
            sim = string.Equals(Native.Processo(pid), "explorer.exe", StringComparison.OrdinalIgnoreCase);
            if (_ehExplorer.Count > 64) _ehExplorer.Clear();
            _ehExplorer[pid] = sim;
            return sim;
        }

        // ---------------- rolagem ----------------

        void Somar(IntPtr alvo, Native.POINT pt, double d, int teclas)
        {
            lock (_trava)
            {
                if (alvo != _alvo || !_andando)
                {
                    // outra lista: a anterior termina o que faltava de uma vez e a nova começa do zero
                    if (_andando) Enviar((int)Math.Round(_destino) - _enviado);
                    _alvo = alvo; _destino = _pos = 0; _enviado = 0;
                }
                _pt = pt; _teclas = teclas;
                // virou o sentido: para na hora e vai para o outro lado (sem "elástico")
                double falta = _destino - _pos;
                if (falta != 0 && Math.Sign(falta) != Math.Sign(d)) _destino = _pos;
                _destino += d;
                if (!_andando)
                {
                    _andando = true;
                    _relogio.Restart(); _ultimoMs = 0;
                    // responde já neste clique: ~30% do caminho, como nas telas do Utilo
                    _pos += (_destino - _pos) * 0.3;
                    EnviarAte(_pos);
                    _acordar.Set();
                }
            }
        }

        void Animar()
        {
            IntPtr timer = CriarTimer();
            try
            {
                while (!_fim)
                {
                    _acordar.WaitOne();
                    while (!_fim)
                    {
                        Esperar(timer, 8);
                        bool continua;
                        try { continua = Passo(); }
                        catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); lock (_trava) _andando = false; continua = false; }
                        if (!continua) break;
                    }
                }
            }
            finally { if (timer != IntPtr.Zero) CloseHandle(timer); }
        }

        bool Passo()
        {
            lock (_trava)
            {
                if (!_andando) return false;
                if (!Native.IsWindow(_alvo)) { _andando = false; return false; }   // a janela fechou ou o Explorador reiniciou
                double agora = _relogio.Elapsed.TotalMilliseconds;
                double dt = Math.Min(50, Math.Max(1, agora - _ultimoMs));
                _ultimoMs = agora;
                double falta = _destino - _pos;
                if (Math.Abs(falta) < 0.5)
                {
                    _pos = _destino;
                    EnviarAte(_pos);
                    _andando = false;
                    return false;
                }
                _pos += falta * (1 - Math.Exp(-dt / Math.Max(10, _op?.Inercia ?? 55)));
                EnviarAte(_pos);
                return true;
            }
        }

        void EnviarAte(double pos)
        {
            int alvo = (int)Math.Round(pos);
            int d = alvo - _enviado;
            if (d == 0) return;
            _enviado = alvo;
            Enviar(d);
        }

        void Enviar(int d)
        {
            if (d == 0 || _alvo == IntPtr.Zero) return;
            d = Math.Clamp(d, short.MinValue, short.MaxValue);
            var w = new IntPtr((long)(((uint)(ushort)(short)d << 16) | (uint)(ushort)_teclas));
            var l = new IntPtr((long)(((uint)(ushort)(short)_pt.Y << 16) | (uint)(ushort)(short)_pt.X));
            Native.PostMessage(_alvo, Native.WM_MOUSEWHEEL, w, l);
        }

        // relógio fino do Windows (8 ms de verdade, sem mexer na resolução do sistema); sem ele, Sleep
        static IntPtr CriarTimer() => CreateWaitableTimerExW(IntPtr.Zero, null, 0x2 /*HIGH_RESOLUTION*/, 0x1F0003 /*TIMER_ALL_ACCESS*/);

        static void Esperar(IntPtr timer, int ms)
        {
            if (timer != IntPtr.Zero)
            {
                long due = -ms * 10_000L;
                if (SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) { WaitForSingleObject(timer, 100); return; }
            }
            Thread.Sleep(ms);
        }

        public void Dispose()
        {
            try { _linhaGancho.Invoke(() => { if (_gancho != IntPtr.Zero) { Native.UnhookWindowsHookEx(_gancho); _gancho = IntPtr.Zero; } }); }
            catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            _linhaGancho.Dispose();
            _fim = true;
            _acordar.Set();
            lock (_trava) _andando = false;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerExW(IntPtr attr, string name, uint flags, uint access);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr h, ref long due, int period, IntPtr fn, IntPtr arg, bool resume);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    }
}
