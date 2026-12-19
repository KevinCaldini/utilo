using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// A janela de um monitor: do topo do monitor até a beira de cima da barra de tarefas (ou o fim da área de
    /// trabalho, se a barra não está embaixo nesse monitor). Por isso nada passa por cima da barra: o que desce além
    /// dessa linha simplesmente some "atrás" dela.
    ///
    /// Desenho: uma grade pequena (cada ponto = 2 a 4 pixels da tela) esticada sem suavizar, numa janela comum
    /// desenhada pela placa de vídeo, com fundo transparente pelo DWM. Em camadas só com opacidade fixa
    /// (WS_EX_LAYERED + LWA_ALPHA) e WS_EX_TRANSPARENT: o clique e o foco passam direto para o que está embaixo.
    /// </summary>
    sealed class Tela
    {
        public readonly Native.RECT Area;     // pixels da tela
        public readonly int W, H, Sim;        // grade e pixels da tela por ponto
        public readonly IEfeito Efeito;
        public readonly IntPtr Monitor;
        readonly Window _win;
        readonly Image _img;
        WriteableBitmap _bmp;
        uint[] _buf;
        IntPtr _hwnd;
        public bool Mostrando { get; private set; }

        public Tela(IntPtr monitor, Native.RECT area, double scale, string efeito, Random rnd)
        {
            Monitor = monitor;
            Area = area;
            Sim = Math.Max(2, (int)Math.Round(2 * scale));
            W = Math.Max(8, (area.Right - area.Left + Sim - 1) / Sim);
            H = Math.Max(8, (area.Bottom - area.Top + Sim - 1) / Sim);
            Efeito = Efeitos.Registro[efeito].Criar();
            Efeito.Iniciar(W, H, scale / Sim, rnd);

            _img = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(_img, BitmapScalingMode.NearestNeighbor);
            _win = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = false, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                ShowActivated = false, Focusable = false, IsHitTestVisible = false, Background = Brushes.Transparent, Title = "Utilo.Clima",
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, Width = 10, Height = 10, Content = _img,
            };
            _win.SourceInitialized += (_, __) => Preparar();
        }

        void Preparar()
        {
            _hwnd = new WindowInteropHelper(_win).Handle;
            long ex = Native.GetWindowLongPtr(_hwnd, -20).ToInt64();
            Native.SetWindowLongPtr(_hwnd, -20, new IntPtr(ex | 0x80 | 0x08000000 | 0x20 | 0x80000 /*TOOLWINDOW|NOACTIVATE|TRANSPARENT|LAYERED*/));
            Native.SetLayeredWindowAttributes(_hwnd, 0, 255, 2 /*LWA_ALPHA*/);
            var m = new Native.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            Native.DwmExtendFrameIntoClientArea(_hwnd, ref m);
            int v = 1; Native.DwmSetWindowAttribute(_hwnd, 33 /*CORNER: não arredondar*/, ref v, 4);
            v = 1; Native.DwmSetWindowAttribute(_hwnd, 12 /*EXCLUDED_FROM_PEEK*/, ref v, 4);
            v = unchecked((int)0xFFFFFFFE); Native.DwmSetWindowAttribute(_hwnd, 34 /*BORDER_COLOR: nenhuma*/, ref v, 4);
            var src = HwndSource.FromHwnd(_hwnd);
            if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
            src?.AddHook(Hook);
            Native.SetWindowPos(_hwnd, IntPtr.Zero, Area.Left, Area.Top, Area.Right - Area.Left, Area.Bottom - Area.Top, 0x0010 | 0x0004 /*NOACTIVATE|NOZORDER*/);
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            switch (msg)
            {
                case 0x0084: handled = true; return new IntPtr(-1);  // WM_NCHITTEST: HTTRANSPARENT
                case 0x0021: handled = true; return new IntPtr(3);   // WM_MOUSEACTIVATE: MA_NOACTIVATE
                case 0x02E0: Clima.Refazer(); break;                  // WM_DPICHANGED
                case 0x0046: // WM_WINDOWPOSCHANGING: sempre no lugar e no tamanho exatos
                    var wp = Marshal.PtrToStructure<Native.WINDOWPOS>(l);
                    wp.x = Area.Left; wp.y = Area.Top; wp.cx = Area.Right - Area.Left; wp.cy = Area.Bottom - Area.Top; wp.flags &= ~0x3u;
                    Marshal.StructureToPtr(wp, l, false);
                    break;
            }
            return IntPtr.Zero;
        }

        /// <summary>Mostra na camada do modo: por cima de tudo, ou logo acima da Área de Trabalho.</summary>
        public void Mostrar(bool topmost, IntPtr desktop)
        {
            if (!Mostrando)
            {
                _bmp ??= new WriteableBitmap(W, H, 96, 96, PixelFormats.Pbgra32, null);
                _buf ??= new uint[W * H];
                _img.Source = _bmp;
                if (!_win.IsVisible) _win.Show();
                Mostrando = true;
            }
            Camada(topmost, desktop);
        }

        public void Camada(bool topmost, IntPtr desktop)
        {
            if (_hwnd == IntPtr.Zero) return;
            const uint f = 0x0001 | 0x0002 | 0x0010 | 0x0040 | 0x0200; // NOSIZE|NOMOVE|NOACTIVATE|SHOWWINDOW|NOOWNERZORDER
            if (topmost)
            {
                if (Native.GetWindowLongPtr(_hwnd, -8) != IntPtr.Zero) Native.SetWindowLongPtr(_hwnd, -8, IntPtr.Zero);
                Native.SetWindowPos(_hwnd, new IntPtr(-1), 0, 0, 0, 0, f);
                return;
            }
            // só a Área de Trabalho: dona = a Área de Trabalho (fica sempre logo acima dela, atrás dos programas)
            if (Native.GetWindowLongPtr(_hwnd, -8) != desktop) Native.SetWindowLongPtr(_hwnd, -8 /*GWLP_HWNDPARENT*/, desktop);
            Native.SetWindowPos(_hwnd, new IntPtr(-2) /*NOTOPMOST*/, 0, 0, 0, 0, f);
            var prev = desktop == IntPtr.Zero ? IntPtr.Zero : Native.GetWindow(desktop, 3 /*GW_HWNDPREV*/);
            if (prev != _hwnd && prev != IntPtr.Zero) Native.SetWindowPos(_hwnd, prev, 0, 0, 0, 0, f);
        }

        /// <summary>Esconde e solta a imagem (a simulação fica parada onde estava).</summary>
        public void Esconder()
        {
            if (!Mostrando) return;
            Mostrando = false;
            _win.Hide();
            _img.Source = null;
            _bmp = null; _buf = null;
        }

        public void Quadro(double dt)
        {
            if (!Mostrando || _bmp == null) return;
            Efeito.Passo(dt);
            Array.Clear(_buf);
            Efeito.Desenhar(_buf);
            _bmp.WritePixels(new Int32Rect(0, 0, W, H), _buf, W * 4, 0);
        }

        public void Fechar()
        {
            Esconder();
            try { _win.Close(); } catch { }
        }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct MARGINS { public int Left, Right, Top, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }
        public delegate bool MonitorEnumProc(IntPtr h, IntPtr dc, ref RECT r, IntPtr data);
        public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFO mi);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc proc, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr h, int type, out uint x, out uint y);
        [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
        [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

        public static string ClassOf(IntPtr h)
        {
            var sb = new System.Text.StringBuilder(128);
            GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }
    }
}
