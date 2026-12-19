using System.Collections.Generic;
using System.Linq;

namespace Utilo
{
    /// <summary>
    /// As categorias das extensões, numa lista só para Meus Apps e para a Loja. Cada extensão diz a sua no catálogo
    /// ("categoria"); se não disser ou disser uma que não existe, vai para "Outros".
    /// </summary>
    public sealed class Categoria
    {
        public string Id, Nome, Glyph, Cor;
        public int Ordem;

        public static readonly IReadOnlyList<Categoria> Todas = new List<Categoria>
        {
            new() { Id = "explorador", Nome = "Explorador de Arquivos", Glyph = "\uE8B7", Cor = "#F5B83D", Ordem = 0 },
            new() { Id = "area", Nome = "Área de Trabalho", Glyph = "\uE7F4", Cor = "#4CC2FF", Ordem = 1 },
            new() { Id = "produtividade", Nome = "Produtividade", Glyph = "\uE945", Cor = "#FCD34D", Ordem = 2 },
            new() { Id = "ferramentas", Nome = "Ferramentas", Glyph = "\uE90F", Cor = "#9AA5B1", Ordem = 3 },
            new() { Id = "visual", Nome = "Visual e Animações", Glyph = "\uE790", Cor = "#A78BFA", Ordem = 4 },
            new() { Id = "outros", Nome = "Outros", Glyph = "\uE712", Cor = "#A8A8A8", Ordem = 5 },
        };

        public static Categoria De(Addon a) => Todas.FirstOrDefault(c => c.Id == a.Category) ?? Todas[^1];

        /// <summary>As extensões agrupadas pela categoria, na ordem da lista; categorias vazias ficam de fora.</summary>
        public static IEnumerable<(Categoria cat, List<Addon> itens)> Agrupar(IEnumerable<Addon> list) =>
            list.GroupBy(De).OrderBy(g => g.Key.Ordem).Select(g => (g.Key, g.ToList()));
    }
}
