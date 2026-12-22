using System;
using System.Runtime.InteropServices;

namespace Utilo.Addons.ScrollSuave
{
    /// <summary>
    /// Janela de "foto" por cima do painel lateral do Explorador (experimental). A árvore do Windows só anda em linhas
    /// inteiras e o deslize próprio dela termina em 5 a 45 ms (medido no PC do Kevin, qualquer tempo pedido): para o olho
    /// é um salto. Aqui a árvore de verdade pula para a posição final escondida embaixo desta janela, que mostra uma tira
    /// feita com a foto de antes e a de depois e desliza por pixels até lá. No fim a janela some e fica a árvore real.
    ///
    /// - A janela é em camadas e transparente ao mouse (WS_EX_TRANSPARENT): cliques, arrastar e a roda vão para a árvore
    ///   de baixo, que já está na posição final.
    /// - As fotos vêm de PrintWindow na própria árvore (não da tela), então a nossa janela nunca entra na foto.
    /// - Nada é injetado no Explorador; ele só recebe WM_VSCROLL (o mesmo que clicar na seta da barra) e WM_PRINT.
    /// A janela é criada numa linha própria com fila de mensagens; quem desenha é a linha da animação (UpdateLayeredWindow).
    /// </summary>
    sealed class Foto : IDisposable
    {
        readonly WorkerThread _linha = new("Utilo.ScrollSuave.Foto");
        readonly WndProc _proc;     // guardado: o coletor de lixo nunca solta a função da janela
        IntPtr _janela;
        bool _visivel;

        // superfície da janela (32 bits, de cima para baixo)
        IntPtr _dc, _dib, _bits, _velho;
        int _w, _h;

        public Foto()
        {
            _proc = (h, m, w, l) => DefWindowProc(h, m, w, l);
            _linha.Invoke(() =>
            {
                var wc = new WNDCLASSEX
                {
                    cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc),
                    hInstance = GetModuleHandle(null), lpszClassName = "Utilo.ScrollSuave.Foto",
                };
                RegisterClassEx(ref wc);   // já registrada (motor refeito): segue com a existente
                _janela = CreateWindowEx(WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST,
                    "Utilo.ScrollSuave.Foto", "", WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
            });
        }

        public bool Ok => _janela != IntPtr.Zero;

        /// <summary>Foto da área da árvore (pixels BGRA, linha a linha). Nulo se não deu.</summary>
        public static int[] Capturar(IntPtr arvore, int w, int h)
        {
            IntPtr tela = GetDC(IntPtr.Zero);
            IntPtr dc = CreateCompatibleDC(tela);
            ReleaseDC(IntPtr.Zero, tela);
            var bi = Bmi(w, h);
            IntPtr dib = CreateDIBSection(dc, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero) { DeleteDC(dc); return null; }
            IntPtr velho = SelectObject(dc, dib);
            try
            {
                if (!PrintWindow(arvore, dc, PW_CLIENTONLY | PW_RENDERFULLCONTENT)) return null;
                GdiFlush();
                var px = new int[w * h];
                Marshal.Copy(bits, px, 0, px.Length);
                return px;
            }
            finally { SelectObject(dc, velho); DeleteObject(dib); DeleteDC(dc); }
        }

        /// <summary>Põe a janela exatamente sobre a área da árvore (pixels da tela) e mostra a imagem dada.</summary>
        public void Mostrar(int x, int y, int w, int h, int[] imagem)
        {
            Superficie(w, h);
            Marshal.Copy(imagem, 0, _bits, w * h);
            Atualizar(x, y);
            if (!_visivel)
            {
                SetWindowPos(_janela, HWND_TOPMOST, x, y, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
                _visivel = true;
            }
        }

        /// <summary>Mostra a faixa da tira que começa na linha <paramref name="topo"/> (a janela já está no lugar).</summary>
        public void Quadro(int[] tira, int topo)
        {
            if (!_visivel || _bits == IntPtr.Zero) return;
            int linhas = tira.Length / _w;
            topo = Math.Clamp(topo, 0, Math.Max(0, linhas - _h));
            Marshal.Copy(tira, topo * _w, _bits, _w * _h);
            Atualizar(int.MinValue, 0);
        }

        public void Esconder()
        {
            if (!_visivel) return;
            _visivel = false;
            SetWindowPos(_janela, IntPtr.Zero, 0, 0, 0, 0, SWP_NOACTIVATE | SWP_HIDEWINDOW | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER);
        }

        void Atualizar(int x, int y)
        {
            var tam = new SIZE { cx = _w, cy = _h };
            var origem = new POINT();
            var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255 };
            if (x == int.MinValue) UpdateLayeredWindow(_janela, IntPtr.Zero, IntPtr.Zero, ref tam, _dc, ref origem, 0, ref blend, ULW_OPAQUE);
            else
            {
                var pos = new POINT { X = x, Y = y };
                UpdateLayeredWindowPos(_janela, IntPtr.Zero, ref pos, ref tam, _dc, ref origem, 0, ref blend, ULW_OPAQUE);
            }
        }

        void Superficie(int w, int h)
        {
            if (_dc != IntPtr.Zero && w == _w && h == _h) return;
            Soltar();
            IntPtr tela = GetDC(IntPtr.Zero);
            _dc = CreateCompatibleDC(tela);
            ReleaseDC(IntPtr.Zero, tela);
            var bi = Bmi(w, h);
            _dib = CreateDIBSection(_dc, ref bi, 0, out _bits, IntPtr.Zero, 0);
            _velho = SelectObject(_dc, _dib);
            _w = w; _h = h;
        }

        void Soltar()
        {
            if (_dc == IntPtr.Zero) return;
            SelectObject(_dc, _velho); DeleteObject(_dib); DeleteDC(_dc);
            _dc = _dib = _bits = IntPtr.Zero;
        }

        public void Dispose()
        {
            Esconder();
            Soltar();
            var j = _janela; _janela = IntPtr.Zero;
            try { if (j != IntPtr.Zero) _linha.Invoke(() => DestroyWindow(j)); }
            catch (InvalidOperationException ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            _linha.Dispose();
        }

        static BITMAPINFO Bmi(int w, int h) => new()
        {
            biSize = (uint)Marshal.SizeOf<BITMAPINFO>() - 4, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32,
        };

        // ---------------- Windows ----------------

        const uint WS_POPUP = 0x80000000, WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80,
                   WS_EX_NOACTIVATE = 0x8000000, WS_EX_TOPMOST = 0x8;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_HIDEWINDOW = 0x80;
        static readonly IntPtr HWND_TOPMOST = new(-1);
        const uint PW_CLIENTONLY = 0x1, PW_RENDERFULLCONTENT = 0x2, ULW_OPAQUE = 0x4;

        delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASSEX
        {
            public uint cbSize, style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; public IntPtr hIconSm;
        }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFO
        {
            public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
            public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
            public uint bmiColors;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")]
        static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, IntPtr pos, ref SIZE size, IntPtr src, ref POINT srcPt, int key, ref BLENDFUNCTION b, uint flags);
        [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")]
        static extern bool UpdateLayeredWindowPos(IntPtr h, IntPtr dst, ref POINT pos, ref SIZE size, IntPtr src, ref POINT srcPt, int key, ref BLENDFUNCTION b, uint flags);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    }
}
