using System;
using System.Globalization;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>A cor de fundo de um botão do deck: as 16 prontas, a leitura do "#RRGGBB", a conta da letra e a do seletor.</summary>
    static class CorDoBotao
    {
        /// <summary>Do vermelho ao rosa pela roda das cores, com o marrom e o grafite no fim: duas linhas de oito.</summary>
        public static readonly (string Nome, Color Cor)[] Prontas =
        {
            ("Vermelho", C(0xD13438)), ("Laranja", C(0xF7630C)), ("Âmbar", C(0xFFB900)), ("Amarelo", C(0xF9E04B)), ("Lima", C(0x8CBD18)), ("Verde", C(0x13803A)), ("Esmeralda", C(0x12B886)), ("Turquesa", C(0x0AA5B5)),
            ("Celeste", C(0x5CB8F2)), ("Azul", C(0x1769C4)), ("Índigo", C(0x4F56C8)), ("Violeta", C(0x8A5CD6)), ("Magenta", C(0xB4359F)), ("Rosa", C(0xF178A8)), ("Marrom", C(0x8A5A36)), ("Grafite", C(0x4B535C)),
        };
        static Color C(int v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);

        /// <summary>"#RRGGBB" (com ou sem o #); nulo se não for uma cor.</summary>
        public static Color? Ler(string t)
        {
            t = t?.Trim().TrimStart('#');
            return t?.Length == 6 && int.TryParse(t, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v) ? C(v) : null;
        }
        public static string Texto(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

        // ---------------- a letra por cima ----------------

        static readonly Color Clara = Colors.White, Escura = Color.FromRgb(0x1A, 0x1A, 0x1A);

        /// <summary>Luminância relativa (WCAG), de 0 a 1.</summary>
        public static double Luz(Color c)
        {
            static double L(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
        }
        public static double Contraste(Color a, Color b) { double x = Luz(a), y = Luz(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

        /// <summary>A letra que mais se destaca nesta cor: branca ou quase preta. O contraste nunca fica abaixo de 4,1.</summary>
        public static Color Letra(Color fundo) => Contraste(fundo, Clara) >= Contraste(fundo, Escura) ? Clara : Escura;

        // ---------------- matiz, saturação e brilho ----------------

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
