using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace Utilo.Addons.ScrollSuave
{
    /// <summary>Onde a roda girou dentro do Explorador.</summary>
    enum Superficie { Fora, Lista, Navegacao, Painel, Nativa }

    /// <summary>
    /// Rolagem suave no Explorador sem entrar no processo dele: um gancho de baixo nível do mouse (só enquanto a extensão
    /// está ligada) pega a roda girando sobre uma janela do Explorador (CabinetWClass do explorer.exe) e, em vez do salto
    /// de 3 linhas, leva a lista até o mesmo lugar deslizando, com a curva das telas do Utilo (SmoothWheel: ~30% do
    /// caminho já no clique e aproximação exponencial). A lista anda por pixels pela Automação da Interface
    /// (<see cref="Rolador"/>); nada é instalado no Windows nem no Explorador e nada precisa reiniciar.
    ///
    /// Nunca engole a roda sem ter um caminho que funciona: a primeira rolagem numa lista nova passa direto para o
    /// Windows enquanto a linha da animação procura o contêiner que rola; só depois de achado as próximas são suaves.
    /// Se a lista não aceitar (ou parar de aceitar), volta a rolagem do Windows e o que faltava é entregue de uma vez.
    ///
    /// Duas linhas próprias: a do gancho (responde ao Windows na hora, nunca espera nem chama outro programa) e a da
    /// animação, que dorme num evento e só acorda enquanto há rolagem andando (parada: zero quadros, zero processador).
    /// </summary>
    sealed class Motor : IDisposable
    {
        /// <summary>Cópia imutável das opções (a linha do gancho lê sem trava).</summary>
        public sealed record Opcoes(bool Lista, bool Navegacao, bool Paineis, double Distancia, double Inercia, bool Acelerar, double GanhoMax, bool FotoLateral);

        enum Estado { Sondando, Suave, Nativo }

        /// <summary>Uma janela do Explorador debaixo do mouse e o que se sabe dela.</summary>
        sealed class Alvo
        {
            public IntPtr Hwnd, Raiz;
            public Superficie Sup;
            public Estado Estado = Estado.Sondando;
            public Rolador Rolador;
            public double PxPorClique = 48;
            public bool Conferido;
        }

        volatile Opcoes _op;
        readonly WorkerThread _linhaGancho;
        readonly Thread _linhaAnima;
        readonly AutoResetEvent _acordar = new(false);
        readonly object _trava = new();
        readonly Native.HookProc _proc;   // guardado no campo: o coletor de lixo nunca solta o gancho
        IntPtr _gancho;
        volatile bool _fim;

        // estado (sob _trava)
        readonly Dictionary<IntPtr, Alvo> _alvos = new();
        readonly Queue<(Alvo alvo, Native.POINT pt)> _sondar = new();
        Alvo _atual;
        double _destino, _pos;
        bool _andando, _novoGiro;
        readonly Stopwatch _relogio = new();
        double _ultimoMs;

        // aceleração (sob _trava): tempo e sentido do último clique e o ganho atual (1 = distância normal)
        long _ultimoClique;
        int _ultimoSentido;
        double _ganho = 1;

        /// <summary>Intervalo entre cliques: acima disto o ganho volta a 1 (pausa); abaixo de Rapido, ganho máximo.</summary>
        const double Lento = 200, Rapido = 35, Pausa = 280;

        // explorer.exe por número de processo (relido a cada minuto: o Explorador pode ter reiniciado)
        readonly Dictionary<uint, bool> _ehExplorer = new();
        long _cacheDesde = Environment.TickCount64;

        // diagnóstico (registro limitado: cada assinatura uma vez, no máximo 40 linhas por sessão do motor)
        readonly HashSet<string> _visto = new();
        int _linhasLog;
        bool _primeiroGiro;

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
            _linhaAnima.SetApartmentState(ApartmentState.MTA);   // a Automação da Interface quer MTA fora da linha da tela
            _linhaAnima.Start();
            _linhaGancho = new WorkerThread("Utilo.ScrollSuave.Gancho");   // tem fila de mensagens própria (Dispatcher.Run)
            _linhaGancho.Invoke(() =>
            {
                _gancho = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _proc, Native.GetModuleHandle(null), 0);
                if (_gancho == IntPtr.Zero) Shell.Log("gancho do mouse falhou: erro " + Marshal.GetLastWin32Error());
                else Shell.Log("gancho do mouse instalado (agora, sem reiniciar nada); entrega: Automação da Interface");
            });
        }

        public void Atualizar(Opcoes op)
        {
            var antes = _op;
            _op = op;
            // trocou o jeito do painel lateral: as árvores já conhecidas são procuradas de novo na próxima rolagem
            if (antes != null && antes.FotoLateral != op.FotoLateral) lock (_trava) { _alvos.Clear(); _andando = false; }
        }

        Foto _foto;
        /// <summary>A janela de foto do painel lateral, criada só na primeira vez que precisa (linha da animação).</summary>
        Foto PegarFoto()
        {
            if (_fim) return null;
            if (_foto == null)
            {
                try { _foto = new Foto(); }
                catch (Exception ex) when (ex is InvalidOperationException or ExternalException) { global::Utilo.Addons.Falha.Registrar(ex); return null; }
                if (!_foto.Ok) Log(null, "janela de foto não abriu: painel lateral fica linha a linha");
            }
            return _foto;
        }

        void Log(string chave, string msg)
        {
            lock (_visto)
            {
                if (_linhasLog >= 40) return;
                if (chave != null && !_visto.Add(chave)) return;
                _linhasLog++;
            }
            Shell.Log(msg);
        }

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
            // rolagem enviada por outro programa: passa direto, nunca entra em laço
            if ((info.flags & (Native.LLMHF_INJECTED | Native.LLMHF_LOWER_IL_INJECTED)) != 0) return false;
            var op = _op;
            if (op == null) return false;
            if (!_primeiroGiro) { _primeiroGiro = true; Log(null, "gancho recebeu a primeira rolagem da roda"); }
            // Alt e Shift + roda têm usos próprios (rolagem de lado em vários programas): ficam com o Windows
            if (Native.Apertada(Native.VK_MENU) || Native.Apertada(Native.VK_SHIFT)) return false;
            if (Native.Apertada(Native.VK_CONTROL)) return false;   // Ctrl + roda: o zoom dos ícones do Explorador
            // arrastando alguma coisa: não mexe
            if (Native.Apertada(Native.VK_LBUTTON) || Native.Apertada(Native.VK_RBUTTON) || Native.Apertada(Native.VK_MBUTTON)) return false;

            var h = Native.WindowFromPoint(info.pt);
            var sup = Classificar(h, out IntPtr raiz);
            bool pega = sup switch
            {
                Superficie.Lista => op.Lista,
                Superficie.Navegacao => op.Navegacao,
                Superficie.Painel => op.Paineis,
                _ => false,                         // fora do Explorador ou partes em XAML: rolagem do próprio Windows
            };
            if (!pega) return false;
            short delta = unchecked((short)((info.mouseData >> 16) & 0xFFFF));
            if (delta == 0) return false;

            lock (_trava)
            {
                if (!_alvos.TryGetValue(h, out var a))
                {
                    // lista nova: esta rolagem fica com o Windows; a linha da animação procura o contêiner que rola
                    if (_alvos.Count > 32) Limpar();
                    a = new Alvo { Hwnd = h, Raiz = raiz, Sup = sup };
                    _alvos[h] = a;
                    _sondar.Enqueue((a, info.pt));
                    _acordar.Set();
                    return false;
                }
                if (a.Estado != Estado.Suave) return false;
                Somar(a, delta / 120.0 * a.PxPorClique * op.Distancia, op);
                return true;
            }
        }

        void Limpar()
        {
            var mortos = new List<IntPtr>();
            foreach (var kv in _alvos) if (!Native.IsWindow(kv.Key)) mortos.Add(kv.Key);
            foreach (var k in mortos) _alvos.Remove(k);
            if (_alvos.Count > 32) _alvos.Clear();
        }

        Superficie Classificar(IntPtr h, out IntPtr raiz)
        {
            raiz = IntPtr.Zero;
            if (h == IntPtr.Zero) return Superficie.Fora;
            raiz = Native.GetAncestor(h, Native.GA_ROOT);
            if (raiz == IntPtr.Zero) return Superficie.Fora;
            string rc = Native.Classe(raiz);
            Native.GetWindowThreadProcessId(raiz, out uint pid);
            bool explorer = EhExplorer(pid);
            string cls = Native.Classe(h);
            if (!explorer || rc != "CabinetWClass")
            {
                // registra uma vez cada janela do explorer.exe que não é a do Explorador (barra, área de trabalho...)
                if (explorer) Log("fora|" + rc + "|" + cls, $"fora do escopo: raiz {rc}, sob o mouse {cls}");
                return Superficie.Fora;
            }
            Superficie s;
            string cadeia = cls;
            if (Ignorar.Contains(cls)) s = Superficie.Fora;
            else
            {
                bool defView = false, arvore = cls == "SysTreeView32", xaml = false;
                int n = 0;
                for (var p = h; p != IntPtr.Zero && p != raiz && n < 16; p = Native.GetParent(p), n++)
                {
                    string c = p == h ? cls : Native.Classe(p);
                    if (p != h) cadeia += " < " + c;
                    if (Xaml.Contains(c)) xaml = true;
                    if (c == "SHELLDLL_DefView") defView = true;
                    else if (c == "SysTreeView32") arvore = true;
                }
                s = xaml ? Superficie.Nativa                   // Início, Galeria e outras partes em XAML: já rolam suave sozinhas
                  : arvore ? Superficie.Navegacao
                  : defView ? Superficie.Lista                 // lista de arquivos (DirectUIHWND dentro do SHELLDLL_DefView)
                  : Superficie.Painel;                         // painel de visualização ou de detalhes
            }
            Log("cls|" + cadeia, $"Explorador: {cadeia} < CabinetWClass -> {s}");
            return s;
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

        /// <summary>
        /// Soma um clique ao giro (sob _trava, na linha do gancho: só contas, quem mexe na lista é a animação).
        ///
        /// Aceleração: cliques seguidos no mesmo sentido e na mesma lista aumentam a distância de cada clique.
        ///   intervalo ≥ 200 ms → 1×; 200 → 35 ms → sobe numa curva suave (smoothstep) até o máximo da sensação
        ///   (Sutil 2,5×, Padrão 3×, Muito suave 3,5×, vezes a intensidade; nunca acima de 4×). O ganho vai até esse
        ///   alvo pela metade a cada clique, então precisa de uma sequência rápida para subir (sem saltos), e desce do
        ///   mesmo jeito quando o giro desacelera. Volta a 1× na hora ao virar o sentido, trocar de lista ou pausar
        ///   mais de 280 ms. O que falta andar nunca passa de 12 cliques normais (um giro frenético não dispara).
        /// </summary>
        void Somar(Alvo a, double d, Opcoes op)
        {
            long agora = Stopwatch.GetTimestamp();
            double gap = _ultimoClique == 0 ? double.MaxValue : (agora - _ultimoClique) * 1000.0 / Stopwatch.Frequency;
            int sentido = Math.Sign(d);
            bool seguido = a == _atual && sentido == _ultimoSentido && gap < Pausa;
            _ultimoClique = agora; _ultimoSentido = sentido;
            if (!seguido || !op.Acelerar) _ganho = 1;
            else
            {
                double t = Math.Clamp((Lento - gap) / (Lento - Rapido), 0, 1);
                double alvo = 1 + (op.GanhoMax - 1) * t * t * (3 - 2 * t);
                _ganho += (alvo - _ganho) * 0.5;
            }
            d *= _ganho;

            if (a != _atual || !_andando)
            {
                // outra lista: a anterior para onde está e a nova começa do zero
                _atual = a; _destino = _pos = 0; _novoGiro = true;
            }
            // virou o sentido: para na hora e vai para o outro lado (sem "elástico")
            double falta = _destino - _pos;
            if (falta != 0 && Math.Sign(falta) != Math.Sign(d)) _destino = _pos;
            _destino += d;
            double teto = Math.Abs(a.PxPorClique * op.Distancia) * 12;
            if (Math.Abs(_destino - _pos) > teto) _destino = _pos + Math.Sign(_destino - _pos) * teto;
            if (!_andando)
            {
                _andando = true;
                _relogio.Restart(); _ultimoMs = 0;
                // responde já neste clique: ~30% do caminho, como nas telas do Utilo
                _pos += (_destino - _pos) * 0.3;
            }
            _acordar.Set();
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
                        Sondar();
                        bool continua;
                        try { continua = Passo(); }
                        catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); lock (_trava) _andando = false; continua = false; }
                        if (!continua) break;
                        Esperar(timer, 8);
                    }
                }
            }
            finally
            {
                if (timer != IntPtr.Zero) CloseHandle(timer);
                // a janela de foto é usada só nesta linha: some junto com ela
                try { _foto?.Dispose(); } catch (Exception ex) when (ex is InvalidOperationException or ExternalException) { global::Utilo.Addons.Falha.Registrar(ex); }
                _foto = null;
            }
        }

        /// <summary>Procura o contêiner que rola das listas novas (fora da trava: a Automação pode demorar).</summary>
        void Sondar()
        {
            while (true)
            {
                (Alvo a, Native.POINT pt) item;
                lock (_trava) { if (_sondar.Count == 0) return; item = _sondar.Dequeue(); }
                var a = item.a;
                Rolador r = null; string motivo;
                int linhas = Native.LinhasPorClique();
                try
                {
                    // painel de navegação: a árvore do Windows só anda em linhas inteiras, então vai linha a linha
                    if (a.Sup != Superficie.Navegacao) r = RoladorUia.Achar(item.pt, a.Raiz, out motivo);
                    else if (_op?.FotoLateral == true) r = (Rolador)RoladorFoto.Criar(a.Hwnd, linhas, PegarFoto, out motivo) ?? RoladorLinhas.Criar(a.Hwnd, linhas, out motivo);
                    else r = RoladorLinhas.Criar(a.Hwnd, linhas, out motivo);
                }
                catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or COMException)
                { motivo = ex.GetType().Name + ": " + ex.Message; }
                double escala = Math.Max(1, Native.GetDpiForWindow(a.Hwnd)) / 96.0;
                // mesma conta da SmoothWheel: 16 px por linha, nas linhas por clique do Windows, na escala do monitor
                double px = r != null && r.PxPorClique > 0 ? r.PxPorClique : 16 * linhas * escala;
                lock (_trava)
                {
                    a.Rolador = r;
                    a.PxPorClique = px;
                    a.Estado = r != null ? Estado.Suave : Estado.Nativo;
                    a.Conferido = r != null && !r.Conferir;
                }
                Log(null, r != null
                    ? $"lista {Native.Classe(a.Hwnd)} 0x{a.Hwnd.ToInt64():X}: suave por {r.Nome} ({px:0} px por clique)"
                    : $"lista {Native.Classe(a.Hwnd)} 0x{a.Hwnd.ToInt64():X}: fica com a rolagem do Windows ({motivo})");
            }
        }

        bool Passo()
        {
            Alvo a; double pos; bool novo;
            lock (_trava)
            {
                if (!_andando) return false;
                a = _atual;
                if (a == null || !Native.IsWindow(a.Hwnd)) { _andando = false; return false; }   // a janela fechou
                double agora = _relogio.Elapsed.TotalMilliseconds;
                double dt = Math.Min(50, Math.Max(1, agora - _ultimoMs));
                _ultimoMs = agora;
                if (!_novoGiro)
                {
                    double falta = _destino - _pos;
                    if (Math.Abs(falta) < 0.5) { _pos = _destino; _andando = a.Rolador?.Pendente == true; }
                    else _pos += falta * (1 - Math.Exp(-dt / Tau(a)));
                }
                pos = _pos; novo = _novoGiro; _novoGiro = false;
                a.Rolador?.Ritmo(_destino - _pos, Tau(a));
            }

            var r = a.Rolador;
            if (r == null) return Desistir(a, "sem contêiner");
            try
            {
                string info = "";
                if (novo && !r.Comecar(out info))
                {
                    // não há o que rolar agora (pasta cabe inteira): termina o giro sem mexer
                    Log("cabe|" + a.Hwnd, $"lista 0x{a.Hwnd.ToInt64():X}: {info}");
                    lock (_trava) { _andando = false; }
                    r.Fim();
                    return false;
                }
                if (novo && info.Length > 0) Log("info|" + info, $"lista 0x{a.Hwnd.ToInt64():X}: {info}");
                bool livre = r.Ir(pos, out double pct);
                if (!a.Conferido && Math.Abs(pos) >= 1)
                {
                    // primeira vez nesta lista: confere se a posição pedida pegou mesmo
                    double lido = r.Atual();
                    a.Conferido = true;
                    if (Math.Abs(lido - pct) > 2) return Desistir(a, $"posição não pegou (pedido {pct:0.##}%, ficou {lido:0.##}%)");
                    Log(null, $"lista 0x{a.Hwnd.ToInt64():X}: conferido (pedido {pct:0.##}%, ficou {lido:0.##}%)");
                }
                if (!livre) lock (_trava) { _destino = _pos; }   // bateu no começo ou no fim: o resto do giro para aqui
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or COMException)
            {
                // a lista foi refeita (outra pasta, troca de exibição): procura de novo na próxima rolagem
                lock (_trava) { _alvos.Remove(a.Hwnd); }
                return Desistir(a, ex.GetType().Name);
            }
            bool segue;
            lock (_trava) segue = _andando;
            if (!segue) r.Fim();
            return segue;
        }

        /// <summary>
        /// Constante da freada. Na árvore, cada linha é um degrau de ~24 px: com a freada das listas, as 3 linhas de um
        /// clique devagar saíam em ~60 ms e pareciam um salto só; lá ela é o dobro, para as linhas virem espaçadas e
        /// o deslize interno de cada uma emendar no da próxima.
        /// </summary>
        double Tau(Alvo a) => Math.Max(10, _op?.Inercia ?? 55) * (a.Sup == Superficie.Navegacao ? 2.0 : 1.0);

        /// <summary>A lista não aceitou: devolve o que faltava como uma rolagem comum e deixa ela com o Windows.</summary>
        bool Desistir(Alvo a, string motivo)
        {
            double resto;
            lock (_trava)
            {
                resto = _destino - _pos;
                _andando = false;
                if (a.Estado == Estado.Suave && _alvos.ContainsKey(a.Hwnd)) a.Estado = Estado.Nativo;
            }
            a.Rolador?.Fim();
            Log(null, $"lista 0x{a.Hwnd.ToInt64():X}: volta para a rolagem do Windows ({motivo})");
            int cliques = (int)Math.Round(resto / Math.Max(1, a.PxPorClique) * 120);
            if (cliques != 0)
            {
                var w = new IntPtr((long)((uint)(ushort)(short)Math.Clamp(cliques, short.MinValue, short.MaxValue) << 16));
                Native.GetCursorPos(out var pt);
                var l = new IntPtr((long)(((uint)(ushort)(short)pt.Y << 16) | (uint)(ushort)(short)pt.X));
                Native.PostMessage(a.Hwnd, Native.WM_MOUSEWHEEL, w, l);
            }
            return false;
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
