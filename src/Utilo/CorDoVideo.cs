using System;

namespace Utilo
{
    /// <summary>A cor que domina a imagem de um vídeo, acalmada para servir de luz de fundo (Vitrine).</summary>
    static class CorDoVideo
    {
        /// <param name="bgra">Pixels Bgra32. Os cinzas, o preto e o branco quase não contam; imagem só de cinza devolve null.</param>
        public static (byte r, byte g, byte b)? Dominante(byte[] bgra, bool viva = false)
        {
            // 12 fatias do círculo de cores: ganha a de maior peso, e a cor é a média dela
            var peso = new double[12]; var soma = new double[12, 3];
            for (int i = 0; i + 3 < bgra.Length; i += 4)
            {
                double b = bgra[i] / 255.0, g = bgra[i + 1] / 255.0, r = bgra[i + 2] / 255.0;
                double max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
                if (d < 0.06) continue;
                double h = max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d;
                int f = (int)Math.Floor((h + 6) * 2) % 12;
                peso[f] += d; soma[f, 0] += r * d; soma[f, 1] += g * d; soma[f, 2] += b * d;
            }
            int m = Array.IndexOf(peso, System.Linq.Enumerable.Max(peso));
            if (peso[m] <= bgra.Length / 4 * 0.01) return null;
            return Suave(soma[m, 0] / peso[m], soma[m, 1] / peso[m], soma[m, 2] / peso[m], viva);
        }

        /// <summary>O mesmo matiz, com luz média e no máximo 55% de saturação: nunca uma cor berrante. Viva (a luz de Recomendados), guarda o claro e o escuro do vídeo.</summary>
        public static (byte r, byte g, byte b) Suave(double r, double g, double b, bool viva = false)
        {
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, d = max - min;
            double s = d <= 0 ? 0 : Math.Min(viva ? 0.8 : 0.55, d / (1 - Math.Abs(2 * l - 1)));
            double luz = viva ? Math.Clamp(l, 0.47, 0.72) : 0.55;
            double c = (1 - Math.Abs(2 * luz - 1)) * s, k = d <= 0 ? 0 : c / d, piso = luz - c / 2;
            byte B(double v) => (byte)Math.Round(255 * ((v - min) * k + piso));
            return (B(r), B(g), B(b));
        }
    }
}
