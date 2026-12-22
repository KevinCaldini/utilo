using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// "Ignorar enquanto um vídeo estiver tocando": diz se tem vídeo (ou, com a opção extra, qualquer mídia) tocando agora,
    /// só pelo controle de mídia do Windows (o mesmo do widget Mídia Tocando), sem extensão no navegador, sem injetar nada
    /// e sem pedir administrador.
    ///
    /// Sinais (todas as sessões, não só a "atual"; só as que estão TOCANDO):
    /// 1. o app diz que é vídeo (PlaybackType = Video);
    /// 2. o app é um player de vídeo conhecido (VLC, mpv, MPC, PotPlayer, KMPlayer, Windows Media Player, Filmes e TV,
    ///    Stremio, Kodi, Plex);
    /// 3. o app é um navegador e ele tem pelo menos uma janela visível e não minimizada (YouTube, Twitch, Netflix... os
    ///    navegadores costumam dizer "música" ou "desconhecido" para vídeo). Navegador só minimizado não conta.
    /// Com "Incluir também música e áudio": qualquer sessão tocando conta (Spotify, abas minimizadas).
    ///
    /// Leve: a leitura roda numa linha própria (MTA, o gerente de sessões fica guardado nela), só quando a Tela de
    /// Descanso está perto de aparecer ou de bloquear, e no máximo a cada 4 s. Nada roda com a opção desligada.
    /// </summary>
    sealed class Reproducao : IDisposable
    {
        const int Intervalo = 4000;
        static readonly string[] Players = { "vlc", "mpv", "mpc-hc", "mpc-be", "potplayer", "kmplayer", "wmplayer", "zunevideo", "stremio", "kodi", "plex" };
        // AUMID -> processo do navegador (o Firefox aparece com o código 308046B0AF4A39CB)
        static readonly (string chave, string processo)[] Navegadores =
        {
            ("msedge", "msedge"), ("edge", "msedge"), ("chrome", "chrome"), ("308046b0af4a39cb", "firefox"), ("firefox", "firefox"),
            ("brave", "brave"), ("opera", "opera"), ("vivaldi", "vivaldi"), ("thebrowsercompany", "arc"), ("arc", "arc"), ("zen", "zen"),
        };

        Thread _linha;
        readonly AutoResetEvent _pedido = new(false);
        volatile bool _fim, _incluirAudio;
        long _ultimaLeitura = long.MinValue / 2;   // Environment.TickCount64 do último pedido
        long _ultimaVezTocando = long.MinValue / 2; // última leitura em que algo contava como tocando
        volatile bool _tocando;

        /// <summary>Tocando na última leitura.</summary>
        public bool Tocando => _tocando;

        /// <summary>Há quantos ms a última leitura viu mídia tocando (grande se nunca viu).</summary>
        public long DesdeQueTocou => Environment.TickCount64 - Interlocked.Read(ref _ultimaVezTocando);

        /// <summary>Pede uma leitura nova (no máximo a cada 4 s); a resposta chega em <see cref="Tocando"/>.</summary>
        public void Conferir(bool incluirAudio)
        {
            long agora = Environment.TickCount64;
            if (agora - Interlocked.Read(ref _ultimaLeitura) < Intervalo) return;
            Interlocked.Exchange(ref _ultimaLeitura, agora);
            _incluirAudio = incluirAudio;
            if (_linha == null)
            {
                _linha = new Thread(Laco) { IsBackground = true, Name = "Utilo.TelaDeDescanso.Reproducao" };
                _linha.SetApartmentState(ApartmentState.MTA);
                _linha.Start();
            }
            _pedido.Set();
        }

        /// <summary>A opção foi desligada (ou a Tela de Descanso parou de esperar): esquece o que viu.</summary>
        public void Esquecer()
        {
            _tocando = false;
            Interlocked.Exchange(ref _ultimaVezTocando, long.MinValue / 2);
        }

        void Laco()
        {
            Gsmtc.Iniciar();
            try
            {
                while (true)
                {
                    _pedido.WaitOne();
                    if (_fim) break;
                    bool t = false;
                    try { t = Ler(_incluirAudio); }
                    catch (Exception ex) when (ex is COMException or InvalidCastException or EntryPointNotFoundException or DllNotFoundException)
                    {
                        global::Utilo.Addons.Falha.Registrar(ex);
                    }
                    if (t && !_tocando) Shell.Log("vídeo tocando: a Tela de Descanso não aparece nem bloqueia sozinha");
                    if (!t && _tocando) Shell.Log("vídeo parou: a contagem do tempo parado recomeça agora");
                    if (t) Interlocked.Exchange(ref _ultimaVezTocando, Environment.TickCount64);
                    _tocando = t;
                }
            }
            finally { Gsmtc.Soltar(); }
        }

        static bool Ler(bool incluirAudio)
        {
            HashSet<string> abertos = null; // processos com janela visível e não minimizada (lidos só se precisar)
            foreach (var s in Gsmtc.Sessoes())
            {
                if (s.Estado != 4) continue; // só o que está tocando
                if (incluirAudio) return true;
                if (s.Tipo == 2) return true; // o app diz que é vídeo
                string app = s.App.ToLowerInvariant();
                foreach (var p in Players) if (app.Contains(p)) return true;
                foreach (var (chave, processo) in Navegadores)
                {
                    if (!app.Contains(chave)) continue;
                    abertos ??= JanelasVisiveis();
                    if (abertos.Contains(processo) || (processo == "opera" && abertos.Contains("opera_gx"))) return true;
                    break;
                }
            }
            return false;
        }

        /// <summary>Nomes (minúsculos, sem .exe) dos processos com alguma janela principal visível, não minimizada e não escondida.</summary>
        static HashSet<string> JanelasVisiveis()
        {
            var pids = new HashSet<uint>();
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h) || IsIconic(h) || GetWindow(h, 4 /*GW_OWNER*/) != IntPtr.Zero) return true;
                if (DwmGetWindowAttribute(h, 14 /*DWMWA_CLOAKED*/, out int cloak, 4) == 0 && cloak != 0) return true;
                if (GetWindowTextLength(h) == 0) return true;
                if (GetWindowRect(h, out var r) && (r.Right - r.Left < 200 || r.Bottom - r.Top < 150)) return true;
                GetWindowThreadProcessId(h, out uint pid);
                pids.Add(pid);
                return true;
            }, IntPtr.Zero);
            var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buf = new StringBuilder(1024);
            foreach (var pid in pids)
            {
                // sem exceção: um processo que já terminou (ou protegido) só não entra na lista
                IntPtr hp = OpenProcess(0x1000 /*PROCESS_QUERY_LIMITED_INFORMATION*/, false, pid);
                if (hp == IntPtr.Zero) continue;
                try
                {
                    buf.Clear();
                    int n = buf.Capacity;
                    if (QueryFullProcessImageName(hp, 0, buf, ref n))
                        nomes.Add(System.IO.Path.GetFileNameWithoutExtension(buf.ToString()).ToLowerInvariant());
                }
                finally { CloseHandle(hp); }
            }
            return nomes;
        }

        public void Dispose()
        {
            _fim = true;
            _pedido.Set();
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
    }
}
