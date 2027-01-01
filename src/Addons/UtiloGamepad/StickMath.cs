using System;

namespace Utilo.Addons.Gamepad
{
    /// <summary>As contas dos analógicos e dos gatilhos. Sem tela e sem controle: a prévia e o remapeamento usam as mesmas.</summary>
    static class StickMath
    {
        /// <summary>
        /// A folga é redonda, medida do centro: o sentido não muda e o movimento começa do zero na beirada dela. A externa é quanto falta para o
        /// fim do curso quando o valor já vale o máximo.
        /// </summary>
        public static (float X, float Y) Tratar(float x, float y, Analogico a)
        {
            double m = Math.Min(1, Math.Sqrt(x * (double)x + y * (double)y));
            double r = Curva(Faixa(m, a.Interna / 100.0, a.Externa / 100.0), a.Curva);
            if (r <= 0) return (0, 0);
            double k = r / Math.Sqrt(x * (double)x + y * (double)y);
            return ((float)(x * k), (float)(y * k));
        }

        public static double Gatilho(double v, int folga) => Faixa(Math.Clamp(v, 0, 1), folga / 100.0, 0);

        static double Faixa(double v, double de, double ate)
        {
            if (v <= de || v <= 0) return 0;
            double fim = Math.Max(de + 0.01, 1 - ate);      // folgas que somam mais de 100 %: depois da interna já vale tudo
            return Math.Clamp((v - de) / (fim - de), 0, 1);
        }

        /// <summary>50 é reta; abaixo, mais fino perto do centro; acima, mais rápido.</summary>
        public static double Curva(double v, int curva) => v <= 0 ? 0 : Math.Pow(v, Math.Pow(2, (50 - curva) / 25.0));
    }
}
