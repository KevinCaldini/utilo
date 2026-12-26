using System;

namespace Utilo.Addons.Rgb
{
    /// <summary>As formas de mover a luz. O nome guardado no disco é o do enum: não renomeie.</summary>
    enum Movimento { Fixa, ArcoIris, Onda, Gota, Nevoa, Respirar, Fundir, Pulsar, Cometa, Brasa, Vagalumes, Tempestade, Aurora, Piscar, Batimento }

    /// <summary>Onde um LED está: de 0 a 1 para os lados e de cima para baixo.</summary>
    readonly record struct Ponto(float X, float Y);

    /// <summary>
    /// O desenho dos efeitos: a cor de cada LED num instante. São contas puras, sem memória nova, usadas igualmente pela linha que manda os
    /// quadros às peças e pelas prévias da tela. As cores são 0x00BBGGRR, como no OpenRGB.
    /// </summary>
    static class RgbEffects
    {
        const float Volta = MathF.PI * 2;

        /// <param name="ms">O tempo desde o começo.</param>
        /// <param name="ciclo">Quanto dura uma volta do efeito, em ms.</param>
        public static void Pintar(Movimento m, ReadOnlySpan<Ponto> leds, Span<uint> sai, double ms, double ciclo, ReadOnlySpan<uint> cores)
        {
            if (cores.Length == 0) { sai.Clear(); return; }
            double voltas = ms / Math.Max(50, ciclo);
            int volta = (int)(long)Math.Floor(voltas); float f = (float)(voltas - Math.Floor(voltas));
            switch (m)
            {
                case Movimento.Fixa:
                    for (int i = 0; i < sai.Length; i++) sai[i] = cores.Length == 1 ? cores[0] : Entre(cores, leds[i].X * (cores.Length - 1) / cores.Length);
                    break;
                case Movimento.ArcoIris:
                    for (int i = 0; i < sai.Length; i++) sai[i] = Entre(cores, leds[i].X * 0.7f + leds[i].Y * 0.3f - f);
                    break;
                case Movimento.Onda:
                {
                    float cor = (float)(voltas / (cores.Length * 2) % 1);
                    for (int i = 0; i < sai.Length; i++)
                    {
                        float p = leds[i].X * 0.8f + leds[i].Y * 0.45f, crista = 0.5f + 0.5f * MathF.Sin(Volta * (p - f)), fina = 0.5f + 0.5f * MathF.Sin(Volta * (p * 2.3f - f * 2 + 0.3f));
                        sai[i] = Forca(Entre(cores, p * 0.5f - cor), 0.10f + 0.72f * crista * crista + 0.18f * fina);
                    }
                    break;
                }
                case Movimento.Gota:
                    // três gotas no ar por vez, cada uma com o próprio lugar e a cor seguinte; o fundo guarda um resto da última
                    for (int i = 0; i < sai.Length; i++)
                    {
                        uint c = Forca(Cor(cores, volta - 1), 0.05f);
                        for (int g = 0; g < 3; g++)
                        {
                            int n = volta - g; float idade = (g + f) / 2.4f; if (idade >= 1) continue;
                            float d = Longe(leds[i], 0.2f + 0.6f * Acaso(n, 1), 0.2f + 0.6f * Acaso(n, 2)), anel = (d - idade * 1.25f) / (0.09f + 0.10f * idade), miolo = d / 0.16f;
                            float forca = MathF.Exp(-anel * anel) * (1 - idade) * (1 - idade * 0.4f) + MathF.Exp(-miolo * miolo) * MathF.Max(0, 1 - idade * 5);
                            c = Mais(c, Forca(Cor(cores, n), MathF.Min(1, forca)));
                        }
                        sai[i] = c;
                    }
                    break;
                case Movimento.Nevoa:
                {
                    float t = (float)(voltas % 4096);
                    for (int i = 0; i < sai.Length; i++)
                    {
                        float x = leds[i].X * 2.4f, y = leds[i].Y * 2.4f;
                        float densa = 0.65f * Nuvem(x + t * 0.9f, y + t * 0.25f, 0) + 0.35f * Nuvem(x * 2.1f - t * 1.3f, y * 2.1f, 7);
                        sai[i] = Forca(Entre(cores, Nuvem(x * 0.6f - t * 0.35f, y * 0.6f + t * 0.2f, 3) * 1.4f), 0.05f + 0.95f * Suave((densa - 0.28f) / 0.44f));
                    }
                    break;
                }
                case Movimento.Respirar:
                {
                    float s = 0.5f - 0.5f * MathF.Cos(Volta * f); uint c = Forca(Cor(cores, volta), 0.03f + 0.97f * s * s);
                    sai.Fill(c);
                    break;
                }
                case Movimento.Fundir:
                {
                    // o PC inteiro passa de uma cor a outra, com a beirada um pouco adiantada: a cor nova "entra" em vez de trocar
                    float s = 0.86f + 0.14f * MathF.Sin(Volta * f);
                    for (int i = 0; i < sai.Length; i++) sai[i] = Forca(Entre(cores, (float)((volta % cores.Length + Suave(f * 1.3f - 0.3f * leds[i].X)) / cores.Length)), s);
                    break;
                }
                case Movimento.Pulsar:
                    for (int i = 0; i < sai.Length; i++)
                    {
                        double p = voltas - Longe(leds[i], 0.5f, 0.5f) * 0.9; int n = (int)(long)Math.Floor(p); float r = 1 - (float)(p - Math.Floor(p));
                        sai[i] = Forca(Cor(cores, n), 0.04f + 0.96f * r * r);
                    }
                    break;
                case Movimento.Cometa:
                    for (int i = 0; i < sai.Length; i++)
                    {
                        float p = leds[i].X * 0.85f + leds[i].Y * 0.15f; uint c = Forca(Cor(cores, volta + 1), 0.03f);
                        for (int g = 0; g < 2; g++)
                        {
                            float atras = (f + g) * 1.0f - 0.05f - p; if (atras is < 0 or > 0.6f) { if (atras is < 0 and > -0.04f) c = Mais(c, Forca(Cor(cores, volta - g), 1 + atras * 25)); continue; }
                            float cauda = 1 - atras / 0.6f; c = Mais(c, Forca(Cor(cores, volta - g), cauda * cauda * cauda));
                        }
                        sai[i] = c;
                    }
                    break;
                case Movimento.Brasa:
                {
                    float t = (float)(voltas % 4096);
                    for (int i = 0; i < sai.Length; i++)
                    {
                        float calor = 0.6f * Nuvem(leds[i].X * 6, leds[i].Y * 5 + t * 2.2f, 1) + 0.4f * Nuvem(leds[i].X * 17, leds[i].Y * 13 + t * 5.5f, 5);
                        calor = Suave((calor - 0.2f) / 0.6f);
                        // da cor mais fria para a mais quente, sem dar a volta
                        sai[i] = Forca(Reta(cores, calor), 0.16f + 0.84f * calor);
                    }
                    break;
                }
                case Movimento.Vagalumes:
                    for (int i = 0; i < sai.Length; i++)
                    {
                        int quem = Quem(leds[i]);
                        double k = voltas * (0.7 + 0.6 * Acaso(quem, 11)) + Acaso(quem, 12) * 7; int n = (int)(long)Math.Floor(k); float r = (float)(k - Math.Floor(k));
                        uint c = Forca(cores[0], 0.10f);
                        if (Acaso(quem * 31 + n, 13) < 0.55f)
                        {
                            float s = MathF.Sin(MathF.PI * r); s *= s;
                            c = Mais(c, Forca(cores.Length == 1 ? cores[0] : cores[1 + Sorteio(quem * 17 + n, 14, cores.Length - 1)], s * s));
                        }
                        sai[i] = c;
                    }
                    break;
                case Movimento.Tempestade:
                {
                    // céu carregado que ondula devagar; em parte das voltas cai um raio duplo, num lugar sorteado
                    float t = (float)(voltas % 4096), raio = 0, onde = Acaso(volta, 21);
                    if (Acaso(volta, 22) < 0.75f)
                    {
                        float a = f - 0.15f - 0.4f * Acaso(volta, 23), b = a - 0.09f;
                        raio = (a >= 0 ? MathF.Exp(-a * 26) : 0) + (b >= 0 ? 0.8f * MathF.Exp(-b * 14) : 0);
                    }
                    for (int i = 0; i < sai.Length; i++)
                    {
                        float ceu = Nuvem(leds[i].X * 2 + t * 0.4f, leds[i].Y * 2, 9), d = leds[i].X - onde;
                        uint c = Forca(cores.Length > 2 ? Mistura(cores[0], cores[1], ceu) : cores[0], 0.10f + 0.30f * ceu);
                        sai[i] = raio < 0.01f ? c : Mais(c, Forca(cores[^1], MathF.Min(1, raio * (0.35f + 0.65f * MathF.Exp(-d * d * 9)))));
                    }
                    break;
                }
                case Movimento.Aurora:
                {
                    float t = (float)(voltas % 4096);
                    for (int i = 0; i < sai.Length; i++)
                    {
                        float x = leds[i].X, cortina = 0.5f + 0.28f * MathF.Sin(Volta * (x * 1.1f - t * 0.5f)) + 0.22f * MathF.Sin(Volta * (x * 2.7f + t * 0.31f) + 1.3f);
                        float cor = 0.5f + 0.5f * MathF.Sin(Volta * (x * 0.45f + leds[i].Y * 0.35f + t * 0.17f));
                        sai[i] = Forca(Reta(cores, cor), 0.08f + 0.92f * cortina * cortina * (1 - 0.35f * leds[i].Y));
                    }
                    break;
                }
                case Movimento.Piscar:
                    sai.Fill(f < 0.5f ? Cor(cores, volta) : 0);
                    break;
                case Movimento.Batimento:
                    for (int i = 0; i < sai.Length; i++)
                    {
                        // a segunda batida é mais fraca, e as duas chegam um pouco depois a quem está longe do centro
                        float q = f - Longe(leds[i], 0.5f, 0.5f) * 0.10f, a = Batida(q, 0.05f), b = Batida(q, 0.27f) * 0.65f;
                        sai[i] = Forca(Cor(cores, volta), 0.04f + 0.96f * MathF.Min(1, a + b));
                    }
                    break;
            }
        }

