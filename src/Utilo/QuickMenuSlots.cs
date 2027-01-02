using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo
{
    /// <summary>As contas da grade do menu rápido, sem tela nenhuma: o menu da barra e o editor em Grade das Configurações saem daqui, e por isso são sempre iguais.</summary>
    public static class GradeDoMenu
    {
        /// <summary>O menor número de linhas em que cabem no máximo "cabem" por linha, com os ícones divididos por igual.</summary>
        public static (int cols, int rows) Layout(int n, int cabem)
        {
            if (n <= 0) return (1, 1);
            int rows = (int)Math.Ceiling(n / (double)cabem);
            return ((int)Math.Ceiling(n / (double)rows), rows);
        }

        /// <summary>Quantos ícones em cada linha, de baixo (0) para cima.</summary>
        public static int[] Rows(int n, int rows)
        {
            var r = new int[rows];
            int b = n / rows, rem = n % rows;
            for (int i = 0; i < rows; i++) r[i] = b + (i < rem ? 1 : 0);
            return r;
        }

        /// <summary>O lugar de cada atalho, em células, contando da esquerda e de cima: o primeiro fica na linha de baixo, e a linha menor, no meio.</summary>
        public static (double x, int y)[] Lugares(int n, int cols, int rows) =>
            n <= 0 ? [] : Rows(n, rows).SelectMany((q, r) => Enumerable.Range(0, q).Select(c => ((cols - q) / 2.0 + c, rows - 1 - r))).ToArray();

        /// <summary>
        /// O atalho logo ao lado (dx) ou na mesma posição da linha de cima ou de baixo (dy: -1 é para cima); -1 quando não há. O que sobra na ponta de uma linha
        /// maior não tem par na menor: assim a seta contrária sempre desfaz a troca.
        /// </summary>
        public static int Vizinho(int n, int rows, int i, int dx, int dy)
        {
            var linhas = Rows(n, rows);
            int c = i, r = 0;
            while (c >= linhas[r]) c -= linhas[r++];
            c += dx; r -= dy;
            return r < 0 || r >= rows || c < 0 || c >= linhas[r] ? -1 : linhas.Take(r).Sum() + c;
        }

        /// <summary>A ordem completa com os atalhos à vista na ordem nova; os desligados, que a grade não mostra, ficam onde estavam.</summary>
        public static List<string> Encaixar(IEnumerable<string> todos, IReadOnlyCollection<string> visiveis)
        {
            var fila = new Queue<string>(visiveis);
            return todos.Select(id => visiveis.Contains(id) ? fila.Dequeue() : id).ToList();
        }
    }
}
