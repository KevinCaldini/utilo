using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Os atalhos globais, que valem com a janela fechada. O atalho com a tecla Windows vai pelo gancho do Utilo, que pega antes do Windows; os outros, por
    /// RegisterHotKey, que não custa nada parado. Nenhum vem escolhido de fábrica: quem decide as teclas é a pessoa.
    /// </summary>
    static class Atalhos
    {
        public static readonly (string Id, string Nome)[] Acoes = { ("gravar", "Iniciar ou parar"), ("pausar", "Pausar ou continuar"), ("replay", "Salvar o replay"), ("cenaantes", "Cena anterior"), ("cena", "Próxima cena"), ("mic", "Ligar ou calar o microfone"), ("webcam", "Ligar/Desligar webcam") };

        /// <summary>A ação "ir para esta cena".</summary>
        public static string DaCena(Cena c) => "cena:" + c.Id;
        /// <summary>O nome de uma ação, ou nulo se ela não existe mais (a cena foi excluída).</summary>
        static string Nome(string acao) => acao.StartsWith("cena:") ? Escolhas.A.Cenas.FirstOrDefault(c => DaCena(c) == acao) is { } c ? "Cena " + c.Nome : null : Acoes.FirstOrDefault(x => x.Id == acao).Nome;

        static HwndSource _janela;
        static readonly Dictionary<int, string> _ids = new();
        static readonly HashSet<string> _recusados = new();

        public static void Start()
        {
            _janela = new HwndSource(new HwndSourceParameters("UtiloRecord") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80 | 0x08000000, Width = 0, Height = 0 });
            _janela.AddHook(Aviso);
            Registrar();
        }

        public static void Stop()
        {
            if (_janela == null) return;
            Largar(); _janela.RemoveHook(Aviso); _janela.Dispose(); _janela = null;
        }

        static IntPtr Aviso(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != 0x0312 /*WM_HOTKEY*/ || !_ids.TryGetValue(w.ToInt32(), out var acao)) return IntPtr.Zero;
            handled = true;
            try { Fazer(acao); } catch (Exception ex) { Falha.Registrar(ex); }
            return IntPtr.Zero;
        }

        static void Fazer(string acao)
        {
            if (acao.StartsWith("cena:")) { Cenas.Ir(acao[5..]); return; }
            switch (acao)
            {
                case "gravar": Motor.Alternar(); break;
                case "pausar": Motor.Pausar(); break;
                case "replay": Motor.SalvarReplay(); break;
                case "cenaantes": Cenas.Proxima(-1); break;
                case "cena": Cenas.Proxima(1); break;
                case "mic": Escolhas.Mudar(a => a.MicMudo = !a.MicMudo); break;
                case "webcam": Cenas.AlternarWebcam(); break;
            }
        }

        static void Largar()
        {
            foreach (var id in _ids.Keys) UnregisterHotKey(_janela.Handle, id);
            Teclado.RemoverDe(_janela.Handle);
            _ids.Clear(); _recusados.Clear();
        }

        /// <summary>Refaz tudo a partir do que está guardado.</summary>
        static void Registrar()
        {
            if (_janela == null) return;
            Largar(); int id = 100;
            foreach (var (acao, teclas) in Escolhas.A.Atalhos)
            {
                if (!Ler(teclas, out int mods, out int vk) || Nome(acao) == null) continue;
                bool pode = true;
                if ((mods & Teclado.Win) != 0) Teclado.Definir(id, mods, vk, _janela.Handle);
                else pode = RegisterHotKey(_janela.Handle, id, (uint)mods | 0x4000 /*NOREPEAT*/, (uint)vk);
                if (pode) _ids[id++] = acao; else { _recusados.Add(teclas); Shell.Log("atalho recusado pelo Windows: " + Texto(teclas)); }
            }
        }

        /// <summary>Guarda (ou tira, com null) o atalho de uma ação. Devolve o motivo quando não dá; aí fica o de antes.</summary>
        public static string Por(string acao, string teclas)
        {
            var a = Escolhas.A.Atalhos; a.TryGetValue(acao, out var antes);
            if (teclas == null) a.Remove(acao);
            else
            {
                if (Proibido(teclas) is { } motivo) return motivo;
                if (a.FirstOrDefault(x => x.Value == teclas && x.Key != acao && Nome(x.Key) != null).Key is { } dono) return "Atalho já utilizado — " + Nome(dono);
                a[acao] = teclas;
            }
            Registrar();
            if (teclas != null && _recusados.Contains(teclas))
            {
                if (antes != null) a[acao] = antes; else a.Remove(acao);
                Registrar();
                return "Atalho já utilizado — outro programa ou extensão";
            }
            Escolhas.Guardar();
            return null;
        }

        static string Proibido(string s)
        {
            if (!Ler(s, out int mods, out int vk)) return "Escolha um atalho.";
            if (Teclado.Proibido(mods, vk) is { } p) return p;
            // as teclas F sozinhas são comuns em gravadores; as outras, sozinhas, atrapalhariam a digitação
            if ((mods & ~4) == 0 && vk is not (>= 0x70 and <= 0x87)) return "Use Ctrl, Alt ou Win junto com outra tecla.";
            if (mods == 1 && vk is 0x09 or 0x73 or 0x1B) return "Alt + Tab, Alt + F4 e Alt + Esc são do Windows.";
            if (mods == 2 && vk == 0x1B) return "Ctrl + Esc é do Windows.";
            return null;
        }

        static bool Ler(string s, out int mods, out int vk)
        {
            mods = vk = 0; var p = s?.Split(':');
            return p?.Length == 2 && int.TryParse(p[0], out mods) && int.TryParse(p[1], out vk) && vk != 0;
        }

        public static string De(string acao) => Escolhas.A.Atalhos.TryGetValue(acao, out var t) ? t : null;
        public static string Texto(string s) => Ler(s, out int mods, out int vk) ? Teclado.Texto(mods, vk) : "Nenhum";

        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    }
}
