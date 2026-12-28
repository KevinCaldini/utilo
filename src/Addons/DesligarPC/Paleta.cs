using System;
using System.Globalization;
using System.Windows.Media;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>As cores dos perfis: as nove prontas, a leitura do "#RRGGBB" e as contas do seletor livre.</summary>
    static class Paleta
    {
        public static readonly (string Nome, string Cor)[] Prontas =
        {
            ("Azul", "#0078D4"), ("Turquesa", "#00A3AD"), ("Verde", "#16A34A"), ("Amarelo", "#EAB308"), ("Laranja", "#F7630C"), ("Vermelho", "#E5484D"), ("Rosa", "#E3479C"), ("Roxo", "#8B5CF6"), ("Grafite", "#647180"),
        };
        public const string Padrao = "#0078D4";

        public static Color? Ler(string t)
        {
            t = t?.Trim().TrimStart('#');
            return t?.Length == 6 && int.TryParse(t, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v) ? Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v) : null;
        }
        public static string Texto(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        public static Color De(string t) => Ler(t) ?? Ler(Padrao).Value;

        /// <summary>O desenho por cima da cor: branco, ou quase preto nas cores claras.</summary>
        public static Color Letra(Color c)
        {
            static double L(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B) > 0.4 ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
        }

        /// <summary>Matiz de 0 a 360; saturação e brilho de 0 a 1.</summary>
        public static (double M, double S, double B) ParaHsb(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
            double m = d == 0 ? 0 : max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
            return ((m * 60 + 360) % 360, max == 0 ? 0 : d / max, max);
        }

        public static Color DeHsb(double m, double s, double b)
        {
            byte F(double n) { double k = (n + m / 60) % 6; return (byte)Math.Round(255 * (b - b * s * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k))))); }
            return Color.FromRgb(F(5), F(3), F(1));
        }
    }
}
