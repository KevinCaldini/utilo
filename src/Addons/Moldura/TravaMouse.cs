using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;
using static Utilo.Addons.Moldura.Native;

namespace Utilo.Addons.Moldura
{
    /// <summary>
    /// "Travar mouse na borda": o ponteiro para na borda de dentro da moldura (ClipCursor). O Windows guarda um retângulo
    /// só para o sistema inteiro e o apaga sozinho a cada troca de janela ativa, então uma conferência leve o repõe,
    /// só com a opção ligada. O lado por onde se chega a outro monitor ou à barra de tarefas (também a que se esconde
    /// sozinha) nunca é travado.
    /// Na dúvida o mouse fica livre: bloqueio, tela apagada, suspensão, UAC, Alt+Tab, tela cheia, moldura desligada e
    /// fim do Utilo soltam na hora.
    /// </summary>
    static class TravaMouse
    {
        /// <summary>Um monitor com a moldura: a tela inteira, a área onde a moldura fica e a espessura de cada lado (pixels).</summary>
        public readonly record struct Area(RECT Full, RECT Work, (int top, int bottom, int left, int right) Borda, bool Livre);

        static DispatcherTimer _relogio;
        static Func<List<Area>> _areas;
        static RECT? _nossa;      // o que está valendo no Windows por nossa causa (só esquece depois de solto de verdade)
        static RECT _pedida;
        // por monitor, os lados (bits 0 esquerda, 1 em cima, 2 direita, 3 embaixo) com barra de tarefas que se esconde.
        // Perguntar isso espera o Explorer, então é lido fora da linha da interface; nulo = ainda não se sabe
        static volatile Dictionary<string, int> _escondidas;
        static volatile bool _lendo;
        static DateTime _lidas;
        static bool _ganchos;

        /// <summary>Liga (ou confere de novo com as medidas novas) ou desliga.</summary>
        public static void Aplicar(bool ligar, Func<List<Area>> areas)
        {
            if (!ligar) { Parar(); return; }
            _areas = areas;
            if (!_ganchos)
            {
                // fim do processo por qualquer caminho em que ainda dá para rodar código
                AppDomain.CurrentDomain.ProcessExit += Saindo;
                AppDomain.CurrentDomain.UnhandledException += Quebrou;
                _ganchos = true;
            }
            if (_relogio == null)
            {
                _relogio = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(100) };
                _relogio.Tick += (_, __) => Conferir();
            }
            _relogio.Start();
            Conferir();
        }

        public static void Parar()
        {
            _relogio?.Stop();
            _relogio = null;
            _areas = null;
            _escondidas = null;
            _lidas = default;
            if (_ganchos)
            {
                AppDomain.CurrentDomain.ProcessExit -= Saindo;
                AppDomain.CurrentDomain.UnhandledException -= Quebrou;
                _ganchos = false;
            }
            Soltar();
        }

        static void Saindo(object s, EventArgs e) => Soltar();
        static void Quebrou(object s, UnhandledExceptionEventArgs e) => Soltar();

        /// <summary>O mouse volta a andar pela tela toda. Só desfaz a nossa trava, nunca a de um jogo.</summary>
        public static void Soltar()
        {
            if (_nossa is not RECT r) return;
            // já não é a nossa (o próprio Windows soltou, ou outro programa pôs a dele)
            if (GetClipCursor(out var agora) && !Igual(agora, r)) { _nossa = null; return; }
            // no meio do UAC o Windows pode recusar: continua marcada como nossa e a próxima conferência tenta de novo
            if (ClipCursor(IntPtr.Zero)) _nossa = null;
        }

        /// <summary>Repõe, troca de monitor ou solta, conforme o que está na tela agora.</summary>
        public static void Conferir()
        {
            if (_relogio == null || _areas == null) return;
            try
            {
                if (Pausa.Escuro || Pausa.Dormindo || !AreaDeTrabalhoNormal() || TrocandoJanela() || !GetCursorPos(out var p)) { Soltar(); return; }
                var areas = _areas();
                int i = areas.FindIndex(a => Dentro(a.Full, p));
                if (i < 0 || areas[i].Livre) { Soltar(); return; }
                LerEscondidas(areas);
                if (_escondidas is not { } barras || !barras.TryGetValue(areas[i].Full.ToString(), out int lados)) { Soltar(); return; }
                var alvo = Limite(areas, i, lados);
                if (alvo is not RECT r) { Soltar(); return; }
                if (GetClipCursor(out var agora))
                {
                    bool valendo = _nossa is RECT n && Igual(agora, n);
                    if (valendo && Igual(_pedida, r)) return;
                    // um jogo ou programa travou o mouse por conta própria: a vez é dele
                    if (!valendo && !Igual(agora, TelaToda())) { _nossa = null; return; }
                }
                if (!ClipCursor(ref r)) return;
                _pedida = r;
                _nossa = GetClipCursor(out var real) ? real : r;
            }
            catch (Exception ex) { Soltar(); global::Utilo.Addons.Falha.Registrar(ex); }
        }

