using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static Utilo.Addons.Moldura.Native;

namespace Utilo.Addons.Moldura
{
    /// <summary>
    /// Uma faixa da moldura: janela em camadas (WS_EX_LAYERED) com transparência por pixel, que deixa todo clique passar
    /// (WS_EX_TRANSPARENT), nunca fica ativa (WS_EX_NOACTIVATE) e não aparece no Alt+Tab nem na barra (WS_EX_TOOLWINDOW).
    /// A imagem é entregue ao Windows por UpdateLayeredWindow e descartada na hora: a faixa não guarda bitmap nenhum.
    /// </summary>
    sealed class Piece : NativeWindow
    {
        public Piece(RECT r, IntPtr owner, bool topmost)
        {
            CreateHandle(new CreateParams
            {
                Caption = "Utilo.Moldura",
                X = r.Left, Y = r.Top, Width = Math.Max(1, r.Width), Height = Math.Max(1, r.Height),
                Style = WS_POPUP,
                ExStyle = WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | (topmost ? WS_EX_TOPMOST : 0),
                Parent = owner, // dona = Área de Trabalho: fica sempre logo acima dela e atrás dos programas
            });
            int pref = 1; // DWMWCP_DONOTROUND: a faixa já tem o próprio desenho
            DwmSetWindowAttribute(Handle, 33, ref pref, 4);
        }

        public bool Alive => Handle != IntPtr.Zero && IsWindow(Handle);

        public void Destroy()
        {
            try { if (Handle != IntPtr.Zero) DestroyHandle(); } catch { }
        }

