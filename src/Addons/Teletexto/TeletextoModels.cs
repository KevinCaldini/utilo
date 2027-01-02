using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Utilo.Addons.Teletexto
{
    sealed class Pasta
    {
        public string Id { get; set; }
        public string Nome { get; set; }
        /// <summary>"#RRGGBB".</summary>
        public string Cor { get; set; }
    }

    /// <summary>O que as listas mostram de um roteiro. O texto mora num arquivo à parte, lido só quando ele abre.</summary>
    sealed class Roteiro
    {
        public string Id { get; set; }
        public string Nome { get; set; }
        /// <summary>Nulo: o roteiro não está em nenhuma pasta.</summary>
        public string Pasta { get; set; }
        public bool Favorito { get; set; }
        /// <summary>O dia que os cartões mostram. Os roteiros de antes desta data existir ganham a da pasta deles no disco.</summary>
        public DateTime Criado { get; set; }
        public DateTime Editado { get; set; }
    }

    sealed class Indice
    {
        public int Versao { get; set; } = 1;
        public List<Pasta> Pastas { get; set; } = new();
        public List<Roteiro> Roteiros { get; set; } = new();
    }

    /// <summary>Um pedaço de uma linha com a mesma formatação, ou uma imagem (então não há texto).</summary>
    sealed class Trecho
    {
        public string T { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool N { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool I { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool S { get; set; }
        /// <summary>A cor da letra e a do destaque atrás dela, "#RRGGBB".</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string Cor { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string Fundo { get; set; }
        /// <summary>O nome do arquivo na pasta "midia" do roteiro.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string Img { get; set; }
        /// <summary>A largura da imagem na tela, para o lugar dela já nascer certo.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double L { get; set; }

        public bool MesmaPele(Trecho o) => Img == null && o.Img == null && N == o.N && I == o.I && S == o.S && Cor == o.Cor && Fundo == o.Fundo;
    }

    sealed class Linha
    {
        public List<Trecho> T { get; set; } = new();
        /// <summary>Quantas vezes a velocidade padrão. Nulo: a linha não tem velocidade própria.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Vel { get; set; }
        /// <summary>A velocidade continua valendo nas linhas de baixo, até outra com velocidade própria.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Aberta { get; set; }
        /// <summary>A cor de destaque da linha inteira, "#RRGGBB".</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string Cor { get; set; }

        [JsonIgnore] public string Texto => string.Concat(T.Select(t => t.T));
    }

    sealed class Conteudo
    {
        public int Versao { get; set; } = 1;
        public List<Linha> Linhas { get; set; } = new();
    }

    /// <summary>As contas da velocidade, sem tela: a mesma regra vale no editor (marcas da margem) e no teleprompter.</summary>
    static class Ritmo
    {
        public const double Menor = 0.25, Maior = 3, Passo = 0.05;
        public const int MenorPadrao = 5, MaiorPadrao = 120;

        public static double? Certa(double? v) => v is { } x && double.IsFinite(x) ? Math.Round(Math.Round(Math.Clamp(x, Menor, Maior) / Passo) * Passo, 2) : null;

        /// <summary>
        /// A velocidade de cada linha. Um intervalo vale só para as linhas dele: a seguinte já volta à velocidade padrão. Uma linha marcada "daqui em diante"
        /// vale até a próxima que tenha velocidade própria.
        /// </summary>
        public static double[] PorLinha(IReadOnlyList<(double? Vel, bool Aberta)> linhas)
        {
            var r = new double[linhas.Count];
            double segue = 1;
            for (int i = 0; i < r.Length; i++)
            {
                var (vel, aberta) = linhas[i];
                r[i] = vel ?? segue;
                if (vel != null) segue = aberta ? vel.Value : 1;
            }
            return r;
        }

        public static string Vezes(double v) => v.ToString("0.##", Cultura) + "×";
        public static string PorMinuto(double linhas) => Math.Round(linhas).ToString(Cultura) + " linhas/min";
        public static readonly System.Globalization.CultureInfo Cultura = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
    }

    /// <summary>O que fica guardado entre uma abertura e outra: o jeito de ver as listas e o teleprompter.</summary>
    sealed class Ajustes
    {
        public int Versao { get; set; } = 1;
        /// <summary>As listas em cartões quadrados, quatro por linha. Falso: em linhas.</summary>
        public bool Grade { get; set; }

        /// <summary>Linhas de texto por minuto: a mesma velocidade parece igual em qualquer tamanho de letra.</summary>
        public double Velocidade { get; set; } = 26;
        public double Letra { get; set; } = 30;
        /// <summary>Quanto sobra de cada lado do texto, em % da largura.</summary>
        public double Margem { get; set; } = 6;
        /// <summary>Transparência, de 0 (nenhuma) a 100.</summary>
        public double Fundo { get; set; } = 20;
        public double Texto { get; set; }
        public double Geral { get; set; }
        public bool Espelhar { get; set; }
        public bool Voz { get; set; }
        /// <summary>O microfone do modo inteligente. Nulo: o padrão do Windows.</summary>
        public string Microfone { get; set; }
        public double Largura { get; set; } = 760;
        public double Altura { get; set; } = 240;

        public const double MenorLargura = 420, MenorAltura = 150, MaisTransparente = 90;

        public void Conferir()
        {
            double C(double v, double de, double ate, double padrao) => double.IsFinite(v) ? Math.Clamp(v, de, ate) : padrao;
            Velocidade = Math.Round(C(Velocidade, Ritmo.MenorPadrao, Ritmo.MaiorPadrao, 26)); Letra = Math.Round(C(Letra, 16, 96, 30)); Margem = Math.Round(C(Margem, 0, 35, 6));
            Fundo = Math.Round(C(Fundo, 0, 100, 20)); Texto = Math.Round(C(Texto, 0, MaisTransparente, 0)); Geral = Math.Round(C(Geral, 0, MaisTransparente, 0));
            Largura = C(Largura, MenorLargura, 8000, 760); Altura = C(Altura, MenorAltura, 4000, 240);
        }

        /// <summary>O quanto se vê do fundo e do texto: cada um tem a própria transparência, e a geral vale por cima das duas.</summary>
        public double VeFundo => (1 - Fundo / 100) * (1 - Geral / 100);
        public double VeTexto => (1 - Texto / 100) * (1 - Geral / 100);
    }
}
