namespace Utilo.Addons.Faixas
{
    enum Instrumento { Voz, Instrumental, Bateria, Baixo, Guitarra, Piano, Outros }

    /// <summary>O que sai de cada modo, na ordem da tela. A última é sempre a música original menos as outras.</summary>
    static class Modos
    {
        public static readonly int[] Todos = { 2, 4, 6 };
        static readonly Instrumento[] _duas = { Instrumento.Voz, Instrumento.Instrumental },
            _quatro = { Instrumento.Voz, Instrumento.Bateria, Instrumento.Baixo, Instrumento.Outros },
            _seis = { Instrumento.Voz, Instrumento.Bateria, Instrumento.Baixo, Instrumento.Guitarra, Instrumento.Piano, Instrumento.Outros };
        public static Instrumento[] Instrumentos(int modo) => modo switch { 6 => _seis, 4 => _quatro, _ => _duas };
    }
}
