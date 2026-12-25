using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Utilo.Addons.Pdf
{
    /// <summary>O que se põe numa página. A ordem dos campos é a da gaveta Formulários.</summary>
    enum Tipo
    {
        Lapis, Retangulo, Arredondado, Circulo, Linha, Tarja, Texto, Anotacao, Imagem,
        CampoTexto, CampoLista, CampoMarcar, CampoOpcao, CampoArea, CampoMultipla, CampoData, CampoBotao,
    }

    enum Pincel { Solido, Caligrafia, Spray, Oleo }
    enum Marca { Check, Ponto, X }
    enum Alinhar { Esquerda, Centro, Direita }
    enum AcaoDoBotao { Limpar, Imprimir, Abrir }

    /// <summary>
    /// A aparência, sem posição nem conteúdo: é o que um "Padrão" guarda. As cores são "#RRGGBB" (nulo: sem cor) e as medidas, pontos do PDF.
    /// </summary>
    sealed record Estilo
    {
        public string Traco { get; init; } = "#1769C4";
        public string Fundo { get; init; }
        public string Letra { get; init; } = "#1A1A1A";
        public double Espessura { get; init; } = 2;
        public double Raio { get; init; } = 12;
        /// <summary>Fixo: esticar a caixa não muda o raio. Solto: ele cresce e diminui na proporção do lado menor (a curva continua redonda).</summary>
        public bool RaioFixo { get; init; } = true;
        public Pincel Pincel { get; init; }
        public bool Seta { get; init; }
        public string Fonte { get; init; } = Base14.Helvetica;
        public double Corpo { get; init; } = 12;
        public bool Negrito { get; init; }
        public bool Italico { get; init; }
        public Alinhar Alinhar { get; init; }
        public Marca Marca { get; init; }
        /// <summary>Itens de exemplo e formato da data também vão no padrão de um campo.</summary>
        public string Itens { get; init; }
        public string Formato { get; init; }

        /// <summary>Como cada ferramenta nasce, antes de a pessoa mexer.</summary>
        public static Estilo De(Tipo t) => t switch
        {
            Tipo.Lapis => new() { Traco = "#1A1A1A", Espessura = 2 },
            Tipo.Tarja => new() { Traco = null, Fundo = "#000000", Espessura = 0 },
            Tipo.Texto => new() { Traco = null, Espessura = 0 },
            Tipo.Anotacao => new() { Traco = "#D9A900", Fundo = "#FFF4BF", Espessura = 1, Raio = 6, Corpo = 11 },
            Tipo.Imagem => new() { Traco = null, Espessura = 0 },
            Tipo.CampoMarcar or Tipo.CampoOpcao => new() { Traco = "#4B535C", Fundo = "#FFFFFF", Letra = "#1769C4", Espessura = 1, Marca = t == Tipo.CampoOpcao ? Marca.Ponto : Marca.Check },
            Tipo.CampoBotao => new() { Traco = "#1769C4", Fundo = "#1769C4", Letra = "#FFFFFF", Espessura = 1, Alinhar = Alinhar.Centro, Negrito = true },
            Tipo.CampoLista or Tipo.CampoMultipla => new() { Traco = "#8A929B", Fundo = "#FFFFFF", Espessura = 1, Itens = "Opção 1; Opção 2; Opção 3" },
            Tipo.CampoData => new() { Traco = "#8A929B", Fundo = "#FFFFFF", Espessura = 1, Formato = "dd/MM/yyyy" },
            >= Tipo.CampoTexto => new() { Traco = "#8A929B", Fundo = "#FFFFFF", Espessura = 1 },
            _ => new(),
        };

        /// <summary>Um arquivo mexido à mão nunca deixa um valor que a tela não conhece.</summary>
        public Estilo Conferir()
        {
            static string C(string c) => Sound.CorDoBotao.Ler(c) is { } x ? Sound.CorDoBotao.Texto(x) : null;
            static double N(double v, double de, double ate) => double.IsFinite(v) ? Math.Clamp(v, de, ate) : de;
            return this with
            {
                Traco = C(Traco), Fundo = C(Fundo), Letra = C(Letra) ?? "#1A1A1A", Espessura = N(Espessura, 0, 60), Raio = N(Raio, 0, 400), Corpo = N(Corpo, 4, 200),
                Fonte = Base14.Familias.Contains(Fonte) ? Fonte : Base14.Helvetica, Pincel = Enum.IsDefined(Pincel) ? Pincel : default, Marca = Enum.IsDefined(Marca) ? Marca : default,
                Alinhar = Enum.IsDefined(Alinhar) ? Alinhar : default,
            };
        }
    }

    /// <summary>O que um campo de formulário tem além da aparência.</summary>
    sealed record Campo
    {
        public string Nome { get; init; } = "";
        public string Dica { get; init; } = "";
        public bool Obrigatorio { get; init; }
        public bool SoLeitura { get; init; }
        public string Valor { get; init; } = "";
        public bool Marcado { get; init; }
        /// <summary>Botões de opção com o mesmo grupo: só um fica marcado.</summary>
        public string Grupo { get; init; } = "";
        public AcaoDoBotao Acao { get; init; }
        public string Endereco { get; init; } = "";
        /// <summary>Só no Botão de ação: desligado, ele existe na tela e some do papel.</summary>
        public bool Imprime { get; init; }
    }

    /// <summary>
    /// Uma coisa posta por cima da página. A caixa é em frações da página (0 a 1, de cima para baixo): vale em qualquer zoom e no arquivo final.
    /// Nada aqui muda depois de criado: editar é trocar por uma cópia, e por isso desfazer e os rascunhos custam quase nada.
    /// </summary>
    sealed record Item
    {
        public string Id { get; init; } = Guid.NewGuid().ToString("N")[..10];
        public Tipo Tipo { get; init; }
        public double X { get; init; }
        public double Y { get; init; }
        public double W { get; init; }
        public double H { get; init; }
        public Estilo E { get; init; } = new();
        public string Texto { get; init; } = "";
        /// <summary>O texto livre que ainda não foi esticado: a caixa acompanha a frase.</summary>
        public bool Livre { get; init; }
        /// <summary>x, y, x, y... em frações da caixa (Lápis e Linha).</summary>
        public ImmutableArray<double> Pontos { get; init; } = ImmutableArray<double>.Empty;
        /// <summary>A chave da imagem na <see cref="Midia"/>.</summary>
        public string Imagem { get; init; }
        public Campo C { get; init; }
        /// <summary>Com o cadeado: não se arrasta, não se estica e não sai com Delete.</summary>
        public bool Preso { get; init; }

        [System.Text.Json.Serialization.JsonIgnore] public bool EhCampo => Tipo >= Tipo.CampoTexto;
    }

    enum FonteDoFundo { Imagem, Pdf, Texto, Cor }
    enum Encaixe { A4, Preencher, Ajustar }

    /// <summary>Papel de fundo (atrás do conteúdo) ou marca d'água (por cima).</summary>
    sealed record Fundo
    {
        public FonteDoFundo Fonte { get; init; } = FonteDoFundo.Texto;
        /// <summary>Imagem pronta na <see cref="Midia"/>, ou os bytes do outro PDF.</summary>
        public string Chave { get; init; }
        public string Nome { get; init; }
        public int Pagina { get; init; }
        public string Texto { get; init; } = "MODELO";
        public double Angulo { get; init; } = 45;
        /// <summary>Giro da imagem em graus, de -360 a 360; positivo é no sentido do relógio.</summary>
        public double Giro { get; init; }
        public string Letra { get; init; } = Base14.Helvetica;
        public bool Negrito { get; init; } = true;
        public double Corpo { get; init; } = 96;
        public string Cor { get; init; } = "#D13438";
        public bool Atras { get; init; }
        public double Opacidade { get; init; } = 0.2;
        public Encaixe Encaixe { get; init; } = Encaixe.Ajustar;
    }

    /// <summary>Uma página do documento: de que arquivo vem e o que foi posto nela.</summary>
    sealed record Folha
    {
        public string Id { get; init; } = Guid.NewGuid().ToString("N")[..10];
        public string Origem { get; init; }
        public int Indice { get; init; }
        /// <summary>O nome dado pela pessoa; nulo: "Página N".</summary>
        public string Nome { get; init; }
        /// <summary>O tamanho da página de origem, já girada como aparece, em pontos.</summary>
        public double De { get; init; }
        public double DeAltura { get; init; }
        /// <summary>Padronizada em A4: a página de origem entra inteira, centralizada, numa folha A4.</summary>
        public bool A4 { get; init; }
        public Fundo Fundo { get; init; }
        public ImmutableArray<Item> Itens { get; init; } = ImmutableArray<Item>.Empty;

        const double Menor = 595.276, Maior = 841.89;
        /// <summary>
        /// Quantos pontos do arquivo valem um ponto daqui. Um escaneado pode dizer que a página tem um metro de largura: ao lado de um A4 ele viraria
        /// um gigante, e uma letra de 64 pt, uma formiga. Fora da faixa dos papéis de verdade (A5 a A3), o lado menor conta como o de um A4. É só a
        /// régua da tela e das medidas: no arquivo a página sai do tamanho que veio.
        /// </summary>
        [System.Text.Json.Serialization.JsonIgnore] public double Regua => A4 || Math.Min(De, DeAltura) is >= 400 and <= 860 or <= 0 ? 1 : Math.Min(De, DeAltura) / Menor;
        [System.Text.Json.Serialization.JsonIgnore] public double W => !A4 ? De / Regua : De > DeAltura ? Maior : Menor;
        [System.Text.Json.Serialization.JsonIgnore] public double H => !A4 ? DeAltura / Regua : De > DeAltura ? Menor : Maior;

        /// <summary>Onde a página de origem fica dentro da folha: escala e deslocamento, em pontos (de cima para baixo).</summary>
        public (double K, double X, double Y) Lugar()
        {
            if (!A4) return (1 / Regua, 0, 0);
            double k = Math.Min(W / De, H / DeAltura);
            return (k, (W - De * k) / 2, (H - DeAltura * k) / 2);
        }

        /// <summary>Passa a folha para A4 (ou de volta) levando junto o que já estava nela, no mesmo lugar do conteúdo.</summary>
        public Folha EmA4(bool sim)
        {
            if (sim == A4) return this;
            var nova = this with { A4 = sim };
            var (k, x, y) = (sim ? nova : this).Lugar(); k *= (sim ? this : nova).Regua;       // da régua da folha solta para a do A4
            double e = sim ? k : 1 / k;
            Item Levar(Item i)
            {
                double px = i.X * W, py = i.Y * H;
                (px, py) = sim ? (x + px * k, y + py * k) : ((px - x) / k, (py - y) / k);
                return i with { X = px / nova.W, Y = py / nova.H, W = i.W * W * e / nova.W, H = i.H * H * e / nova.H, E = i.E with { Corpo = i.E.Corpo * e, Espessura = i.E.Espessura * e, Raio = i.E.Raio * e } };
            }
            return nova with { Itens = Itens.Select(Levar).ToImmutableArray() };
        }

        /// <summary>
        /// A posição mais alta e a mais baixa que este item pode ter na pilha. Um campo de formulário fica sempre por cima do resto: em qualquer leitor
        /// de PDF é assim, e a tela não pode mostrar outra coisa.
        /// </summary>
        public (int De, int Ate) Faixa(Item i) { int meio = Itens.Count(x => !x.EhCampo); return i.EhCampo ? (meio, Itens.Length) : (0, meio); }
        public Folha Com(Item i) => this with { Itens = Itens.Insert(Faixa(i).Ate, i) };
        /// <summary>O item no lugar "para" (contado sem ele) da pilha, de baixo para cima.</summary>
        public Folha Empilhar(Item i, int para) { var sem = this with { Itens = Itens.Remove(i) }; var (de, ate) = sem.Faixa(i); return sem with { Itens = sem.Itens.Insert(Math.Clamp(para, de, ate), i) }; }
        /// <summary>Um rascunho de uma versão antiga pode ter campos no meio dos desenhos.</summary>
        public Folha NaOrdem() => this with { Itens = Itens.OrderBy(i => i.EhCampo).ToImmutableArray() };

        public Folha Trocar(Item velho, Item novo) { int n = Itens.IndexOf(velho); return n < 0 ? this : this with { Itens = novo == null ? Itens.RemoveAt(n) : Itens.SetItem(n, novo) }; }
    }

    /// <summary>
    /// O documento inteiro num instante. Desfazer, refazer e os rascunhos guardam referências a isto: o que não mudou é o mesmo objeto em todos,
    /// e os bytes dos PDFs nunca entram aqui (ficam uma vez só na sessão).
    /// </summary>
    sealed record Estado
    {
        public string Nome { get; init; } = "";
        public ImmutableArray<Folha> Folhas { get; init; } = ImmutableArray<Folha>.Empty;

        public int Onde(string id) { for (int i = 0; i < Folhas.Length; i++) if (Folhas[i].Id == id) return i; return -1; }
        public Folha De(string id) { int i = Onde(id); return i < 0 ? null : Folhas[i]; }
        public Estado Com(Folha f) { int i = Onde(f.Id); return i < 0 ? this : this with { Folhas = Folhas.SetItem(i, f) }; }

        /// <summary>As setas da grade: as duas páginas trocam de lugar e nenhuma outra se mexe.</summary>
        public Estado TrocarLugar(int a, int b) => this with { Folhas = Folhas.SetItem(a, Folhas[b]).SetItem(b, Folhas[a]) };
        /// <summary>Arrastar: a página sai de um lugar e entra em outro, e as do caminho andam uma casa.</summary>
        public Estado Mover(int de, int para) { var f = Folhas[de]; return this with { Folhas = Folhas.RemoveAt(de).Insert(para, f) }; }

        public string NomeDe(int i) => string.IsNullOrWhiteSpace(Folhas[i].Nome) ? "Página " + (i + 1) : Folhas[i].Nome;
    }
}
