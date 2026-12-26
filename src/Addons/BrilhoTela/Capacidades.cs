using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>Uma entrada de vídeo do monitor, com o nome que aparece no botão.</summary>
    sealed record Entrada(byte Codigo, string Nome);

    /// <summary>
    /// O texto de capacidades do monitor: "(prot(monitor)type(LCD)...vcp(02 10 12 14(05 08 0B) 60(0F 11 12) 62)mccs_ver(2.1))".
    /// Só o que está escrito ali vira controle: nenhuma entrada é inventada.
    /// </summary>
    sealed class Capacidades
    {
        readonly Dictionary<byte, List<byte>> _vcp = new();
        public IReadOnlyList<Entrada> Entradas { get; private set; } = Array.Empty<Entrada>();

        public bool Tem(byte codigo) => _vcp.ContainsKey(codigo);
        public bool Tem(byte codigo, byte valor) => _vcp.TryGetValue(codigo, out var l) && l.Contains(valor);

        public static Capacidades Ler(string texto)
        {
            var c = new Capacidades();
            if (string.IsNullOrEmpty(texto)) return c;
            int i = Vcps(texto);
            if (i < 0) return c;
            List<byte> dentro = null; byte ultimo = 0; bool algum = false;
            while (i < texto.Length)
            {
                char x = texto[i];
                if (x == '(') { if (algum) dentro = c._vcp[ultimo]; i++; continue; }
                if (x == ')') { if (dentro == null) break; dentro = null; i++; continue; }
                // sempre dois dígitos por código; alguns monitores escrevem tudo grudado (vcp(0210120860(0F11)))
                if (i + 1 < texto.Length && byte.TryParse(texto.AsSpan(i, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte v))
                {
                    if (dentro != null) { if (!dentro.Contains(v)) dentro.Add(v); }
                    else { ultimo = v; algum = true; c._vcp.TryAdd(v, new()); }
                    i += 2; continue;
                }
                i++;
            }
            c.Entradas = Nomear(c._vcp.TryGetValue(Vcp.Entrada, out var e) ? e : new());
            return c;
        }

        static int Vcps(string t)
        {
            for (int i = 0; (i = t.IndexOf("vcp", i, StringComparison.OrdinalIgnoreCase)) >= 0; i += 3)
            {
                int k = i + 3;
                while (k < t.Length && t[k] == ' ') k++;
                if (k < t.Length && t[k] == '(' && (i == 0 || !char.IsLetterOrDigit(t[i - 1]) && t[i - 1] != '_')) return k + 1;
            }
            return -1;
        }

        // o número só aparece quando o monitor tem mais de uma do mesmo tipo; as HDMI sempre levam o que está escrito atrás do monitor
        static (string Tipo, int Numero) Tipo(byte c) => c switch
        {
            0x01 => ("VGA", 1), 0x02 => ("VGA", 2),
            0x03 => ("DVI", 1), 0x04 => ("DVI", 2),
            0x05 => ("Vídeo composto", 1), 0x06 => ("Vídeo composto", 2),
            0x07 => ("S-Video", 1), 0x08 => ("S-Video", 2),
            0x09 => ("Antena", 1), 0x0A => ("Antena", 2), 0x0B => ("Antena", 3),
            0x0C => ("Componente", 1), 0x0D => ("Componente", 2), 0x0E => ("Componente", 3),
            0x0F => ("DisplayPort", 1), 0x10 => ("DisplayPort", 2),
            0x11 => ("HDMI", 1), 0x12 => ("HDMI", 2), 0x13 => ("HDMI", 3), 0x14 => ("HDMI", 4),
            0x1B => ("USB-C", 1), 0x1C => ("USB-C", 2),
            _ => ($"Entrada {c}", 0),
        };

        // a mesma ordem em todos os cartões, seja qual for a do monitor
        static readonly string[] Ordem = { "HDMI", "DisplayPort", "DVI", "VGA", "USB-C" };
        static int Lugar(string tipo) => Array.IndexOf(Ordem, tipo) is >= 0 and var i ? i : Ordem.Length;

        static List<Entrada> Nomear(List<byte> codigos)
        {
            var l = codigos.Where(c => c != 0).Select(c => (c, Tipo(c))).OrderBy(x => Lugar(x.Item2.Tipo)).ThenBy(x => x.c).ToList();
            return l.Select(x => new Entrada(x.c, x.Item2.Numero > 0 && l.Count(y => y.Item2.Tipo == x.Item2.Tipo) > 1 ? $"{x.Item2.Tipo} {x.Item2.Numero}" : x.Item2.Tipo)).ToList();
        }
    }
}
