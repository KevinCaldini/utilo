using System;
using System.Threading;

namespace Utilo.Addons.Synth
{
    /// <summary>Como a tecla vira nota. Imutável: a interface troca o objeto inteiro de uma vez.</summary>
    sealed record Toque(CurvaDeToque Curva, ModoDoPedal Pedal, int Tom)
    {
        /// <summary>O do Modo Simples: a tecla como ela é.</summary>
        public static readonly Toque Puro = new(CurvaDeToque.Normal, ModoDoPedal.Pedal, 0);

        static readonly byte[] _leve = Tabela(0.6), _firme = Tabela(1.7);
        static byte[] Tabela(double k)
        {
            var t = new byte[128];
            for (int i = 1; i < 128; i++) t[i] = (byte)Math.Clamp(Math.Round(127 * Math.Pow(i / 127.0, k)), 1, 127);
            return t;
        }
        public int Forca(int f) => Curva switch { CurvaDeToque.Leve => _leve[f], CurvaDeToque.Firme => _firme[f], CurvaDeToque.Fixa => 100, _ => f };
    }

    /// <summary>
    /// Passa cada mensagem do teclado pela transposição, pela curva e pelo pedal, na linha do áudio. Lembra em que nota cada tecla soou:
    /// mudar o tom com uma tecla apertada não deixa a nota presa.
    /// </summary>
    sealed class Tocador
    {
        readonly byte[] _soa = new byte[128];     // a nota de cada tecla, mais um (0: solta)
        Toque _t = Toque.Puro;

        /// <summary>O que sai para o instrumento e para a gravação.</summary>
        public Action<uint> Sai;

        public void Trocar(Toque t)
        {
            if (ReferenceEquals(t, _t)) return;
            bool pedal = t.Pedal != _t.Pedal;
            _t = t;
            if (pedal) Sai(Mensagem.Controle(64, t.Pedal == ModoDoPedal.Ligado ? 127 : 0));
        }

        /// <summary>O instrumento é novo e não sabe do pedal.</summary>
        public void Recomecar()
        {
            Array.Clear(_soa);
            if (_t.Pedal == ModoDoPedal.Ligado) Sai(Mensagem.Controle(64, 127));
        }

        public void Entrar(uint m)
        {
            int a = Mensagem.Um(m);
            if (m == Mensagem.Silencio) { Sai(m); Recomecar(); return; }
            if (Mensagem.Aperta(m))
            {
                Soltar(a);
                int n = a + _t.Tom;
                if (n is < 0 or > 127) return;
                _soa[a] = (byte)(n + 1);
                Sai(Mensagem.Nota(n, _t.Forca(Mensagem.Dois(m))));
            }
            else if (Mensagem.Solta(m)) Soltar(a);
            else if (Mensagem.Tipo(m) == 0xB0 && a == 64) { if (_t.Pedal == ModoDoPedal.Pedal) Sai(m); }
            else Sai(m);
        }

        void Soltar(int tecla)
        {
            if (_soa[tecla] is not (> 0 and var n)) return;
            _soa[tecla] = 0;
            Sai(Mensagem.Nota(n - 1, 0));
        }
    }

    /// <summary>
    /// Segura os picos sem atrasar o som: o que passaria do teto baixa na hora, e o volume volta aos poucos. Um acorde de dez notas não
    /// estoura.
    /// </summary>
    struct Teto
    {
        const float Maximo = 0.89f;     // -1 dB
        float _pico, _volta;
        public Teto(int taxa) { _pico = 0; _volta = MathF.Exp(-1f / (0.25f * taxa)); }

        public void Aplicar(float[] e, float[] d, int n)
        {
            float p = _pico, v = _volta;
            for (int i = 0; i < n; i++)
            {
                float a = MathF.Max(MathF.Abs(e[i]), MathF.Abs(d[i]));
                if (!float.IsFinite(a)) { e[i] = d[i] = 0; continue; }       // um plugin com defeito não pode calar o resto
                p = a > p ? a : p * v;
                if (p > Maximo) { float g = Maximo / p; e[i] *= g; d[i] *= g; }
            }
            _pico = p;
        }
    }
}
