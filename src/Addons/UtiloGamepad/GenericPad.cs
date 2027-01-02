using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Utilo.Addons.Gamepad
{
    /// <summary>
    /// Em que botão, eixo ou direcional de um controle comum está cada comando. Sai da lista aberta da comunidade SDL (Assets/gamecontrollerdb.txt,
    /// só as linhas do Windows); sem o modelo nela, vale a ordem que quase todo controle USB usa.
    /// </summary>
    sealed class MapaGenerico
    {
        /// <summary>Tipo: 'b' botão, 'a' eixo, 'h' direcional. Metade: +1 ou -1 usa só meio curso do eixo.</summary>
        readonly record struct Fonte(char Tipo, int Qual, int Lado, int Metade, bool Invertido);

        public string Nome { get; private init; }
        readonly List<(Botao Botao, Fonte De)> _botoes = [];
        Fonte? _lx, _ly, _rx, _ry, _lt, _rt;

        const string Comum = ",,a:b1,b:b2,x:b0,y:b3,leftshoulder:b4,rightshoulder:b5,lefttrigger:b6,righttrigger:b7,back:b8,start:b9,leftstick:b10,rightstick:b11,guide:b12,dpup:h0.1,dpright:h0.2,dpdown:h0.4,dpleft:h0.8,leftx:a0,lefty:a1,rightx:a2,righty:a3,";

        static readonly Lazy<Dictionary<(int, int), string>> _lista = new(() =>
        {
            var d = new Dictionary<(int, int), string>();
            using var s = typeof(MapaGenerico).Assembly.GetManifestResourceStream("gamecontrollerdb.txt");
            if (s == null) return d;
            using var r = new StreamReader(s);
            while (r.ReadLine() is { } linha)
                // o identificador começa por barramento, fabricante e modelo, cada um com os bytes trocados
                if (linha.Length > 33 && linha[0] != '#' && Par(linha, 8) is { } v && Par(linha, 16) is { } p) d.TryAdd((v, p), linha);
            return d;
        });

        static int? Par(string t, int i) =>
            int.TryParse(string.Concat(t.AsSpan(i + 2, 2), t.AsSpan(i, 2)), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int n) ? n : null;

        /// <summary>Lê o arquivo na primeira vez: nunca na linha da interface.</summary>
        public static MapaGenerico De(int vid, int pid) => _lista.Value.TryGetValue((vid, pid), out var linha) ? Ler(linha) : Ler(Comum);

        public static MapaGenerico Ler(string linha)
        {
            var partes = linha.Split(',');
            var m = new MapaGenerico { Nome = partes.Length > 1 && partes[1].Length > 0 ? partes[1] : null };
            for (int i = 2; i < partes.Length; i++)
            {
                int dois = partes[i].IndexOf(':');
                if (dois < 1 || Origem(partes[i].AsSpan(dois + 1)) is not { } f) continue;
                switch (partes[i][..dois])
                {
                    case "leftx": m._lx = f; break;
                    case "lefty": m._ly = f; break;
                    case "rightx": m._rx = f; break;
                    case "righty": m._ry = f; break;
                    case "lefttrigger": m._lt = f; break;
                    case "righttrigger": m._rt = f; break;
                    case var n when Nomes.TryGetValue(n, out var b): m._botoes.Add((b, f)); break;
                }
            }
            return m;
        }

        static readonly Dictionary<string, Botao> Nomes = new()
        {
            ["a"] = Botao.A, ["b"] = Botao.B, ["x"] = Botao.X, ["y"] = Botao.Y, ["leftshoulder"] = Botao.LB, ["rightshoulder"] = Botao.RB, ["back"] = Botao.Ver, ["start"] = Botao.Menu,
            ["guide"] = Botao.Guia, ["leftstick"] = Botao.L3, ["rightstick"] = Botao.R3, ["dpup"] = Botao.Cima, ["dpdown"] = Botao.Baixo, ["dpleft"] = Botao.Esquerda, ["dpright"] = Botao.Direita,
            ["misc1"] = Botao.Captura, ["touchpad"] = Botao.Touch, ["paddle1"] = Botao.PalhetaD, ["paddle2"] = Botao.PalhetaE,
        };

        static Fonte? Origem(ReadOnlySpan<char> t)
        {
            int metade = 0; bool vira = false;
            if (t.Length > 0 && t[0] is '+' or '-') { metade = t[0] == '+' ? 1 : -1; t = t[1..]; }
            if (t.Length > 0 && t[^1] == '~') { vira = true; t = t[..^1]; }
            if (t.Length < 2) return null;
            if (t[0] == 'h')
            {
                int p = t.IndexOf('.');
                return p > 1 && int.TryParse(t[1..p], out int h) && int.TryParse(t[(p + 1)..], out int lado) ? new('h', h, lado, 0, false) : null;
            }
            return t[0] is 'a' or 'b' && int.TryParse(t[1..], out int n) ? new(t[0], n, 0, metade, vira) : null;
        }

        /// <param name="botoes">Os apertados, na ordem do controle.</param>
        /// <param name="eixos">De -1 a 1, na ordem X, Y, Z, Rx, Ry, Rz, controle deslizante.</param>
        /// <param name="cruzes">Cada direcional em bits: 1 cima, 2 direita, 4 baixo, 8 esquerda.</param>
        public Leitura Traduzir(ReadOnlySpan<bool> botoes, ReadOnlySpan<float> eixos, ReadOnlySpan<int> cruzes)
        {
            var l = new Leitura();
            foreach (var (b, f) in _botoes) if (Valor(f, botoes, eixos, cruzes) > 0.5f) l.Por(b, true);
            l.Lx = Eixo(_lx, botoes, eixos, cruzes); l.Ly = -Eixo(_ly, botoes, eixos, cruzes);
            l.Rx = Eixo(_rx, botoes, eixos, cruzes); l.Ry = -Eixo(_ry, botoes, eixos, cruzes);
            l.Lt = _lt is { } e ? Valor(e, botoes, eixos, cruzes) : 0; l.Rt = _rt is { } d ? Valor(d, botoes, eixos, cruzes) : 0;
            return l;
        }

        static float Eixo(Fonte? f, ReadOnlySpan<bool> b, ReadOnlySpan<float> e, ReadOnlySpan<int> c)
        {
            if (f is not { } x) return 0;
            if (x.Tipo != 'a') return Valor(x, b, e, c);
            float v = x.Qual < e.Length ? e[x.Qual] : 0;
            return x.Invertido ? -v : v;
        }

        /// <summary>De 0 a 1, também quando a fonte é um eixo.</summary>
        static float Valor(Fonte f, ReadOnlySpan<bool> b, ReadOnlySpan<float> e, ReadOnlySpan<int> c)
        {
            switch (f.Tipo)
            {
                case 'b': return f.Qual < b.Length && b[f.Qual] ? 1 : 0;
                case 'h': return f.Qual < c.Length && (c[f.Qual] & f.Lado) != 0 ? 1 : 0;
                default:
                    float v = f.Qual < e.Length ? e[f.Qual] : (f.Metade == 0 ? -1 : 0);
                    if (f.Invertido) v = -v;
                    return Math.Clamp(f.Metade switch { 1 => v, -1 => -v, _ => (v + 1) / 2 }, 0, 1);
            }
        }
    }
}
