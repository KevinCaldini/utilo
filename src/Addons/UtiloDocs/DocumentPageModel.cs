using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Utilo.Addons.Docs
{
    /// <summary>Um ponto em frações da imagem (0 a 1): vale em qualquer tamanho, da miniatura à foto inteira.</summary>
    readonly record struct Ponto(double X, double Y);

    /// <summary>Um retângulo em frações da página endireitada (0 a 1).</summary>
    readonly record struct Ret(double X, double Y, double W, double H)
    {
        public double Direita => X + W;
        public double Embaixo => Y + H;
        public double Cx => X + W / 2;
        public double Cy => Y + H / 2;
        public bool Tem(double x, double y) => x >= X && x <= Direita && y >= Y && y <= Embaixo;
        public static Ret Uniao(IEnumerable<Ret> todos)
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            foreach (var r in todos) { x0 = Math.Min(x0, r.X); y0 = Math.Min(y0, r.Y); x1 = Math.Max(x1, r.Direita); y1 = Math.Max(y1, r.Embaixo); }
            return x1 < x0 ? default : new Ret(x0, y0, x1 - x0, y1 - y0);
        }
    }

    enum Filtro { Original, Documento, Cinza, AltoContraste }

    /// <summary>Tudo o que muda a imagem da página. O arquivo de origem nunca é tocado.</summary>
    sealed record Ajuste(Ponto[] Cantos, int Giro, Filtro Filtro, double Brilho, double Contraste);

    sealed class Palavra
    {
        public string Texto;
        public Ret Caixa;
    }

    sealed class LinhaLida
    {
        public List<Palavra> Palavras = new();
        /// <summary>No texto corrigido à mão há uma linha em branco antes desta: começa um parágrafo.</summary>
        public bool Quebra;
        public string Texto => string.Join(" ", Palavras.Select(p => p.Texto));
        public Ret Caixa => Ret.Uniao(Palavras.Select(p => p.Caixa));
    }

    /// <summary>Uma tabela: as divisas das colunas e das linhas, em frações da página. O texto das células sai das palavras na hora de usar.</summary>
    sealed class Tabela
    {
        public double[] X, Y;
        /// <summary>Quantas colunas cada célula ocupa (0: está coberta pela célula da esquerda).</summary>
        public int[,] Ocupa;
        public bool ComRiscos;
        public int Linhas => Y.Length - 1;
        public int Colunas => X.Length - 1;
        public Ret Caixa => new(X[0], Y[0], X[^1] - X[0], Y[^1] - Y[0]);
        public Ret Celula(int l, int c) => new(X[c], Y[l], X[c + Math.Max(1, Ocupa[l, c])] - X[c], Y[l + 1] - Y[l]);
    }

    /// <summary>O que o OCR achou numa página endireitada.</summary>
    sealed class Leitura
    {
        /// <summary>Já na ordem de leitura.</summary>
        public List<LinhaLida> Linhas = new();
        public List<Tabela> Tabelas = new();
        public string Idioma;
        /// <summary>Altura dividida pela largura da página lida.</summary>
        public double Proporcao = 1;
        public int Palavras => Linhas.Sum(l => l.Palavras.Count);
    }

    /// <summary>Uma assinatura ou data posta na página: o PNG transparente e o lugar dele.</summary>
    sealed class Selo
    {
        public byte[] Png;
        /// <summary>Largura dividida pela altura do PNG: o tamanho muda sempre por igual.</summary>
        public double Aspecto = 1;
        /// <summary>Centro e largura, em frações da página endireitada.</summary>
        public double Cx, Cy, L;
        /// <summary>Texto de uma data (nulo: é uma assinatura).</summary>
        public string Texto;

        /// <param name="proporcao">Altura dividida pela largura da página.</param>
        public Ret Lugar(double proporcao) { double h = L / Aspecto / proporcao; return new Ret(Cx - L / 2, Cy - h / 2, L, h); }
    }

    /// <summary>
    /// Uma página da fila: de onde ela vem e o que foi feito com ela. Pesa poucos KB: as imagens ficam só na tela, e as edições
    /// continuam aqui com o painel fechado.
    /// </summary>
    sealed class Pagina
    {
        public string Arquivo;
        /// <summary>Página do PDF ou quadro do TIFF, a partir de 0.</summary>
        public int Indice;
        /// <summary>Quantas páginas o arquivo tem.</summary>
        public int De = 1;
        public bool EhPdf => Path.GetExtension(Arquivo).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
        public string Nome => Path.GetFileName(Arquivo) + (De > 1 ? $" (página {Indice + 1})" : "");

        public static Ponto[] Inteira => new Ponto[] { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };

        /// <summary>Esquerda de cima, direita de cima, direita de baixo, esquerda de baixo, na foto sem giro.</summary>
        public Ponto[] Cantos = Inteira;
        /// <summary>As bordas já foram procuradas, ou a pessoa já mexeu nelas.</summary>
        public bool Procurada;
        /// <summary>Quartos de volta para a direita.</summary>
        public int Giro;
        public Filtro Filtro;
        public double Brilho, Contraste;
        /// <summary>Tamanho da foto inteira, em pixels (0: ainda não aberta).</summary>
        public int Largura, Altura;
        /// <summary>Pontos por polegada de uma página de PDF (0: foto). Serve para o PDF exportado sair no tamanho de papel do original.</summary>
        public double Dpi;

        public Leitura Leitura;
        /// <summary>O texto corrigido à mão (nulo: vale o do OCR).</summary>
        public string TextoEditado;
        public readonly List<Selo> Selos = new();
        /// <summary>Por que este arquivo não abre (nulo: abre).</summary>
        public string Erro;

        public Ajuste Ajuste => new((Ponto[])Cantos.Clone(), Giro, Filtro, Brilho, Contraste);
        public bool Alinhada => !Cantos.SequenceEqual(Inteira);
        public bool Mexida => Selos.Count > 0 || TextoEditado != null || Alinhada || Giro != 0;

        string _guardado;
        /// <summary>O que a pessoa fez na página, num texto só para comparar: desfeito à mão, volta a ser igual. A leitura do OCR não conta.</summary>
        public string Retrato => string.Join("|", string.Join(";", Cantos), Giro, Filtro, Brilho, Contraste, string.Join(";", Selos.Select(s => (s.Cx, s.Cy, s.L, s.Texto, s.Png?.Length))), TextoEditado);
        /// <summary>Este estado não se perde ao fechar: é o de quando a página abriu, ou o que acabou de ser exportado.</summary>
        public void Guardar(string retrato = null) => _guardado = retrato ?? Retrato;
        /// <summary>Há mudanças da pessoa que ainda não foram exportadas.</summary>
        public bool PorExportar => _guardado != null && _guardado != Retrato;

        /// <summary>Os cantos ou o giro mudaram: as caixas do OCR não valem mais. O texto corrigido à mão fica.</summary>
        public void MudouForma() => Leitura = null;

        public void Girar(int quartos)
        {
            quartos = ((quartos % 4) + 4) % 4;
            for (int i = 0; i < quartos; i++)
                foreach (var s in Selos)
                {
                    // a assinatura acompanha o papel no lugar, e continua de pé
                    (s.Cx, s.Cy) = (1 - s.Cy, s.Cx);
                }
            Giro = (Giro + quartos) % 4;
            MudouForma();
        }

        /// <summary>Um ponto da foto como ela aparece girada na tela, e de volta.</summary>
        public static Ponto NaTela(Ponto p, int giro) => giro switch { 1 => new(1 - p.Y, p.X), 2 => new(1 - p.X, 1 - p.Y), 3 => new(p.Y, 1 - p.X), _ => p };
        public static Ponto NaFoto(Ponto p, int giro) => NaTela(p, (4 - giro) % 4);
    }
}
