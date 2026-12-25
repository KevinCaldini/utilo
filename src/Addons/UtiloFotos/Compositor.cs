using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Fotos
{
    /// <summary>De onde o desenho tira as fotos e os recortes de fundo, e o que ele já mediu delas.</summary>
    sealed class Apoio
    {
        readonly Func<string, Imagem> _imagem; readonly Func<string, Mapa> _mapa; readonly object _vez = new();
        readonly LinkedList<(string K, Serie<Censura> C, Lazy<Guia> G)> _guias = new(); readonly LinkedList<(string K, Serie<Censura> C, double F, CensorMap M)> _censuras = new();
        readonly LinkedList<((string, Serie<Censura>, string, double) K, Lazy<Franja> V)> _franjas = new(); readonly LinkedList<((string, double) K, Lazy<Mapa> V)> _macios = new();
        public Apoio(Func<string, Imagem> imagem, Func<string, Mapa> mapa) { _imagem = imagem; _mapa = mapa; }
        public Imagem Imagem(string k) => k == null ? null : _imagem(k);
        public Mapa Mapa(string k) => k == null ? null : _mapa(k);
        public void Limpar() { lock (_vez) { _guias.Clear(); _censuras.Clear(); _franjas.Clear(); _macios.Clear(); } BrushRaster.Limpar(); }

        /// <summary>O recorte do fundo desta camada, com a beirada na maciez pedida.</summary>
        public Mapa Fundo(Camada c)
        {
            if (Mapa(c.SemFundo) is not { } m) return null; if (c.FundoBorda <= 0) return m; return Um(_macios, (c.SemFundo, c.FundoBorda), 3, () => Utilo.Addons.Fotos.Franja.Amaciar(m, c.FundoBorda));
        }
        /// <summary>As cores de cada lado da beirada do recorte.</summary>
        public Franja Franja(Camada c, Imagem im) => Fundo(c) is { } m ? Um(_franjas, (c.Imagem, c.Censuras, c.SemFundo, c.FundoBorda), 6, () => new Franja(im, m, Censura(c, im, 2.0 * Math.Max(im.W, im.H) / Utilo.Addons.Fotos.Franja.Lado))) : null;
        T Um<K, T>(LinkedList<(K K, Lazy<T> V)> l, K k, int teto, Func<T> faz)
        {
            Lazy<T> r = null; lock (_vez) { for (var n = l.First; n != null; n = n.Next) if (n.Value.K.Equals(k)) { r = n.Value.V; l.Remove(n); l.AddFirst(n); break; } if (r == null) { l.AddFirst((k, r = new(faz))); while (l.Count > teto) l.RemoveLast(); } }
            return r.Value;
        }

        public CensorMap Censura(Camada c, Imagem im, double folga)
        {
            if (c.Censuras.Count == 0) return null;
            lock (_vez)
            {
                for (var n = _censuras.First; n != null; n = n.Next) if (n.Value.K == c.Imagem && n.Value.F == folga && n.Value.C == c.Censuras) return n.Value.M;
                var m = new CensorMap(c.Censuras, im, folga); _censuras.AddFirst((c.Imagem, c.Censuras, folga, m)); while (_censuras.Count > 6) _censuras.RemoveLast(); return m;
            }
        }

        public Guia Guia(Camada c, Imagem im)
        {
            Lazy<Guia> g = null;
            lock (_vez)
            {
                for (var n = _guias.First; n != null; n = n.Next) if (n.Value.K == c.Imagem && n.Value.C == c.Censuras) { g = n.Value.G; break; }
                if (g == null) { g = new(() => Medir(c, im)); _guias.AddFirst((c.Imagem, c.Censuras, g)); while (_guias.Count > 12) _guias.RemoveLast(); }
            }
            return g.Value;
        }
        Guia Medir(Camada c, Imagem im)
        {
            double k = Math.Min(1, Utilo.Addons.Fotos.Guia.Lado / (double)Math.Max(im.W, im.H)); int w = Math.Max(1, (int)Math.Round(im.W * k)), h = Math.Max(1, (int)Math.Round(im.H * k)); var p = new Vector4[w * h]; var a = new Amostra(im, 1 / k, false); var cs = Censura(c, im, 2 / k);
            Parallel.For(0, h, y => { for (int x = 0; x < w; x++) { double u = (x + 0.5) / w * im.W, v = (y + 0.5) / h * im.H; p[y * w + x] = cs != null && cs.Em(u, v, out var cor) != 0 ? new(cor, 1) : a.Em((float)u, (float)v); } });
            return new Guia(p, w, h);
        }
    }

    /// <summary>As camadas já desenhadas numa vista: arrastar uma não refaz as outras.</summary>
    sealed class CacheDeCamadas
    {
        readonly LinkedList<(Camada C, Vista V, int W, int H, bool Fino, string M, Azulejo A)> _v = new(); long _peso;
        public Azulejo Achar(Camada c, Vista v, int w, int h, bool fino, string m) { lock (_v) for (var n = _v.First; n != null; n = n.Next) if (n.Value.V == v && n.Value.W == w && n.Value.H == h && (n.Value.Fino || !fino) && n.Value.M == m && n.Value.C.Equals(c)) { _v.Remove(n); _v.AddFirst(n); return n.Value.A; } return null; }
        public void Guardar(Camada c, Vista v, int w, int h, bool fino, string m, Azulejo a) { lock (_v) { _v.AddFirst((c, v, w, h, fino, m, a)); _peso += a.P.LongLength; while (_v.Count > 1 && _peso * 16 > 160L << 20) { _peso -= _v.Last.Value.A.P.LongLength; _v.RemoveLast(); } } }
        public void Limpar() { lock (_v) { _v.Clear(); _peso = 0; } }
    }

    /// <summary>
    /// Junta as molduras visíveis, da de baixo para a de cima, com a transparência e a mesclagem de cada uma. A tela e o arquivo são este mesmo
    /// código: o que se vê é o que sai.
    /// </summary>
    static class Compositor
    {
        /// <summary>Um retângulo do projeto em w × h pixels. Cor multiplicada pela transparência, de 0 a 1.</summary>
        public static Vector4[] Compor(Composicao comp, Vista vista, int w, int h, bool fino, Apoio apoio, CancellationToken t, CacheDeCamadas cache = null, string mascaraAVista = null)
        {
            var r = new Vector4[w * h];
            foreach (var c in comp.Camadas)
            {
                if (!c.Visivel || c.Opacidade <= 0 || c.W <= 0 || c.H <= 0) continue; t.ThrowIfCancellationRequested();
                var a = cache?.Achar(c, vista, w, h, fino, mascaraAVista); if (a == null) { a = Uma(c, vista, w, h, fino, apoio, t, mascaraAVista); if (a != null) cache?.Guardar(c, vista, w, h, fino, mascaraAVista, a); }
                if (a != null) Juntar(r, w, a, c.Mistura);
            }
            return r;
        }

        /// <summary>Uma camada sozinha, só no pedaço da saída que ela toca.</summary>
        static Azulejo Uma(Camada c, Vista v, int w, int h, bool fino, Apoio apoio, CancellationToken t, string mascara)
        {
            var b = c.Contorno(); int x0 = (int)Math.Clamp(Math.Floor((b.X - v.X) * v.Escala - 1), 0, w), y0 = (int)Math.Clamp(Math.Floor((b.Y - v.Y) * v.Escala - 1), 0, h);
            int x1 = (int)Math.Clamp(Math.Ceiling((b.Direita - v.X) * v.Escala + 1), 0, w), y1 = (int)Math.Clamp(Math.Ceiling((b.Embaixo - v.Y) * v.Escala + 1), 0, h); if (x1 <= x0 || y1 <= y0) return null;
            if (!c.EhFoto) return Formas.Pintar(c, v, x0, y0, x1 - x0, y1 - y0, t);
            var im = apoio.Imagem(c.Imagem); return im == null ? null : PhotoPainter.Pintar(c, im, apoio.Fundo(c), v, x0, y0, x1 - x0, y1 - y0, fino, apoio, mascara, t);
        }

        static void Juntar(Vector4[] r, int w, Azulejo a, Mistura m) => Parallel.For(0, a.H, y =>
        {
            int o = (a.Y + y) * w + a.X, i = y * a.W;
            for (int x = 0; x < a.W; x++, o++, i++)
            {
                var s = a.P[i]; if (s.W <= 0) continue; var b = r[o]; if (b.W <= 0) { r[o] = s; continue; }
                if (m != Mistura.Normal)
                {
                    Vector3 cs = new Vector3(s.X, s.Y, s.Z) / s.W, cb = new Vector3(b.X, b.Y, b.Z) / b.W, n = Misturar(cb, cs, m); cs += (n - cs) * b.W; s = new(cs * s.W, s.W);
                }
                r[o] = s + b * (1 - s.W);
            }
        });

        static Vector3 Misturar(Vector3 b, Vector3 s, Mistura m)
        {
            switch (m)
            {
                case Mistura.Multiplicar: return b * s;
                case Mistura.Tela: return b + s - b * s;
                case Mistura.Escurecer: return Vector3.Min(b, s);
                case Mistura.Clarear: return Vector3.Max(b, s);
                case Mistura.Diferenca: return Vector3.Abs(b - s);
                case Mistura.Sobrepor: return new(Dura(s.X, b.X), Dura(s.Y, b.Y), Dura(s.Z, b.Z));
                case Mistura.LuzSuave: return new(Macia(b.X, s.X), Macia(b.Y, s.Y), Macia(b.Z, s.Z));
                default: return s;
            }
            static float Dura(float x, float y) => y <= 0.5f ? 2 * x * y : 1 - 2 * (1 - x) * (1 - y);
            static float Macia(float b, float s) { if (s <= 0.5f) return b - (1 - 2 * s) * b * (1 - b); float d = b <= 0.25f ? ((16 * b - 12) * b + 4) * b : MathF.Sqrt(b); return b + (2 * s - 1) * (d - b); }
        }

        // ------------------------------------------------ para os 8 bits ------------------------------------------------
        /// <summary>Para a tela do Windows: azul, verde, vermelho e transparência, multiplicados.</summary>
        public static void ParaTela(Vector4[] p, int w, int h, byte[] v) => Parallel.For(0, h, y =>
        {
            for (int i = y * w, f = i + w; i < f; i++) { var c = Vector4.Clamp(p[i], Vector4.Zero, Vector4.One) * 255 + new Vector4(0.5f); int o = i * 4; byte a = (byte)c.W; v[o] = Math.Min(a, (byte)c.Z); v[o + 1] = Math.Min(a, (byte)c.Y); v[o + 2] = Math.Min(a, (byte)c.X); v[o + 3] = a; }
        });

        /// <summary>Para um arquivo: vermelho, verde, azul e transparência, sem multiplicar. Onde é transparente, a cor é zero: nada fica escondido ali.</summary>
        public static void ParaArquivo(Vector4[] p, int w, int h, byte[] v, int em, Vector3? fundo) => Parallel.For(0, h, y =>
        {
            for (int i = y * w, f = i + w; i < f; i++)
            {
                var c = Vector4.Clamp(p[i], Vector4.Zero, Vector4.One); int o = em + i * 4;
                if (fundo is { } m) c = new(new Vector3(c.X, c.Y, c.Z) + m * (1 - c.W), 1); else if (c.W < 0.5f / 255) { v[o] = v[o + 1] = v[o + 2] = v[o + 3] = 0; continue; } else if (c.W < 1) c = new(c.X / c.W, c.Y / c.W, c.Z / c.W, c.W);
                c = Vector4.Clamp(c, Vector4.Zero, Vector4.One) * 255 + new Vector4(0.5f); v[o] = (byte)c.X; v[o + 1] = (byte)c.Y; v[o + 2] = (byte)c.Z; v[o + 3] = (byte)c.W;
            }
        });
    }
}