        /// <summary>Mostra (na camada certa) ou esconde.</summary>
        public void Place(bool topmost, IntPtr owner, bool visible)
        {
            var h = Handle;
            if (h == IntPtr.Zero) return;
            if (!visible) { ShowWindow(h, 0 /*SW_HIDE*/); return; }
            const uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER;
            if (topmost) { SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, flags); return; }
            // logo acima da Área de Trabalho: abaixo da janela que está imediatamente acima dela
            var prev = owner == IntPtr.Zero ? IntPtr.Zero : GetWindow(owner, GW_HWNDPREV);
            if (prev == h) SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, flags | 0x4 /*SWP_NOZORDER*/);
            else SetWindowPos(h, prev == IntPtr.Zero ? HWND_TOP : prev, 0, 0, 0, 0, flags);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x0084: m.Result = new IntPtr(-1); return;          // WM_NCHITTEST: HTTRANSPARENT
                case 0x0021: m.Result = new IntPtr(3); return;           // WM_MOUSEACTIVATE: MA_NOACTIVATE
                case 0x02E0: Overlay.Schedule(); m.Result = IntPtr.Zero; return; // WM_DPICHANGED: refaz na escala nova
            }
            base.WndProc(ref m);
        }

        /// <summary>Desenha a faixa (pixels da tela) e entrega ao Windows, já na posição e no tamanho certos.</summary>
        public unsafe void Paint(RECT r, Shape shape, Look look, RECT monitor)
        {
            int w = r.Width, h = r.Height;
            if (Handle == IntPtr.Zero || w <= 0 || h <= 0) return;
            IntPtr screen = IntPtr.Zero, mem = IntPtr.Zero, dib = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                screen = GetDC(IntPtr.Zero);
                mem = CreateCompatibleDC(screen);
                var bmi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
                dib = CreateDIBSection(mem, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero || bits == IntPtr.Zero) return;
                old = SelectObject(mem, dib);

                uint* px = (uint*)bits;
                double mw = Math.Max(1, monitor.Width), mh = Math.Max(1, monitor.Height);
                for (int y = 0; y < h; y++)
                {
                    double sy = r.Top + y + 0.5;
                    double v = (sy - monitor.Top) / mh;
                    uint* row = px + (long)y * w;
                    for (int x = 0; x < w; x++)
                    {
                        double sx = r.Left + x + 0.5;
                        double d = shape.Distance(sx, sy);
                        double a = d + 0.5;               // cobertura da moldura (borda suavizada de 1 px)
                        if (a <= 0) { row[x] = 0; continue; }
                        if (a > 1) a = 1;
                        look.Color((sx - monitor.Left) / mw, v, out float cr, out float cg, out float cb);
                        // fio fino na beirada de dentro, como a borda das janelas do Windows 11
                        double line = 1 - Math.Abs(d - 0.5);
                        if (line > 0 && look.LineAlpha > 0)
                        {
                            float l = (float)(line * look.LineAlpha);
                            cr += (look.LineR - cr) * l; cg += (look.LineG - cg) * l; cb += (look.LineB - cb) * l;
                        }
                        uint A = (uint)Math.Round(a * 255);
                        uint R = (uint)Math.Clamp(Math.Round(cr * a), 0, 255), G = (uint)Math.Clamp(Math.Round(cg * a), 0, 255), B = (uint)Math.Clamp(Math.Round(cb * a), 0, 255);
                        row[x] = (A << 24) | (R << 16) | (G << 8) | B;
                    }
                }

                var pos = new POINT { X = r.Left, Y = r.Top };
                var size = new SIZE { W = w, H = h };
                var src = new POINT();
                var blend = new BLENDFUNCTION { BlendOp = 0 /*AC_SRC_OVER*/, SourceConstantAlpha = 255, AlphaFormat = 1 /*AC_SRC_ALPHA*/ };
                if (!UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref blend, 2 /*ULW_ALPHA*/))
                    Shell.Log("desenhar faixa: erro " + Marshal.GetLastWin32Error());
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(mem, old);
                if (dib != IntPtr.Zero) DeleteObject(dib);
                if (mem != IntPtr.Zero) DeleteDC(mem);
                if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen);
            }
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    }

    /// <summary>O "buraco" da moldura: a área de trabalho menos a espessura, com os cantos arredondados.</summary>
    readonly struct Shape
    {
        readonly double _cx, _cy, _hx, _hy, _r;
        readonly bool _empty;

        public Shape(RECT work, int thickness, int radius)
        {
            double l = work.Left + thickness, t = work.Top + thickness, r = work.Right - thickness, b = work.Bottom - thickness;
            _empty = r <= l || b <= t;
            _cx = (l + r) / 2; _cy = (t + b) / 2;
            _hx = Math.Max(0, (r - l) / 2); _hy = Math.Max(0, (b - t) / 2);
            _r = Math.Min(radius, Math.Min(_hx, _hy));
        }

        /// <summary>Distância (px) até a beirada do buraco: negativa dentro dele (sem moldura), positiva na moldura.</summary>
        public double Distance(double x, double y)
        {
            if (_empty) return 1e6;
            double qx = Math.Abs(x - _cx) - (_hx - _r), qy = Math.Abs(y - _cy) - (_hy - _r);
            double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
            return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - _r;
        }
    }

    /// <summary>Cor da moldura em cada ponto: Mica (papel de parede desfocado e tingido) ou cor sólida.</summary>
    sealed class Look
    {
        float _r, _g, _b, _tint;
        Backdrop _back;
        public float LineR, LineG, LineB, LineAlpha;

        public static Look For(Config c, bool light, string monKey)
        {
            var k = new Look();
            bool lightFrame;
            switch (c.Style)
            {
                case "preto": k.Set(0x18, 0x1A, 0x1F); lightFrame = false; break;
                case "branco": k.Set(0xF3, 0xF5, 0xF8); lightFrame = true; break;
                default:
                    // Mica: escuro #202020, claro #F3F3F3, com um pouco da cor do papel de parede por baixo
                    if (light) k.Set(0xF3, 0xF3, 0xF3); else k.Set(0x20, 0x20, 0x20);
                    k._tint = light ? 0.74f : 0.84f;
                    k._back = Overlay.BackdropOf(monKey);
                    lightFrame = light;
                    break;
            }
            if (lightFrame) { k.LineR = k.LineG = k.LineB = 0; k.LineAlpha = 0.08f; }
            else { k.LineR = k.LineG = k.LineB = 255; k.LineAlpha = 0.09f; }
            return k;
        }

        void Set(byte r, byte g, byte b) { _r = r; _g = g; _b = b; }

        public void Color(double u, double v, out float r, out float g, out float b)
        {
            if (_back == null) { r = _r; g = _g; b = _b; return; }
            _back.Sample(u, v, out float wr, out float wg, out float wb);
            r = _r * _tint + wr * (1 - _tint);
            g = _g * _tint + wg * (1 - _tint);
            b = _b * _tint + wb * (1 - _tint);
        }
    }
}
