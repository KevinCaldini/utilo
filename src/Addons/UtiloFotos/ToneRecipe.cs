using System;
using System.Numerics;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Os ajustes de uma foto prontos para rodar pixel a pixel. A prévia e o arquivo usam esta mesma conta. Entra e sai cor em sRGB, de 0 a 1.
    /// Ordem: névoa, temperatura, exposição, realces e sombras, clareza, contraste e curvas, as oito cores, saturação e filtro.
    /// </summary>
    sealed class Receita
    {
        readonly bool _luz, _regiao, _tons, _hsl, _nada; readonly Vector3 _ganho; readonly float _exp, _realces, _sombras, _clareza, _satura, _nevoa, _mistura; readonly Tabela _r, _g, _b;
        readonly Lut3D _lut; readonly Banda[] _bandas;

        /// <summary>Nenhum destes ajustes muda a cor: a conta nem começa.</summary>
        public bool Nada => _nada;
        public bool PrecisaDaGuia => _regiao || _nevoa != 0;

        public Receita(Ajustes a)
        {
            _ganho = Ganho(a.Temperatura); _exp = (float)Math.Pow(2, a.Exposicao / 40); _luz = a.Temperatura != 0 || a.Exposicao != 0;
            _realces = (float)a.Realces / 100; _sombras = (float)a.Sombras / 100; _clareza = (float)a.Clareza / 100; _regiao = _realces != 0 || _sombras != 0 || _clareza != 0;
            _nevoa = (float)a.Desembacar / 100; _satura = 1 + (float)a.Saturacao / 100;
            if (a.Contraste != 0 || a.Curvas is { Nenhuma: false })
            {
                double k = a.Contraste / 100; var luz = Tabela.Spline(a.Curvas?.Luz); _tons = true;
                Tabela Uma(Serie<Ponto> p) { var f = Tabela.Spline(p); return new(x => f(luz(Contraste(x, k)))); }
                _r = Uma(a.Curvas?.R); _g = Uma(a.Curvas?.G); _b = Uma(a.Curvas?.B);
            }
            if (a.Hsl is { Count: 8 } h) foreach (var x in h) if (x != default) { _hsl = true; _bandas = new Banda[8]; for (int i = 0; i < 8; i++) _bandas[i] = h[i]; break; }
            if (a.Intensidade > 0 && Filtros.De(a.Filtro) is { } l) { _lut = l; _mistura = (float)a.Intensidade / 100; }
            _nada = !_luz && !_regiao && !_tons && !_hsl && _nevoa == 0 && _satura == 1 && _lut == null;
        }

        public static double Contraste(double x, double k) => k >= 0 ? x + k * 0.95 * (x * x * (3 - 2 * x) - x) : x - k * 0.7 * (0.5 - x);
        /// <summary>Do azul ao âmbar, sem mudar a luz da foto.</summary>
        static Vector3 Ganho(double t) { if (t == 0) return Vector3.One; double k = t / 100; var g = new Vector3((float)Math.Pow(2, 0.55 * k), (float)Math.Pow(2, 0.06 * k), (float)Math.Pow(2, -0.75 * k)); return g / Tom.Luz(g); }
        /// <summary>Clarear dobra a luz sem estourar o branco: quanto mais perto dele, menos sobe.</summary>
        static Vector3 Expor(Vector3 c, float k) { c *= k; return k <= 1 ? c : c * (Vector3.One + c / (k * k)) / (Vector3.One + c); }

        /// <param name="base_">A luz do lugar (não a do pixel), da <see cref="Guia"/>.</param>
        /// <param name="ar">A cor da névoa e, no W, quanto dela há neste ponto.</param>
        public Vector3 Aplicar(Vector3 c, float base_, Vector4 ar)
        {
            if (_nevoa != 0)
            {
                var a = new Vector3(ar.X, ar.Y, ar.Z); float luz = Tom.Luz(a);
                if (_nevoa > 0) { float t = Math.Max(0.18f, 1 - 0.92f * _nevoa * ar.W); c = Vector3.Clamp((c - a) / t + a, Vector3.Zero, Vector3.One); base_ = Math.Clamp((base_ - luz) / t + luz, 0.01f, 1); }
                else { float t = -_nevoa * 0.6f; c += (a - c) * t; base_ += (luz - base_) * t; }
            }
            if (_luz)
            {
                c = Tom.Gama(Expor(Tom.Linear(c) * _ganho, _exp));
                if (_regiao) base_ = Tom.Gama(Expor(Tom.Linear(new Vector3(base_)), _exp)).X;
            }
            if (_regiao)
            {
                if (_sombras != 0) { float p = (1 - base_) * (1 - base_) * (1 - base_), k = _sombras > 0 ? 1 + 1.9f * _sombras * p : 1 / (1 - 1.6f * _sombras * p); c *= k; base_ *= k; }
                if (_realces != 0) { float p = Tom.Suave(0.35f, 1, base_); if (_realces < 0) { float k = 1 + 0.42f * _realces * p; c *= k; base_ *= k; } else c = Vector3.One - (Vector3.One - c) * (1 - 0.65f * _realces * p); }
                if (_clareza != 0) { float l = Math.Clamp(Tom.Luz(c), 0, 1), d = (l - base_) * _clareza * 1.1f * 4 * l * (1 - l); c += new Vector3(d); }
                c = Vector3.Clamp(c, Vector3.Zero, Vector3.One);
            }
            if (_tons) c = new(_r.De(c.X), _g.De(c.Y), _b.De(c.Z));
            if (_hsl) c = OitoCores(c);
            if (_satura != 1) { float l = Tom.Luz(c); c = Vector3.Clamp(new Vector3(l) + (c - new Vector3(l)) * _satura, Vector3.Zero, Vector3.One); }
            if (_lut != null) c += (_lut.De(c) - c) * _mistura;
            return c;
        }

        /// <summary>O centro de cada uma das oito cores, em graus.</summary>
        public static readonly float[] Matizes = { 0, 30, 60, 120, 180, 225, 270, 315, 360 };

        Vector3 OitoCores(Vector3 c)
        {
            float max = Math.Max(c.X, Math.Max(c.Y, c.Z)), min = Math.Min(c.X, Math.Min(c.Y, c.Z)), d = max - min; if (d < 1e-4f) return c;
            float h = max == c.X ? (c.Y - c.Z) / d : max == c.Y ? 2 + (c.Z - c.X) / d : 4 + (c.X - c.Y) / d; h *= 60; if (h < 0) h += 360;
            int i = 0; while (i < 7 && h >= Matizes[i + 1]) i++;
            float t = Tom.Suave(Matizes[i], Matizes[i + 1], h); var a = _bandas[i]; var b = _bandas[(i + 1) % 8];
            float mh = (float)(a.Matiz * (1 - t) + b.Matiz * t) / 100, ms = (float)(a.Saturacao * (1 - t) + b.Saturacao * t) / 100, ml = (float)(a.Luz * (1 - t) + b.Luz * t) / 100;
            if (mh != 0)
            {
                h = (h + mh * 40 + 360) % 360 / 60; float x = d * (1 - Math.Abs(h % 2 - 1)), l0 = Tom.Luz(c);
                c = new Vector3(min) + ((int)h switch { 0 => new Vector3(d, x, 0), 1 => new(x, d, 0), 2 => new(0, d, x), 3 => new(0, x, d), 4 => new(x, 0, d), _ => new(d, 0, x) });
                c += new Vector3((l0 - Tom.Luz(c)) * 0.5f);
            }
            if (ms != 0) { float l = Tom.Luz(c); c = new Vector3(l) + (c - new Vector3(l)) * (1 + ms); }
            // o quase cinza não tem cor para mudar: a luz só anda onde ela é viva, senão a parede branca mancha
            if (ml != 0) { float k = ml * Tom.Suave(0, 0.5f, d / Math.Max(max, 1e-4f)); c = k > 0 ? c + (Vector3.One - c) * (k * 0.5f * Math.Min(1, max * 1.5f)) : c * (1 + k * 0.6f); }
            return Vector3.Clamp(c, Vector3.Zero, Vector3.One);
        }

        /// <summary>O que uma máscara faz no pixel, já na medida em que ela o cobre.</summary>
        public static Vector3 Regional(Vector3 c, Mascara m, float v)
        {
            if (m.Exposicao != 0 || m.Temperatura != 0) c = Tom.Gama(Expor(Tom.Linear(c) * Ganho(m.Temperatura * v), MathF.Pow(2, (float)m.Exposicao / 40 * v)));
            if (m.Contraste != 0) { double k = m.Contraste / 100 * v; c = new((float)Contraste(c.X, k), (float)Contraste(c.Y, k), (float)Contraste(c.Z, k)); }
            if (m.Saturacao != 0) { var l = new Vector3(Tom.Luz(c)); c = l + (c - l) * (1 + (float)m.Saturacao / 100 * v); }
            return Vector3.Clamp(c, Vector3.Zero, Vector3.One);
        }
    }
}