        static float Batida(float q, float quando) { float d = q - quando; return d < -0.04f ? 0 : d < 0 ? 1 + d * 25 : MathF.Exp(-d * 11); }

        // ---------------- contas com cores ----------------

        public static uint De(byte r, byte g, byte b) => (uint)(r | g << 8 | b << 16);

        /// <summary>A luz multiplicada por uma força de 0 a 1.</summary>
        public static uint Forca(uint c, float f)
        {
            if (f <= 0) return 0; if (f >= 1) return c;
            return (uint)((c & 0xFF) * f + 0.5f) | (uint)((c >> 8 & 0xFF) * f + 0.5f) << 8 | (uint)((c >> 16 & 0xFF) * f + 0.5f) << 16;
        }

        public static uint Mais(uint a, uint b) => Math.Min(255, (a & 0xFF) + (b & 0xFF)) | Math.Min(255, (a >> 8 & 0xFF) + (b >> 8 & 0xFF)) << 8 | Math.Min(255, (a >> 16 & 0xFF) + (b >> 16 & 0xFF)) << 16;

        /// <summary>Entre duas cores pela energia da luz: o meio do caminho não escurece nem fica barrento.</summary>
        public static uint Mistura(uint a, uint b, float t)
        {
            if (t <= 0) return a; if (t >= 1) return b;
            static uint C(uint x, uint y, float t) => (uint)(MathF.Sqrt(x * x * (1 - t) + y * y * t) + 0.5f);
            return C(a & 0xFF, b & 0xFF, t) | C(a >> 8 & 0xFF, b >> 8 & 0xFF, t) << 8 | C(a >> 16 & 0xFF, b >> 16 & 0xFF, t) << 16;
        }

