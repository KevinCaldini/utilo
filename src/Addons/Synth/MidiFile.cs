using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Utilo.Addons.Synth
{
    /// <summary>Uma mensagem e o quadro do áudio em que ela valeu.</summary>
    readonly record struct Tecla(long Quadro, uint Msg);

    /// <summary>
    /// Arquivo MIDI (.mid) de uma pista. O andamento escrito é 120, então o tempo do que foi tocado fica exato em qualquer programa, com
    /// precisão de 1 ms.
    /// </summary>
    static class MidiFile
    {
        const int PorTempo = 480, PorSegundo = PorTempo * 2;

        public static void Gravar(string arquivo, IReadOnlyList<Tecla> teclas, int taxa, long quadros)
        {
            using var pista = new MemoryStream();
            void Tempo(long v)
            {
                Span<byte> b = stackalloc byte[5]; int n = 5;
                b[--n] = (byte)(v & 0x7F);
                while ((v >>= 7) > 0) b[--n] = (byte)(v & 0x7F | 0x80);
                pista.Write(b[n..]);
            }
            void Texto(byte tipo, string s) { var b = Encoding.UTF8.GetBytes(s); Tempo(0); pista.Write([0xFF, tipo]); Tempo(b.Length); pista.Write(b); }
            Texto(3, "Utilo Synth");
            Tempo(0); pista.Write([0xFF, 0x51, 3, 0x07, 0xA1, 0x20]);       // 500000 µs por tempo
            Tempo(0); pista.Write([0xFF, 0x58, 4, 4, 2, 24, 8]);
            Tempo(0); pista.Write([0xC0, 0]);                               // piano, para quem abrir em outro programa

            long antes = 0, fim = Passos(quadros);
            var abertas = new bool[128];
            void Por(long passo, uint m)
            {
                passo = Math.Max(antes, passo);
                Tempo(passo - antes); antes = passo;
                int tipo = Mensagem.Tipo(m);
                pista.WriteByte((byte)(m & 0xFF)); pista.WriteByte((byte)Mensagem.Um(m));
                if (tipo != 0xD0 && tipo != 0xC0) pista.WriteByte((byte)Mensagem.Dois(m));
                if (Mensagem.Aperta(m)) abertas[Mensagem.Um(m)] = true; else if (Mensagem.Solta(m)) abertas[Mensagem.Um(m)] = false;
            }
            long Passos(long q) => (long)Math.Round(q * (double)PorSegundo / taxa);
            foreach (var t in teclas) Por(Passos(t.Quadro), t.Msg);
            // parou com teclas apertadas: elas soltam no fim
            for (int i = 0; i < 128; i++) if (abertas[i]) Por(fim, Mensagem.Nota(i, 0));
            Tempo(Math.Max(0, fim - antes)); pista.Write([0xFF, 0x2F, 0]);

            using var f = new FileStream(arquivo, FileMode.Create, FileAccess.Write, FileShare.None);
            Span<byte> cab = stackalloc byte[22];
            "MThd"u8.CopyTo(cab); BinaryPrimitives.WriteInt32BigEndian(cab[4..], 6);
            BinaryPrimitives.WriteInt16BigEndian(cab[8..], 0); BinaryPrimitives.WriteInt16BigEndian(cab[10..], 1); BinaryPrimitives.WriteInt16BigEndian(cab[12..], PorTempo);
            "MTrk"u8.CopyTo(cab[14..]); BinaryPrimitives.WriteInt32BigEndian(cab[18..], (int)pista.Length);
            f.Write(cab); pista.WriteTo(f);
        }

        /// <summary>
        /// As teclas de um .mid gravado aqui, para acender o teclado da tela enquanto a gravação toca. Os tempos voltam em quadros da taxa
        /// pedida.
        /// </summary>
        public static List<Tecla> Ler(string arquivo, int taxa)
        {
            var r = new List<Tecla>();
            var b = File.ReadAllBytes(arquivo);
            if (b.Length < 22 || !b.AsSpan(0, 4).SequenceEqual("MThd"u8) || !b.AsSpan(14, 4).SequenceEqual("MTrk"u8)) return r;
            int p = 22, fim = Math.Min(b.Length, 22 + BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(18)));
            long passo = 0;
            long Tempo() { long v = 0; while (p < fim) { byte x = b[p++]; v = v << 7 | (uint)(x & 0x7F); if (x < 0x80) break; } return v; }
            while (p < fim)
            {
                passo += Tempo();
                if (p >= fim) break;
                byte s = b[p++];
                if (s == 0xFF) { p++; int k = (int)Tempo(); p += k; continue; }
                if (s < 0x80 || s >= 0xF0) break;       // não foi o Utilo que escreveu
                int n = (s & 0xF0) is 0xC0 or 0xD0 ? 1 : 2;
                if (p + n > fim) break;
                uint m = s | (uint)b[p] << 8 | (n == 2 ? (uint)b[p + 1] << 16 : 0); p += n;
                r.Add(new Tecla((long)Math.Round(passo * (double)taxa / PorSegundo), m));
            }
            return r;
        }
    }
}
