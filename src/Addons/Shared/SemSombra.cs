using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace Utilo.Addons
{
    /// <summary>
    /// Nenhum menu, lista, dica ou painel do Utilo tem sombra na barra de tarefas (regra no CLAUDE.md, "Sombra zero"). Há dois casos:
    ///
    /// Popup (menu, lista suspensa, dica, aviso): sombra nenhuma. O com transparência não ganha sombra do Windows; o opaco perde a
    /// moldura que o DWM desenha, e com ela a sombra (<see cref="Menu"/>).
    ///
    /// Painel de vidro: o acrílico vem da mesma moldura que a sombra, então ele fica com a pequena. O que não pode é ela cair na barra
    /// de tarefas. O Windows põe a janela por cima da barra toda vez que ela é ativada (um clique, a volta do foco, uma lista que
    /// fecha), e era aí que a sombra aparecia, às vezes sim, às vezes não. <see cref="Painel"/> corrige a ordem dentro do próprio
    /// pedido do Windows, antes de qualquer quadro.
    /// </summary>
    public static class SemSombra
    {
        // ---------------- popups ----------------

        /// <summary>Tira tudo o que faz o Windows desenhar sombra em volta deste popup. Vale chamar de novo.</summary>
        public static void Menu(IntPtr h)
        {
            if (h == IntPtr.Zero) return;
            SemClasse(h);
            int v = 1; Dwm(h, 2 /*DWMWA_NCRENDERING_POLICY = DISABLED*/, v);
            v = 0; Dwm(h, 4 /*DWMWA_ALLOW_NCPAINT*/, v);
            v = 1; Dwm(h, 33 /*DWMWA_WINDOW_CORNER_PREFERENCE = DONOTROUND*/, v);
            v = unchecked((int)0xFFFFFFFE); Dwm(h, 34 /*DWMWA_BORDER_COLOR = NONE*/, v);
            // o de transparência é desenhado inteiro pelo WPF: não há moldura para recolher
            if ((GetWindowLongPtr(h, -20).ToInt64() & 0x80000 /*WS_EX_LAYERED*/) != 0) return;
            var m = new MARGINS();
            DwmExtendFrameIntoClientArea(h, ref m);
        }

        /// <summary>A sombra antiga do Windows (CS_DROPSHADOW), que é uma janela à parte atrás desta.</summary>
        static void SemClasse(IntPtr h)
        {
            const int CS_DROPSHADOW = 0x20000, GCL_STYLE = -26;
            long classe = GetClassLongPtr(h, GCL_STYLE).ToInt64();
            if ((classe & CS_DROPSHADOW) != 0) SetClassLongPtr(h, GCL_STYLE, new IntPtr(classe & ~CS_DROPSHADOW));
        }

        /// <summary>O mesmo para a janela em que este elemento está (dica, conteúdo de um Popup).</summary>
        public static void Menu(Visual dentro) { if (PresentationSource.FromVisual(dentro) is HwndSource j) Menu(j.Handle); }

        /// <summary>Aplica a cada abertura: o WPF cria uma janela nova para o Popup toda vez.</summary>
        public static T Vestir<T>(T p) where T : Popup { p.Opened += (_, __) => { if (p.Child != null) Menu(p.Child); }; return p; }

        /// <summary>
        /// Cantos redondos de um popup opaco. Sem a moldura do DWM não há canto do Windows: a janela é recortada, em pixels, na medida
        /// da borda de 1 px que o conteúdo desenha.
        /// </summary>
        public static void Recortar(IntPtr h, double largura, double altura, double raio, double escala)
        {
            int w = (int)Math.Round(largura * escala), a = (int)Math.Round(altura * escala), d = (int)Math.Round(raio * 2 * escala);
            if (h == IntPtr.Zero || w <= 0 || a <= 0) return;
            var r = CreateRoundRectRgn(0, 0, w + 1, a + 1, d, d);
            if (SetWindowRgn(h, r, true) == 0) DeleteObject(r);     // aceita, a região passa a ser da janela
        }

        // ---------------- painéis de vidro ----------------

        const int WM_WINDOWPOSCHANGING = 0x46, WM_WINDOWPOSCHANGED = 0x47, WM_THEMECHANGED = 0x31A, WM_DWMCOMPOSITIONCHANGED = 0x31E, WM_DWMCOLORIZATIONCOLORCHANGED = 0x320;
        const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;

        /// <summary>
        /// Mantém uma janela "sempre por cima" logo abaixo da barra de tarefas, quem quer que a mova, e reafirma os cantos
        /// (<see cref="Tokens.Cantos"/>: é deles que sai o tamanho da sombra) quando o tema ou o DWM mudam. Janela comum não é tocada.
        /// </summary>
        public static void Painel(Window w, int cantos)
        {
            // a sombra sai só do arredondamento (medido: com NCRENDERING desligado, sem borda ou com a janela recortada ela continua igual)
            void Reafirmar() { var h = new WindowInteropHelper(w).Handle; if (h != IntPtr.Zero) { SemClasse(h); Dwm(h, 33, cantos); } }
            w.Loaded += (_, __) => Reafirmar(); w.IsVisibleChanged += (_, __) => Reafirmar(); w.Activated += (_, __) => Reafirmar(); w.Deactivated += (_, __) => Reafirmar();
            void Ligar(IntPtr h)
            {
                SemClasse(h); Dwm(h, 33, cantos);
                HwndSource.FromHwnd(h)?.AddHook((IntPtr j, int msg, IntPtr wp, IntPtr lp, ref bool tratada) =>
                {
                    switch (msg)
                    {
                        case WM_WINDOWPOSCHANGING:
                            var p = Marshal.PtrToStructure<WINDOWPOS>(lp);
                            // só os pedidos de "por cima de tudo": os que dizem atrás de quem ficar já escolheram
                            if ((p.flags & SWP_NOZORDER) != 0 || p.hwndInsertAfter != IntPtr.Zero && p.hwndInsertAfter != new IntPtr(-1) || !PorCima(j)) break;
                            if (Barra(j) is var barra && barra == IntPtr.Zero) break;
                            p.hwndInsertAfter = barra;
                            Marshal.StructureToPtr(p, lp, false);
                            break;
                        case WM_WINDOWPOSCHANGED:
                            // acabou de virar "sempre por cima": só agora dá para pedir o lugar abaixo da barra
                            if ((Marshal.PtrToStructure<WINDOWPOS>(lp).flags & SWP_NOZORDER) == 0 && PorCima(j)) Abaixo(j);
                            break;
                        case WM_THEMECHANGED or WM_DWMCOMPOSITIONCHANGED or WM_DWMCOLORIZATIONCOLORCHANGED:
                            Dwm(j, 33, cantos);
                            break;
                    }
                    return IntPtr.Zero;
                });
            }
            var ja = new WindowInteropHelper(w).Handle;
            if (ja != IntPtr.Zero) Ligar(ja); else w.SourceInitialized += (_, __) => Ligar(new WindowInteropHelper(w).Handle);
        }

        static bool PorCima(IntPtr h) => (GetWindowLongPtr(h, -20).ToInt64() & 0x8 /*WS_EX_TOPMOST*/) != 0;

        /// <summary>Se a janela está por cima da barra, passa para baixo dela.</summary>
        static void Abaixo(IntPtr h)
        {
            var barra = Barra(h);
            if (barra == IntPtr.Zero) return;
            // da janela para baixo: encontrar a barra quer dizer que ela está sendo coberta
            for (var x = GetWindow(h, 2 /*GW_HWNDNEXT*/); x != IntPtr.Zero && PorCima(x); x = GetWindow(x, 2))
                if (x == barra) { SetWindowPos(h, barra, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE); return; }
        }

        /// <summary>
        /// A barra de tarefas do monitor da janela (ou a principal), se ela estiver "sempre por cima". Zero num jogo ou vídeo em tela
        /// cheia: o Windows a tira dessa faixa, e ficar abaixo dela esconderia o painel.
        /// </summary>
        /// <param name="qualquer">Devolve a barra mesmo fora dessa faixa.</param>
        public static IntPtr Barra(IntPtr h, bool qualquer = false)
        {
            var principal = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
            var monitor = MonitorFromWindow(h, 2);
            if (principal != IntPtr.Zero && MonitorFromWindow(principal, 2) != monitor)
                for (var x = IntPtr.Zero; (x = FindWindowEx(IntPtr.Zero, x, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero;)
                    if (MonitorFromWindow(x, 2) == monitor && (qualquer || PorCima(x))) return x;
            return principal != IntPtr.Zero && (qualquer || PorCima(principal)) ? principal : IntPtr.Zero;
        }

        static void Dwm(IntPtr h, int atributo, int valor)
        {
            // Windows 10 não conhece todos: devolve um erro, sem efeito nenhum
            try { DwmSetWindowAttribute(h, atributo, ref valor, 4); }
            catch (DllNotFoundException ex) { Falha.Registrar(ex); }
        }

        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] static extern IntPtr GetClassLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetClassLongPtrW")] static extern IntPtr SetClassLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr pai, IntPtr depois, string classe, string titulo);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr r, bool redesenha);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    }
}
