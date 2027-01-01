using System;
using System.Threading;

namespace Utilo.Addons.Synth
{
    /// <summary>Como a tecla vira nota. Imutável: a interface troca o objeto inteiro de uma vez.</summary>
    sealed record Toque(CurvaDeToque Curva, ModoDoPedal Pedal, int Tom, NiveisDeForca Niveis = null)
    {
        /// <summary>O do Modo Simples: a tecla como ela é.</summary>
        public static readonly Toque Puro = new(CurvaDeToque.Normal, ModoDoPedal.Pedal, 0);

        /// <summary>O do Modo Simples. Como o piano foi ligado não é questão de gosto, e continua valendo.</summary>
        public static Toque Simples(ModoDoPedal pedal) => pedal == ModoDoPedal.JaAtivo ? Puro with { Pedal = pedal } : Puro;

        /// <summary>
        /// A sustentação que vale, de 0 a 127, com o pedal do teclado onde ele está (menos de zero: ele ainda não disse nada). Um piano ligado com o
        /// pé no pedal passa a sustentar sozinho e só corta quando a pessoa pisa, mas não avisa ninguém: é disso que cuida o <see cref="ModoDoPedal.JaAtivo"/>.
        /// </summary>
        public int Sustenta(int pe) => Pedal switch { ModoDoPedal.Ligado => 127, ModoDoPedal.Pedal => Math.Max(0, pe), ModoDoPedal.JaAtivo => pe < 0 ? 127 : pe, _ => 0 };
        /// <summary>Quem manda é o pedal do teclado.</summary>
        public bool DoTeclado => Pedal is ModoDoPedal.Pedal or ModoDoPedal.JaAtivo;

        static readonly byte[] _leve = Tabela(0.6), _firme = Tabela(1.7);
        static byte[] Tabela(double k)
        {
            var t = new byte[128];
            for (int i = 1; i < 128; i++) t[i] = (byte)Math.Clamp(Math.Round(127 * Math.Pow(i / 127.0, k)), 1, 127);
            return t;
        }
        public int Forca(int f)
        {
            if (Curva == CurvaDeToque.Fixa) return 100;
            f = Curva switch { CurvaDeToque.Leve => _leve[f], CurvaDeToque.Firme => _firme[f], _ => f };
            return Niveis?.Forca(f) ?? f;
        }
    }

    /// <summary>
    /// Com que força sai cada faixa do toque, em % da maior. O teclado raramente manda menos de 35 de 127, mesmo no toque mais leve: sem isto, a
    /// parte baixa dos sons nunca é ouvida. Entre o meio de uma faixa e o da outra a força sobe por igual, sem degrau.
    /// </summary>
    sealed record NiveisDeForca(int Baixa, int Media, int Alta)
    {
        public static readonly NiveisDeForca DeFabrica = new(11, 47, 85);
        /// <summary>O meio de cada faixa, na força que o teclado manda. As divisas ficam no meio do caminho: 48 e 84.</summary>
        const int NaBaixa = 32, NaMedia = 64, NaAlta = 104;

        public int Forca(int f)
        {
            double b = Baixa * 1.27, m = Media * 1.27, a = Alta * 1.27, v = f <= NaBaixa ? b * f / NaBaixa : f <= NaMedia ? b + (m - b) * (f - NaBaixa) / (NaMedia - NaBaixa) : f <= NaAlta ? m + (a - m) * (f - NaMedia) / (NaAlta - NaMedia) : a * f / NaAlta;
            return (int)Math.Clamp(Math.Round(v), 1, 127);
        }

        /// <summary>Em que faixa soa uma nota desta força, que já passou por aqui: 0 é a baixa, 1 a média e 2 a alta.</summary>
        public int Faixa(int forca) { double p = forca / 1.27; return p < (Baixa + Media) / 2.0 ? 0 : p < (Media + Alta) / 2.0 ? 1 : 2; }
        /// <summary>A força do meio de uma faixa, de 1 a 127.</summary>
        public int DaFaixa(int faixa) => (int)Math.Clamp(Math.Round((faixa == 0 ? Baixa : faixa == 1 ? Media : Alta) * 1.27), 1, 127);

        /// <summary>Sempre de 1 a 100, e uma faixa nunca mais forte que a de cima.</summary>
        public NiveisDeForca Certos() { int b = Math.Clamp(Baixa, 1, 100), m = Math.Clamp(Media, b, 100); return new(b, m, Math.Clamp(Alta, m, 100)); }
    }

    /// <summary>
    /// Passa cada mensagem do teclado pela transposição, pela curva e pelo pedal, na linha do áudio. Lembra em que nota cada tecla soou:
    /// mudar o tom com uma tecla apertada não deixa a nota presa.
    /// </summary>
    sealed class Tocador
    {
        readonly byte[] _soa = new byte[128];     // a nota de cada tecla, mais um (0: solta)
        Toque _t = Toque.Puro;
        int _pe = -1;                             // onde está o pedal do teclado, valendo ou não (-1: ainda não se sabe)

        /// <summary>O que sai para o instrumento e para a gravação.</summary>
        public Action<uint> Sai;

        public int Pedal => _t.Sustenta(_pe);
        /// <summary>Quem manda é o pedal do teclado, e ele ainda não contou onde está: o piano só avisa quando o pedal se mexe.</summary>
        public bool SemNoticia => _pe < 0 && _t.Pedal == ModoDoPedal.Pedal;

        /// <summary>Onde o pedal já estava antes de este objeto existir.</summary>
        public void JaApertado(int pedal) => _pe = pedal;

        public void Trocar(Toque t)
        {
            if (ReferenceEquals(t, _t)) return;
            int antes = Pedal;
            _t = t;
            if (Pedal != antes) Sai(Mensagem.Controle(Mensagem.Sustentar, Pedal));
        }

        /// <summary>O instrumento é novo: solta o que soava no antigo e conta a ele do pedal que já está apertado.</summary>
        public void Recomecar()
        {
            SoltarTudo();
            if (Pedal > 0) Sai(Mensagem.Controle(Mensagem.Sustentar, Pedal));
        }

        public void SoltarTudo() { for (int i = 0; i < 128; i++) Soltar(i); }

        public void Entrar(uint m)
        {
            int a = Mensagem.Um(m);
            if (m == Mensagem.Silencio)
            {
                // o teclado saiu da USB: nem as teclas nem o pedal dele continuam apertados
                SoltarTudo(); _pe = -1;
                Sai(Mensagem.Controle(Mensagem.Sustentar, 0)); Sai(m);
                if (Pedal > 0) Sai(Mensagem.Controle(Mensagem.Sustentar, Pedal));
                return;
            }
            if (Mensagem.Aperta(m))
            {
                Soltar(a);
                int n = a + _t.Tom;
                if (n is < 0 or > 127) return;
                _soa[a] = (byte)(n + 1);
                Sai(Mensagem.Nota(n, _t.Forca(Mensagem.Dois(m))));
            }
            else if (Mensagem.Solta(m)) Soltar(a);
            else if (Mensagem.EhPedal(m)) { _pe = Mensagem.Dois(m); if (_t.DoTeclado) Sai(m); }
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
