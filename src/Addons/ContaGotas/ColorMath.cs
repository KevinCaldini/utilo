using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Utilo.Addons.ContaGotas
{
    public readonly struct Rgb
    {
        public readonly byte R, G, B;
        public Rgb(byte r, byte g, byte b) { R = r; G = g; B = b; }
        public string Hex => $"#{R:X2}{G:X2}{B:X2}";
        public static Rgb Parse(string hex)
        {
            hex = (hex ?? "").Trim().TrimStart('#');
            if (hex.Length == 8) hex = hex.Substring(2);
            if (hex.Length != 6) return new Rgb(0, 0, 0);
            return new Rgb(byte.Parse(hex.Substring(0, 2), NumberStyles.HexNumber), byte.Parse(hex.Substring(2, 2), NumberStyles.HexNumber), byte.Parse(hex.Substring(4, 2), NumberStyles.HexNumber));
        }
        public System.Windows.Media.Color Wpf => System.Windows.Media.Color.FromRgb(R, G, B);
    }

    /// <summary>Um formato de cópia (aba Color, .NET ou CSS).</summary>
    public sealed class Format
    {
        public string Id, Tab, Label;
        public Func<Rgb, string, string> Make; // cor, nome (para a variável CSS)
    }

    public static class ColorMath
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ---------------- conversões ----------------

        public static (double h, double s, double l) ToHsl(Rgb c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            double l = (max + min) / 2, h = 0, s = 0;
            if (d > 1e-9)
            {
                s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
                if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
                else if (max == g) h = (b - r) / d + 2;
                else h = (r - g) / d + 4;
                h *= 60;
            }
            return (h, s, l);
        }

        public static Rgb FromHsl(double h, double s, double l)
        {
            double C(double t)
            {
                double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
                if (t < 0) t += 1; if (t > 1) t -= 1;
                if (t < 1.0 / 6) return p + (q - p) * 6 * t;
                if (t < 0.5) return q;
                if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
                return p;
            }
            double hh = h / 360.0;
            if (s < 1e-9) { var v = B(l); return new Rgb(v, v, v); }
            return new Rgb(B(C(hh + 1.0 / 3)), B(C(hh)), B(C(hh - 1.0 / 3)));
        }

        static byte B(double v) => (byte)Math.Round(Math.Max(0, Math.Min(1, v)) * 255);

        public static (double h, double s, double v) ToHsv(Rgb c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            var (h, _, _) = ToHsl(c);
            return (h, max == 0 ? 0 : d / max, max);
        }

        public static (double c, double m, double y, double k) ToCmyk(Rgb x)
        {
            double r = x.R / 255.0, g = x.G / 255.0, b = x.B / 255.0;
            double k = 1 - Math.Max(r, Math.Max(g, b));
            if (k >= 1 - 1e-9) return (0, 0, 0, 1);
            return ((1 - r - k) / (1 - k), (1 - g - k) / (1 - k), (1 - b - k) / (1 - k), k);
        }

        public static (double L, double A, double B) ToLab(Rgb c)
        {
            static double Lin(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            double r = Lin(c.R), g = Lin(c.G), b = Lin(c.B);
            double X = (r * 0.4124 + g * 0.3576 + b * 0.1805) / 0.95047;
            double Y = r * 0.2126 + g * 0.7152 + b * 0.0722;
            double Z = (r * 0.0193 + g * 0.1192 + b * 0.9505) / 1.08883;
            static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16.0 / 116;
            double fx = F(X), fy = F(Y), fz = F(Z);
            return (116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz));
        }

        public static double Distance(Rgb a, Rgb b)
        {
            var x = ToLab(a); var y = ToLab(b);
            return Math.Sqrt((x.L - y.L) * (x.L - y.L) + (x.A - y.A) * (x.A - y.A) + (x.B - y.B) * (x.B - y.B));
        }

        /// <summary>Escala tonal: -2 e -1 mais claros, 0 a cor, 1 e 2 mais escuros.</summary>
        public static Rgb Shade(Rgb c, int step)
        {
            if (step == 0) return c;
            var (h, s, l) = ToHsl(c);
            double nl = step < 0 ? l + (1 - l) * 0.28 * -step : l * (1 - 0.28 * step);
            return FromHsl(h, s, nl);
        }

        // ---------------- formatos ----------------

        static string N(double v, int dec = 0) => Math.Round(v, dec).ToString(Inv);

        public static readonly Format[] Formats =
        {
            new Format { Id = "hex", Tab = "Color", Label = "HEX", Make = (c, n) => c.Hex },
            new Format { Id = "rgb", Tab = "Color", Label = "RGB", Make = (c, n) => $"{c.R}, {c.G}, {c.B}" },
            new Format { Id = "hsl", Tab = "Color", Label = "HSL", Make = (c, n) => { var (h, s, l) = ToHsl(c); return $"{N(h)}°, {N(s * 100)}%, {N(l * 100)}%"; } },
            new Format { Id = "hsv", Tab = "Color", Label = "HSV", Make = (c, n) => { var (h, s, v) = ToHsv(c); return $"{N(h)}°, {N(s * 100)}%, {N(v * 100)}%"; } },
            new Format { Id = "cmyk", Tab = "Color", Label = "CMYK", Make = (c, n) => { var (cc, m, y, k) = ToCmyk(c); return $"{N(cc * 100)}%, {N(m * 100)}%, {N(y * 100)}%, {N(k * 100)}%"; } },
            new Format { Id = "net-argb", Tab = ".NET", Label = "Color.FromArgb", Make = (c, n) => $"Color.FromArgb(255, {c.R}, {c.G}, {c.B})" },
            new Format { Id = "net-rgb", Tab = ".NET", Label = "Color.FromRgb", Make = (c, n) => $"Color.FromRgb({c.R}, {c.G}, {c.B})" },
            new Format { Id = "net-brush", Tab = ".NET", Label = "Brush", Make = (c, n) => $"new SolidColorBrush(Color.FromRgb({c.R}, {c.G}, {c.B}))" },
            new Format { Id = "net-xaml", Tab = ".NET", Label = "XAML", Make = (c, n) => $"#FF{c.R:X2}{c.G:X2}{c.B:X2}" },
            new Format { Id = "css-var", Tab = "CSS", Label = "Variável", Make = (c, n) => $"--{Slug(n)}: {c.Hex.ToLowerInvariant()};" },
            new Format { Id = "css-hex", Tab = "CSS", Label = "hex", Make = (c, n) => c.Hex.ToLowerInvariant() },
            new Format { Id = "css-rgb", Tab = "CSS", Label = "rgb()", Make = (c, n) => $"rgb({c.R} {c.G} {c.B})" },
            new Format { Id = "css-rgba", Tab = "CSS", Label = "rgba()", Make = (c, n) => $"rgba({c.R}, {c.G}, {c.B}, 1)" },
            new Format { Id = "css-hsl", Tab = "CSS", Label = "hsl()", Make = (c, n) => { var (h, s, l) = ToHsl(c); return $"hsl({N(h)} {N(s * 100)}% {N(l * 100)}%)"; } },
        };

        public static Format FormatById(string id) => Formats.FirstOrDefault(f => f.Id == id) ?? Formats[0];

        public static string Slug(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "cor";
            var norm = name.Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder();
            foreach (var ch in norm)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
                else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
            }
            return sb.ToString().Trim('-') is { Length: > 0 } s ? "cor-" + s : "cor";
        }

        // ---------------- cor inteligente ----------------

        /// <summary>
        /// Cor percebida num raio: agrupa os pixels parecidos, fica com o grupo maior (a cor que domina a região)
        /// e tira a média só dele. Ruído de compressão, borda suavizada e textura ficam de fora.
        /// </summary>
        public static Rgb Smart(IReadOnlyList<Rgb> pixels)
        {
            if (pixels.Count == 0) return new Rgb(0, 0, 0);
            if (pixels.Count < 4) return Average(pixels);
            var bins = new Dictionary<int, List<Rgb>>();
            foreach (var p in pixels)
            {
                int key = (p.R >> 4) << 8 | (p.G >> 4) << 4 | (p.B >> 4);
                if (!bins.TryGetValue(key, out var l)) bins[key] = l = new List<Rgb>();
                l.Add(p);
            }
            // o grupo mais cheio, somando os vizinhos (uma cor que caiu bem na divisa não se perde)
            int best = 0, bestScore = -1;
            foreach (var k in bins.Keys)
            {
                int r = k >> 8, g = (k >> 4) & 15, b = k & 15, score = 0;
                for (int dr = -1; dr <= 1; dr++) for (int dg = -1; dg <= 1; dg++) for (int db = -1; db <= 1; db++)
                {
                    int nr = r + dr, ng = g + dg, nb = b + db;
                    if (nr < 0 || ng < 0 || nb < 0 || nr > 15 || ng > 15 || nb > 15) continue;
                    if (bins.TryGetValue(nr << 8 | ng << 4 | nb, out var l)) score += l.Count * (dr == 0 && dg == 0 && db == 0 ? 2 : 1);
                }
                if (score > bestScore) { bestScore = score; best = k; }
            }
            var center = Average(bins[best]);
            var close = pixels.Where(p => Distance(p, center) < 12).ToList();
            return close.Count > 0 ? Average(close) : center;
        }

        static Rgb Average(IEnumerable<Rgb> px)
        {
            long r = 0, g = 0, b = 0; int n = 0;
            foreach (var p in px) { r += p.R; g += p.G; b += p.B; n++; }
            return n == 0 ? new Rgb(0, 0, 0) : new Rgb((byte)(r / n), (byte)(g / n), (byte)(b / n));
        }

        // ---------------- nome da cor ----------------

        static readonly (string name, Rgb c)[] Names = BuildNames();

        static (string, Rgb)[] BuildNames()
        {
            var raw = new (string, string)[]
            {
                ("Preto", "000000"), ("Grafite", "2B2B2B"), ("Chumbo", "3C3F41"), ("Cinza Escuro", "555555"), ("Cinza", "808080"),
                ("Cinza Médio", "A0A0A0"), ("Cinza Claro", "C8C8C8"), ("Prata", "D9D9D9"), ("Gelo", "EEF1F4"), ("Branco", "FFFFFF"),
                ("Cinza Ardósia", "708090"), ("Ardósia Escuro", "2F4F4F"), ("Cinza Azulado", "6E7F8D"), ("Cinza Quente", "8A8178"), ("Fumê", "5B5B5F"),
                ("Vermelho", "E53935"), ("Vermelho Escuro", "8B0000"), ("Vinho", "722F37"), ("Bordô", "800020"), ("Carmim", "960018"),
                ("Cereja", "C2185B"), ("Escarlate", "FF2400"), ("Coral", "FF7F50"), ("Salmão", "FA8072"), ("Salmão Claro", "FFA07A"),
                ("Tijolo", "B22222"), ("Ferrugem", "B7410E"), ("Terracota", "E2725B"), ("Telha", "C1440E"), ("Rosa", "FFC0CB"),
                ("Rosa Claro", "FFD6E0"), ("Rosa Chiclete", "FF69B4"), ("Pink", "FF1493"), ("Magenta", "FF00FF"), ("Fúcsia", "D2006E"),
                ("Rosa Antigo", "C08081"), ("Rosé", "E8B4B8"), ("Pêssego", "FFCBA4"), ("Damasco", "FBCEB1"), ("Laranja", "FF8C00"),
                ("Laranja Claro", "FFB347"), ("Laranja Queimado", "CC5500"), ("Tangerina", "F28500"), ("Abóbora", "FF7518"), ("Âmbar", "FFBF00"),
                ("Mostarda", "FFDB58"), ("Ouro", "D4AF37"), ("Dourado", "FFD700"), ("Amarelo", "FFEB3B"), ("Amarelo Claro", "FFF59D"),
                ("Amarelo Canário", "FFEF00"), ("Limão", "E3FF00"), ("Creme", "FFFDD0"), ("Bege", "F5F5DC"), ("Areia", "C2B280"),
                ("Caqui", "C3B091"), ("Nude", "E3BC9A"), ("Caramelo", "C68E17"), ("Marrom Claro", "B5835A"), ("Marrom", "8B4513"),
                ("Café", "6F4E37"), ("Chocolate", "7B3F00"), ("Castanho", "954535"), ("Tabaco", "71543D"), ("Sépia", "704214"),
                ("Oliva", "808000"), ("Verde Oliva", "6B8E23"), ("Verde Musgo", "556B2F"), ("Verde Militar", "4B5320"), ("Verde Limão", "32CD32"),
                ("Verde Claro", "90EE90"), ("Verde", "43A047"), ("Verde Bandeira", "009C3B"), ("Verde Escuro", "006400"), ("Verde Floresta", "228B22"),
                ("Verde Garrafa", "006A4E"), ("Esmeralda", "50C878"), ("Verde Menta", "98FF98"), ("Menta", "3EB489"), ("Verde Água", "66DDAA"),
                ("Verde Pistache", "93C572"), ("Verde Neon", "39FF14"), ("Verde Jade", "00A86B"), ("Verde Sálvia", "9CAF88"), ("Turquesa", "40E0D0"),
                ("Turquesa Escuro", "00838F"), ("Ciano", "00BCD4"), ("Água-Marinha", "7FFFD4"), ("Azul Tiffany", "81D8D0"), ("Azul Petróleo", "1E5C6B"),
                ("Petróleo Escuro", "0F3D47"), ("Azul Piscina", "4FC3F7"), ("Azul Céu", "87CEEB"), ("Azul Bebê", "B3DDF2"), ("Azul Claro", "ADD8E6"),
                ("Azul Windows", "0078D4"), ("Azul Destaque", "4CC2FF"), ("Azul", "1E88E5"), ("Azul Royal", "4169E1"), ("Azul Cobalto", "0047AB"),
                ("Azul Marinho", "1F3A5F"), ("Azul Noite", "191970"), ("Azul Escuro", "00008B"), ("Azul Aço", "4682B4"), ("Azul Acinzentado", "6699CC"),
                ("Azul Jeans", "5D8AA8"), ("Azul Anil", "3F51B5"), ("Índigo", "4B0082"), ("Azul Lavanda", "A5B4FC"), ("Lavanda", "E6E6FA"),
                ("Lilás", "C8A2C8"), ("Lilás Escuro", "9370DB"), ("Violeta", "8F00FF"), ("Roxo", "7B1FA2"), ("Roxo Escuro", "4A148C"),
                ("Ameixa", "8E4585"), ("Berinjela", "5B2A3A"), ("Uva", "6F2DA8"), ("Orquídea", "DA70D6"), ("Malva", "E0B0FF"),
            };
            return raw.Select(r => (r.Item1, Rgb.Parse(r.Item2))).ToArray();
        }

        /// <summary>Nome em português da cor conhecida mais próxima (ex.: "Azul Petróleo").</summary>
        public static string Name(Rgb c)
        {
            string best = "Cor"; double bd = double.MaxValue;
            foreach (var (n, x) in Names)
            {
                double d = Distance(c, x);
                if (d < bd) { bd = d; best = n; }
            }
            return best;
        }
    }
}
