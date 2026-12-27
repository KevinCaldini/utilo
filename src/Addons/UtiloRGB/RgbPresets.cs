using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.Rgb
{
    /// <summary>Um efeito pronto: como a luz anda, em que cores e em que ritmo.</summary>
    sealed record Efeito(string Id, string Nome, string Descricao, Movimento Movimento, int Ciclo, params string[] Cores);

    /// <summary>Os 10 efeitos da tela Início, os 5 do Modo Simples e os tipos de etapa do Modo Personalizado.</summary>
    static class RgbPresets
    {
        /// <summary>Um clique e o PC inteiro muda.</summary>
        public static readonly Efeito[] Inicio =
        [
            new("aurora", "Aurora boreal", "Cortinas verdes e violeta", Movimento.Aurora, 9000, "#12F7A0", "#00C2FF", "#7B3BFF", "#FF3BD4"),
            new("mare", "Maré alta", "Ondas que vêm e voltam", Movimento.Onda, 4200, "#0038FF", "#00B7FF", "#00FFD0"),
            new("nevoa", "Névoa violeta", "Neblina que se espalha", Movimento.Nevoa, 5200, "#5A1BFF", "#C22BFF", "#1B6DFF"),
            new("chuva", "Gotas de chuva", "Anéis que se abrem", Movimento.Gota, 1500, "#00A2FF", "#00FFC8", "#6A5CFF", "#FF5CC8"),
            new("brasa", "Brasa", "Carvão que respira", Movimento.Brasa, 2600, "#7A0A00", "#FF3A00", "#FFB000"),
            new("pordosol", "Pôr do sol", "Do laranja ao roxo", Movimento.Fundir, 5000, "#FF6A00", "#FF2D55", "#A21CFF", "#FF9A3C"),
            new("neon", "Neon", "Pulsos saindo do centro", Movimento.Pulsar, 1300, "#FF00B8", "#00E5FF", "#8B00FF", "#00FF6A"),
            new("cometa", "Cometa", "Risco de luz com cauda", Movimento.Cometa, 2200, "#FFFFFF", "#00B2FF", "#FF7A00"),
            new("estrelas", "Céu estrelado", "Pontos que piscam", Movimento.Vagalumes, 2400, "#0A1A8C", "#FFFFFF", "#8FC7FF", "#FFE08A"),
            new("tempestade", "Tempestade", "Nuvens e relâmpagos", Movimento.Tempestade, 3600, "#0A1450", "#3A1C8C", "#E8F1FF"),
        ];

        /// <summary>Feitos pelo Utilo, quadro a quadro: a pessoa escolhe as cores, a velocidade e o brilho.</summary>
        public static readonly Efeito[] Simples =
        [
            new("gota", "Gota d'água", "Anéis que se abrem de um ponto e trocam de cor", Movimento.Gota, 1800, "#0A84FF", "#00FFC8", "#8A5CD6"),
            new("neblina", "Névoa", "Uma neblina que se espalha pelo PC", Movimento.Nevoa, 5000, "#0AA5B5", "#4F56C8", "#B4359F"),
            new("correnteza", "Correnteza", "Ondas que atravessam as peças em sequência", Movimento.Onda, 3000, "#1769C4", "#12B886", "#5CB8F2"),
            new("vagalumes", "Vaga-lumes", "Luzes soltas que acendem e se apagam", Movimento.Vagalumes, 2600, "#13803A", "#F9E04B", "#8CBD18"),
            new("coracao", "Coração", "Duas batidas e uma pausa, do centro para fora", Movimento.Batimento, 1400, "#D13438", "#F178A8"),
        ];

        /// <summary>O que uma etapa da sequência pode ser.</summary>
        public static readonly (Movimento Movimento, string Nome, string[] Cores)[] Etapas =
        [
            (Movimento.Fixa, "Cor fixa", ["#1769C4"]),
            (Movimento.ArcoIris, "Arco-íris", ["#FF0000", "#FF8000", "#FFE600", "#00FF2A", "#00C8FF", "#2A3BFF", "#C800FF"]),
            (Movimento.Pulsar, "Pulsar", ["#FF00B8", "#00E5FF"]),
            (Movimento.Piscar, "Piscar", ["#FFFFFF"]),
            (Movimento.Respirar, "Respirar", ["#8A5CD6"]),
            (Movimento.Fundir, "Passar de cor em cor", ["#FF6A00", "#FF2D55", "#A21CFF"]),
            (Movimento.Onda, "Onda", ["#0038FF", "#00FFD0"]),
            (Movimento.Gota, "Gota d'água", ["#0A84FF", "#00FFC8"]),
            (Movimento.Nevoa, "Névoa", ["#5A1BFF", "#1B6DFF"]),
            (Movimento.Cometa, "Cometa", ["#FFFFFF", "#00B2FF"]),
            (Movimento.Vagalumes, "Vaga-lumes", ["#0A1A8C", "#FFFFFF"]),
            (Movimento.Batimento, "Coração", ["#D13438"]),
        ];

        public static Efeito Achar(string id) => Simples.FirstOrDefault(e => e.Id == id) ?? Inicio.FirstOrDefault(e => e.Id == id) ?? Simples[0];
        public static string NomeDaEtapa(Movimento m) => Etapas.FirstOrDefault(e => e.Movimento == m).Nome ?? "Cor fixa";

        // ---------------- os modos da própria peça ----------------

        static readonly Dictionary<string, (string Nome, Movimento Parecido)> Modos = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Static"] = ("Cor fixa", Movimento.Fixa), ["Breathing"] = ("Respiração", Movimento.Respirar), ["Pulse"] = ("Pulso", Movimento.Respirar),
            ["Flashing"] = ("Piscar", Movimento.Piscar), ["Blink"] = ("Piscar", Movimento.Piscar), ["Blinking"] = ("Piscar", Movimento.Piscar), ["Strobe"] = ("Estrobo", Movimento.Piscar), ["Double Flash"] = ("Piscar duplo", Movimento.Batimento),
            ["Color Cycle"] = ("Ciclo de cores", Movimento.Fundir), ["Spectrum Cycle"] = ("Ciclo de cores", Movimento.Fundir), ["Cycle"] = ("Ciclo de cores", Movimento.Fundir),
            ["Rainbow"] = ("Arco-íris", Movimento.ArcoIris), ["Rainbow Wave"] = ("Onda arco-íris", Movimento.ArcoIris), ["Wave"] = ("Onda", Movimento.Onda), ["Color Wave"] = ("Onda de cor", Movimento.Onda),
            ["Wave 1"] = ("Onda 1", Movimento.Onda), ["Wave 2"] = ("Onda 2", Movimento.Onda), ["Wave 3"] = ("Onda 3", Movimento.Onda), ["Wave 4"] = ("Onda 4", Movimento.Onda),
            ["Comet"] = ("Cometa", Movimento.Cometa), ["Meteor"] = ("Meteoro", Movimento.Cometa), ["Chase"] = ("Perseguição", Movimento.Cometa), ["Heartbeat"] = ("Batimento", Movimento.Batimento),
            ["Bounce"] = ("Vai e vem", Movimento.Cometa), ["Random"] = ("Aleatório", Movimento.Vagalumes), ["Flicker"] = ("Tremular", Movimento.Brasa), ["Off"] = ("Apagado", Movimento.Fixa),
        };

        /// <summary>O nome em português; um modo que ninguém traduziu fica com o do OpenRGB.</summary>
        public static string NomeDoModo(string modo) => Modos.TryGetValue(modo ?? "", out var m) ? m.Nome : modo;
        /// <summary>O efeito do Utilo mais parecido com um modo da peça: a prévia na tela, e o que vale quando a peça está dividida em partes.</summary>
        public static Movimento Parecido(string modo) => Modos.TryGetValue(modo ?? "", out var m) ? m.Parecido : Movimento.Fixa;

        /// <summary>De 0 a 100, a velocidade vira a duração de uma volta: 8 s no mínimo, 0,5 s no máximo.</summary>
        public static int CicloDa(int velocidade) => (int)(8000 * Math.Pow(500 / 8000.0, Math.Clamp(velocidade, 0, 100) / 100.0));
    }
}
