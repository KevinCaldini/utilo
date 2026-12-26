using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>
    /// Uma opção de temperatura. Primeiro o ajuste do próprio monitor (código 0x14: 03 = 4000 K, 04 = 5000 K, 06 = 7500 K, 08 = 9300 K...), se ele diz que
    /// tem aquele; senão, o <see cref="Filtro"/> pelo Windows. "Neutro" é sempre a cor que a pessoa já usava.
    /// </summary>
    sealed record Temperatura(string Id, string Nome, Filtro Filtro, params byte[] DoMonitor)
    {
        public static readonly IReadOnlyList<Temperatura> Todas = new[]
        {
            new Temperatura("neutro", "Neutro", Filtro.Nenhum),
            new Temperatura("suave", "Suave", new Filtro(1, .93, .87)),
            new Temperatura("quente", "Quente", new Filtro(1, .855, .735), 0x04),
            new Temperatura("noturno", "Noturno", new Filtro(1, .745, .53), 0x03),
            new Temperatura("frio", "Frio", new Filtro(.86, .92, 1), 0x08, 0x07, 0x06),
        };
        public static Temperatura De(string id) => Todas.FirstOrDefault(t => t.Id == id) ?? Todas[0];
    }
}
