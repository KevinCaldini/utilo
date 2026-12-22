using System;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// O que faz a Tela de Descanso aparecer: o PC parado (GetLastInputInfo a cada segundo, sem gancho de teclado ou mouse)
    /// e o atalho de teclado (RegisterHotKey; com a tecla Windows, pelo gancho de teclado, que pega antes do Windows).
    /// </summary>
    sealed class Gatilhos : IDisposable
    {
        const int HotId = 0x4D4C;
        readonly HwndSource _src;
        readonly DispatcherTimer _idle;
        bool _registered, _sessao;
        uint _armedAfter; // depois de sumir, só aparece sozinha de novo quando houver uso novo
        public static Gatilhos Current { get; private set; }
        /// <summary>O último problema do atalho (para mostrar nas configurações), ou null.</summary>
        public string Problema { get; private set; }

        public Gatilhos()
        {
            Current = this;
            _src = new HwndSource(new HwndSourceParameters("UtiloMesaLimpa") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
            _src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == 0x0312 && w.ToInt32() == HotId) { handled = true; Mesa.Alternar(); }
                else if (msg == 0x02B1 /*WM_WTSSESSION_CHANGE*/) Sessao(w.ToInt32());
                return IntPtr.Zero;
            });
            // bloqueio e desbloqueio do Windows (para recomeçar a contagem do tempo parado ao voltar)
            _sessao = NativeM.WTSRegisterSessionNotification(_src.Handle, 0 /*NOTIFY_FOR_THIS_SESSION*/);
            AppDomain.CurrentDomain.ProcessExit += (_, __) => Energia.Liberar();
            // a integração antiga pelo protetor de tela do Windows (1.1.0) não funcionava: devolve o de antes
            Protetor.Desfazer(Settings.Current);
            _idle = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _idle.Tick += (_, __) => Checar();
            Mesa.Fechou += () => { _armedAfter = LastInput(); Energia.Liberar(); };
            Aplicar();
        }

        /// <summary>Liga e desliga conforme as opções. Devolve o problema do atalho, se houver.</summary>
        public string Aplicar()
        {
            var c = Settings.Current;
            if (c.Ocioso) _armedAfter = LastInput();
            // a conferência de 1 s roda com o "PC parado" ou com o bloqueio ligado (o bloqueio vale também quando a
            // tela foi aberta pelo atalho)
            if (c.Ocioso || c.Bloqueio) { if (!_idle.IsEnabled) _idle.Start(); } else _idle.Stop();
            if (!c.Bloqueio) Energia.Liberar();
            if (!c.IgnorarVideo) _rep?.Esquecer();
            if (_registered) { NativeM.UnregisterHotKey(_src.Handle, HotId); _registered = false; }
            Teclado.RemoverDe(_src.Handle);
            Problema = null;
            if (c.AtalhoLigado)
            {
                Problema = Validar(c.Atalho);
                if (Problema == null && TryParse(c.Atalho, out int mods, out int vk))
                {
                    if ((mods & Teclado.Win) != 0) Teclado.Definir(HotId, mods, vk, _src.Handle);
                    else
                    {
                        _registered = NativeM.RegisterHotKey(_src.Handle, HotId, mods | 0x4000 /*NOREPEAT*/, vk);
                        if (!_registered) Problema = "Esse atalho já é usado por outro programa ou por outra extensão.";
                    }
                }
            }
            if (Problema != null) Shell.Log("atalho: " + Problema);
            return Problema;
        }

        /// <summary>Atalhos que não podemos usar.</summary>
        public static string Validar(string s)
        {
            if (!TryParse(s, out int mods, out int vk)) return "Escolha um atalho.";
            var proibido = Teclado.Proibido(mods, vk);
            if (proibido != null) return proibido;
            if ((mods & ~4) == 0) return "Use Ctrl, Alt ou Win junto com outra tecla.";
            if (mods == 1 && vk is 0x09 or 0x73 or 0x1B) return "Alt + Tab, Alt + F4 e Alt + Esc são do Windows.";
            if (mods == 2 && vk is 0x1B) return "Ctrl + Esc é do Windows.";
            if ((mods & 3) == 3 && vk == 0x2E) return "Ctrl + Alt + Delete é do Windows.";
            return null;
        }

        void Checar()
        {
            var c = Settings.Current;
            uint last = LastInput();
            uint idleMs = unchecked((uint)Environment.TickCount - last);
            if (Mesa.Visivel) { Bloqueio(c, idleMs); return; }
            if (!c.Ocioso) return;
            if (last != _armedAfter && _armedAfter != 0 && last < _armedAfter) _armedAfter = last;
            if (last == _armedAfter && _armedAfter != 0) return; // ainda o mesmo descanso de quando ela sumiu
            uint alvo = (uint)c.OciosoSegundos * 1000u;
            uint parado = Efetivo(c, idleMs, alvo);
            if (parado < alvo) return;
            if (c.RespeitarTelaCheia && NativeM.SHQueryUserNotificationState(out int q) == 0 && q is 2 or 3 or 4) return; // ocupado, jogo ou apresentação
            _armedAfter = last;
            Mesa.Mostrar(DateTime.Now - TimeSpan.FromMilliseconds(parado), false);
        }

        Reproducao _rep;

        /// <summary>
        /// O tempo parado que vale para aparecer ou bloquear sozinha. Com "Ignorar enquanto um vídeo estiver tocando":
        /// enquanto toca, zero; quando para, conta a partir do fim do vídeo (pausar um filme longo dá o tempo inteiro de
        /// novo, não bloqueia no segundo seguinte). A mídia só é conferida perto do tempo (5 s antes) e a cada 4 s.
        /// O Alt + L e o botão de mostrar não passam por aqui.
        /// </summary>
        uint Efetivo(Config c, uint idleMs, uint alvo)
        {
            if (!c.IgnorarVideo) return idleMs;
            if ((ulong)idleMs + 5000 < alvo) return idleMs; // ainda longe: nada é conferido
            (_rep ??= new Reproducao()).Conferir(c.IncluirAudio);
            if (_rep.Tocando) return 0;
            return (uint)Math.Min((long)idleMs, Math.Max(0L, _rep.DesdeQueTocou));
        }

        /// <summary>
        /// Com a Tela de Descanso aberta e o bloqueio ligado: o PC não dorme nem apaga a tela antes da hora; no tempo de
        /// bloquear, fecha a Tela de Descanso e chama o bloqueio de verdade do Windows (a tela de senha é a do Windows).
        /// Desligado: só a tela visual, sem mexer em energia nem bloqueio.
        /// </summary>
        void Bloqueio(Config c, uint idleMs)
        {
            if (!c.Bloqueio || Mesa.Previa) { Energia.Liberar(); return; }
            uint alvo = (uint)c.BloqueioSegundos * 1000u;
            if (Efetivo(c, idleMs, alvo) >= alvo)
            {
                Shell.Log("bloqueando o Windows depois de " + idleMs / 1000 + " s parado");
                Mesa.FecharJa();
                Energia.Bloquear();
                return;
            }
            Energia.ManterAcordado(tela: true);
        }

        /// <summary>Bloqueou: solta tudo. Desbloqueou: a contagem do tempo parado recomeça daqui (não abre na hora).</summary>
        void Sessao(int evento)
        {
            if (evento == 7 /*WTS_SESSION_LOCK*/) { Energia.Liberar(); if (Mesa.Visivel) Mesa.FecharJa(); }
            else if (evento == 8 /*WTS_SESSION_UNLOCK*/) { _armedAfter = LastInput(); Entry.Reciclar(); }
        }

        static uint LastInput()
        {
            var li = new NativeM.LASTINPUTINFO { cbSize = 8 };
            return NativeM.GetLastInputInfo(ref li) ? li.dwTime : 0;
        }

        public static bool TryParse(string s, out int mods, out int vk)
        {
            mods = vk = 0;
            if (string.IsNullOrEmpty(s)) return false;
            var p = s.Split(':');
            return p.Length == 2 && int.TryParse(p[0], out mods) && int.TryParse(p[1], out vk) && vk != 0;
        }

        public static string Texto(string s) => TryParse(s, out int mods, out int vk) ? Teclado.Texto(mods, vk) : "Nenhum";

        public void Dispose()
        {
            _idle.Stop();
            _rep?.Dispose();
            Energia.Liberar();
            if (_sessao) NativeM.WTSUnRegisterSessionNotification(_src.Handle);
            if (_registered) NativeM.UnregisterHotKey(_src.Handle, HotId);
            Teclado.RemoverDe(_src.Handle);
            _src.Dispose();
            if (Current == this) Current = null;
        }
    }
}