        /// <summary>Até onde o mouse vai neste monitor, ou nulo se nenhum lado precisa de trava.</summary>
        static RECT? Limite(List<Area> areas, int i, int escondida)
        {
            var a = areas[i];
            var f = a.Full; var w = a.Work; var b = a.Borda;
            var tudo = TelaToda();
            bool Escondida(int lado) => (escondida & (1 << lado)) != 0;
            bool Vizinho(Func<RECT, bool> encosta) => areas.Where((_, j) => j != i).Any(o => encosta(o.Full));
            bool ladoALado(RECT o) => o.Top < f.Bottom && o.Bottom > f.Top;
            bool empilhado(RECT o) => o.Left < f.Right && o.Right > f.Left;
            // com vizinho, o lado abre até o fim da tela toda; com a barra de tarefas (à vista ou escondida), até o fim do monitor
            int Lado(bool vizinho, int longe, bool barra, int fim, int borda, int preso) => vizinho ? longe : barra || borda <= 0 ? fim : preso;
            var r = new RECT
            {
                Left = Lado(Vizinho(o => o.Right <= f.Left && ladoALado(o)), tudo.Left, w.Left != f.Left || Escondida(0), f.Left, b.left, w.Left + b.left),
                Top = Lado(Vizinho(o => o.Bottom <= f.Top && empilhado(o)), tudo.Top, w.Top != f.Top || Escondida(1), f.Top, b.top, w.Top + b.top),
                Right = Lado(Vizinho(o => o.Left >= f.Right && ladoALado(o)), tudo.Right, w.Right != f.Right || Escondida(2), f.Right, b.right, w.Right - b.right),
                Bottom = Lado(Vizinho(o => o.Top >= f.Bottom && empilhado(o)), tudo.Bottom, w.Bottom != f.Bottom || Escondida(3), f.Bottom, b.bottom, w.Bottom - b.bottom),
            };
            return Igual(r, tudo) || r.Width < 100 || r.Height < 100 ? null : r;
        }

        /// <summary>De tempos em tempos, numa linha de fundo: onde há barra que só aparece com o mouse encostado no fim da tela.</summary>
        static void LerEscondidas(List<Area> areas)
        {
            if (_lendo || DateTime.UtcNow - _lidas < TimeSpan.FromSeconds(3)) return;
            _lendo = true;
            var telas = areas.Select(a => a.Full).ToList();
            Task.Run(() =>
            {
                try
                {
                    var d = new Dictionary<string, int>();
                    foreach (var t in telas) d[t.ToString()] = Enumerable.Range(0, 4).Where(b => TemEscondida(t, (uint)b)).Sum(b => 1 << b);
                    _escondidas = d;
                }
                catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
                finally { _lidas = DateTime.UtcNow; _lendo = false; }
            });
        }

        static bool TemEscondida(RECT monitor, uint borda)
        {
            var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), uEdge = borda, rc = monitor };
            return SHAppBarMessage(0x0B /*ABM_GETAUTOHIDEBAREX*/, ref d) != IntPtr.Zero;
        }

        static RECT TelaToda()
        {
            int x = GetSystemMetrics(76), y = GetSystemMetrics(77);
            return new RECT { Left = x, Top = y, Right = x + GetSystemMetrics(78), Bottom = y + GetSystemMetrics(79) };
        }

        /// <summary>Falso no UAC, na tela de bloqueio e no Ctrl+Alt+Del: quem recebe o mouse é outra área de trabalho.</summary>
        static bool AreaDeTrabalhoNormal()
        {
            var d = OpenInputDesktop(0, false, 0x0001 /*DESKTOP_READOBJECTS*/);
            if (d == IntPtr.Zero) return false;
            try
            {
                var nome = new StringBuilder(64);
                return GetUserObjectInformation(d, 2 /*UOI_NAME*/, nome, nome.Capacity * 2, out _) && nome.ToString().Equals("Default", StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseDesktop(d); }
        }

        /// <summary>Alt+Tab ou Visão de Tarefas na tela.</summary>
        static bool TrocandoJanela() => ClassOf(GetForegroundWindow()) is "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" or "ForegroundStaging" or "TaskSwitcherWnd";

        static bool Dentro(RECT r, POINT p) => p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
        static bool Igual(RECT a, RECT b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;

        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
        [DllImport("user32.dll")] static extern bool ClipCursor(ref RECT r);
        [DllImport("user32.dll")] static extern bool ClipCursor(IntPtr nada);
        [DllImport("user32.dll")] static extern bool GetClipCursor(out RECT r);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr d);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetUserObjectInformationW")] static extern bool GetUserObjectInformation(IntPtr o, int i, StringBuilder s, int n, out int precisa);
    }
}
