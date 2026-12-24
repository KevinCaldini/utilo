using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.Faixas
{
    enum Instrumento { Voz, Instrumental, Bateria, Baixo, Outros }

    /// <summary>Uma faixa na linha do tempo. Cortar e arrastar só mexem nestes números: o som guardado nunca muda.</summary>
    sealed class Trilha
    {
        public Instrumento Qual { get; init; }
        public Gravada Som { get; init; }
        public Picos Onda { get; init; }
        public long Quadros { get; init; }

        /// <summary>Onde começa o som inteiro (com o que foi cortado) na linha do tempo. Negativo só com o começo cortado.</summary>
        public long Inicio;
        /// <summary>Quadros escondidos em cada ponta.</summary>
        public long CorteIni, CorteFim;
        public bool Mudo, Solo;
        public double Volume = 1;

        /// <summary>O trecho que toca, na linha do tempo.</summary>
        public long De => Inicio + CorteIni;
        public long Ate => Inicio + Quadros - CorteFim;
        public bool Editada => Inicio != 0 || CorteIni != 0 || CorteFim != 0;

        /// <summary>O menor trecho que pode sobrar de um corte: 20 ms.</summary>
        public const long Minimo = 20 * Faixas.Som.QuadrosPorMs;

        public void CortarInicio(long ponto) => CorteIni = Math.Clamp(ponto - Inicio, Math.Max(0, -Inicio), Math.Max(0, Quadros - CorteFim - Minimo));
        public void CortarFim(long ponto) => CorteFim = Math.Clamp(Inicio + Quadros - ponto, 0, Math.Max(0, Quadros - CorteIni - Minimo));
        public void Mover(long inicio) => Inicio = Math.Max(-CorteIni, inicio);

    }

    /// <summary>A música aberta, já separada.</summary>
    sealed class Musica : IDisposable
    {
        public string Arquivo { get; init; }
        public string Nome => System.IO.Path.GetFileNameWithoutExtension(Arquivo);
        public int Modo { get; init; }
        public IReadOnlyList<Trilha> Trilhas { get; init; }
        public int Tom;
        public double Velocidade = 1;
        /// <summary>Repetir de A a B, em quadros (-1: não marcado).</summary>
        public long A = -1, B = -1;

        /// <summary>Até o fim da última faixa.</summary>
        public long Total => Trilhas.Max(t => t.Ate);
        /// <summary>O que a tela mostra: inclui as pontas cortadas, que dá para puxar de volta.</summary>
        public long Extensao => Trilhas.Max(t => t.Inicio + t.Quadros);
        public bool Editada => Trilhas.Any(t => t.Editada);
        public bool Ouve(Trilha t) => Trilhas.Any(x => x.Solo) ? t.Solo : !t.Mudo;

        /// <summary>A foto do que tocar agora, para a linha de som: não muda mais depois de feita.</summary>
        public Plano Plano() => new(Trilhas.Select(t => new Parte(t.Som, t.Inicio, t.De, t.Ate, Ouve(t) ? (float)t.Volume : 0, t.CorteIni > 0, t.CorteFim > 0)).ToArray(), Total, Tom, Velocidade, A >= 0 && B > A ? A : -1, B);

        public void Dispose() { foreach (var t in Trilhas) t.Som?.Dispose(); }
    }

    readonly record struct Parte(Gravada Som, long Inicio, long De, long Ate, float Ganho, bool CortouIni, bool CortouFim);

    sealed record Plano(Parte[] Partes, long Total, int Tom, double Velocidade, long A, long B)
    {
        public bool Repete => A >= 0;
        /// <summary>Tom e velocidade originais: o som passa intocado, sem o SoundTouch.</summary>
        public bool Original => Tom == 0 && Math.Abs(Velocidade - 1) < 0.001;
    }

    static class Tempo
    {
        /// <summary>"01:12,050", ou "1:02:03,050" a partir de uma hora.</summary>
        public static string Texto(long quadros)
        {
            // o ms em que o ponto está. As sobras vêm do mouse; as setas andam sempre em ms inteiros
            long ms = Math.Max(0, quadros) / Som.QuadrosPorMs, s = ms / 1000, m = s / 60;
            return m >= 60 ? $"{m / 60}:{m % 60:00}:{s % 60:00},{ms % 1000:000}" : $"{m:00}:{s % 60:00},{ms % 1000:000}";
        }
    }
}
