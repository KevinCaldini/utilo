using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Input;
using System.Windows.Threading;

namespace Utilo.Addons
{
    /// <summary>
    /// Gancho de teclado de baixo nível (WH_KEYBOARD_LL) numa thread só dele, ligado apenas quando precisa:
    ///
    /// - Atalhos com a tecla Windows (como Win + U): o próprio Windows é dono deles e o RegisterHotKey falha (ou
    ///   perde para o Explorer). O gancho vê a combinação antes do Windows, engole a tecla (o Windows não abre a
    ///   Acessibilidade) e manda um WM_HOTKEY para a janela de quem registrou, como se fosse um atalho comum.
    /// - Gravação de atalho: enquanto uma caixa de atalho está esperando, todas as combinações chegam aqui primeiro
    ///   (inclusive Win + letra, que nunca chegariam na janela) e são engolidas.
    ///
    /// O retorno do gancho é O(1), sem alocação, sem disco e sem chamar a interface: só lê a tabela (trocada inteira
    /// por quem registra), compara e posta uma mensagem. Ao soltar a tecla Windows depois de uma combinação engolida,
    /// uma tecla "muda" (VK 0xE8, sem uso) é injetada logo em seguida, ainda com o Win apertado, para o Iniciar não
    /// abrir ao soltar; nada fica preso.
    /// Nunca engole Ctrl + Alt + Del nem Win + L.
    /// </summary>
    static class Teclado
    {
        sealed class Tabela
        {
            public readonly int[] Ids, Mods, Vks;
            public readonly IntPtr[] Alvos;
            public readonly bool[] Usa = new bool[256];
            public Tabela(int n) { Ids = new int[n]; Mods = new int[n]; Vks = new int[n]; Alvos = new IntPtr[n]; }
        }

        static readonly object _lock = new();
        static volatile Tabela _tab = new(0);
        static Thread _thread;
        static uint _tid;
        static IntPtr _hook;
        static readonly HookProc _proc = Callback;
        static readonly bool[] _engolida = new bool[256];
        static readonly INPUT[] _mascara = new INPUT[2];

        // gravação (lida pela interface num timer)
        static volatile bool _gravando;
        static volatile int _gMods, _gVk, _gSeq;
        static volatile bool _gEsc;

        public const int Win = 8;

        /// <summary>Combinações que nunca podem ser usadas nem engolidas. null: pode.</summary>
        public static string Proibido(int mods, int vk)
        {
            if ((mods & Win) != 0 && vk == 0x4C) return "Win + L é do Windows (bloquear o PC) e não pode ser usado.";
            if ((mods & 3) == 3 && vk == 0x2E) return "Ctrl + Alt + Delete é do Windows e não pode ser usado.";
            return null;
        }

        /// <summary>Liga (ou troca) um atalho pelo gancho: ao apertar, posta WM_HOTKEY(id) para "alvo".</summary>
        public static void Definir(int id, int mods, int vk, IntPtr alvo)
        {
            lock (_lock)
            {
                var t = _tab;
                int n = 0;
                for (int i = 0; i < t.Ids.Length; i++) if (t.Ids[i] != id) n++;
                var nova = new Tabela(n + 1);
                int k = 0;
                for (int i = 0; i < t.Ids.Length; i++)
                    if (t.Ids[i] != id) { nova.Ids[k] = t.Ids[i]; nova.Mods[k] = t.Mods[i]; nova.Vks[k] = t.Vks[i]; nova.Alvos[k] = t.Alvos[i]; nova.Usa[t.Vks[i] & 255] = true; k++; }
                nova.Ids[k] = id; nova.Mods[k] = mods & 15; nova.Vks[k] = vk; nova.Alvos[k] = alvo; nova.Usa[vk & 255] = true;
                _tab = nova;
                Conferir();
            }
        }

        /// <summary>Tira um atalho do gancho (sem nenhum atalho e sem gravação, o gancho é desligado).</summary>
        public static void Remover(int id) => Filtrar(i => _tab.Ids[i] == id);

        /// <summary>Tira todos os atalhos de uma janela.</summary>
        public static void RemoverDe(IntPtr alvo) => Filtrar(i => _tab.Alvos[i] == alvo);

        static void Filtrar(Func<int, bool> sai)
        {
            lock (_lock)
            {
                var t = _tab;
                int n = 0;
                for (int i = 0; i < t.Ids.Length; i++) if (!sai(i)) n++;
                if (n == t.Ids.Length) return;
                var nova = new Tabela(n);
                int k = 0;
                for (int i = 0; i < t.Ids.Length; i++)
                    if (!sai(i)) { nova.Ids[k] = t.Ids[i]; nova.Mods[k] = t.Mods[i]; nova.Vks[k] = t.Vks[i]; nova.Alvos[k] = t.Alvos[i]; nova.Usa[t.Vks[i] & 255] = true; k++; }
                _tab = nova;
                Conferir();
            }
        }

