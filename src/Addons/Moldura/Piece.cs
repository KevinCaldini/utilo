using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static Utilo.Addons.Moldura.Native;

namespace Utilo.Addons.Moldura
{
    /// <summary>
    /// Uma faixa da moldura: janela em camadas (WS_EX_LAYERED) com transparência por pixel, que deixa todo clique passar
    /// (WS_EX_TRANSPARENT), nunca fica ativa (WS_EX_NOACTIVATE) e não aparece no Alt+Tab nem na barra (WS_EX_TOOLWINDOW).
    /// A imagem é entregue ao Windows por UpdateLayeredWindow e descartada na hora: a faixa não guarda bitmap nenhum.
    /// No estilo Nativo, o próprio Windows desfoca o que está atrás (acrílico do DWM, como a barra de tarefas). Esse
    /// desfoque sempre ocupa a janela inteira, então no acrílico cada janela é um retângulo que é só moldura.
    /// </summary>
    sealed class Piece : NativeWindow
    {
        bool _acrylic, _fundo;
        uint _tint;
        /// <summary>Marca lida pelo Clima na Tela (outra extensão): esta janela é só fundo, a neve passa por cima dela.</summary>
        const string MarcaFundo = "Utilo.Fundo";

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
            // a "espiada" das miniaturas da barra (parar o mouse em cima de uma prévia) esconde todas as janelas menos
            // a espiada: a moldura fica de fora e continua na tela
            int peek = 1;
            DwmSetWindowAttribute(Handle, 12 /*DWMWA_EXCLUDED_FROM_PEEK*/, ref peek, 4);
            // nenhuma borda nem sombra do Windows em volta da faixa
            int none = unchecked((int)0xFFFFFFFE);
            DwmSetWindowAttribute(Handle, 34 /*DWMWA_BORDER_COLOR: DWMWA_COLOR_NONE*/, ref none, 4);
            int off = 1;
            DwmSetWindowAttribute(Handle, 2 /*DWMWA_NCRENDERING_POLICY*/, ref off, 4); // DWMNCRP_DISABLED: sem sombra
            int notr = 1;
            DwmSetWindowAttribute(Handle, 3 /*DWMWA_TRANSITIONS_FORCEDISABLED*/, ref notr, 4);
        }

        public bool Alive => Handle != IntPtr.Zero && IsWindow(Handle);

        /// <summary>Estilo Transparente: a faixa só repõe o papel de parede, então fica atrás dos efeitos do Clima na Tela.</summary>
        public void Fundo(bool on)
        {
            if (on == _fundo || Handle == IntPtr.Zero) return;
            _fundo = on;
            if (on) SetProp(Handle, MarcaFundo, new IntPtr(1));
            else RemoveProp(Handle, MarcaFundo);
        }

