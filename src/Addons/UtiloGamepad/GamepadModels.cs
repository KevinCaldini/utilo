using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Utilo.Addons.Gamepad
{
    /// <summary>Os botões pelo lugar no controle, como no Xbox: A é sempre o de baixo. Os nomes estão no config.json: não renomeie nem mude a ordem.</summary>
    enum Botao { A, B, X, Y, LB, RB, LT, RT, L3, R3, Cima, Baixo, Esquerda, Direita, Menu, Ver, Guia, Touch, Captura, PalhetaE, PalhetaD }

    enum Familia { Xbox, DualSense, DualShock4, Switch, Bitdo, Generico }
    enum Ligacao { Nenhuma, Usb, Bluetooth, SemFio }

    /// <summary>Um instante do controle: botões em bits, analógicos de -1 a 1 (para cima é positivo) e gatilhos de 0 a 1.</summary>
    struct Leitura : IEquatable<Leitura>
    {
        public uint Botoes;
        public float Lx, Ly, Rx, Ry, Lt, Rt;

        public readonly bool Tem(Botao b) => (Botoes & 1u << (int)b) != 0;
        public void Por(Botao b, bool sim) { if (sim) Botoes |= 1u << (int)b; else Botoes &= ~(1u << (int)b); }
        public readonly bool Equals(Leitura o) => Botoes == o.Botoes && Lx == o.Lx && Ly == o.Ly && Rx == o.Rx && Ry == o.Ry && Lt == o.Lt && Rt == o.Rt;
        public override readonly bool Equals(object o) => o is Leitura l && Equals(l);
        public override readonly int GetHashCode() => HashCode.Combine(Botoes, Lx, Ly, Rx, Ry, Lt, Rt);
    }

    /// <summary>Carga de 0 a 100, ou nulo quando o controle não informa.</summary>
    readonly record struct Bateria(int? Carga, bool Carregando);

    /// <summary>Quem é o controle ligado. Nunca muda depois de criado.</summary>
    sealed record Identidade(string Id, string Modelo, string Nome, Familia Familia, Ligacao Ligacao, bool Vibra, bool Luz, bool Palhetas);

    // ---------------- o que um perfil guarda ----------------

    enum TipoDeAcao { Padrao, Tecla, Mouse, Midia, Desativado }
    enum AcaoDoMouse { Esquerdo, Direito, Meio, Voltar, Avancar, RodaCima, RodaBaixo }
    enum UsoDoAnalogico { Jogo, Mouse, Rolagem, Wasd, Setas }

    sealed record Acao
    {
        public TipoDeAcao Tipo { get; init; }
        /// <summary>Código virtual da tecla ou da tecla de mídia.</summary>
        public int Tecla { get; init; }
        /// <summary>Teclas seguradas junto: 1 Ctrl, 2 Shift, 4 Alt, 8 Windows.</summary>
        public int Junto { get; init; }
        public AcaoDoMouse Mouse { get; init; }

        public static readonly Acao Nada = new();
        /// <summary>O Utilo envia alguma coisa ao Windows por causa dela.</summary>
        [JsonIgnore] public bool Envia => Tipo switch { TipoDeAcao.Tecla => Tecla > 0 || Junto != 0, TipoDeAcao.Midia => Tecla > 0, TipoDeAcao.Mouse => true, _ => false };
    }

    sealed record Analogico
    {
        /// <summary>Folgas e curva de 0 a 100. Curva em 50: resposta reta.</summary>
        public int Interna { get; init; } = 10;
        public int Externa { get; init; } = 5;
        public int Curva { get; init; } = 50;
        public UsoDoAnalogico Uso { get; init; }
    }

    sealed class Perfil
    {
        public const int MaiorNome = 32;
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Nome { get; set; } = "";
        public Familia Familia { get; set; }
        /// <summary>O controle dono ("054C:0CE6") e o nome dele. Nulo: serve a qualquer controle desta família.</summary>
        public string Modelo { get; set; }
        public string ModeloNome { get; set; }
        /// <summary>Entra sozinho quando o controle dele é ligado.</summary>
        public bool Automatico { get; set; } = true;
        public Dictionary<Botao, Acao> Mapa { get; set; } = [];
        public Analogico Esquerdo { get; set; } = new();
        public Analogico Direito { get; set; } = new();
        public int FolgaLt { get; set; } = 10;
        public int FolgaRt { get; set; } = 10;
        public int Vibracao { get; set; } = 70;
        /// <summary>"#RRGGBB"; nulo: a luz fica como o controle ou o jogo quiser.</summary>
        public string Luz { get; set; }
        public int Brilho { get; set; } = 100;

        public Acao Da(Botao b) => Mapa.TryGetValue(b, out var a) ? a : Acao.Nada;
        /// <summary>Há algo para enviar ao Windows: é o que mantém a leitura viva com a janela fechada.</summary>
        [JsonIgnore] public bool Remapeia { get { if (Esquerdo.Uso != UsoDoAnalogico.Jogo || Direito.Uso != UsoDoAnalogico.Jogo) return true; foreach (var a in Mapa.Values) if (a.Envia) return true; return false; } }

        public Perfil Copia(string nome) => new()
        {
            Nome = nome, Familia = Familia, Automatico = Automatico, Mapa = new(Mapa), Esquerdo = Esquerdo, Direito = Direito,
            FolgaLt = FolgaLt, FolgaRt = FolgaRt, Vibracao = Vibracao, Luz = Luz, Brilho = Brilho,
        };

        /// <summary>O que vem do disco nunca passa daqui fora da faixa.</summary>
        public void Conferir()
        {
            static int Pc(int v) => Math.Clamp(v, 0, 100);
            static Analogico An(Analogico a) => a == null ? new() : a with { Interna = Pc(a.Interna), Externa = Pc(a.Externa), Curva = Pc(a.Curva), Uso = Enum.IsDefined(a.Uso) ? a.Uso : UsoDoAnalogico.Jogo };
            if (string.IsNullOrWhiteSpace(Id)) Id = Guid.NewGuid().ToString("N");
            Nome = string.IsNullOrWhiteSpace(Nome) ? "Perfil" : Nome.Trim();
            if (Nome.Length > MaiorNome) Nome = Nome[..MaiorNome];
            if (!Enum.IsDefined(Familia)) Familia = Familia.Generico;
            Mapa ??= [];
            foreach (var b in new List<Botao>(Mapa.Keys))
                if (!Enum.IsDefined(b) || Mapa[b] is not { } a || !Enum.IsDefined(a.Tipo) || !Enum.IsDefined(a.Mouse) || a.Tecla is < 0 or > 254 || a.Junto is < 0 or > 15) Mapa.Remove(b);
            Esquerdo = An(Esquerdo); Direito = An(Direito);
            FolgaLt = Pc(FolgaLt); FolgaRt = Pc(FolgaRt); Vibracao = Pc(Vibracao); Brilho = Pc(Brilho);
        }
    }
}