        internal static void Gravar(bool ligar)
        {
            lock (_lock)
            {
                _gEsc = false; _gVk = 0; _gMods = 0;
                _gravando = ligar;
                Conferir();
            }
        }

        internal static int Seq => _gSeq;
        internal static int GMods => _gMods;
        internal static int GVk => _gVk;
        internal static bool GEsc => _gEsc;

        /// <summary>Liga a thread do gancho quando há o que vigiar; desliga (e solta o gancho) quando não há.</summary>
        static void Conferir()
        {
            bool precisa = _gravando || _tab.Ids.Length > 0;
            if (precisa && _thread == null)
            {
                using var pronto = new ManualResetEventSlim();
                _thread = new Thread(() => Laco(pronto)) { IsBackground = true, Name = "Utilo.Teclado", Priority = ThreadPriority.AboveNormal };
                _thread.Start();
                pronto.Wait(2000);
            }
            else if (!precisa && _thread != null)
            {
                PostThreadMessage(_tid, 0x0012 /*WM_QUIT*/, IntPtr.Zero, IntPtr.Zero);
                _thread.Join(1000);
                _thread = null; _tid = 0;
            }
        }

        static void Laco(ManualResetEventSlim pronto)
        {
            _tid = GetCurrentThreadId();
            PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // cria a fila de mensagens antes de avisar que está pronto
            _hook = SetWindowsHookEx(13 /*WH_KEYBOARD_LL*/, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) RegistroDisco.Escrever("teclado", "gancho de teclado recusado: " + Marshal.GetLastWin32Error());
            pronto.Set();
            while (GetMessage(out var m, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref m); DispatchMessage(ref m); }
            if (_hook != IntPtr.Zero) { UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
            Array.Clear(_engolida);
        }

        /// <summary>A tecla está apertada agora, também quando o gancho a engoliu (o Windows não soube dela).</summary>
        public static bool Apertada(int vk) => _engolida[vk & 255] || GetAsyncKeyState(vk) < 0;

        static int Mods()
        {
            int m = 0;
            if (GetAsyncKeyState(0x12) < 0) m |= 1;
            if (GetAsyncKeyState(0x11) < 0) m |= 2;
            if (GetAsyncKeyState(0x10) < 0) m |= 4;
            if (GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0) m |= Win;
            return m;
        }

        static int Bit(int mods, int bit, bool up) => up ? mods & ~bit : mods | bit;

        static bool Modificador(int vk) => vk is 0x10 or 0x11 or 0x12 or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5 or 0x5B or 0x5C;

        static IntPtr Callback(int code, IntPtr w, IntPtr l)
        {
            if (code < 0) return CallNextHookEx(IntPtr.Zero, code, w, l);
            int vk = Marshal.ReadInt32(l, 0) & 255;
            int flags = Marshal.ReadInt32(l, 8);
            if ((flags & 0x10) != 0) return CallNextHookEx(IntPtr.Zero, code, w, l); // injetada (inclusive a nossa)
            bool up = (flags & 0x80) != 0;

            if (vk is 0x5B or 0x5C)
            {
                if (_gravando) { _gMods = Bit(Mods(), Win, up); _gSeq++; }
                return CallNextHookEx(IntPtr.Zero, code, w, l);
            }
            if (Modificador(vk))
            {
                // o estado lido aqui ainda é o de antes desta tecla: acerta o bit dela
                if (_gravando) { _gMods = Bit(Mods(), vk is 0x12 or 0xA4 or 0xA5 ? 1 : vk is 0x11 or 0xA2 or 0xA3 ? 2 : 4, up); _gSeq++; }
                return CallNextHookEx(IntPtr.Zero, code, w, l);
            }
            if (up)
            {
                if (_engolida[vk]) { _engolida[vk] = false; return new IntPtr(1); }
                return CallNextHookEx(IntPtr.Zero, code, w, l);
            }

            int mods = Mods();
            if (((mods & Win) != 0 && vk == 0x4C) || ((mods & 3) == 3 && vk == 0x2E)) return CallNextHookEx(IntPtr.Zero, code, w, l);

            if (_gravando)
            {
                if (vk == 0x1B && mods == 0) _gEsc = true;
                else { _gMods = mods; _gVk = vk; }
                _gSeq++;
                _engolida[vk] = true;
                if ((mods & Win) != 0) Mascara();
                return new IntPtr(1);
            }

            var t = _tab;
            if (t.Usa[vk])
                for (int i = 0; i < t.Vks.Length; i++)
                    if (t.Vks[i] == vk && t.Mods[i] == mods)
                    {
                        PostMessage(t.Alvos[i], 0x0312 /*WM_HOTKEY*/, new IntPtr(t.Ids[i]), IntPtr.Zero);
                        _engolida[vk] = true;
                        // a tecla muda já agora, com o Win ainda apertado: soltar o Win não abre o Iniciar, e o Utilo
                        // passa a ser "quem recebeu a última tecla" (o Windows deixa o menu rápido vir para a frente)
                        if ((mods & Win) != 0) Mascara();
                        return new IntPtr(1);
                    }
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        }

        static void Mascara()
        {
            _mascara[0].Type = 1; _mascara[0].Vk = 0xE8; _mascara[0].Flags = 0;
            _mascara[1].Type = 1; _mascara[1].Vk = 0xE8; _mascara[1].Flags = 2 /*KEYUP*/;
            SendInput(2, _mascara, Marshal.SizeOf<INPUT>());
        }

        /// <summary>Texto de uma combinação: "Win + U", "Ctrl + Shift + K".</summary>
        public static string Texto(int mods, int vk)
        {
            var sb = new System.Text.StringBuilder();
            if ((mods & Win) != 0) sb.Append("Win + ");
            if ((mods & 2) != 0) sb.Append("Ctrl + ");
            if ((mods & 1) != 0) sb.Append("Alt + ");
            if ((mods & 4) != 0) sb.Append("Shift + ");
            if (vk != 0) sb.Append(NomeTecla(vk));
            return sb.ToString();
        }

        public static string NomeTecla(int vk)
        {
            var key = KeyInterop.KeyFromVirtualKey(vk);
            return key switch
            {
                Key.Space => "Espaço",
                Key.Return => "Enter",
                Key.Back => "Backspace",
                Key.Delete => "Delete",
                Key.Insert => "Insert",
                Key.Home => "Home",
                Key.End => "End",
                Key.PageUp => "Page Up",
                Key.PageDown => "Page Down",
                Key.Left => "Seta esquerda",
                Key.Right => "Seta direita",
                Key.Up => "Seta acima",
                Key.Down => "Seta abaixo",
                Key.Tab => "Tab",
                Key.OemComma => ",",
                Key.OemPeriod => ".",
                Key.OemMinus => "-",
                Key.OemPlus => "=",
                >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
                >= Key.NumPad0 and <= Key.NumPad9 => "Num " + (int)(key - Key.NumPad0),
                _ => key.ToString(),
            };
        }

        delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Explicit, Size = 40)]
        struct INPUT
        {
            [FieldOffset(0)] public int Type;
            [FieldOffset(8)] public ushort Vk;
            [FieldOffset(10)] public ushort Scan;
            [FieldOffset(12)] public uint Flags;
            [FieldOffset(16)] public uint Time;
            [FieldOffset(24)] public IntPtr Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr Hwnd; public uint Message; public IntPtr W, L; public uint Time; public int X, Y; }

        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint tid, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m, IntPtr h, uint min, uint max, uint remove);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    }

    /// <summary>
    /// Uma caixa de atalho gravando: liga o gancho de gravação e mostra ao vivo o que está apertado ("Ctrl + Shift +
    /// ...") e a combinação final. Esc cancela (volta ao atalho salvo); quem usa cancela também no clique fora e
    /// quando a janela fecha. Só uma gravação por vez.
    /// </summary>
    sealed class Gravador
    {
        /// <summary>O texto enquanto nenhuma tecla está apertada.</summary>
        public const string Pedido = "Pressione o atalho... (Esc cancela)";
        static Gravador _atual;
        readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        readonly Action<string> _mostrar;
        readonly Action<int, int> _pronto;
        readonly Action _cancelou;
        int _seq;

        public static bool Ativo => _atual != null;

        Gravador(Action<string> mostrar, Action<int, int> pronto, Action cancelou)
        {
            _mostrar = mostrar; _pronto = pronto; _cancelou = cancelou;
            _timer.Tick += (_, __) => Ler();
        }

        /// <summary>Começa a gravar. mostrar: o texto ao vivo; pronto: (mods, vk) da combinação; cancelou: Esc ou Parar.</summary>
        public static void Iniciar(Action<string> mostrar, Action<int, int> pronto, Action cancelou)
        {
            _atual?.Fim(true);
            var g = new Gravador(mostrar, pronto, cancelou);
            _atual = g;
            Teclado.Gravar(true);
            g._seq = Teclado.Seq;
            g._timer.Start();
            mostrar(Pedido);
        }

        /// <summary>Cancela a gravação em andamento (clique fora, janela fechou).</summary>
        public static void Parar() => _atual?.Fim(true);

        void Ler()
        {
            int s = Teclado.Seq;
            if (s == _seq) return;
            _seq = s;
            if (Teclado.GEsc) { Fim(true); return; }
            int vk = Teclado.GVk, mods = Teclado.GMods;
            if (vk != 0) { Fim(false); _pronto(mods, vk); return; }
            _mostrar(mods == 0 ? Pedido : Teclado.Texto(mods, 0) + "...");
        }

        void Fim(bool cancelou)
        {
            if (_atual != this) return;
            _atual = null;
            _timer.Stop();
            Teclado.Gravar(false);
            if (cancelou) _cancelou();
        }
    }
}
