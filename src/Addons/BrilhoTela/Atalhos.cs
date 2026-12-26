using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Interop;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>
    /// Os atalhos globais das entradas e os avisos do Windows (telas mudaram, suspensão), numa janela escondida. O atalho com a tecla Windows vai pelo
    /// gancho do Utilo, que pega antes do Windows; os outros, por RegisterHotKey, que não custa nada parado.
    /// </summary>
    static class Atalhos
    {
        public const string Proxima = "proxima", Anterior = "anterior";

        static HwndSource _janela;
        static readonly Dictionary<int, (string Tela, string Acao)> _ids = new();
        static readonly HashSet<string> _recusados = new();

        public static void Start()
        {
            // de nível de cima (não "só de mensagens"): é a única que recebe os avisos gerais do Windows
            _janela = new HwndSource(new HwndSourceParameters("UtiloBrilhoTela") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80 | 0x08000000, Width = 0, Height = 0 });
            _janela.AddHook(Aviso);
            Registrar();
        }

        public static void Stop()
        {
            if (_janela == null) return;
            Largar();
            _janela.RemoveHook(Aviso); _janela.Dispose(); _janela = null;
        }

        static IntPtr Aviso(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0312 /*WM_HOTKEY*/ && _ids.TryGetValue(w.ToInt32(), out var de)) { handled = true; Central.Atalho(de.Tela, de.Acao); }
            else if (msg == 0x007E /*WM_DISPLAYCHANGE*/) Central.TelasMudaram();
            else if (msg == 0x0218 /*WM_POWERBROADCAST*/)
            {
                if (w.ToInt32() == 4 /*vai dormir*/) Central.Dormir();
                else if (w.ToInt32() == 0x12 /*acordou*/) Central.TelasMudaram(2500);
            }
            return IntPtr.Zero;
        }

        static void Largar()
        {
            foreach (var id in _ids.Keys) Native.UnregisterHotKey(_janela.Handle, id);
            Teclado.RemoverDe(_janela.Handle);
            _ids.Clear(); _recusados.Clear();
        }

        /// <summary>Refaz tudo a partir do que está guardado. Cada combinação é de uma ação só, em todas as telas (<see cref="Config.Acertar"/> e <see cref="Dono"/>).</summary>
        public static void Registrar()
        {
            if (_janela == null) return;
            Largar();
            int id = 100;
            foreach (var (tela, acao, teclas) in Todos())
            {
                if (!Ler(teclas, out int mods, out int vk)) continue;
                bool pode = true;
                if ((mods & Teclado.Win) != 0) Teclado.Definir(id, mods, vk, _janela.Handle);
                else pode = Native.RegisterHotKey(_janela.Handle, id, mods | 0x4000 /*NOREPEAT*/, vk);
                if (pode) _ids[id++] = (tela, acao); else { _recusados.Add(teclas); Shell.Log("atalho recusado pelo Windows: " + Texto(teclas)); }
            }
        }

        static IEnumerable<(string Tela, string Acao, string Teclas)> Todos() => Settings.Atual.Telas.SelectMany(t => t.Value.Atalhos.Select(a => (t.Key, a.Key, a.Value))).ToList();

        /// <summary>
        /// Quem já usa esta combinação, em qualquer tela (também nas desligadas agora: elas voltam com os atalhos delas), sem contar a própria ação.
        /// O texto é o que aparece dentro da caixa: o nome do aparelho e, entre parênteses, a entrada.
        /// </summary>
        static string Dono(string tela, string acao, string teclas)
        {
            foreach (var x in Todos())
            {
                if (x.Teclas != teclas || x.Tela == tela && x.Acao == acao) continue;
                var c = Settings.Atual.Telas[x.Tela];
                var entrada = x.Acao switch
                {
                    Proxima => "Próxima entrada",
                    Anterior => "Entrada anterior",
                    _ => byte.TryParse(x.Acao, out var codigo) ? Capacidades.Ler(c.Capacidades).Entradas.FirstOrDefault(e => e.Codigo == codigo)?.Nome : null,
                };
                return "Atalho já utilizado — " + (string.IsNullOrWhiteSpace(c.Nome) ? "outra tela" : c.Nome) + (entrada == null ? "" : $" ({entrada})");
            }
            return null;
        }

        /// <summary>Guarda (ou tira, com null) o atalho de uma entrada. Devolve o motivo quando não dá; aí fica o de antes.</summary>
        public static string Por(Tela t, string acao, string teclas)
        {
            var a = t.Config.Atalhos;
            a.TryGetValue(acao, out var antes);
            if (teclas == null) a.Remove(acao);
            else
            {
                if (Proibido(teclas) is { } motivo) return motivo;
                if (Dono(t.Id, acao, teclas) is { } dono) return dono;
                a[acao] = teclas;
            }
            Registrar();
            if (teclas != null && _recusados.Contains(teclas))
            {
                if (antes != null) a[acao] = antes; else a.Remove(acao);
                Registrar();
                return "Atalho já utilizado — outro programa ou extensão";
            }
            Settings.Mudou();
            return null;
        }

        static string Proibido(string s)
        {
            if (!Ler(s, out int mods, out int vk)) return "Escolha um atalho.";
            if (Teclado.Proibido(mods, vk) is { } p) return p;
            // de F13 a F24 (teclados e mouses com teclas extras) não atrapalham ninguém sozinhas
            if ((mods & ~4) == 0 && vk is not (>= 0x7C and <= 0x87)) return "Use Ctrl, Alt ou Win junto com outra tecla.";
            if (mods == 1 && vk is 0x09 or 0x73 or 0x1B) return "Alt + Tab, Alt + F4 e Alt + Esc são do Windows.";
            if (mods == 2 && vk == 0x1B) return "Ctrl + Esc é do Windows.";
            return null;
        }

        static bool Ler(string s, out int mods, out int vk)
        {
            mods = vk = 0;
            var p = s?.Split(':');
            return p?.Length == 2 && int.TryParse(p[0], out mods) && int.TryParse(p[1], out vk) && vk != 0;
        }

        public static string Texto(string s) => Ler(s, out int mods, out int vk) ? Teclado.Texto(mods, vk) : "Nenhum";
    }
}