        public void Destroy()
        {
            Fundo(false);
            try { if (Handle != IntPtr.Zero) DestroyHandle(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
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

        /// <summary>Liga ou desliga o desfoque acrílico do Windows atrás da faixa. Devolve false se o Windows recusar.</summary>
        public bool Acrylic(bool on, uint tint)
        {
            if (Handle == IntPtr.Zero) return false;
            if (on == _acrylic && (!on || tint == _tint)) return true;
            bool ok = SetAccent(Handle, on ? 4 /*ACCENT_ENABLE_ACRYLICBLURBEHIND*/ : 0, tint);
            if (!ok) return false;
            _acrylic = on; _tint = tint;
            return true;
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
                        double cov = d + 0.5;             // cobertura da moldura (borda suavizada de 1 px)
                        if (cov <= 0)
                        {
                            row[x] = 0;
                            continue;
                        }
                        if (cov > 1) cov = 1;
                        float cr, cg, cb, ta;
                        if (look.Photo != null && shape.InHole(sx, sy) && (look.Cantos & shape.Canto(sx, sy)) != 0)
                        {
                            // Transparente, fora da curva mas dentro do retângulo do buraco, com uma janela ali embaixo para
                            // arredondar: o próprio papel de parede. Sem janela, cai no caso de baixo (alfa 0, nada pintado)
                            look.Photo.Sample(r.Left + x - monitor.Left, r.Top + y - monitor.Top, out cr, out cg, out cb);
                            ta = 1;
                        }
                        else
                        {
                            look.Color((sx - monitor.Left) / mw, v, out cr, out cg, out cb);
                            ta = look.Alpha;
                        }
                        // camada da cor (opaca, ou véu sobre o acrílico) e, por cima, o fio fino da beirada de dentro
                        float pr = cr * ta, pg = cg * ta, pb = cb * ta, pa = ta;
                        double line = 1 - Math.Abs(d - 0.5);
                        if (line > 0 && look.LineAlpha > 0)
                        {
                            float la = (float)(line * look.LineAlpha);
                            pr = look.LineR * la + pr * (1 - la);
                            pg = look.LineG * la + pg * (1 - la);
                            pb = look.LineB * la + pb * (1 - la);
                            pa = la + pa * (1 - la);
                        }
                        float k = (float)cov;
                        uint A = (uint)Math.Clamp(Math.Round(pa * k * 255), 0, 255);
                        uint R = (uint)Math.Clamp(Math.Round(pr * k), 0, A), G = (uint)Math.Clamp(Math.Round(pg * k), 0, A), B = (uint)Math.Clamp(Math.Round(pb * k), 0, A);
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

        static bool SetAccent(IntPtr h, int state, uint tint)
        {
            // AccentFlags 2: usa a cor; sem os bits de borda (0x20/0x40/0x80/0x100), que desenham um fio cinza em volta
            var accent = new ACCENT_POLICY { AccentState = state, AccentFlags = state == 0 ? 0 : 2, GradientColor = tint };
            int size = Marshal.SizeOf<ACCENT_POLICY>();
            IntPtr p = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, p, false);
                var data = new WINCOMPATTRDATA { Attribute = 19 /*WCA_ACCENT_POLICY*/, Data = p, SizeOfData = size };
                return SetWindowCompositionAttribute(h, ref data);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
            finally { Marshal.FreeHGlobal(p); }
        }

        [StructLayout(LayoutKind.Sequential)] struct ACCENT_POLICY { public int AccentState, AccentFlags; public uint GradientColor; public int AnimationId; }
        [StructLayout(LayoutKind.Sequential)] struct WINCOMPATTRDATA { public int Attribute; public IntPtr Data; public int SizeOfData; }
        [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(IntPtr h, ref WINCOMPATTRDATA data);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    }

    /// <summary>O "buraco" da moldura: a área de trabalho menos a espessura, com cada canto no seu raio.</summary>
    readonly struct Shape
    {
        readonly double _cx, _cy, _hx, _hy, _tl, _tr, _bl, _br;
        readonly bool _empty;

        public Shape(RECT work, (int top, int bottom, int left, int right) e, int tl, int tr, int bl, int br)
        {
            double l = work.Left + e.left, t = work.Top + e.top, r = work.Right - e.right, b = work.Bottom - e.bottom;
            _empty = r <= l || b <= t;
            _cx = (l + r) / 2; _cy = (t + b) / 2;
            _hx = Math.Max(0, (r - l) / 2); _hy = Math.Max(0, (b - t) / 2);
            double max = Math.Min(_hx, _hy);
            _tl = Math.Min(tl, max); _tr = Math.Min(tr, max); _bl = Math.Min(bl, max); _br = Math.Min(br, max);
        }

        /// <summary>Dentro do retângulo do buraco (sem contar a curva dos cantos).</summary>
        public bool InHole(double x, double y) => !_empty && Math.Abs(x - _cx) < _hx && Math.Abs(y - _cy) < _hy;

        /// <summary>O canto mais perto do ponto: 1 superior esquerdo, 2 superior direito, 4 inferior esquerdo, 8 inferior direito.</summary>
        public int Canto(double x, double y) => x < _cx ? (y < _cy ? 1 : 4) : (y < _cy ? 2 : 8);

        /// <summary>Distância (px) até a beirada do buraco: negativa dentro dele (sem moldura), positiva na moldura.</summary>
        public double Distance(double x, double y)
        {
            if (_empty) return 1e6;
            double rad = x < _cx ? (y < _cy ? _tl : _bl) : (y < _cy ? _tr : _br);
            double qx = Math.Abs(x - _cx) - (_hx - rad), qy = Math.Abs(y - _cy) - (_hy - rad);
            double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
            return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - rad;
        }
    }

    /// <summary>
    /// Cor da moldura em cada ponto. Nativo: véu da cor do tema sobre o acrílico do Windows (ou, sem acrílico, sobre o
    /// papel de parede desfocado). Preto e Branco: cor sólida.
    /// </summary>
    sealed class Look
    {
        float _r, _g, _b, _tint;
        Backdrop _back;
        /// <summary>Transparente: papel de parede nítido para o pedaço de fora da curva (o resto da faixa fica vazio).</summary>
        public Photo Photo;
        /// <summary>Transparente: quais cantos têm uma janela embaixo e por isso são pintados (bits de Shape.Canto).</summary>
        public int Cantos;
        public float Alpha = 1;
        public float LineR, LineG, LineB, LineAlpha;
        /// <summary>Usa o acrílico do Windows (o desfoque vem do DWM).</summary>
        public bool Acrylic;
        /// <summary>Cor do acrílico do DWM (AABBGGRR).</summary>
        public uint AccentTint;

        public static Look For(Config c, bool light, bool acrylic, string monKey)
        {
            var k = new Look();
            bool lightFrame;
            switch (c.Style)
            {
                case "preto": k.Set(0x18, 0x1A, 0x1F); lightFrame = false; break;
                case "branco": k.Set(0xF3, 0xF5, 0xF8); lightFrame = true; break;
                // sem preenchimento: só o fio fino da beirada mostra a curva (cor do tema do Windows)
                case "transparente":
                    k.Set(0, 0, 0); k.Alpha = 0; lightFrame = light;
                    var ph = Overlay.PhotoOf(monKey);
                    k.Photo = ph != null && ph.HasImage ? ph : null;
                    break;
                default:
                    lightFrame = light;
                    if (light) k.Set(0xF3, 0xF3, 0xF3); else k.Set(0x20, 0x20, 0x20);
                    if (acrylic)
                    {
                        // como a barra de tarefas: o Windows desfoca o que está atrás e a cor do tema fica por cima, translúcida
                        k.Acrylic = true;
                        k.Alpha = light ? 0.58f : 0.62f;
                        k.AccentTint = light ? 0x20F3F3F3u : 0x20202020u;
                    }
                    else
                    {
                        // sem acrílico (transparência desligada no Windows): papel de parede desfocado e tingido
                        // como a barra de tarefas e o Iniciar: superfície neutra (#F3F3F3 / #202020 a ~82%), com a cor do
                        // papel de parede só como um brilho leve e quase sem saturação por baixo
                        k._tint = light ? 0.80f : 0.84f;
                        k._back = Overlay.BackdropOf(monKey);
                    }
                    break;
            }
            // sem fio na beirada: só a cor da moldura, sem contorno cinza nem sombra
            k.LineAlpha = 0;
            return k;
        }

        void Set(byte r, byte g, byte b) { _r = r; _g = g; _b = b; }

        public void Color(double u, double v, out float r, out float g, out float b)
        {
            if (_back == null) { r = _r; g = _g; b = _b; return; }
            _back.Sample(u, v, out float wr, out float wg, out float wb);
            // tira quase toda a saturação (fica 25% da cor), para não puxar o tom forte do papel de parede
            float l = 0.299f * wr + 0.587f * wg + 0.114f * wb;
            wr = l + (wr - l) * 0.25f; wg = l + (wg - l) * 0.25f; wb = l + (wb - l) * 0.25f;
            r = _r * _tint + wr * (1 - _tint);
            g = _g * _tint + wg * (1 - _tint);
            b = _b * _tint + wb * (1 - _tint);
        }
    }
}
