using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.DXGI;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Destaque do cursor, ondas dos cliques e o zoom no clique. O mouse é só perguntado ao Windows a cada quadro, sem gancho nenhum: com o motor
    /// parado não sobra nada ligado.
    /// </summary>
    sealed class EfeitosDoCursor : IDisposable
    {
        readonly record struct Onda(double X, double Y, double T);
        readonly List<Onda> _ondas = new();
        double _antes, _zoom = 1, _vz, _fx = 0.5, _fy = 0.5, _ate;
        bool _apertado;
        Textura _seta; IntPtr _qual; int _hx, _hy;

        /// <summary>O pedaço da imagem que aparece, já com o zoom.</summary>
        public Vector4 Visto { get; private set; } = Gpu.Inteiro;
        public double X { get; private set; }
        public double Y { get; private set; }
        public bool Dentro { get; private set; }

        /// <summary>Verdadeiro: há algo para redesenhar (o destaque andou, uma onda ou o zoom).</summary>
        public bool Andar(Ajustes a, Tela t, double agora)
        {
            var c = a.Atual; double ax = X, ay = Y, az = _zoom; bool era = _apertado, dentro = Dentro;
            double dt = Math.Clamp(agora - _antes, 0, 0.1); _antes = agora;
            GetCursorPos(out var p);
            var l = t.Lugar;
            X = l.W > 0 ? (p.X - l.X) / (double)l.W : -1; Y = l.H > 0 ? (p.Y - l.Y) / (double)l.H : -1;
            Dentro = X >= 0 && Y >= 0 && X <= 1 && Y <= 1;
            // o bit de baixo conta um clique mais curto que um quadro
            short e = GetAsyncKeyState(1), d = GetAsyncKeyState(2); bool ap = (e & 0x8000) != 0 || (d & 0x8000) != 0;
            bool clicou = ap && !_apertado || !ap && !_apertado && ((e | d) & 1) != 0; _apertado = ap;
            if (clicou && Dentro)
            {
                if (c.DestacarCliques) _ondas.Add(new(X, Y, agora));
                if (c.ZoomNoClique) { if (_zoom < 1.02) (_fx, _fy) = (X, Y); _ate = agora + 2.2; }
            }
            _ondas.RemoveAll(o => agora - o.T > 0.55);

            bool perto = c.ZoomNoClique && agora < _ate; double alvo = perto ? c.ZoomForca : 1;
            // mola sem balanço: chega rápido e para macio
            const double w = 9;
            _vz += (w * w * (alvo - _zoom) - 2 * w * _vz) * dt; _zoom = Math.Max(1, _zoom + _vz * dt);
            if (_zoom < 1.0005 && !perto) { _zoom = 1; _vz = 0; }
            if (perto && Dentro)
            {
                if (ap) _ate = Math.Max(_ate, agora + 1.2);      // arrastando: continua perto
                double k = 1 - Math.Exp(-dt * 4); _fx += (X - _fx) * k; _fy += (Y - _fy) * k;
            }
            double lado = 1 / _zoom;
            Visto = new((float)Math.Clamp(_fx - lado / 2, 0, 1 - lado), (float)Math.Clamp(_fy - lado / 2, 0, 1 - lado), (float)lado, (float)lado);
            return _ondas.Count > 0 || _zoom != az || _zoom > 1 || (ax != X || ay != Y || era != _apertado || dentro != Dentro) && (c.DestacarCursor || a.Cursor && !t.CursorNaImagem);
        }

        /// <summary>Por cima da imagem principal, que está em "r" (frações do alvo de w x h pixels).</summary>
        public void Desenhar(Gpu g, Ajustes a, Cena cena, Tela t, Vector4 r, int w, int h, double agora)
        {
            Vector2 Ponto(double x, double y) => new((float)(r.X + (x - Visto.X) / Visto.Z * r.Z), (float)(r.Y + (y - Visto.Y) / Visto.W * r.W));
            void Disco(double x, double y, double raio, double opaco, double anel, Vector4 cor)
            {
                var c = Ponto(x, y); if (c.X < r.X || c.Y < r.Y || c.X > r.X + r.Z || c.Y > r.Y + r.W) return;
                float dw = (float)(raio * 2 / w), dh = (float)(raio * 2 / h);
                g.Pintar("PsDisco", new Parametros { Ret = new(c.X - dw / 2, c.Y - dh / 2, dw, dh), Uv = Gpu.Inteiro, Tam = new((float)raio * 2, (float)raio * 2, 1, 1), A = new((float)opaco, 0, (float)anel, 0.5f), B = cor }, null, null, true);
            }
            double u = h / 1080.0 * Math.Sqrt(1 / Visto.Z);
            if (cena.DestacarCursor && Dentro) Disco(X, Y, 34 * u, _apertado ? 0.5 : 0.32, 0, new(1, 0.84f, 0.25f, 1));
            if (cena.DestacarCliques) foreach (var o in _ondas)
            {
                double k = Math.Clamp((agora - o.T) / 0.5, 0, 1), s = 1 - Math.Pow(1 - k, 3);
                Disco(o.X, o.Y, (12 + 42 * s) * u, 1 - k, 3.5 * u, new(0.30f, 0.76f, 1, 1));
            }
            if (a.Cursor && !t.CursorNaImagem && t.Metodo != "teste" && Dentro) Seta(g, r, Ponto(X, Y), t, w, h);
        }

        void Seta(Gpu g, Vector4 r, Vector2 c, Tela t, int w, int h)
        {
            var i = new CURSORINFO { Size = Marshal.SizeOf<CURSORINFO>() };
            if (!GetCursorInfo(ref i) || (i.Flags & 1) == 0 || i.Cursor == IntPtr.Zero) return;
            if (i.Cursor != _qual) { _seta?.Dispose(); _seta = null; _qual = i.Cursor; try { _seta = Copiar(g, i.Cursor); } catch (System.ComponentModel.Win32Exception ex) { Fala.Falha("cursor", ex); } }
            if (_seta == null) return;
            double kx = r.Z / Visto.Z / t.W, ky = r.W / Visto.W / t.H;
            g.Pintar("PsImagem", new Parametros { Ret = new((float)(c.X - _hx * kx), (float)(c.Y - _hy * ky), (float)(_seta.W * kx), (float)(_seta.H * ky)), Uv = Gpu.Inteiro, Tam = new((float)(_seta.W * kx * w), (float)(_seta.H * ky * h), _seta.W, _seta.H), A = new(1, 0, 0, 0) }, _seta.Le, null, true);
        }

        unsafe Textura Copiar(Gpu g, IntPtr cursor)
        {
            if (!GetIconInfo(cursor, out var ic)) throw new System.ComponentModel.Win32Exception();
            _hx = ic.X; _hy = ic.Y;
            GetObject(ic.Cor != IntPtr.Zero ? ic.Cor : ic.Mascara, Marshal.SizeOf<BITMAP>(), out var bm);
            int w = Math.Max(1, bm.W), h = Math.Max(1, ic.Cor != IntPtr.Zero ? bm.H : bm.H / 2);
            DeleteObject(ic.Cor); DeleteObject(ic.Mascara);
            // desenhado sobre preto e sobre branco: a diferença entre os dois é a transparência, também nos cursores antigos sem ela
            var dc = CreateCompatibleDC(IntPtr.Zero);
            var bi = new BITMAPINFOHEADER { Size = 40, W = w, H = -h, Planes = 1, Bits = 32 };
            var bmp = CreateDIBSection(dc, ref bi, 0, out var bits, IntPtr.Zero, 0); var velho = SelectObject(dc, bmp);
            var preto = new uint[w * h]; var saida = new uint[w * h]; var v = new Span<uint>((void*)bits, w * h);
            v.Clear(); DrawIconEx(dc, 0, 0, cursor, w, h, 0, IntPtr.Zero, 3); GdiFlush(); v.CopyTo(preto);
            v.Fill(0xFFFFFF); DrawIconEx(dc, 0, 0, cursor, w, h, 0, IntPtr.Zero, 3); GdiFlush();
            for (int n = 0; n < saida.Length; n++)
            {
                uint b = preto[n], c = v[n]; int alfa = 255 - Math.Clamp((int)((c >> 8) & 255) - (int)((b >> 8) & 255), 0, 255);
                if (alfa == 0) continue;
                uint Sem(int d) => (uint)Math.Min(255, ((b >> d) & 255) * 255 / alfa) << d;
                saida[n] = Sem(0) | Sem(8) | Sem(16) | (uint)alfa << 24;
            }
            SelectObject(dc, velho); DeleteObject(bmp); DeleteDC(dc);
            var t = g.Nova(w, h, alvo: false);
            fixed (uint* p = saida) g.Ctx.UpdateSubresource(t.Tex, 0, null, (IntPtr)p, (uint)w * 4, 0);
            return t;
        }

        public void Dispose() { _seta?.Dispose(); _seta = null; }

        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int Size, Flags; public IntPtr Cursor; public PT P; }
        [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public int Icone, X, Y; public IntPtr Mascara, Cor; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int Tipo, W, H, Linha; public ushort Planos, Bits; public IntPtr Dados; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int Size, W, H; public ushort Planes, Bits; public uint Comp, Tam; public int Px, Py; public uint Usadas, Importantes; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out PT p);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO i);
        [DllImport("user32.dll", SetLastError = true)] static extern bool GetIconInfo(IntPtr h, out ICONINFO i);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr h, int w, int a, uint passo, IntPtr fundo, uint f);
        [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] static extern int GetObject(IntPtr h, int n, out BITMAP b);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr h);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr h);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER b, uint uso, out IntPtr bits, IntPtr s, uint o);
    }
}
