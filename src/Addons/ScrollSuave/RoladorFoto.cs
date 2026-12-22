using System;
using System.Runtime.InteropServices;

namespace Utilo.Addons.ScrollSuave
{
    /// <summary>
    /// Painel de navegação com deslize por foto (experimental; veja <see cref="Foto"/>). A cada linha que a curva pede,
    /// a árvore real pula na hora (WM_VSCROLL síncrono) por baixo da janela de foto, que mostra uma tira montada com o
    /// quadro que está na tela e a foto nova da árvore, e desliza por pixels na posição da curva. Quanto a árvore andou de
    /// verdade é medido comparando as duas fotos (no topo ela tem uma folga de ~6 px, e na ponta não anda nada).
    ///
    /// Volta para o linha a linha neste giro quando o Explorador não é a janela da frente (a foto ficaria por cima de
    /// outra janela) ou quando uma foto falha; no fim do giro a foto some e fica a árvore real, já no lugar.
    /// Coordenadas: S = pixels rolados para baixo desde o começo do giro (a roda para baixo aumenta S).
    /// </summary>
    sealed class RoladorFoto : Rolador
    {
        const int WM_VSCROLL = 0x0115, SB_LINEUP = 0, SB_LINEDOWN = 1, SB_VERT = 1, TVM_GETITEMHEIGHT = 0x111C;
        const uint SIF_RANGE = 0x1, SIF_PAGE = 0x2, SIF_POS = 0x4, GA_ROOT = 2;

        readonly IntPtr _h;
        readonly Func<Foto> _foto;
        readonly double _alturaLinha;

        // giro atual
        bool _porLinhas, _mostrando;
        int _x, _y, _w, _hh;
        int _linhasEnviadas;      // positivo = para cima (como a roda)
        int _sr;                  // onde a árvore real está (S)
        int[] _real;              // foto da árvore real em _sr
        int[] _tira; int _tiraTopo;   // tira montada e o S da primeira linha dela
        int _mostradoS;           // S do quadro que está na janela agora

        RoladorFoto(IntPtr h, double altura, int linhasPorClique, Func<Foto> foto)
        {
            _h = h; _alturaLinha = altura; _foto = foto;
            PxPorClique = altura * linhasPorClique;
            Nome = $"foto deslizante sobre a árvore (linhas de {altura:0} px; experimental)";
        }

        public static RoladorFoto Criar(IntPtr h, int linhasPorClique, Func<Foto> foto, out string motivo)
        {
            motivo = "";
            if (SendMessageTimeout(h, TVM_GETITEMHEIGHT, IntPtr.Zero, IntPtr.Zero, 0x2, 200, out IntPtr r) == IntPtr.Zero)
            { motivo = "a árvore não respondeu"; return null; }
            double alt = r.ToInt64();
            if (alt <= 0 || alt > 200) { motivo = "altura da linha estranha: " + alt; return null; }
            return new RoladorFoto(h, alt, linhasPorClique, foto);
        }

        public override bool Comecar(out string info)
        {
            _linhasEnviadas = 0; _sr = 0; _mostradoS = 0; _mostrando = false; _porLinhas = true;
            _real = _tira = null; _tiraTopo = 0;
            if (Barra(out _, out int max, out int pagina) && max - pagina + 1 <= 0) { info = "cabe inteiro"; return false; }
            info = "";
            // só com o Explorador na frente: a foto é "sempre por cima" e cobriria uma janela que estivesse sobre a árvore
            if (GetForegroundWindow() != GetAncestor(_h, GA_ROOT)) { info = "Explorador atrás de outra janela: linha a linha"; return true; }
            if (!GetClientRect(_h, out RECT rc) || rc.Right <= 0 || rc.Bottom <= 0) return true;
            var p = new POINT();
            ClientToScreen(_h, ref p);
            _x = p.X; _y = p.Y; _w = rc.Right; _hh = rc.Bottom;
            var foto = _foto();
            if (foto == null || !foto.Ok) return true;
            _real = Foto.Capturar(_h, _w, _hh);
            if (_real == null) { info = "a foto da árvore falhou: linha a linha"; return true; }
            _tira = _real;
            _porLinhas = false;
            return true;
        }

        public override bool Ir(double px, out double pct)
        {
            pct = double.NaN;
            double sv = -px;
            if (_porLinhas) return PorLinhas(px);

            // a árvore real anda sempre uma linha à frente do que aparece: a tira já tem o pedaço que vai entrar
            int desejadas = sv > 0 ? -(int)Math.Ceiling(sv / _alturaLinha - 0.001) : (int)Math.Ceiling(-sv / _alturaLinha - 0.001);
            int d = desejadas - _linhasEnviadas;
            bool livre = true;
            if (d != 0)
            {
                var foto = _foto();
                if (!_mostrando) { foto.Mostrar(_x, _y, _w, _hh, Fatia(_mostradoS)); _mostrando = true; }
                var antes = _real;
                for (int i = 0; i < Math.Abs(d); i++)
                    SendMessageTimeout(_h, WM_VSCROLL, new IntPtr(d > 0 ? SB_LINEUP : SB_LINEDOWN), IntPtr.Zero, 0x2, 150, out _);
                _linhasEnviadas = desejadas;
                var depois = Foto.Capturar(_h, _w, _hh);
                if (depois == null) { Falhou(); return PorLinhas(px); }
                int esperado = -d * (int)Math.Round(_alturaLinha);
                int andou = Deslocamento(antes, depois, esperado);
                if (andou == 0) livre = false;            // bateu na ponta
                _sr += andou;
                _real = depois;
                Montar();
            }
            Desenhar(sv);
            return livre;
        }