        static uint Cor(ReadOnlySpan<uint> cores, int n) => cores[(n % cores.Length + cores.Length) % cores.Length];

        /// <summary>Um lugar da roda das cores escolhidas: depois da última vem a primeira.</summary>
        static uint Entre(ReadOnlySpan<uint> cores, float p)
        {
            p = (p - MathF.Floor(p)) * cores.Length;
            int i = (int)p;
            return Mistura(Cor(cores, i), Cor(cores, i + 1), Suave(p - i));
        }

        /// <summary>Da primeira cor à última, sem dar a volta.</summary>
        static uint Reta(ReadOnlySpan<uint> cores, float p)
        {
            p = Math.Clamp(p, 0, 1) * (cores.Length - 1);
            int i = Math.Min((int)p, Math.Max(0, cores.Length - 2));
            return cores.Length == 1 ? cores[0] : Mistura(cores[i], cores[i + 1], p - i);
        }

        // ---------------- acaso e nuvens ----------------

        static float Suave(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
        static float Longe(Ponto p, float x, float y) { float a = p.X - x, b = p.Y - y; return MathF.Sqrt(a * a + b * b); }

        /// <summary>Sorteio que dá sempre o mesmo para os mesmos números: a prévia e a peça mostram a mesma gota.</summary>
        static float Acaso(int n, int semente)
        {
            uint h = (uint)n * 374761393u + (uint)semente * 668265263u; h = (h ^ h >> 13) * 1274126177u; h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
        /// <summary>O número de um LED pelo lugar dele: módulos iguais, lado a lado, não piscam juntos.</summary>
        static int Quem(Ponto p) => (int)(p.X * 4093) * 8191 + (int)(p.Y * 4093);
        static int Sorteio(int n, int semente, int quantos) => (int)(Acaso(n, semente) * quantos);

        /// <summary>Ruído contínuo de 0 a 1.</summary>
        static float Nuvem(float x, float y, int semente)
        {
            int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y); float u = Suave(x - i), v = Suave(y - j);
            float P(int a, int b) => Acaso(a * 7919 + b, semente);
            float cima = P(i, j) + (P(i + 1, j) - P(i, j)) * u, baixo = P(i, j + 1) + (P(i + 1, j + 1) - P(i, j + 1)) * u;
            return cima + (baixo - cima) * v;
        }
    }
}
