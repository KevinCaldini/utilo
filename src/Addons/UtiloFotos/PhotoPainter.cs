using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Fotos
{
    /// <summary>Um pedaço da saída, em pixels dela: cor já multiplicada pela transparência.</summary>
    sealed class Azulejo { public int X, Y, W, H; public Vector4[] P; }

    /// <summary>De um pixel de saída para o projeto.</summary>
    readonly record struct Vista(double X, double Y, double Escala)
    {
        public Afim ParaMundo => Afim.Anda(0.5, 0.5).Depois(Afim.Escala(1 / Escala, 1 / Escala)).Depois(Afim.Anda(X, Y));
    }

    /// <summary>Desenha uma foto com tudo o que foi feito nela, no tamanho e no lugar pedidos.</summary>
    static class PhotoPainter
    {
        /// <param name="mascaraAVista">Pinta de vermelho o que esta máscara cobre.</param>
        public static Azulejo Pintar(Camada c, Imagem im, Mapa fundo, Vista vista, int x0, int y0, int w, int h, bool fino, Apoio apoio, string mascaraAVista, CancellationToken t)
        {
            var a = c.Ajustes; var mundo = vista.ParaMundo; var paraCamada = mundo.Depois(Geometria.ParaCamada(c)); var paraFoto = mundo.Depois(Geometria.ParaFoto(c, im.W, im.H));
            double reduz = paraFoto.Tamanho, s = Math.Min(8, 1 / reduz);
            double ruidoCor = a.RuidoCor > 0 ? 6 * s : 0, ruidoLuz = a.RuidoLuz > 0 ? 2.2 * s : 0, textura = a.Textura != 0 ? 3.2 * s : 0, nitidez = a.Nitidez > 0 ? 0.9 * s : 0, menor = Math.Min(im.W, im.H);
            double borrao = 0; foreach (var m in c.Mascaras) borrao = Math.Max(borrao, Borrao(m, menor) * s);
            // o fundo que a IA achou: transparente, ou fora de foco atrás do assunto
            bool desfoca = fundo != null && c.Fundo == JeitoDoFundo.Desfocar; double foco = desfoca ? c.FundoForca / 100 * 0.03 * menor * s : 0; var franja = fundo != null && (!desfoca || foco > 0.25) ? apoio.Franja(c, im) : null;
            int margem = (int)Math.Ceiling(Math.Max(2 * ruidoCor, 2 * ruidoLuz) + 3 * Math.Max(textura, nitidez) + 3 * borrao + 3 * foco); if (margem > 0) margem += 2;
            int tw = w + 2 * margem, th = h + 2 * margem, ox = x0 - margem, oy = y0 - margem; var p = new Vector4[tw * th]; var op = new ParallelOptions { CancellationToken = t };

            // 1. a foto, já no lugar e sem o que a censura esconde
            // fora do um para um exato, um pixel de saída lê os vizinhos do dele: a censura cresce essa medida para nenhum de fora ler um de dentro
            bool exato = Math.Abs(reduz - 1) < 1e-6 && c.Giro % 90 == 0 && c.Recorte.Angulo == 0 && a.Distorcao == 0 && a.Aberracao == 0 && Inteiro(paraFoto.E) && Inteiro(paraFoto.F);
            var amostra = new Amostra(im, reduz, fino); var censura = apoio.Censura(c, im, exato ? 0 : 2.8 * Math.Max(1, reduz)); var tarja = censura != null ? new byte[tw * th] : null;
            double aber = a.Aberracao / 100 * 0.006, cx = im.W / 2.0, cy = im.H / 2.0;
            var receita = new Receita(a); var guia = receita.PrecisaDaGuia ? apoio.Guia(c, im) : null; var campos = MaskField.De(c.Mascaras, im.W, im.H);
            bool vizinhos = margem > 0;
            Parallel.For(0, th, op, j =>
            {
                for (int i = 0, o = j * tw; i < tw; i++, o++)
                {
                    var q = paraFoto.De(ox + i, oy + j); if (a.Distorcao != 0) q = Geometria.Lente(q.X, q.Y, im.W, im.H, a.Distorcao);
                    Vector4 v; int esconde = 0; Vector3 cor = default;
                    if (censura != null) esconde = censura.Em(q.X, q.Y, out cor);
                    if (esconde != 0) { v = new(cor, amostra.Em((float)q.X, (float)q.Y).W); if (esconde == 2) tarja[o] = 1; }
                    else
                    {
                        v = amostra.Em((float)q.X, (float)q.Y);
                        if (aber != 0)
                        {
                            Ponto r = new(cx + (q.X - cx) * (1 + aber), cy + (q.Y - cy) * (1 + aber)), b = new(cx + (q.X - cx) * (1 - aber), cy + (q.Y - cy) * (1 - aber));
                            // o vermelho e o azul vêm de outro ponto: se lá está escondido, vale a cor da censura
                            v.X = censura != null && censura.Em(r.X, r.Y, out var k1) != 0 ? k1.X : amostra.Em((float)r.X, (float)r.Y).X; v.Z = censura != null && censura.Em(b.X, b.Y, out var k2) != 0 ? k2.Z : amostra.Em((float)b.X, (float)b.Y).Z;
                        }
                    }
                    if (franja != null && !desfoca && esconde == 0) { double u = q.X / im.W, z = q.Y / im.H; v = new(franja.Limpa(new(v.X, v.Y, v.Z), fundo.Em(u, z), u, z), v.W); }
                    p[o] = v; if (!vizinhos) p[o] = Cor(o, v, q);
                }
            });

            // 2. sem os grãos, antes de qualquer conta que os aumente; 3. a cor; 4. o que olha os vizinhos
            if (vizinhos)
            {
                if (foco > 0.25) { ForaDeFoco(p, tw, th, foco, (i, j) => { var q = Foto(i, j); double u = q.X / im.W, z = q.Y / im.H; float a = fundo.Em(u, z); var k = p[j * tw + i]; return (a, a <= 0.001f ? default : franja.Limpa(new(k.X, k.Y, k.Z), a, u, z)); }); t.ThrowIfCancellationRequested(); }
                if (ruidoLuz > 0.3 || ruidoCor > 0.3) SemGraos(p, tw, th, (float)ruidoLuz, (float)ruidoCor, a); t.ThrowIfCancellationRequested();
                Parallel.For(0, th, op, j => { for (int i = 0, o = j * tw; i < tw; i++, o++) p[o] = Cor(o, p[o], Foto(i, j)); });
                if (textura > 0.25 || nitidez > 0.25) Realcar(p, tw, th, textura, nitidez, a); t.ThrowIfCancellationRequested();
                foreach (var f in campos) if (Borrao(f.M, menor) * s is > 0.25 and var sigma) Embacar(p, tw, th, sigma, (i, j) => { var q = Foto(i, j); return f.Em(q.X / im.W, q.Y / im.H); });
            }

            // 5. a tarja de volta à cor exata, a vinheta, o fundo tirado e a beirada da moldura
            var saida = new Vector4[w * h]; var campoAVista = mascaraAVista == null ? null : campos.FirstOrDefault(f => f.M.Id == mascaraAVista); double vin = a.Vinheta / 100, escala = vista.Escala, raio = Math.Min(c.Raio, Math.Min(c.W, c.H) / 2);
            Parallel.For(0, h, op, j =>
            {
                for (int i = 0; i < w; i++)
                {
                    int o = (j + margem) * tw + i + margem; var l = paraCamada.De(x0 + i, y0 + j); float cobre = Formas.Cobertura(l.X, l.Y, c.W, c.H, raio, escala); if (cobre <= 0) continue;
                    var v = p[o]; var cor = new Vector3(v.X, v.Y, v.Z); bool exata = tarja != null && tarja[o] == 1; var q = Foto(i + margem, j + margem);
                    if (exata && censura.Em(q.X, q.Y, out var k) == 2) cor = k;
                    else if (vin != 0)
                    {
                        double dx = (l.X / c.W - 0.5) * 2, dy = (l.Y / c.H - 0.5) * 2; float d = Tom.Suave(0.35f, 1.35f, (float)Math.Sqrt(dx * dx + dy * dy));
                        cor = vin > 0 ? cor * (1 - 0.85f * (float)vin * d) : cor + (Vector3.One - cor) * (0.85f * (float)-vin * d);
                    }
                    if (campoAVista != null) cor += (new Vector3(0.93f, 0.16f, 0.2f) - cor) * (0.55f * campoAVista.Em(q.X / im.W, q.Y / im.H));
                    float alfa = v.W * cobre * (float)c.Opacidade; if (fundo != null && !desfoca) alfa *= fundo.Em(q.X / im.W, q.Y / im.H);
                    saida[j * w + i] = new(cor * alfa, alfa);
                }
            });
            return new Azulejo { X = x0, Y = y0, W = w, H = h, P = saida };

            Ponto Foto(int i, int j) { var q = paraFoto.De(ox + i, oy + j); return a.Distorcao != 0 ? Geometria.Lente(q.X, q.Y, im.W, im.H, a.Distorcao) : q; }
            Vector4 Cor(int o, Vector4 v, Ponto q)
            {
                if (receita.Nada && campos.Length == 0 || tarja != null && tarja[o] == 1) return v;
                var r = new Vector3(v.X, v.Y, v.Z); double u = q.X / im.W, z = q.Y / im.H;
                if (!receita.Nada) { float luz = 0; Vector4 ar = default; guia?.Em((float)u, (float)z, out luz, out ar); r = receita.Aplicar(r, luz, ar); }
                foreach (var f in campos) if (f.Em(u, z) is > 0.002f and var k) r = Receita.Regional(r, f.M, k);
                return new(r, v.W);
            }
        }

        static bool Inteiro(double v) { v = Math.Abs(v - 0.5 - Math.Round(v - 0.5)); return v < 0.003; }
        static double Borrao(Mascara m, double menor) => m.Desfoque <= 0 ? 0 : m.Desfoque / 100 * 0.025 * menor;

        static void SemGraos(Vector4[] p, int w, int h, float raioLuz, float raioCor, Ajustes a)
        {
            var l = Planos.Canal(p, c => 0.299f * c.X + 0.587f * c.Y + 0.114f * c.Z, w, h); float[] cb = null, cr = null, nl = l;
            if (raioCor > 0.3)
            {
                float e = (float)a.RuidoCor / 100; e = e * e * 0.012f + 1e-5f;
                cb = Planos.Canal(p, c => 0.564f * (c.Z - (0.299f * c.X + 0.587f * c.Y + 0.114f * c.Z)), w, h); cr = Planos.Canal(p, c => 0.713f * (c.X - (0.299f * c.X + 0.587f * c.Y + 0.114f * c.Z)), w, h);
                cb = Planos.Guiado(cb, cb, w, h, raioCor, e); cr = Planos.Guiado(cr, cr, w, h, raioCor, e);
            }
            if (raioLuz > 0.3) { float e = (float)a.RuidoLuz / 100; nl = Planos.Guiado(l, l, w, h, raioLuz, e * e * 0.012f + 1e-6f); }
            Parallel.For(0, h, y =>
            {
                for (int i = y * w, f = i + w; i < f; i++)
                {
                    var c = new Vector3(p[i].X, p[i].Y, p[i].Z); if (cb == null) c += new Vector3(nl[i] - l[i]); else c = new(nl[i] + 1.403f * cr[i], nl[i] - 0.344f * cb[i] - 0.714f * cr[i], nl[i] + 1.773f * cb[i]);
                    p[i] = new(Vector3.Clamp(c, Vector3.Zero, Vector3.One), p[i].W);
                }
            });
        }

        static void Realcar(Vector4[] p, int w, int h, double textura, double nitidez, Ajustes a)
        {
            var l = Planos.Canal(p, c => Tom.Luz(new Vector3(c.X, c.Y, c.Z)), w, h); float[] m = null, n = null;
            if (textura > 0.25) { m = (float[])l.Clone(); Planos.Desfocar(m, w, h, textura); }
            if (nitidez > 0.25) { n = (float[])l.Clone(); Planos.Desfocar(n, w, h, nitidez); }
            float kt = (float)a.Textura / 100 * (a.Textura > 0 ? 1.2f : 0.85f), kn = (float)a.Nitidez / 100 * 2.4f;
            Parallel.For(0, h, y =>
            {
                for (int i = y * w, f = i + w; i < f; i++)
                {
                    float d = 0; if (m != null) d += Math.Clamp(l[i] - m[i], -0.16f, 0.16f) * kt;
                    // diferença muito pequena é grão, não contorno
                    if (n != null) { float x = l[i] - n[i], g = Math.Abs(x); d += x * kn * (g / (g + 0.006f)); }
                    var c = Vector3.Clamp(new Vector3(p[i].X, p[i].Y, p[i].Z) + new Vector3(Math.Clamp(d, -0.35f, 0.35f)), Vector3.Zero, Vector3.One); p[i] = new(c, p[i].W);
                }
            });
        }

        /// <summary>
        /// Só o fundo desfocado, com o assunto por cima. Os pixels do assunto não entram na média: senão a cor dele vazaria em volta, como um
        /// halo. A conta é na luz de verdade, e não na da tela, para os pontos claros abrirem como numa lente.
        /// </summary>
        static void ForaDeFoco(Vector4[] p, int w, int h, double sigma, Func<int, int, (float A, Vector3 Frente)> assunto)
        {
            var a = new float[w * h]; var frente = new Vector3[w * h]; Parallel.For(0, h, y => { for (int x = 0, i = y * w; x < w; x++, i++) (a[i], frente[i]) = assunto(x, y); });
            var l = new float[4][]; for (int k = 0; k < 4; k++) l[k] = new float[w * h];
            Parallel.For(0, w * h, i => { float m = (1 - a[i]) * (1 - a[i]) * p[i].W + 1e-5f; l[0][i] = p[i].X * p[i].X * m; l[1][i] = p[i].Y * p[i].Y * m; l[2][i] = p[i].Z * p[i].Z * m; l[3][i] = m; });
            Parallel.For(0, 4, k => Planos.Desfocar(l[k], w, h, sigma));
            Parallel.For(0, w * h, i => { float s = 1 / Math.Max(1e-7f, l[3][i]); var b = new Vector3(MathF.Sqrt(Math.Max(0, l[0][i] * s)), MathF.Sqrt(Math.Max(0, l[1][i] * s)), MathF.Sqrt(Math.Max(0, l[2][i] * s))); p[i] = new(a[i] <= 0.001f ? b : b + (frente[i] - b) * a[i], p[i].W); });
        }

        static void Embacar(Vector4[] p, int w, int h, double sigma, Func<int, int, float> quanto)
        {
            float[] r = Planos.Canal(p, c => c.X, w, h), g = Planos.Canal(p, c => c.Y, w, h), b = Planos.Canal(p, c => c.Z, w, h); Planos.Desfocar(r, w, h, sigma); Planos.Desfocar(g, w, h, sigma); Planos.Desfocar(b, w, h, sigma);
            Parallel.For(0, h, y => { for (int x = 0, i = y * w; x < w; x++, i++) if (quanto(x, y) is > 0.002f and var k) { var c = new Vector3(p[i].X, p[i].Y, p[i].Z); c += (new Vector3(r[i], g[i], b[i]) - c) * k; p[i] = new(c, p[i].W); } });
        }
    }
}