        /// <summary>Tira nova: o quadro que está na tela mais o pedaço da foto nova que fica entre ele e a árvore real.</summary>
        void Montar()
        {
            int[] f = Fatia(_mostradoS);
            int dist = _sr - _mostradoS;
            if (Math.Abs(dist) >= _hh) { _tira = _real; _tiraTopo = _sr; return; }
            var t = new int[_w * (_hh + Math.Abs(dist))];
            if (dist >= 0)
            {
                Array.Copy(f, 0, t, 0, f.Length);
                Array.Copy(_real, (_hh - dist) * _w, t, f.Length, dist * _w);
                _tiraTopo = _mostradoS;
            }
            else
            {
                Array.Copy(_real, 0, t, 0, -dist * _w);
                Array.Copy(f, 0, t, -dist * _w, f.Length);
                _tiraTopo = _sr;
            }
            _tira = t;
        }

        int[] Fatia(int s)
        {
            int linhas = _tira.Length / _w;
            int topo = Math.Clamp(s - _tiraTopo, 0, Math.Max(0, linhas - _hh));
            if (topo == 0 && linhas == _hh) return _tira;
            var f = new int[_w * _hh];
            Array.Copy(_tira, topo * _w, f, 0, f.Length);
            return f;
        }

        void Desenhar(double sv)
        {
            if (!_mostrando) return;
            int linhas = _tira.Length / _w;
            int topo = Math.Clamp((int)Math.Round(sv) - _tiraTopo, 0, Math.Max(0, linhas - _hh));
            _mostradoS = _tiraTopo + topo;
            _foto().Quadro(_tira, topo);
        }

        /// <summary>Quanto o conteúdo subiu de uma foto para a outra (perto do esperado, ou zero na ponta).</summary>
        int Deslocamento(int[] a, int[] b, int esperado)
        {
            int melhor = 0; double menor = Diferenca(a, b, 0);
            int lo = esperado - 12, hi = esperado + 12;
            for (int d = lo; d <= hi; d++)
            {
                if (d == 0 || Math.Abs(d) >= _hh - 8) continue;
                double v = Diferenca(a, b, d);
                if (v < menor) { menor = v; melhor = d; }
            }
            return melhor;
        }

        /// <summary>Diferença média entre a linha r de a e a linha r − d de b, numa faixa do meio (amostrada).</summary>
        double Diferenca(int[] a, int[] b, int d)
        {
            int x0 = _w * 3 / 10, x1 = _w * 7 / 10;
            int r0 = Math.Max(0, d), r1 = Math.Min(_hh, _hh + d);
            long soma = 0; int n = 0;
            for (int r = r0; r < r1; r += 2)
            {
                int ia = r * _w, ib = (r - d) * _w;
                for (int x = x0; x < x1; x += 3)
                {
                    int pa = a[ia + x], pb = b[ib + x];
                    soma += Math.Abs((pa & 0xFF) - (pb & 0xFF)) + Math.Abs(((pa >> 8) & 0xFF) - ((pb >> 8) & 0xFF)) + Math.Abs(((pa >> 16) & 0xFF) - ((pb >> 16) & 0xFF));
                    n++;
                }
            }
            return n == 0 ? double.MaxValue : (double)soma / n;
        }

        void Falhou()
        {
            _porLinhas = true;
            if (_mostrando) { _foto()?.Esconder(); _mostrando = false; }
        }

        bool PorLinhas(double px)
        {
            int alvo = (int)Math.Round(px / _alturaLinha);
            int d = Math.Clamp(alvo - _linhasEnviadas, -4, 4);
            for (int i = 0; i < Math.Abs(d); i++)
                PostMessage(_h, WM_VSCROLL, new IntPtr(d > 0 ? SB_LINEUP : SB_LINEDOWN), IntPtr.Zero);
            _linhasEnviadas += d;
            return true;
        }

        public override void Fim()
        {
            if (!_mostrando) return;
            // acomoda o que sobrou entre a foto e a árvore real (a folga de ~6 px do topo) e entrega a árvore real
            int de = _mostradoS;
            for (int i = 1; i <= 6 && de != _sr; i++)
            {
                double t = i / 6.0;
                Desenhar(de + (_sr - de) * (1 - (1 - t) * (1 - t)));
                System.Threading.Thread.Sleep(8);
            }
            _foto()?.Esconder();
            _mostrando = false;
        }

        bool Barra(out int pos, out int max, out int pagina)
        {
            var si = new SCROLLINFO { cbSize = (uint)Marshal.SizeOf<SCROLLINFO>(), fMask = SIF_RANGE | SIF_PAGE | SIF_POS };
            bool ok = GetScrollInfo(_h, SB_VERT, ref si);
            pos = si.nPos; max = si.nMax; pagina = (int)si.nPage;
            return ok;
        }

        [StructLayout(LayoutKind.Sequential)] struct SCROLLINFO { public uint cbSize, fMask; public int nMin, nMax; public uint nPage; public int nPos, nTrackPos; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

        [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr h, int bar, ref SCROLLINFO si);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    }
}
