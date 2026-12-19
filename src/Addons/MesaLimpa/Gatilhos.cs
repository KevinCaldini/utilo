using System;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// O que faz a Mesa Limpa aparecer: o PC parado (GetLastInputInfo a cada segundo, sem gancho de teclado ou mouse)
    /// e o atalho de teclado (RegisterHotKey). Atalhos com a tecla Windows não são aceitos: são do próprio Windows.
    /// </summary>
    sealed class Gatilhos : IDisposable
    {
        const int HotId = 0x4D4C;
        readonly HwndSource _src;
        readonly DispatcherTimer _idle;
        bool _registered;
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
                return IntPtr.Zero;
            });
            _idle = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _idle.Tick += (_, __) => Checar();
            Mesa.Fechou += () => _armedAfter = LastInput();
            Aplicar();
        }

        /// <summary>Liga e desliga conforme as opções. Devolve o problema do atalho, se houver.</summary>
        public string Aplicar()
        {
            var c = Settings.Current;
            if (c.Ocioso) { _armedAfter = LastInput(); if (!_idle.IsEnabled) _idle.Start(); } else _idle.Stop();
            if (_registered) { NativeM.UnregisterHotKey(_src.Handle, HotId); _registered = false; }
            Problema = null;
            if (c.AtalhoLigado)
            {
                Problema = Validar(c.Atalho);
                if (Problema == null && TryParse(c.Atalho, out int mods, out int vk))
                {
                    _registered = NativeM.RegisterHotKey(_src.Handle, HotId, mods | 0x4000 /*NOREPEAT*/, vk);
                    if (!_registered) Problema = "Esse atalho já é usado por outro programa ou por outra extensão.";
                }
            }
            if (Problema != null) Shell.Log("atalho: " + Problema);
            return Problema;
        }

        /// <summary>Atalhos que não podemos usar.</summary>
        public static string Validar(string s)
        {
            if (!TryParse(s, out int mods, out int vk)) return "Escolha um atalho.";
            if ((mods & 8) != 0) return "Atalhos com a tecla Windows (como Windows + L) são reservados pelo Windows.";
            if ((mods & 7) == 0 || mods == 4) return "Use Ctrl ou Alt junto com outra tecla.";
            if (mods == 1 && vk is 0x09 or 0x73 or 0x1B) return "Alt + Tab, Alt + F4 e Alt + Esc são do Windows.";
            if (mods == 2 && vk is 0x1B) return "Ctrl + Esc é do Windows.";
            if ((mods & 3) == 3 && vk == 0x2E) return "Ctrl + Alt + Delete é do Windows.";
            return null;
        }

        void Checar()
        {
            var c = Settings.Current;
            if (!c.Ocioso || Mesa.Visivel) return;
            uint last = LastInput();
            if (last != _armedAfter && _armedAfter != 0 && last < _armedAfter) _armedAfter = last;
            if (last == _armedAfter && _armedAfter != 0) return; // ainda o mesmo descanso de quando ela sumiu
            uint idleMs = unchecked((uint)Environment.TickCount - last);
            if (idleMs < c.OciosoSegundos * 1000u) return;
            if (c.RespeitarTelaCheia && NativeM.SHQueryUserNotificationState(out int q) == 0 && q is 2 or 3 or 4) return; // ocupado, jogo ou apresentação
            _armedAfter = last;
            Mesa.Mostrar(DateTime.Now - TimeSpan.FromMilliseconds(idleMs), false);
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

        public static string Texto(string s)
        {
            if (!TryParse(s, out int mods, out int vk)) return "Nenhum";
            var parts = new System.Collections.Generic.List<string>();
            if ((mods & 2) != 0) parts.Add("Ctrl");
            if ((mods & 1) != 0) parts.Add("Alt");
            if ((mods & 4) != 0) parts.Add("Shift");
            if ((mods & 8) != 0) parts.Add("Windows");
            var key = KeyInterop.KeyFromVirtualKey(vk);
            parts.Add(key switch
            {
                Key.Space => "Espaço",
                Key.Return => "Enter",
                >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
                _ => key.ToString(),
            });
            return string.Join(" + ", parts);
        }

        public void Dispose()
        {
            _idle.Stop();
            if (_registered) NativeM.UnregisterHotKey(_src.Handle, HotId);
            _src.Dispose();
            if (Current == this) Current = null;
        }
    }
}
