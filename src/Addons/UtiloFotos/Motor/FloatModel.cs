using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Um modelo de 16 bits passado para 32. A placa de vídeo faz as contas em 16 bits, com metade da memória e do download; o processador não tem
    /// essas operações e as imitaria uma por uma (uma foto levava mais de cinco minutos em vez de alguns segundos). O arquivo é um protobuf: aqui
    /// só mudam os números guardados em 16 bits, os tipos declarados e as conversões para 16 bits; o resto é copiado como está.
    /// </summary>
    static class FloatModel
    {
        const int Float = 1, Float16 = 10;

        public static byte[] De(byte[] modelo) => Campos(modelo, (f, w, v) => f == 7 && w == 2 ? Grafo(v) : null);

        static byte[] Grafo(ReadOnlyMemory<byte> g) => Campos(g, (f, w, v) => w != 2 ? null : f switch { 1 => No(v), 5 => Tensor(v), 11 or 12 or 13 => Valor(v), _ => null });

        static byte[] No(ReadOnlyMemory<byte> n)
        {
            string tipo = null; Ler(n, (f, w, v, _) => { if (f == 4 && w == 2) tipo = Encoding.UTF8.GetString(v.Span); });
            return Campos(n, (f, w, v) => f == 5 && w == 2 ? Atributo(v, tipo) : null);
        }
        static byte[] Atributo(ReadOnlyMemory<byte> a, string no)
        {
            string nome = null; Ler(a, (f, w, v, _) => { if (f == 1 && w == 2) nome = Encoding.UTF8.GetString(v.Span); }); bool para = no == "Cast" && nome == "to";
            return Campos(a, (f, w, v) => w == 2 ? f switch { 5 or 10 => Tensor(v), 6 or 11 => Grafo(v), _ => null } : null, para ? (f, x) => f == 3 && x == Float16 ? Float : x : null);
        }
        static byte[] Valor(ReadOnlyMemory<byte> i) => Campos(i, (f, w, v) => f == 2 && w == 2 ? Campos(v, (f2, w2, v2) => f2 == 1 && w2 == 2 ? Campos(v2, (_, _, _) => null, (f3, x) => f3 == 1 && x == Float16 ? Float : x) : null) : null);

        static byte[] Tensor(ReadOnlyMemory<byte> t)
        {
            bool meio = false; Ler(t, (f, w, _, x) => { if (f == 2 && w == 0) meio = x == Float16; }); if (!meio) return null;
            // os números vêm crus (campo 9) ou, nos muito pequenos, um a um como inteiros (campo 5)
            var soltos = new List<Half>(); Ler(t, (f, w, v, x) => { if (f != 5) return; if (w == 0) soltos.Add(BitConverter.UInt16BitsToHalf((ushort)x)); else { int p = 0; var s = v.Span; while (p < s.Length) soltos.Add(BitConverter.UInt16BitsToHalf((ushort)Varint(s, ref p))); } });
            var r = Campos(t, (f, w, v) => f == 9 && w == 2 ? Dobro(MemoryMarshal.Cast<byte, Half>(v.Span)) : null, (f, x) => f == 2 ? Float : x, menos: 5); if (soltos.Count == 0) return r;
            using var m = new MemoryStream(); m.Write(r); Escrever(m, 9, Dobro(soltos.ToArray())); return m.ToArray();
        }
        static byte[] Dobro(ReadOnlySpan<Half> h) { var r = new byte[h.Length * 4]; var f = MemoryMarshal.Cast<byte, float>(r.AsSpan()); for (int i = 0; i < h.Length; i++) f[i] = (float)h[i]; return r; }

        /// <summary>No processador, o recorte preciso chega a usar 7 GB. Sem isso livre o Windows inteiro travaria: é a vez do modo leve.</summary>
        public static void CabeNaMemoria()
        {
            long livre = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes; if (OperatingSystem.IsWindows()) { var m = new MEMORIA { Tamanho = (uint)Marshal.SizeOf<MEMORIA>() }; if (GlobalMemoryStatusEx(ref m)) livre = (long)m.Livre; }
            Program.Registro($"memória livre: {livre >> 20} MB"); if (livre < 7_500L << 20) throw new SemMemoria();
        }
        [StructLayout(LayoutKind.Sequential)] struct MEMORIA { public uint Tamanho, Uso; public ulong Total, Livre, TotalArquivo, LivreArquivo, TotalVirtual, LivreVirtual, Estendida; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORIA m);

        // ------------------------------------------------ protobuf ------------------------------------------------

        delegate byte[] Troca(int campo, int forma, ReadOnlyMemory<byte> v);

        /// <summary>Copia uma mensagem trocando o conteúdo dos campos em que <paramref name="troca"/> devolve algo.</summary>
        static byte[] Campos(ReadOnlyMemory<byte> m, Troca troca, Func<int, ulong, ulong> numero = null, int menos = -1)
        {
            using var s = new MemoryStream(m.Length);
            Ler(m, (f, w, v, x) =>
            {
                if (f == menos) return; if (w == 0) { Copiar(s, f, w, v, numero == null ? x : numero(f, x)); return; }
                if (w == 2) { Escrever(s, f, troca(f, w, v) is { } n ? n : v.Span); return; }
                Copiar(s, f, w, v, x);
            });
            return s.ToArray();
        }
        /// <summary>Um campo como veio.</summary>
        public static void Copiar(Stream s, int f, int w, ReadOnlyMemory<byte> v, ulong x)
        {
            if (w == 2) { Escrever(s, f, v.Span); return; } PorVarint(s, (ulong)f << 3 | (uint)w); if (w == 0) PorVarint(s, x); else s.Write(v.Span);
        }
        public static void Escrever(Stream s, int f, ReadOnlySpan<byte> v) { PorVarint(s, (ulong)f << 3 | 2); PorVarint(s, (ulong)v.Length); s.Write(v); }
        static void PorVarint(Stream s, ulong x) { while (x > 127) { s.WriteByte((byte)(x | 128)); x >>= 7; } s.WriteByte((byte)x); }

        public static void Ler(ReadOnlyMemory<byte> m, Action<int, int, ReadOnlyMemory<byte>, ulong> ver)
        {
            int p = 0;
            while (p < m.Length)
            {
                ulong k = Varint(m.Span, ref p); int f = (int)(k >> 3), w = (int)(k & 7);
                switch (w)
                {
                    case 0: ver(f, w, default, Varint(m.Span, ref p)); break;
                    case 1: ver(f, w, m.Slice(p, 8), 0); p += 8; break;
                    case 5: ver(f, w, m.Slice(p, 4), 0); p += 4; break;
                    case 2: { int n = checked((int)Varint(m.Span, ref p)); ver(f, w, m.Slice(p, n), 0); p += n; break; }
                    default: throw new InvalidDataException("modelo com um campo desconhecido");
                }
            }
        }
        static ulong Varint(ReadOnlySpan<byte> s, ref int p) { ulong r = 0; for (int d = 0; ; d += 7) { byte b = s[p++]; r |= (ulong)(b & 127) << d; if (b < 128) return r; } }
    }

    /// <summary>Falta memória livre para o modelo preciso no processador.</summary>
    sealed class SemMemoria : Exception { }
}
