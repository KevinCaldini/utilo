using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.Rgb
{
    enum TipoDeAparelho { PlacaMae = 0, Memoria = 1, Video = 2, Cooler = 3, Fita = 4 }

    /// <summary>O que um modo aceita, nos bits do protocolo do OpenRGB.</summary>
    [Flags]
    enum Aceita : uint
    {
        Velocidade = 1 << 0, Brilho = 1 << 4, CorPorLed = 1 << 5, CorDoModo = 1 << 6, CorAleatoria = 1 << 7,
        /// <summary>MODE_FLAG_MANUAL_SAVE: a peça guarda a cor quando mandamos salvar.</summary>
        SalvaPedindo = 1 << 8,
        /// <summary>MODE_FLAG_AUTOMATIC_SAVE: a peça guarda sozinha.</summary>
        SalvaSozinho = 1 << 9,
    }

    enum UsoDaCor { Nenhuma = 0, PorLed = 1, DoModo = 2, Aleatoria = 3 }

    /// <summary>Um modo que o aparelho diz ter. Os números voltam ao servidor como vieram, só com as escolhas trocadas.</summary>
    sealed record Modo
    {
        public string Nome { get; init; }
        public int Indice { get; init; }
        public int Valor { get; init; }
        public Aceita Aceita { get; init; }
        public uint VelMin { get; init; }
        public uint VelMax { get; init; }
        public uint BriMin { get; init; }
        public uint BriMax { get; init; }
        public uint CoresMin { get; init; }
        public uint CoresMax { get; init; }
        public uint Vel { get; init; }
        public uint Bri { get; init; }
        public uint Direcao { get; init; }
        public UsoDaCor Uso { get; init; }
        public uint[] Cores { get; init; } = [];

        public bool Tem(Aceita a) => (Aceita & a) != 0;
        /// <summary>A peça lembra deste modo sem o Windows.</summary>
        public bool Guarda => Tem(Aceita.SalvaPedindo | Aceita.SalvaSozinho);
        public bool PorLed => Uso == UsoDaCor.PorLed || Tem(Aceita.CorPorLed);
    }

    sealed record Zona
    {
        public string Nome { get; init; }
        public int Indice { get; init; }
        public int Min { get; init; }
        public int Max { get; init; }
        public int Leds { get; init; }
        /// <summary>O primeiro LED dela na lista do aparelho.</summary>
        public int Inicio { get; init; }
        /// <summary>O número de LEDs é a pessoa quem diz (a fita ligada nela).</summary>
        public bool Ajustavel { get; init; }
    }

    /// <summary>Um aparelho como o servidor o descreveu. Nunca muda: uma lista nova do servidor cria outros.</summary>
    sealed record Aparelho
    {
        public int Indice { get; init; }
        public TipoDeAparelho Tipo { get; init; }
        public string Nome { get; init; }
        public string Fabricante { get; init; }
        public string Local { get; init; }
        public int Ativo { get; init; }
        public int Leds { get; init; }
        public IReadOnlyList<Modo> Modos { get; init; } = [];
        public IReadOnlyList<Zona> Zonas { get; init; } = [];

        static readonly string[] NomesDoDireto = ["Direct", "Custom"];

        /// <summary>O modo que aceita um quadro por vez, LED a LED. Nulo: só efeitos da própria peça.</summary>
        public Modo Direto => NomesDoDireto.Select(n => Modos.FirstOrDefault(m => m.Nome == n && m.PorLed)).FirstOrDefault(m => m != null);
        /// <summary>Os efeitos que a própria peça faz.</summary>
        public IEnumerable<Modo> DaPeca => Modos.Where(m => !NomesDoDireto.Contains(m.Nome));
        public Modo Fixo => Modos.FirstOrDefault(m => m.Nome == "Static");
        /// <summary>A cor parada continua na peça com o PC desligado.</summary>
        public bool GuardaCorFixa => Fixo is { Guarda: true };
        /// <summary>Barramento lento (SMBus): quadros demais por segundo só formam fila.</summary>
        public bool Lento => Tipo is TipoDeAparelho.Memoria or TipoDeAparelho.Video;
    }
}
