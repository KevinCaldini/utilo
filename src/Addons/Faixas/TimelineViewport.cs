using System;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// O trecho da linha do tempo que está à vista. A régua, as ondas, o ponteiro e a barra de rolagem olham para este mesmo objeto:
    /// não há como um andar sem o outro.
    /// </summary>
    sealed class Vista
    {
        /// <summary>O mais perto que o zoom chega: 1 ms ocupa 1,5 px.</summary>
        const double Perto = 1500.0 / Som.Taxa;
        double _largura = 1;
        long _extensao = 1;
        bool _inteira = true;

        /// <summary>Pixels por quadro.</summary>
        public double Px { get; private set; } = 1;
        /// <summary>O quadro na borda esquerda.</summary>
        public double Inicio { get; private set; }
        public double Visiveis => _largura / Px;
        public double MaiorInicio => Math.Max(0, _extensao - Visiveis);
        public double Largura => _largura;
        public bool Rola => MaiorInicio > 1;
        public event Action Mudou;

        double Longe => _largura / Math.Max(1, _extensao);
        public double X(double quadro) => (quadro - Inicio) * Px;
        public double Quadro(double x) => Inicio + x / Px;

        /// <summary>Música nova: inteira na tela.</summary>
        public void Inteira() { _inteira = true; Inicio = 0; Conferir(); }

        /// <summary>A área mudou de largura ou a música mudou de tamanho. Quem vê a música inteira continua vendo.</summary>
        public void Medir(double largura, long extensao) { _largura = Math.Max(1, largura); _extensao = Math.Max(1, extensao); Conferir(); }

        void Conferir()
        {
            if (_inteira || Px < Longe) Px = Math.Min(Longe, Perto);
            Inicio = Math.Clamp(Inicio, 0, MaiorInicio);
            Mudou?.Invoke();
        }

        public void Rolar(double inicio) { Inicio = Math.Clamp(inicio, 0, MaiorInicio); Mudou?.Invoke(); }

        /// <summary>Aproxima ou afasta sem tirar do lugar o ponto que está em "x".</summary>
        public void Zoom(double vezes, double x)
        {
            double q = Quadro(x), longe = Math.Min(Longe, Perto);
            Px = Math.Clamp(Px * vezes, longe, Perto);
            _inteira = Px <= longe * 1.0001;
            Inicio = Math.Clamp(q - x / Px, 0, MaiorInicio);
            Mudou?.Invoke();
        }

        /// <summary>Traz o ponto para a tela se ele saiu. "Pagina": o ponteiro andando chega ao fim e a tela vira.</summary>
        public void Mostrar(double quadro, bool pagina)
        {
            if (quadro >= Inicio && quadro <= Inicio + Visiveis) return;
            Rolar(pagina && quadro > Inicio ? quadro - Visiveis * 0.04 : quadro - Visiveis / 2);
        }
        public bool Ve(double quadro) => quadro >= Inicio && quadro <= Inicio + Visiveis;
    }
}
