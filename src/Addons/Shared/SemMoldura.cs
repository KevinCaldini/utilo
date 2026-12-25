using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Utilo.Addons
{
    /// <summary>
    /// Janela sem a moldura do Windows e, por isso, sem sombra nenhuma: transparente por pixel (sem o preço de uma janela em camadas), com a curva de 8 px e
    /// o risco de 1 px desenhados por ela mesma. O fundo é de quem a usa: o vidro (<see cref="Vidro"/>) ou o material próprio (<see cref="PanelWindow"/>).
    /// A janela precisa nascer com WindowStyle.None, sem WindowChrome e sem AllowsTransparency.
    /// </summary>
    public sealed class SemMoldura
    {
        /// <summary>O canto das janelas do Windows 11.</summary>
        public const double Raio = 8;

        readonly Window _w;
        readonly bool _solta;
        DispatcherTimer _semLegenda;

        IntPtr H => new WindowInteropHelper(_w).Handle;

        /// <summary>Chamar no SourceInitialized.</summary>
        /// <param name="solta">Com botão na barra de tarefas: minimiza e restaura.</param>
        public SemMoldura(Window w, bool solta)
        {
            _w = w; _solta = solta;
            var h = H;
            if (HwndSource.FromHwnd(h) is { } src)
            {
                if (src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                src.AddHook((IntPtr j, int msg, IntPtr wp, IntPtr l, ref bool tratada) => { if (msg == 0x031E /*WM_DWMCOMPOSITIONCHANGED*/) PorPixel(j); return IntPtr.Zero; });
                if (solta) src.AddHook(SemBarraDeTitulo);
            }
            PorPixel(h);
            // sem título nem borda não há moldura, e sem moldura não há sombra. A solta tem menu do sistema e minimizar (o clique no botão da barra);
            // o WS_CAPTION, que o DWM exige para animar, só existe enquanto ela minimiza e volta (Legenda)
            int style = GetWindowLong(h, -16) & ~(0x00080000 | 0x00020000 | 0x00010000 | 0x00C00000 | 0x00040000) | unchecked((int)0x80000000);
            if (solta) style |= 0x00080000 | 0x00020000;
            SetWindowLong(h, -16, style);
            int cantos = 1 /*DWMWCP_DONOTROUND*/; DwmSetWindowAttribute(h, 33, ref cantos, 4);
            Refazer(h);
            w.SizeChanged += (_, __) => RecortarSemPlaca();
            RecortarSemPlaca();
        }

        /// <summary>
        /// Arredonda a superfície e põe o risco de 1 px por cima de tudo. Posto na própria borda da superfície, ele clarearia o que está atrás da janela
        /// em vez do fundo dela.
        /// </summary>
        public static Border Riscar(Border superficie)
        {
            var dentro = superficie.Child; superficie.Child = null;
            superficie.CornerRadius = new CornerRadius(Raio);
            var risco = new Border { CornerRadius = new CornerRadius(Raio), BorderThickness = new Thickness(1), BorderBrush = Tokens.Pincel(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), IsHitTestVisible = false };
            var g = new Grid();
            if (dentro != null) g.Children.Add(dentro);
            g.Children.Add(risco);
            superficie.Child = g;
            return risco;
        }

        /// <summary>
        /// O DWM só anima o minimizar e o restaurar de quem tem WS_CAPTION. Parada na tela com esse estilo, a janela ganha a moldura cinza do
        /// Windows 7: a DefWindowProc a pinta por cima do conteúdo, com os botões antigos, em vários avisos (mouse, foco, uma janela de abrir
        /// arquivo). Então ele entra logo antes de minimizar e sai quando a animação da volta termina.
        /// </summary>
        void Legenda(IntPtr h, bool sim)
        {
            _semLegenda?.Stop();
            int s = GetWindowLong(h, -16), novo = sim ? s | 0x00C00000 : s & ~0x00C00000;
            if (novo == s) return;
            SetWindowLong(h, -16, novo);
            Refazer(h);
        }

        /// <summary>Minimiza com a animação do Windows. Mudar só o WindowState a faria sumir num quadro.</summary>
        public void Minimizar()
        {
            if (_solta) Legenda(H, true);
            _w.WindowState = WindowState.Minimized;
        }

        /// <summary>A janela solta: a tela é a janela inteira, e o Windows não pinta nem reconhece título, borda ou botões dele.</summary>
        IntPtr SemBarraDeTitulo(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool tratada)
        {
            switch (msg)
            {
                // o clique no botão da barra de tarefas e o menu dela
                case 0x0112 /*WM_SYSCOMMAND*/ when (w.ToInt64() & 0xFFF0) is 0xF020 /*SC_MINIMIZE*/ or 0xF120 /*SC_RESTORE*/: Legenda(h, true); break;
                case 0x0005 /*WM_SIZE*/ when w == IntPtr.Zero && (GetWindowLong(h, -16) & 0x00C00000) != 0:
                    if (_semLegenda == null) { _semLegenda = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; _semLegenda.Tick += (_, __) => { _semLegenda.Stop(); var j = H; if (j != IntPtr.Zero && !IsIconic(j)) Legenda(j, false); }; }
                    _semLegenda.Stop(); _semLegenda.Start(); break;
                case 0x0084 /*WM_NCHITTEST*/: tratada = true; return new IntPtr(1 /*HTCLIENT*/);      // nunca os botões do Windows: passar o mouse neles os desenharia
                case 0x0083 /*WM_NCCALCSIZE*/ when w != IntPtr.Zero && !IsIconic(h): tratada = true; break;
                case 0x0085 /*WM_NCPAINT*/ or 0x00AE /*WM_NCUAHDRAWCAPTION*/ or 0x00AF /*WM_NCUAHDRAWFRAME*/: tratada = true; break;
                case 0x0086 /*WM_NCACTIVATE*/: tratada = true; return new IntPtr(1);      // aceita a troca de foco sem deixar repintar nada
            }
            return IntPtr.Zero;
        }

        /// <summary>A transparência do WPF passa a valer na tela, sem desfoque nenhum (região vazia) e sem o preço de uma janela em camadas.</summary>
        static void PorPixel(IntPtr h)
        {
            var nada = CreateRectRgn(0, 0, -1, -1);
            try { var b = new BLURBEHIND { Flags = 3 /*ENABLE | BLURREGION*/, Enable = 1, Region = nada }; DwmEnableBlurBehindWindow(h, ref b); }
            finally { DeleteObject(nada); }
        }

        /// <summary>Desenhada pelo processador a janela não tem transparência: os cantos saem de um recorte, como nas listas.</summary>
        public void RecortarSemPlaca()
        {
            var h = H; if (h == IntPtr.Zero || RenderKit.Modo == RenderMode.Default) return;
            SemSombra.Recortar(h, _w.ActualWidth, _w.ActualHeight, Raio, VisualTreeHelper.GetDpi(_w).DpiScaleX);
        }

        static void Refazer(IntPtr h) => SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);

        [StructLayout(LayoutKind.Sequential)] struct BLURBEHIND { public uint Flags; public int Enable; public IntPtr Region; public int Maximizado; }
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("dwmapi.dll")] static extern int DwmEnableBlurBehindWindow(IntPtr h, ref BLURBEHIND b);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    }
}
