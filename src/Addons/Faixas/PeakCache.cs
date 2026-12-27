using System;
using System.IO;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// O desenho da onda, pronto antes de aparecer: o menor e o maior valor de cada 32 quadros e, a partir deles, versões 4 vezes mais
    /// resumidas. Desenhar qualquer zoom olha no máximo uns poucos valores por pixel, sem tocar no som.
    /// </summary>
    sealed class Picos
    {
        public const int Base = 32, Passo = 4;
        readonly sbyte[][] _n;      // pares (menor, maior)
        public Picos(sbyte[] fino)
        {
            int niveis = 1; for (long t = fino.Length / 2; t > 512; t /= Passo) niveis++;
            _n = new sbyte[niveis][]; _n[0] = fino;
            for (int k = 1; k < niveis; k++)
            {
                var a = _n[k - 1]; int na = a.Length / 2, nb = (na + Passo - 1) / Passo; var b = new sbyte[nb * 2];
                for (int i = 0; i < nb; i++)
                {
                    sbyte lo = 127, hi = -128;
                    for (int j = i * Passo; j < Math.Min(na, (i + 1) * Passo); j++) { if (a[j * 2] < lo) lo = a[j * 2]; if (a[j * 2 + 1] > hi) hi = a[j * 2 + 1]; }
                    b[i * 2] = lo; b[i * 2 + 1] = hi;
                }
                _n[k] = b;
            }
        }

        /// <summary>O ponto mais alto da faixa inteira, de 0 a 1.</summary>
        public float Maior { get { float m = 0; foreach (var v in _n[^1]) m = MathF.Max(m, MathF.Abs(v / 127f)); return m; } }

        /// <summary>O menor e o maior valor (de -1 a 1) entre dois quadros.</summary>
        public (float Baixo, float Alto) Entre(double de, double ate)
        {
            if (ate <= 0) return (0, 0);
            double larg = Math.Max(1, ate - de);
            int k = 0; long cada = Base;
            while (k + 1 < _n.Length && cada * Passo <= larg) { k++; cada *= Passo; }
            var a = _n[k]; int n = a.Length / 2;
            int i = (int)Math.Max(0, Math.Floor(de / cada)), f = (int)Math.Min(n, Math.Max(i + 1, Math.Ceiling(ate / cada)));
            if (i >= n) return (0, 0);
            sbyte lo = 127, hi = -128;
            for (; i < f; i++) { if (a[i * 2] < lo) lo = a[i * 2]; if (a[i * 2 + 1] > hi) hi = a[i * 2 + 1]; }
            return (lo / 127f, hi / 127f);
        }

        public static Picos Abrir(string arquivo) { var b = File.ReadAllBytes(arquivo); return new Picos((sbyte[])(Array)b); }

        /// <summary>Junta os picos enquanto a faixa é gravada.</summary>
        public sealed class Coletor
        {
            readonly sbyte[] _p; int _i, _c; float _lo, _hi;
            public Coletor(long quadros) => _p = new sbyte[(quadros + Base - 1) / Base * 2];
            public void Por(float e, float d)
            {
                float a = MathF.Min(e, d), b = MathF.Max(e, d);
                if (_c == 0) { _lo = a; _hi = b; } else { if (a < _lo) _lo = a; if (b > _hi) _hi = b; }
                if (++_c == Base) Fechar();
            }
            void Fechar() { _p[_i++] = Em(_lo); _p[_i++] = Em(_hi); _c = 0; }
            static sbyte Em(float v) => (sbyte)Math.Clamp(MathF.Round(v * 127), -127, 127);
            public void Gravar(string arquivo) { if (_c > 0) Fechar(); File.WriteAllBytes(arquivo, (byte[])(Array)_p); }
        }
    }
}
