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
        const int TVM_GETITEMHEIGHT = 0x111C;
        const uint SIF_RANGE = 0x1, SIF_PAGE = 0x2, SIF_POS = 0x4;

        readonly IntPtr _h;
        double _alturaLinha;
        int _linhasEnviadas, _alvoLinhas;

        /// <summary>Ainda há linhas para entregar (o limite de 4 por quadro segurou parte delas).</summary>
        public override bool Pendente => _alvoLinhas != _linhasEnviadas;

        RoladorLinhas(IntPtr h, double altura, int linhasPorClique)
        {
            _h = h;
            _alturaLinha = altura;
            PxPorClique = altura * linhasPorClique;
            Nome = $"linhas de {altura:0} px (a árvore do Windows só rola em linhas inteiras)";
        }

        public static RoladorLinhas Criar(IntPtr h, int linhasPorClique, out string motivo)
        {
            motivo = "";
            // altura do item: SendMessageTimeout para nunca esperar um Explorador travado
            if (SendMessageTimeout(h, TVM_GETITEMHEIGHT, IntPtr.Zero, IntPtr.Zero, 0x2 /*ABORTIFHUNG*/, 200, out IntPtr r) == IntPtr.Zero)
            { motivo = "a árvore não respondeu"; return null; }
            double alt = r.ToInt64();
            if (alt <= 0 || alt > 200) alt = 24 * Math.Max(1, GetDpiForWindow(h)) / 96.0;
            return new RoladorLinhas(h, alt, linhasPorClique);
        }

        public override bool Comecar(out string info)
        {
            _linhasEnviadas = _alvoLinhas = 0;
            if (!Barra(out int pos, out int max, out int pagina)) { info = "sem barra de rolagem"; return true; }
            info = $"linha {pos} de {Math.Max(0, max - pagina + 1)}";
            if (max - pagina + 1 <= 0) { info = "cabe inteiro"; return false; }
            return true;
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
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    }
}
