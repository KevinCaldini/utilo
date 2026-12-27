using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// As miniaturas das molduras, cada uma com os seus ajustes e sem as outras. São feitas fora da linha da interface, uma por vez, no tamanho
    /// em que aparecem; delas também saem o histograma e o ajuste automático.
    /// </summary>
    sealed class LayerThumbs
    {
        const int Lado = 176; const int Guarda = 160;
        public sealed class Pronta { public Camada De; public BitmapSource Foto; public byte[] Bgra; public int W, H; }
        readonly UtiloFotosViewModel _m; readonly Dictionary<string, Pronta> _prontas = new(); readonly LinkedList<Camada> _fila = new(); readonly LinkedList<(Camada C, BitmapSource B)> _avulsas = new(); bool _anda, _parado;
        /// <summary>A miniatura desta moldura ficou pronta.</summary>
        public event Action<string> Chegou;
        public LayerThumbs(UtiloFotosViewModel m) { _m = m; }

        /// <summary>O que muda o desenho dela; o lugar, a opacidade e a ordem não mudam.</summary>
        static Camada So(Camada c) => c with { Id = "", Nome = "", X = 0, Y = 0, Giro = 0, Opacidade = 1, Mistura = Mistura.Normal, Visivel = true, Presa = false };

        /// <summary>A que há agora, ainda que de antes da última mudança; a nova é pedida.</summary>
        public Pronta De(Camada c)
        {
            var s = So(c); _prontas.TryGetValue(c.Id, out var p); if (p != null && p.De.Equals(s)) return p;
            for (var n = _fila.First; n != null; n = n.Next) if (n.Value.Id == c.Id) { _fila.Remove(n); break; }
            _fila.AddLast(c); Andar(); return p;
        }

        async void Andar()
        {
            if (_anda || _parado) return; _anda = true;
            try
            {
                while (_fila.First is { } n && !_parado)
                {
                    var c = n.Value; _fila.RemoveFirst(); if (_m.Atual.De(c.Id) is not { } agora) continue; c = agora; var s = So(c);
                    try { var p = await Task.Run(() => Fazer(s, Lado)); if (_parado) return; _prontas[c.Id] = p; } catch (ErroDeFoto ex) { Falha.Registrar(ex); _prontas[c.Id] = new Pronta { De = s }; }
                    Chegou?.Invoke(c.Id);
                }
                foreach (var k in _prontas.Keys.Where(k => _m.Atual.De(k) == null).ToArray()) _prontas.Remove(k);
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally { _anda = false; }
        }

        Pronta Fazer(Camada s, int lado)
        {
            double k = Math.Min(1, lado / Math.Max(s.W, s.H)); int w = Math.Max(1, (int)Math.Round(s.W * k)), h = Math.Max(1, (int)Math.Round(s.H * k));
            var v = Compositor.Compor(new Composicao { Tela = new(0, 0, s.W, s.H), Camadas = new(s) }, new Vista(0, 0, k), w, h, true, _m.Apoio, default); var b = new byte[w * h * 4]; Compositor.ParaTela(v, w, h, b);
            var i = BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null, b, w * 4); i.Freeze(); return new Pronta { De = s, Foto = i, Bgra = b, W = w, H = h };
        }

        /// <summary>Uma miniatura solta (os filtros), com as últimas guardadas.</summary>
        public async Task<BitmapSource> Avulsa(Camada c, int lado)
        {
            var s = So(c); for (var n = _avulsas.First; n != null; n = n.Next) if (n.Value.C.Equals(s)) { _avulsas.Remove(n); _avulsas.AddFirst(n); return n.Value.B; }
            var p = await Task.Run(() => Fazer(s, lado)); if (_parado) return null; _avulsas.AddFirst((s, p.Foto)); while (_avulsas.Count > Guarda) _avulsas.RemoveLast(); return p.Foto;
        }
        public Task<Pronta> Crua(Camada c, int lado) { var s = So(c); return Task.Run(() => Fazer(s, lado)); }

        public void Limpar() { _prontas.Clear(); _avulsas.Clear(); _fila.Clear(); }
        public void Parar() { _parado = true; Limpar(); }
        public void Voltar() => _parado = false;
    }

    /// <summary>A varinha: exposição, contraste, luzes, sombras e temperatura medidos na própria foto.</summary>
    static class AutoAdjust
    {
        public static Ajustes De(LayerThumbs.Pronta p, Ajustes a)
        {
            var h = new int[256]; double r = 0, g = 0, b = 0; int n = 0, cinzas = 0;
            for (int i = 0; i + 3 < p.Bgra.Length; i += 4)
            {
                if (p.Bgra[i + 3] < 250) continue; int bb = p.Bgra[i], gg = p.Bgra[i + 1], rr = p.Bgra[i + 2]; int l = (int)(0.2126 * rr + 0.7152 * gg + 0.0722 * bb + 0.5); h[Math.Min(255, l)]++; n++;
                // o branco se mede no que já é quase cinza: um céu ou uma parede colorida enganariam a conta
                int max = Math.Max(rr, Math.Max(gg, bb)), min = Math.Min(rr, Math.Min(gg, bb)); if (max < 245 && max > 30 && max - min < 0.32 * max) { r += rr; g += gg; b += bb; cinzas++; }
            }
            if (n < 64) return a; double Corte(double q) { double s = 0; for (int i = 0; i < 256; i++) if ((s += h[i]) >= q * n) return i / 255.0; return 1; }
            double p1 = Corte(0.01), p50 = Corte(0.5), p99 = Corte(0.99); double exp = 0, contraste = 0, realces = 0, sombras = 0, temp = 0;
            // o meio da foto vai até a metade do caminho do cinza médio, sem empurrar o branco para fora
            double ev = Math.Log2(Tom.Linear(0.46) / Math.Max(0.004, Tom.Linear(p50))) * 0.5, teto = Math.Log2(1.15 / Math.Max(0.02, Tom.Linear(p99))); exp = Math.Clamp(ev > 0 ? Math.Min(ev, Math.Max(teto, 0.12)) : ev, -1, 1.2) * 40;
            double faixa = p99 - p1; if (faixa < 0.92) contraste = Math.Clamp((0.92 - faixa) * 90, 0, 38); if (p99 > 0.97 && Corte(0.94) > 0.95) realces = -30; if (p50 < 0.36) sombras = Math.Clamp((0.36 - p50) * 110, 0, 32); else if (p1 > 0.08) sombras = -Math.Clamp((p1 - 0.08) * 160, 0, 25);
            if (cinzas > n / 25) { double quente = Math.Log2(Tom.Linear(r / cinzas / 255) / Math.Max(1e-4, Tom.Linear(b / cinzas / 255))); temp = Math.Clamp(-quente / 1.3 * 100 * 0.55, -28, 28); if (Math.Abs(temp) < 2) temp = 0; }
            return a with { Exposicao = Math.Round(exp), Contraste = Math.Round(contraste), Realces = Math.Round(realces), Sombras = Math.Round(sombras), Temperatura = Math.Round(temp) };
        }
    }
}
