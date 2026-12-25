using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Utilo.Addons.Fotos
{
    // O projeto inteiro é feito de registros que nunca mudam: desfazer, refazer e as versões guardam só referências a eles (poucos KB). Os
    // pixels das fotos ficam uma vez só, na ImageStore, e nada daqui os copia.

    enum TipoDeCamada { Foto, Cor, Gradiente, Moldura, Texto }
    enum Mistura { Normal, Multiplicar, Tela, Sobrepor, Escurecer, Clarear, LuzSuave, Diferenca }
    enum TipoDeMascara { Pincel, Linear, Radial }
    enum TipoDeCensura { Tarja, Desfoque, Pixelar }
    enum Alinhar { Esquerda, Centro, Direita }
    /// <summary>O que se faz com o fundo que a IA achou.</summary>
    enum JeitoDoFundo { Remover, Desfocar }

    /// <summary>Uma lista que não muda e que se compara pelo conteúdo, como o resto dos registros.</summary>
    [JsonConverter(typeof(ConversorDeSerie))]
    sealed class Serie<T> : IReadOnlyList<T>, IEquatable<Serie<T>>
    {
        public static readonly Serie<T> Vazia = new();
        readonly T[] _v;
        public Serie(params T[] v) => _v = v;
        public T this[int i] => _v[i];
        public int Count => _v.Length;
        public bool Equals(Serie<T> o) => ReferenceEquals(this, o) || o != null && _v.AsSpan().SequenceEqual(o._v);
        public override bool Equals(object o) => Equals(o as Serie<T>);
        public override int GetHashCode() { var h = new HashCode(); h.Add(_v.Length); if (_v.Length > 0) { h.Add(_v[0]); h.Add(_v[^1]); } return h.ToHashCode(); }
        public static bool operator ==(Serie<T> a, Serie<T> b) => a is null ? b is null : a.Equals(b);
        public static bool operator !=(Serie<T> a, Serie<T> b) => !(a == b);
        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_v).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => _v.GetEnumerator();

        public Serie<T> Mais(T x) => new(_v.Append(x).ToArray());
        public Serie<T> Em(int i, T x) { var n = (T[])_v.Clone(); n[i] = x; return new(n); }
        public Serie<T> Sem(int i) => new(_v.Where((_, k) => k != i).ToArray());
        public Serie<T> Por(int i, T x) { var l = _v.ToList(); l.Insert(Math.Clamp(i, 0, l.Count), x); return new(l.ToArray()); }
    }

    static class Serie { public static Serie<T> De<T>(IEnumerable<T> v) => new(v.ToArray()); }

    sealed class ConversorDeSerie : JsonConverterFactory
    {
        public override bool CanConvert(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Serie<>);
        public override JsonConverter CreateConverter(Type t, JsonSerializerOptions o) => (JsonConverter)Activator.CreateInstance(typeof(De<>).MakeGenericType(t.GetGenericArguments()));
        sealed class De<T> : JsonConverter<Serie<T>>
        {
            public override Serie<T> Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => new(JsonSerializer.Deserialize<T[]>(ref r, o) ?? Array.Empty<T>());
            public override void Write(Utf8JsonWriter w, Serie<T> v, JsonSerializerOptions o) => JsonSerializer.Serialize(w, v.ToArray(), o);
        }
    }

    readonly record struct Ponto(double X, double Y);
    /// <summary>Um canal da Cor avançada: matiz, saturação e luminância de uma das oito cores, de -100 a 100.</summary>
    readonly record struct Banda(double Matiz, double Saturacao, double Luz);
    readonly record struct Parada(double Onde, string Cor, double Alfa);

    /// <summary>As curvas de tons. Nula, a curva é a reta.</summary>
    sealed record Curvas
    {
        public Serie<Ponto> Luz { get; init; }
        public Serie<Ponto> R { get; init; }
        public Serie<Ponto> G { get; init; }
        public Serie<Ponto> B { get; init; }
        [JsonIgnore] public bool Nenhuma => Luz == null && R == null && G == null && B == null;
    }

    /// <summary>A luz e a cor de uma foto. Tudo de -100 a 100 (ou de 0 a 100), e zero não faz nada: a foto sai com os mesmos bytes.</summary>
    sealed record Ajustes
    {
        public static readonly Ajustes Nenhum = new();

        public double Exposicao { get; init; }
        public double Contraste { get; init; }
        public double Realces { get; init; }
        public double Sombras { get; init; }
        public double Temperatura { get; init; }
        public double Saturacao { get; init; }

        public double Nitidez { get; init; }
        public double Clareza { get; init; }
        public double Textura { get; init; }
        public double Desembacar { get; init; }
        public double RuidoLuz { get; init; }
        public double RuidoCor { get; init; }
        public double Vinheta { get; init; }
        public double Distorcao { get; init; }
        public double Aberracao { get; init; }

        /// <summary>As oito cores, de Vermelho a Magenta; nula: nenhuma mexida.</summary>
        public Serie<Banda> Hsl { get; init; }
        public Curvas Curvas { get; init; }
        /// <summary>O nome de um filtro de fábrica ou "lut:" e o de um arquivo .cube importado.</summary>
        public string Filtro { get; init; }
        public double Intensidade { get; init; } = 100;

        /// <summary>Um padrão lido do disco nunca traz um valor que a tela não conhece.</summary>
        public Ajustes Conferir()
        {
            static double L(double v, double de = -100) => double.IsFinite(v) ? Math.Clamp(v, de, 100) : 0;
            return this with
            {
                Exposicao = L(Exposicao), Contraste = L(Contraste), Realces = L(Realces), Sombras = L(Sombras), Temperatura = L(Temperatura), Saturacao = L(Saturacao),
                Nitidez = L(Nitidez, 0), Clareza = L(Clareza), Textura = L(Textura), Desembacar = L(Desembacar), RuidoLuz = L(RuidoLuz, 0), RuidoCor = L(RuidoCor, 0),
                Vinheta = L(Vinheta), Distorcao = L(Distorcao), Aberracao = L(Aberracao), Intensidade = L(Intensidade, 0), Hsl = Hsl?.Count == 8 ? Hsl : null,
            };
        }
    }

    /// <summary>O recorte de uma foto: um retângulo em frações dela já virada e endireitada. A foto original nunca é cortada.</summary>
    sealed record Recorte
    {
        public static readonly Recorte Inteiro = new();
        public double X { get; init; }
        public double Y { get; init; }
        public double W { get; init; } = 1;
        public double H { get; init; } = 1;
        /// <summary>Endireitar, de -45 a 45 graus. A foto cresce o bastante para não sobrar canto vazio.</summary>
        public double Angulo { get; init; }
        public bool EspelhoH { get; init; }
        public bool EspelhoV { get; init; }
        /// <summary>Quartos de volta para a direita, de 0 a 3.</summary>
        public int Quartos { get; init; }
    }

    /// <summary>Um traço do pincel, em frações da foto. O raio é uma fração do lado menor.</summary>
    sealed record Traco { public Serie<Ponto> Pontos { get; init; } = Serie<Ponto>.Vazia; public double Raio { get; init; } public bool Apaga { get; init; } }

    /// <summary>Ajustes que valem só numa parte da foto.</summary>
    sealed record Mascara
    {
        public string Id { get; init; } = Ids.Novo();
        public string Nome { get; init; }
        public TipoDeMascara Tipo { get; init; }
        public bool Inverter { get; init; }
        public double Pena { get; init; } = 50;
        /// <summary>Linear: onde o efeito é inteiro. Radial: o centro.</summary>
        public Ponto A { get; init; }
        /// <summary>Linear: onde o efeito acaba. Radial: os dois raios.</summary>
        public Ponto B { get; init; }
        public Serie<Traco> Tracos { get; init; } = Serie<Traco>.Vazia;
        public double Exposicao { get; init; }
        public double Contraste { get; init; }
        public double Temperatura { get; init; }
        public double Saturacao { get; init; }
        public double Desfoque { get; init; }
    }

    /// <summary>Uma parte da foto que não pode ser vista: uma caixa ou um traço de pincel. É queimada nos pixels em todo arquivo que sai.</summary>
    sealed record Censura
    {
        public string Id { get; init; } = Ids.Novo();
        public TipoDeCensura Tipo { get; init; }
        public double Forca { get; init; } = 50;
        public string Cor { get; init; } = "#000000";
        public double X { get; init; }
        public double Y { get; init; }
        public double W { get; init; }
        public double H { get; init; }
        /// <summary>Não nulo: em vez da caixa, por onde o pincel passou.</summary>
        public Traco Traco { get; init; }
    }

    sealed record Gradiente
    {
        public bool Radial { get; init; }
        public double Angulo { get; init; } = 90;
        public Serie<Parada> Paradas { get; init; } = new(new Parada(0, "#000000", 0), new Parada(1, "#000000", 0.7));
    }

    sealed record Letra
    {
        public string Texto { get; init; } = "Texto";
        public string Fonte { get; init; } = "Segoe UI";
        public double Corpo { get; init; } = 64;
        public int Peso { get; init; } = 600;
        public bool Italico { get; init; }
        public string Cor { get; init; } = "#FFFFFF";
        public Alinhar Alinhar { get; init; } = Alinhar.Centro;
        /// <summary>A cor da pílula atrás do texto; nula: sem pílula.</summary>
        public string Fundo { get; init; }
        public double Raio { get; init; } = 16;
    }

    /// <summary>
    /// Uma "Moldura": uma foto, uma cor, um gradiente, uma borda ou um texto. O lugar é em pixels do projeto, com a caixa ainda sem girar.
    /// </summary>
    sealed record Camada
    {
        public string Id { get; init; } = Ids.Novo();
        public string Nome { get; init; } = "";
        public TipoDeCamada Tipo { get; init; }
        public bool Visivel { get; init; } = true;
        public bool Presa { get; init; }
        public double Opacidade { get; init; } = 1;
        public Mistura Mistura { get; init; }
        public double X { get; init; }
        public double Y { get; init; }
        public double W { get; init; }
        public double H { get; init; }
        public double Giro { get; init; }

        // ---- foto ----
        /// <summary>A chave da imagem na ImageStore.</summary>
        public string Imagem { get; init; }
        /// <summary>A chave da imagem como chegou, se o apagador ou a ampliação já a trocou por outra: o lado "Antes".</summary>
        public string Original { get; init; }
        /// <summary>A chave do recorte do fundo feito pela IA, ou nula. O mesmo recorte serve para remover, trocar e desfocar.</summary>
        public string SemFundo { get; init; }
        public JeitoDoFundo Fundo { get; init; }
        /// <summary>Quanto o fundo é desfocado, de 0 a 100.</summary>
        public double FundoForca { get; init; } = 50;
        /// <summary>Quanto a beirada do recorte é amaciada, de 0 a 100, sempre para dentro: nada do fundo volta.</summary>
        public double FundoBorda { get; init; }
        /// <summary>Esta moldura é o fundo novo daquela foto: anda e estica junto com ela.</summary>
        public string FundoDe { get; init; }
        public Ajustes Ajustes { get; init; } = Ajustes.Nenhum;
        public Recorte Recorte { get; init; } = Recorte.Inteiro;
        public Serie<Mascara> Mascaras { get; init; } = Serie<Mascara>.Vazia;
        public Serie<Censura> Censuras { get; init; } = Serie<Censura>.Vazia;

        // ---- cor, gradiente e moldura ----
        /// <summary>O preenchimento; nulo: transparente.</summary>
        public string Cor { get; init; }
        public Gradiente Gradiente { get; init; }
        public string Borda { get; init; }
        public double Espessura { get; init; }
        /// <summary>Em pixels do projeto: esticar a camada nunca distorce a curva.</summary>
        public double Raio { get; init; }

        public Letra Letra { get; init; }

        [JsonIgnore] public Ponto Centro => new(X + W / 2, Y + H / 2);
        public bool EhFoto => Tipo == TipoDeCamada.Foto;

        /// <summary>O retângulo reto que a contém, já girada.</summary>
        public Caixa Contorno()
        {
            double a = Giro * Math.PI / 180, c = Math.Abs(Math.Cos(a)), s = Math.Abs(Math.Sin(a)), w = W * c + H * s, h = W * s + H * c;
            return new(X + W / 2 - w / 2, Y + H / 2 - h / 2, w, h);
        }
    }

    readonly record struct Caixa(double X, double Y, double W, double H)
    {
        public double Direita => X + W;
        public double Embaixo => Y + H;
        public bool Perto(Caixa o, double folga = 0.6) => Math.Abs(X - o.X) < folga && Math.Abs(Y - o.Y) < folga && Math.Abs(W - o.W) < folga && Math.Abs(H - o.H) < folga;
        public Caixa Unir(Caixa o) { double x = Math.Min(X, o.X), y = Math.Min(Y, o.Y); return new(x, y, Math.Max(Direita, o.Direita) - x, Math.Max(Embaixo, o.Embaixo) - y); }
    }

    /// <summary>O projeto: a tela (o que sai no arquivo) e as molduras, da de baixo para a de cima.</summary>
    sealed record Composicao
    {
        public static readonly Composicao Vazia = new();
        public string Nome { get; init; } = "Projeto sem título";
        public Caixa Tela { get; init; }
        public Serie<Camada> Camadas { get; init; } = Serie<Camada>.Vazia;

        public Camada De(string id) { foreach (var c in Camadas) if (c.Id == id) return c; return null; }
        public int Onde(string id) { for (int i = 0; i < Camadas.Count; i++) if (Camadas[i].Id == id) return i; return -1; }
        public Composicao Com(Camada c) { int i = Onde(c.Id); return i < 0 ? this : this with { Camadas = Camadas.Em(i, c) }; }

        /// <summary>As fotos como chegaram, no lugar em que estão agora: o lado "Antes".</summary>
        public Composicao SemEdicoes() => this with
        {
            Camadas = Serie.De(Camadas.Where(c => c.EhFoto && c.FundoDe == null).Select(c => c with { Imagem = c.Original ?? c.Imagem, Original = null, Ajustes = Ajustes.Nenhum, Mascaras = Serie<Mascara>.Vazia, Censuras = Serie<Censura>.Vazia, SemFundo = null, Opacidade = 1, Mistura = Mistura.Normal })),
        };

        /// <summary>O fundo novo de uma foto fica no lugar dela, se estava antes. Mexido à parte, ele é uma moldura como as outras.</summary>
        public Composicao Seguir(Camada antes, Camada depois)
        {
            if (Camadas.All(c => c.FundoDe != depois.Id)) return this;
            return this with { Camadas = Serie.De(Camadas.Select(c => c.FundoDe != depois.Id || c.Presa || c.Giro != antes.Giro || !new Caixa(c.X, c.Y, c.W, c.H).Perto(new(antes.X, antes.Y, antes.W, antes.H)) ? c : c with { X = depois.X, Y = depois.Y, W = depois.W, H = depois.H, Giro = depois.Giro, Recorte = c.EhFoto ? Geometria.Ajeitar(c, depois.W / depois.H) : c.Recorte })) };
        }

        /// <summary>O projeto inteiro maior ou menor. Nenhuma foto perde pixels: muda só o tamanho em que cada uma é desenhada.</summary>
        public Composicao Escalar(double k) => this with
        {
            Tela = new(Tela.X * k, Tela.Y * k, Math.Max(1, Math.Round(Tela.W * k)), Math.Max(1, Math.Round(Tela.H * k))),
            Camadas = Serie.De(Camadas.Select(c => c with { X = c.X * k, Y = c.Y * k, W = c.W * k, H = c.H * k, Espessura = c.Espessura * k, Raio = c.Raio * k, Letra = c.Letra is { } l ? l with { Corpo = l.Corpo * k, Raio = l.Raio * k } : null })),
        };
    }

    static class Ids { public static string Novo() => Guid.NewGuid().ToString("N")[..12]; }

    /// <summary>Um momento guardado do projeto: só os valores das edições.</summary>
    sealed class Versao { public string Id { get; init; } = Ids.Novo(); public string Nome { get; set; } public Composicao Estado { get; set; } public DateTime Quando { get; init; } = DateTime.Now; public bool Original { get; init; } }
}
