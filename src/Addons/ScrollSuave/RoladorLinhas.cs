using System;
using System.Runtime.InteropServices;

namespace Utilo.Addons.ScrollSuave
{
    /// <summary>
    /// Painel de navegação (SysTreeView32 dentro do NamespaceTreeControl). A árvore clássica do Windows só rola em
    /// linhas inteiras: a posição dela é o índice do primeiro item visível (GetScrollInfo em itens), sem pixels no meio.
    /// Pela Automação, SetScrollPercent virava "pule para a linha mais perto" e às vezes nem pegava (no seu log: pedido
    /// 71,81%, ficou 100%); com WM_MOUSEWHEEL pequeno ela junta até 120 e salta 3 linhas. Por isso aqui o giro é
    /// entregue linha a linha (WM_VSCROLL SB_LINEUP/SB_LINEDOWN, o mesmo que clicar na seta da barra), no ritmo da
    /// curva suave: várias linhas seguidas rápidas no começo e espaçadas no fim, sem perder resto (a fração de linha
    /// fica guardada para o próximo quadro). Não mexe em seleção, foco, setas de expandir nem arrastar.
    /// </summary>
    sealed class RoladorLinhas : Rolador
    {
        const int WM_VSCROLL = 0x0115, SB_LINEUP = 0, SB_LINEDOWN = 1, SB_VERT = 1;
        const int TVM_GETITEMHEIGHT = 0x111C, TVM_SETSCROLLTIME = 0x1121, TVM_GETSCROLLTIME = 0x1122;
        const uint SIF_RANGE = 0x1, SIF_PAGE = 0x2, SIF_POS = 0x4;

        readonly IntPtr _h;
        double _alturaLinha;
        int _linhasEnviadas, _alvoLinhas;
        double _restante, _tau = 110;
        readonly int _tempoOriginal;
        bool _mexeuTempo;

        /// <summary>Ainda há linhas para entregar (o limite de 4 por quadro segurou parte delas).</summary>
        public override bool Pendente => _alvoLinhas != _linhasEnviadas;

        RoladorLinhas(IntPtr h, double altura, int linhasPorClique, int tempoOriginal, bool suaveDoWindows)
        {
            _h = h;
            _alturaLinha = altura;
            _tempoOriginal = tempoOriginal;
            PxPorClique = altura * linhasPorClique;
            Nome = $"linhas de {altura:0} px, deslize interno da árvore {tempoOriginal} ms, "
                 + $"\"rolagem suave de caixas de listagem\" do Windows {(suaveDoWindows ? "ligada" : "DESLIGADA")}";
        }

        public static RoladorLinhas Criar(IntPtr h, int linhasPorClique, out string motivo)
        {
            motivo = "";
            // altura do item: SendMessageTimeout para nunca esperar um Explorador travado
            if (SendMessageTimeout(h, TVM_GETITEMHEIGHT, IntPtr.Zero, IntPtr.Zero, 0x2 /*ABORTIFHUNG*/, 200, out IntPtr r) == IntPtr.Zero)
            { motivo = "a árvore não respondeu"; return null; }
            double alt = r.ToInt64();
            if (alt <= 0 || alt > 200) alt = 24 * Math.Max(1, GetDpiForWindow(h)) / 96.0;
            int tempo = SendMessageTimeout(h, TVM_GETSCROLLTIME, IntPtr.Zero, IntPtr.Zero, 0x2, 200, out IntPtr t) != IntPtr.Zero ? (int)t.ToInt64() : -1;
            SystemParametersInfo(0x1006 /*SPI_GETLISTBOXSMOOTHSCROLLING*/, 0, out int suave, 0);
            return new RoladorLinhas(h, alt, linhasPorClique, tempo, suave != 0);
        }

        public override bool Comecar(out string info)
        {
            _linhasEnviadas = _alvoLinhas = 0;
            if (!Barra(out int pos, out int max, out int pagina)) { info = "sem barra de rolagem"; return true; }
            info = $"linha {pos} de {Math.Max(0, max - pagina + 1)}";
            if (max - pagina + 1 <= 0) { info = "cabe inteiro"; return false; }
            return true;
        }

        public override void Ritmo(double restantePx, double tauMs) { _restante = Math.Abs(restantePx); _tau = tauMs; }

        /// <summary>
        /// Quanto tempo a próxima linha leva na curva (aproximação exponencial: falta R px, a linha tem h px →
        /// t = −τ·ln(1 − h/R)). A árvore desliza cada linha por dentro (SmoothScrollWindow) nesse tempo: assim as linhas
        /// emendam umas nas outras num movimento contínuo, em vez de saltos de uma linha com pausa.
        /// </summary>
        int TempoDaLinha()
        {
            double t = _restante > _alturaLinha * 1.01 ? -_tau * Math.Log(1 - _alturaLinha / _restante) : _tau * 0.8;
            return (int)Math.Clamp(t, 16, 220);
        }

        public override void Fim()
        {
            // devolve o tempo de deslize que o Explorador usava (nada fica mudado nele depois do giro)
            if (_mexeuTempo && _tempoOriginal >= 0) PostMessage(_h, TVM_SETSCROLLTIME, new IntPtr(_tempoOriginal), IntPtr.Zero);
            _mexeuTempo = false;
        }

        public override bool Ir(double px, out double pct)
        {
            pct = double.NaN;
            // positivo = para cima (como a roda): linhas para cima
            int alvo = (int)Math.Round(px / _alturaLinha);
            _alvoLinhas = alvo;
            int d = alvo - _linhasEnviadas;
            if (d == 0) return true;
            // no máximo 4 linhas por quadro: um giro acelerado continua deslizando, nunca teletransporta
            d = Math.Clamp(d, -4, 4);
            if (_tempoOriginal >= 0)
            {
                // várias linhas no mesmo quadro (giro rápido): cada uma leva a sua parte do tempo
                PostMessage(_h, TVM_SETSCROLLTIME, new IntPtr(Math.Max(16, TempoDaLinha() / Math.Abs(d))), IntPtr.Zero);
                _mexeuTempo = true;
            }
            for (int i = 0; i < Math.Abs(d); i++)
                PostMessage(_h, WM_VSCROLL, new IntPtr(d > 0 ? SB_LINEUP : SB_LINEDOWN), IntPtr.Zero);
            _linhasEnviadas += d;
            if (!Barra(out int pos, out int max, out int pagina)) return true;
            int fim = Math.Max(0, max - pagina + 1);
            // pos ainda é o de antes das mensagens: bateu na ponta quando já estava nela e pediu para ir além
            return !((d > 0 && pos <= 0) || (d < 0 && pos >= fim));
        }

        bool Barra(out int pos, out int max, out int pagina)
        {
            var si = new SCROLLINFO { cbSize = (uint)Marshal.SizeOf<SCROLLINFO>(), fMask = SIF_RANGE | SIF_PAGE | SIF_POS };
            bool ok = GetScrollInfo(_h, SB_VERT, ref si);
            pos = si.nPos; max = si.nMax; pagina = (int)si.nPage;
            return ok;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SCROLLINFO { public uint cbSize, fMask; public int nMin, nMax; public uint nPage; public int nPos, nTrackPos; }

        [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr h, int bar, ref SCROLLINFO si);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, out int value, uint ini);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    }
}
