using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Utilo.Addons.Fotos
{
    /// <summary>As contas de cor: sRGB para luz linear e de volta, tabelas de um canal e tabelas 3D (.cube).</summary>
    static class Tom
    {
        const int N = 4096;
        static readonly float[] _linear = new float[N + 2], _gama = new float[N + 2];      // a de volta é indexada pela raiz: onde a curva é íngreme há mais pontos

        static Tom()
        {
            for (int i = 0; i <= N + 1; i++) { double x = i / (double)N; _linear[i] = (float)Linear(x); _gama[i] = (float)Gama(x * x); }
        }
        public static double Linear(double x) => x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        public static double Gama(double x) => x <= 0.0031308 ? x * 12.92 : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055;

        static float Ler(float[] t, float x) { x = x <= 0 ? 0 : x >= 1 ? N : x * N; int i = (int)x; return t[i] + (t[i + 1] - t[i]) * (x - i); }
        public static Vector3 Linear(Vector3 c) => new(Ler(_linear, c.X), Ler(_linear, c.Y), Ler(_linear, c.Z));
        /// <summary>De 0 a 1; o que passa de 1 é branco.</summary>
        public static Vector3 Gama(Vector3 c) { c = Vector3.SquareRoot(Vector3.Max(c, Vector3.Zero)); return new(Ler(_gama, c.X), Ler(_gama, c.Y), Ler(_gama, c.Z)); }
        public static readonly Vector3 Peso = new(0.2126f, 0.7152f, 0.0722f);
        public static float Luz(Vector3 c) => Vector3.Dot(c, Peso);
        public static float Suave(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

        public static Vector3 Cor(string hex)
        {
            var t = (hex ?? "#000000").TrimStart('#'); if (t.Length != 6 || !int.TryParse(t, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v)) v = 0;
            return new Vector3(v >> 16 & 255, v >> 8 & 255, v & 255) / 255;
        }
    }

    /// <summary>Uma curva de um canal, pronta para ler.</summary>
    sealed class Tabela
    {
        const int N = 1024;
        readonly float[] _v = new float[N + 2];
        public Tabela(Func<double, double> f) { for (int i = 0; i <= N + 1; i++) _v[i] = (float)Math.Clamp(f(Math.Min(1, i / (double)N)), 0, 1); }
        public float De(float x) { x = x <= 0 ? 0 : x >= 1 ? N : x * N; int i = (int)x; return _v[i] + (_v[i + 1] - _v[i]) * (x - i); }

        /// <summary>
        /// A curva que passa pelos pontos sem subir além deles (cúbica monótona): um ponto puxado para cima não cria um buraco ao lado.
        /// </summary>
        public static Func<double, double> Spline(IReadOnlyList<Ponto> pontos)
        {
            if (pontos == null || pontos.Count == 0) return x => x;
            var p = pontos.OrderBy(q => q.X).ToArray(); int n = p.Length; if (n == 1) return _ => p[0].Y;
            var d = new double[n - 1]; var m = new double[n];
            for (int i = 0; i < n - 1; i++) d[i] = (p[i + 1].Y - p[i].Y) / Math.Max(1e-6, p[i + 1].X - p[i].X);
            m[0] = d[0]; m[n - 1] = d[n - 2]; for (int i = 1; i < n - 1; i++) m[i] = d[i - 1] * d[i] <= 0 ? 0 : (d[i - 1] + d[i]) / 2;
            for (int i = 0; i < n - 1; i++)
            {
                if (d[i] == 0) { m[i] = m[i + 1] = 0; continue; }
                double a = m[i] / d[i], b = m[i + 1] / d[i], s = a * a + b * b; if (s > 9) { double t = 3 / Math.Sqrt(s); m[i] = t * a * d[i]; m[i + 1] = t * b * d[i]; }
            }
            return x =>
            {
                if (x <= p[0].X) return p[0].Y; if (x >= p[n - 1].X) return p[n - 1].Y; int i = 0; while (x > p[i + 1].X) i++;
                double h = Math.Max(1e-6, p[i + 1].X - p[i].X), t = (x - p[i].X) / h, t2 = t * t, t3 = t2 * t;
                return (2 * t3 - 3 * t2 + 1) * p[i].Y + (t3 - 2 * t2 + t) * h * m[i] + (-2 * t3 + 3 * t2) * p[i + 1].Y + (t3 - t2) * h * m[i + 1];
            };
        }
    }

    /// <summary>Uma tabela de cor 3D: os filtros de fábrica e os arquivos .cube passam todos por aqui.</summary>
    sealed class Lut3D
    {
        readonly int _n; readonly Vector3[] _v; readonly Vector3 _de = Vector3.Zero, _escala = Vector3.One;
        public Lut3D(int n, Vector3[] v, Vector3? de = null, Vector3? ate = null) { _n = n; _v = v; if (de is { } a && ate is { } b) { _de = a; _escala = Vector3.One / Vector3.Max(b - a, new Vector3(1e-6f)); } }

        public static Lut3D Fazer(Func<Vector3, Vector3> f, int n = 33)
        {
            var v = new Vector3[n * n * n];
            for (int b = 0, i = 0; b < n; b++) for (int g = 0; g < n; g++) for (int r = 0; r < n; r++, i++) v[i] = Vector3.Clamp(f(new Vector3(r, g, b) / (n - 1)), Vector3.Zero, Vector3.One);
            return new(n, v);
        }

        /// <summary>A cor na tabela, entre os quatro vértices do tetraedro em que ela cai (o cinza continua cinza, o que a conta pelos oito não garante).</summary>
        public Vector3 De(Vector3 c)
        {
            c = Vector3.Clamp((c - _de) * _escala, Vector3.Zero, Vector3.One) * (_n - 1);
            int r = Math.Min((int)c.X, _n - 2), g = Math.Min((int)c.Y, _n - 2), b = Math.Min((int)c.Z, _n - 2); float x = c.X - r, y = c.Y - g, z = c.Z - b;
            int o = (b * _n + g) * _n + r, dr = 1, dg = _n, db = _n * _n; var a = _v[o]; var f = _v[o + dr + dg + db];
            if (x > y)
            {
                if (y > z) return a * (1 - x) + _v[o + dr] * (x - y) + _v[o + dr + dg] * (y - z) + f * z;
                if (x > z) return a * (1 - x) + _v[o + dr] * (x - z) + _v[o + dr + db] * (z - y) + f * y;
                return a * (1 - z) + _v[o + db] * (z - x) + _v[o + dr + db] * (x - y) + f * y;
            }
            if (z > y) return a * (1 - z) + _v[o + db] * (z - y) + _v[o + dg + db] * (y - x) + f * x;
            if (z > x) return a * (1 - y) + _v[o + dg] * (y - z) + _v[o + dg + db] * (z - x) + f * x;
            return a * (1 - y) + _v[o + dg] * (y - x) + _v[o + dr + dg] * (x - z) + f * z;
        }

        /// <summary>Lê um .cube, 3D ou 1D. O erro diz à pessoa o que há de errado com o arquivo.</summary>
        public static Lut3D Ler(TextReader t)
        {
            int n3 = 0, n1 = 0; Vector3 de = Vector3.Zero, ate = Vector3.One; var v = new List<Vector3>();
            while (t.ReadLine() is { } linha)
            {
                linha = linha.Trim(); if (linha.Length == 0 || linha[0] == '#') continue;
                var p = linha.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                switch (p[0].ToUpperInvariant())
                {
                    case "TITLE": continue;
                    case "LUT_3D_SIZE": if (p.Length < 2 || !int.TryParse(p[1], out n3) || n3 is < 2 or > 129) throw new FormatException("tamanho"); continue;
                    case "LUT_1D_SIZE": if (p.Length < 2 || !int.TryParse(p[1], out n1) || n1 is < 2 or > 65536) throw new FormatException("tamanho"); continue;
                    case "DOMAIN_MIN": de = Tres(p, 1); continue;
                    case "DOMAIN_MAX": ate = Tres(p, 1); continue;
                    case "LUT_3D_INPUT_RANGE" or "LUT_1D_INPUT_RANGE": if (p.Length < 3) throw new FormatException("faixa"); de = new(Numero(p[1])); ate = new(Numero(p[2])); continue;
                }
                if (char.IsLetter(p[0][0]) && !p[0].StartsWith("nan", StringComparison.OrdinalIgnoreCase)) continue;      // uma palavra que não conhecemos
                v.Add(Tres(p, 0)); if (v.Count > 129 * 129 * 129) throw new FormatException("tamanho");
            }
            if (n3 > 0) { if (v.Count != n3 * n3 * n3) throw new FormatException("incompleto"); return new(n3, v.ToArray(), de, ate); }
            if (n1 > 0)
            {
                if (v.Count != n1) throw new FormatException("incompleto");
                float Um(float x, int c) { x = Math.Clamp(x, 0, 1) * (n1 - 1); int i = Math.Min((int)x, n1 - 2); return v[i][c] + (v[i + 1][c] - v[i][c]) * (x - i); }
                var tam = Vector3.Max(ate - de, new Vector3(1e-6f)); return Fazer(c => { c = (c - de) / tam; return new(Um(c.X, 0), Um(c.Y, 1), Um(c.Z, 2)); }, 65);
            }
            throw new FormatException("sem tabela");
        }
        static float Numero(string t) => float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && float.IsFinite(x) ? x : throw new FormatException("número");
        static Vector3 Tres(string[] p, int i) => p.Length >= i + 3 ? new(Numero(p[i]), Numero(p[i + 1]), Numero(p[i + 2])) : throw new FormatException("linha");
    }

    /// <summary>Os filtros de um clique. Cada um é uma conta de cor, transformada em tabela no primeiro uso.</summary>
    static class Filtros
    {
        public static readonly (string Id, string Nome)[] Todos =
        {
            ("natural", "Natural"), ("vibrante", "Vibrante"), ("quente", "Quente"), ("frio", "Frio"), ("pb", "Preto e branco"), ("noir", "Noir"),
            ("retro", "Retrô"), ("filme", "Filme"), ("sepia", "Sépia"), ("cinema", "Cinema"), ("desbotado", "Desbotado"), ("dourado", "Hora dourada"),
        };
        static readonly Dictionary<string, Lut3D> _prontos = new();
        /// <summary>De onde sai um .cube importado (nulo: ele não existe mais). Quem sabe é a LutStore.</summary>
        public static Func<string, Lut3D> DeArquivo { get; set; }

        public static Lut3D De(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (id.StartsWith("lut:", StringComparison.Ordinal)) return DeArquivo?.Invoke(id[4..]);
            lock (_prontos) { if (_prontos.TryGetValue(id, out var l)) return l; return Receita(id) is { } f ? _prontos[id] = Lut3D.Fazer(f) : null; }
        }

        static Vector3 Satura(Vector3 c, float k) { var l = new Vector3(Tom.Luz(c)); return l + (c - l) * k; }
        /// <summary>Contraste em volta do meio, com as pontas presas.</summary>
        static Vector3 Contrasta(Vector3 c, float k) { static float F(float x, float k) { float s = x * x * (3 - 2 * x); return x + (s - x) * k; } return new(F(Math.Clamp(c.X, 0, 1), k), F(Math.Clamp(c.Y, 0, 1), k), F(Math.Clamp(c.Z, 0, 1), k)); }
        /// <summary>Uma cor nas sombras e outra nas luzes.</summary>
        static Vector3 Tinge(Vector3 c, Vector3 sombras, Vector3 luzes) { float l = Math.Clamp(Tom.Luz(c), 0, 1); return c + sombras * (1 - l) * (1 - l) + luzes * l * l; }
        /// <summary>O preto vira cinza e o branco abaixa.</summary>
        static Vector3 Lava(Vector3 c, float preto, float branco) => new Vector3(preto) + c * (branco - preto);
        /// <summary>Cores apagadas ganham mais que as que já são fortes.</summary>
        static Vector3 Aviva(Vector3 c, float k) { float s = Math.Max(c.X, Math.Max(c.Y, c.Z)) - Math.Min(c.X, Math.Min(c.Y, c.Z)); return Satura(c, 1 + k * (1 - s)); }

        static Func<Vector3, Vector3> Receita(string id) => id switch
        {
            "natural" => c => Aviva(Contrasta(c, 0.18f), 0.14f),
            "vibrante" => c => Aviva(Contrasta(c, 0.35f), 0.6f),
            "quente" => c => Aviva(Contrasta(c * new Vector3(1.07f, 1.01f, 0.88f), 0.15f), 0.1f),
            "frio" => c => Contrasta(c * new Vector3(0.91f, 1f, 1.08f), 0.15f),
            "pb" => c => Contrasta(new Vector3(Vector3.Dot(c, new(0.32f, 0.56f, 0.12f))), 0.25f),
            "noir" => c => Contrasta(Contrasta(new Vector3(Vector3.Dot(c, new(0.42f, 0.48f, 0.10f))), 0.9f), 0.5f) * 0.97f,
            "retro" => c => Lava(Tinge(Satura(c, 0.72f) * new Vector3(1.05f, 1f, 0.88f), new(0.05f, 0.01f, 0.05f), new(0.03f, 0.01f, -0.06f)), 0.07f, 0.95f),
            "filme" => c => Lava(Tinge(Contrasta(Satura(c, 0.88f), 0.4f), new(-0.015f, 0.02f, 0.03f), new(0.03f, 0.015f, -0.03f)), 0.035f, 0.97f),
            "sepia" => c => { float l = Vector3.Dot(c, new(0.35f, 0.55f, 0.1f)); return Contrasta(new(l * 1.07f + 0.02f, l * 0.93f, l * 0.72f), 0.15f); },
            "cinema" => c => Tinge(Contrasta(Satura(c, 0.92f), 0.35f), new(-0.05f, 0.015f, 0.06f), new(0.06f, 0.02f, -0.06f)),
            "desbotado" => c => Lava(Satura(c, 0.62f), 0.13f, 0.93f),
            "dourado" => c => Aviva(Tinge(c * new Vector3(1.06f, 1f, 0.86f), new(0.02f, 0f, 0.015f), new(0.05f, 0.025f, -0.05f)), 0.2f),
            _ => null,
        };
    }
}
