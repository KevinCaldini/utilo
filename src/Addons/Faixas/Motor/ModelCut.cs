using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Tira dos modelos HT-Demucs as duas transformadas de Fourier que foram gravadas dentro deles. A de volta foi exportada como um laço
    /// desenrolado de 340 quadros, com uma tabela de índices para cada um: ao abrir, o ONNX Runtime junta tudo em mais de 3 GB de
    /// constantes. A DirectML recusava ("memória insuficiente", 0x8007000E) no primeiro pedaço, com a placa vazia, e o processador
    /// aceitava, gastando até 8 GB. As transformadas são feitas aqui fora (Demucs, em Separator.cs), e do modelo ficam só as redes:
    /// 183 MB de constantes, e o mesmo resultado.
    ///
    /// O arquivo baixado não muda: o corte é feito na memória, lendo o formato do ONNX (protobuf) direto. Os pesos não são tocados.
    /// </summary>
    static class RecorteDoModelo
    {
        /// <summary>O espectro que entra, e as duas saídas que o modelo somaria no fim: a do espectro e a da onda.</summary>
        public const string Som = "mix", Espectro = "/Slice_2_output_0", NoEspectro = "/Add_3_output_0", NaOnda = "/Add_4_output_0";

        readonly record struct Campo(int Numero, int De, int Dentro, int Ate);
        sealed class No { public int De, Ate; public readonly List<string> Entra = new(), Sai = new(); public bool Fica; }

        public static byte[] Fazer(byte[] m, int faixas, int quadros, int linhas, int tempos)
        {
            var modelo = Campos(m, 0, m.Length);
            var grafo = modelo.Find(c => c.Numero == 7);
            if (grafo.Ate == 0) throw new InvalidDataException("modelo sem grafo");
            var partes = Campos(m, grafo.Dentro, grafo.Ate);

            var nos = new List<No>(); var quemFaz = new Dictionary<string, No>();
            foreach (var c in partes)
            {
                if (c.Numero != 1) continue;
                var n = new No { De = c.De, Ate = c.Ate };
                foreach (var x in Campos(m, c.Dentro, c.Ate)) if (x.Numero is 1 or 2) (x.Numero == 1 ? n.Entra : n.Sai).Add(Texto(m, x));
                nos.Add(n); foreach (var s in n.Sai) quemFaz[s] = n;
            }
            foreach (var nome in new[] { Espectro, NoEspectro, NaOnda }) if (!quemFaz.ContainsKey(nome)) throw new InvalidDataException("modelo sem " + nome);

            // das saídas para trás: fica só o que elas usam, parando no espectro e na onda que entram
            var usados = new HashSet<string>(); var pilha = new Stack<string>(new[] { NoEspectro, NaOnda });
            while (pilha.TryPop(out var x))
            {
                if (x is "" or Som or Espectro) continue;
                if (!quemFaz.TryGetValue(x, out var n)) { usados.Add(x); continue; }
                if (n.Fica) continue;
                n.Fica = true; foreach (var e in n.Entra) pilha.Push(e);
            }

            using var g = new MemoryStream(m.Length / 2);
            foreach (var n in nos) if (n.Fica) g.Write(m, n.De, n.Ate - n.De);
            foreach (var c in partes)
            {
                bool fica = c.Numero switch
                {
                    1 or 12 or 13 => false,                                                     // os nós já foram; as saídas são outras; formas intermediárias o ONNX refaz
                    5 => Campos(m, c.Dentro, c.Ate) is var t && usados.Contains(Texto(m, t.Find(f => f.Numero == 8))),
                    _ => true,
                };
                if (fica) g.Write(m, c.De, c.Ate - c.De);
            }
            Bloco(g, 11, Forma(Espectro, 1, 2, 2, linhas, tempos));
            Bloco(g, 12, Forma(NoEspectro, 1, faixas, 4, linhas, tempos));
            Bloco(g, 12, Forma(NaOnda, 1, faixas, 2, quadros));

            using var f = new MemoryStream((int)g.Length + 4096);
            foreach (var c in modelo) if (c.Numero != 7) f.Write(m, c.De, c.Ate - c.De);
            Numero(f, 7 << 3 | 2); Numero(f, (ulong)g.Length); g.WriteTo(f);
            return f.ToArray();
        }

        // ---------------- protobuf, só o que o ONNX usa ----------------

        static List<Campo> Campos(byte[] b, int i, int fim)
        {
            var l = new List<Campo>();
            while (i < fim)
            {
                int de = i; ulong chave = Ler(b, ref i); int dentro = i;
                switch ((int)(chave & 7))
                {
                    case 0: Ler(b, ref i); break;
                    case 1: i += 8; break;
                    case 2: int n = checked((int)Ler(b, ref i)); dentro = i; i += n; break;
                    case 5: i += 4; break;
                    default: throw new InvalidDataException("modelo ilegível");
                }
                if (i > fim) throw new InvalidDataException("modelo cortado");
                l.Add(new((int)(chave >> 3), de, dentro, i));
            }
            return l;
        }

        static ulong Ler(byte[] b, ref int i) { ulong v = 0; for (int d = 0; ; d += 7) { byte x = b[i++]; v |= (ulong)(x & 127) << d; if (x < 128) return v; if (d > 56) throw new InvalidDataException("modelo ilegível"); } }
        static string Texto(byte[] b, Campo c) => Encoding.UTF8.GetString(b, c.Dentro, c.Ate - c.Dentro);
        static void Numero(Stream s, ulong v) { while (v > 127) { s.WriteByte((byte)(v | 128)); v >>= 7; } s.WriteByte((byte)v); }
        static void Bloco(Stream s, int campo, byte[] dados) { Numero(s, (ulong)(campo << 3 | 2)); Numero(s, (ulong)dados.Length); s.Write(dados); }

        /// <summary>ValueInfoProto: um nome e um tensor de ponto flutuante com estas medidas.</summary>
        static byte[] Forma(string nome, params int[] medidas)
        {
            using var forma = new MemoryStream();
            foreach (var d in medidas) { using var x = new MemoryStream(); Numero(x, 1 << 3); Numero(x, (ulong)d); Bloco(forma, 1, x.ToArray()); }
            using var tensor = new MemoryStream(); Numero(tensor, 1 << 3); Numero(tensor, 1); Bloco(tensor, 2, forma.ToArray());
            using var tipo = new MemoryStream(); Bloco(tipo, 1, tensor.ToArray());
            using var v = new MemoryStream(); Bloco(v, 1, Encoding.UTF8.GetBytes(nome)); Bloco(v, 2, tipo.ToArray());
            return v.ToArray();
        }
    }
}
