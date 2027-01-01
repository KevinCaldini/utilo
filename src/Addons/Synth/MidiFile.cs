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
    /// Arquivos MIDI (.mid). O que o Utilo grava tem uma pista e andamento 120, então o tempo do que foi tocado fica exato em qualquer
    /// programa, com precisão de 1 ms. O que ele lê pode vir de qualquer lugar.
    /// </summary>
    static class MidiFile
    {
        /// <summary>O nome da pista do que é gravado aqui: diz que o andamento do arquivo é só uma régua, não o da música.</summary>
        const string Assinatura = "Utilo Synth";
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
            Texto(3, Assinatura);
            Tempo(0); pista.Write([0xFF, 0x51, 3, 0x07, 0xA1, 0x20]);       // 500000 µs por tempo
            Tempo(0); pista.Write([0xFF, 0x58, 4, 4, 2, 24, 8]);
            Tempo(0); pista.Write([0xC0, 0]);                               // piano, para quem abrir em outro programa

            long antes = 0, fim = Passos(quadros);
            var abertas = new bool[128]; var pedais = new bool[128];
            void Por(long passo, uint m)
            {
                passo = Math.Max(antes, passo);
                Tempo(passo - antes); antes = passo;
                int tipo = Mensagem.Tipo(m);
                pista.WriteByte((byte)(m & 0xFF)); pista.WriteByte((byte)Mensagem.Um(m));
                if (tipo != 0xD0 && tipo != 0xC0) pista.WriteByte((byte)Mensagem.Dois(m));
                if (Mensagem.Aperta(m)) abertas[Mensagem.Um(m)] = true; else if (Mensagem.Solta(m)) abertas[Mensagem.Um(m)] = false;
                else if (tipo == 0xB0 && Mensagem.Um(m) is Mensagem.Sustentar or 66 or 67) pedais[Mensagem.Um(m)] = Mensagem.Dois(m) > 0;
            }
            long Passos(long q) => (long)Math.Round(q * (double)PorSegundo / taxa);
            foreach (var t in teclas) Por(Passos(t.Quadro), t.Msg);
            // parou com teclas ou pedais apertados: eles soltam no fim, para nada ficar soando em quem tocar o arquivo
            for (int i = 0; i < 128; i++) if (abertas[i]) Por(fim, Mensagem.Nota(i, 0));
            for (int i = 0; i < 128; i++) if (pedais[i]) Por(fim, Mensagem.Controle(i, 0));
            Tempo(Math.Max(0, fim - antes)); pista.Write([0xFF, 0x2F, 0]);

            using var f = new FileStream(arquivo, FileMode.Create, FileAccess.Write, FileShare.None);
            Span<byte> cab = stackalloc byte[22];
            "MThd"u8.CopyTo(cab); BinaryPrimitives.WriteInt32BigEndian(cab[4..], 6);
            BinaryPrimitives.WriteInt16BigEndian(cab[8..], 0); BinaryPrimitives.WriteInt16BigEndian(cab[10..], 1); BinaryPrimitives.WriteInt16BigEndian(cab[12..], PorTempo);
            "MTrk"u8.CopyTo(cab[14..]); BinaryPrimitives.WriteInt32BigEndian(cab[18..], (int)pista.Length);
            f.Write(cab); pista.WriteTo(f);
        }

        /// <summary>As teclas de um .mid gravado aqui, em quadros da taxa pedida, para acender o teclado da tela enquanto a gravação toca.</summary>
        public static List<Tecla> Ler(string arquivo, int taxa) => Abrir(arquivo).Notas.ConvertAll(t => new Tecla((long)Math.Round(t.Quadro * (double)taxa / 1_000_000), t.Msg));

        public const long Maximo = 32 << 20;

        /// <summary>
        /// Qualquer arquivo MIDI: uma ou várias pistas, com as mudanças de andamento. O "quadro" de cada mensagem é o instante dela, em
        /// milionésimos de segundo, e os três bytes levam o canal. <see cref="InvalidDataException"/>: não é um .mid que dê para ler.
        /// </summary>
        public static Musica Abrir(string arquivo) => Abrir(arquivo, null);

        /// <param name="escrita">Recebe também o que só interessa a quem escreve a partitura: as notas de cada pista, os compassos e o tom.</param>
        public static Musica Abrir(string arquivo, Escrita escrita)
        {
            if (new FileInfo(arquivo).Length > Maximo) throw new InvalidDataException("grande demais");
            var b = File.ReadAllBytes(arquivo); int p = 0;
            // alguns .mid vêm dentro de um RIFF (.rmi)
            if (b.Length > 20 && b.AsSpan(0, 4).SequenceEqual("RIFF"u8)) p = Math.Max(0, b.AsSpan().IndexOf("MThd"u8));
            if (b.Length < p + 14 || !b.AsSpan(p, 4).SequenceEqual("MThd"u8)) throw new InvalidDataException("sem o cabeçalho MThd");
            int cabecalho = BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(p + 4)), formato = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(p + 8)), divisao = BinaryPrimitives.ReadInt16BigEndian(b.AsSpan(p + 12));
            if (cabecalho < 6 || divisao == 0 || formato > 2) throw new InvalidDataException("cabeçalho estranho");
            p += 8 + cabecalho;

            // (passo, ordem de chegada, mensagem); o andamento entra como mensagem de tipo 0xFF, com os milionésimos por tempo no resto
            var tudo = new List<(long Passo, int Ordem, uint Msg)>(); long depois = 0, ultimo = 0; int pista = 0;
            while (p >= 0 && p + 8 <= b.Length)
            {
                int tamanho = BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(p + 4)), fim = (int)Math.Min(b.Length, p + 8L + (tamanho < 0 ? int.MaxValue : tamanho));
                if (b.AsSpan(p, 4).SequenceEqual("MTrk"u8))
                {
                    int desde = tudo.Count;
                    ultimo = Math.Max(ultimo, Pista(b, p + 8, fim, formato == 2 ? depois : 0, tudo, escrita));
                    if (escrita != null) { escrita.PorPista(tudo, desde, pista); pista++; }
                }
                if (formato == 2) depois = ultimo;
                p = fim;
            }
            if (escrita != null) { escrita.PorTempo = divisao > 0 ? divisao : 0; escrita.Fim = ultimo; }
            // na mesma hora: andamento primeiro e o resto na ordem do arquivo. A tecla que solta junto com o pedal que aperta tem de vir depois dele,
            // senão a nota morre seca
            static int Vez(uint m) => (m & 0xFF) == 0xFF ? 0 : 1;
            tudo.Sort((x, y) => x.Passo != y.Passo ? x.Passo.CompareTo(y.Passo) : Vez(x.Msg) != Vez(y.Msg) ? Vez(x.Msg).CompareTo(Vez(y.Msg)) : x.Ordem.CompareTo(y.Ordem));

            // divisão negativa: quadros de vídeo por segundo, sem andamento
            double porPasso = divisao > 0 ? 500_000.0 / divisao : 1_000_000.0 / (-(divisao >> 8) * Math.Max(1, divisao & 0xFF)), agora = 0; long antes = 0;
            var notas = new List<Tecla>(tudo.Count); var soa = new bool[16 * 128]; var solta = new int[16 * 128]; var pula = new int[16 * 128];
            static int Qual(uint m) => (int)(m & 0xF) << 7 | Mensagem.Um(m);
            int contado = 0;
            for (int i = 0; i < tudo.Count; i++)
            {
                var (passo, _, m) = tudo[i];
                // quantas vezes cada nota ainda solta neste mesmo instante
                for (; contado < tudo.Count && tudo[contado].Passo == passo; contado++) if (tudo[contado].Msg is var x && (x & 0xFF) != 0xFF && Mensagem.Solta(x)) solta[Qual(x)]++;
                agora += (passo - antes) * porPasso; antes = passo;
                escrita?.Relogio(passo, agora);
                if ((m & 0xFF) == 0xFF) { if (divisao > 0) porPasso = (m >> 8) / (double)divisao; continue; }
                int qual = Qual(m);
                if (Mensagem.Solta(m)) { solta[qual]--; if (pula[qual] > 0) { pula[qual]--; continue; } soa[qual] = false; }
                else if (Mensagem.Aperta(m))
                {
                    if (solta[qual] > pula[qual])
                    {
                        // o soltar vem depois, no mesmo instante. Se a nota já soava, ele é dela, e passa na frente da nova; senão, a nota não tem
                        // duração nenhuma e fica de fora
                        pula[qual]++;
                        if (!soa[qual]) continue;
                        notas.Add(new Tecla((long)agora, 0x80 | m & 0xF | (uint)Mensagem.Um(m) << 8 | 64 << 16));
                    }
                    soa[qual] = true;
                }
                notas.Add(new Tecla((long)agora, m));
            }
            agora += (ultimo - antes) * porPasso; escrita?.Relogio(ultimo, agora);
            return new Musica(notas, agora / 1_000_000);
        }

        /// <summary>Uma pista. Um arquivo cortado no meio vale até onde dá para ler. Volta com o passo em que ela acaba.</summary>
        static long Pista(byte[] b, int p, int fim, long passo, List<(long, int, uint)> tudo, Escrita escrita)
        {
            byte estado = 0;
            long Numero() { long v = 0; for (int i = 0; i < 4 && p < fim; i++) { byte x = b[p++]; v = v << 7 | (uint)(x & 0x7F); if (x < 0x80) break; } return v; }
            while (p < fim)
            {
                passo += Numero();
                if (p >= fim) break;
                byte s = b[p];
                if (s == 0xFF)
                {
                    if (p + 2 > fim) break;
                    byte tipo = b[p + 1]; p += 2; int n = (int)Numero();
                    if (tipo == 0x2F) break;
                    if (tipo == 0x51 && n == 3 && p + 3 <= fim) tudo.Add((passo, tudo.Count, 0xFF | (uint)(b[p] << 16 | b[p + 1] << 8 | b[p + 2]) << 8));
                    if (escrita != null && n >= 2 && p + n <= fim)
                    {
                        if (tipo == 0x58 && b[p] > 0 && b[p + 1] <= 6) escrita.Compassos.Add((passo, b[p], 1 << b[p + 1]));
                        else if (tipo == 3 && n == Assinatura.Length && b.AsSpan(p, n).SequenceEqual(Encoding.UTF8.GetBytes(Assinatura))) escrita.Livre = true;
                        else if (tipo == 0x59 && (sbyte)b[p] is >= -7 and <= 7) escrita.Tons.Add((passo, (sbyte)b[p], b[p + 1] == 1));
                    }
                    p += n; estado = 0; continue;
                }
                if (s is 0xF0 or 0xF7) { p++; int n = (int)Numero(); p += n; estado = 0; continue; }
                // sem o primeiro byte vale o de antes ("running status")
                if (s >= 0x80) { estado = s; p++; }
                if (estado is < 0x80 or >= 0xF0) break;
                int dados = (estado & 0xF0) is 0xC0 or 0xD0 ? 1 : 2;
                if (p + dados > fim) break;
                tudo.Add((passo, tudo.Count, estado | (uint)(b[p] & 0x7F) << 8 | (dados == 2 ? (uint)(b[p + 1] & 0x7F) << 16 : 0)));
                p += dados;
            }
            return passo;
        }
    }

    /// <summary>Uma música lida de um .mid: as mensagens na ordem, com o instante em milionésimos de segundo.</summary>
    sealed record Musica(List<Tecla> Notas, double Segundos)
    {
        public bool TemNotas => Notas.Exists(n => Mensagem.Aperta(n.Msg));
        /// <summary>A mesma música mais devagar (menos de 1) ou mais depressa. As notas não mudam de altura.</summary>
        public Musica NaVelocidade(double v) => v == 1 ? this : new(Notas.ConvertAll(t => t with { Quadro = (long)(t.Quadro / v) }), Segundos / v);
        /// <summary>Há notas que acabam também com o pedal apertado.</summary>
        public bool TemCorte => Notas.Exists(n => (n.Msg & Mensagem.DeVez) != 0);
    }

    /// <summary>O que um .mid diz além das notas: em que pista e canal cada uma está, os compassos, o tom e onde cada passo cai no tempo.</summary>
    sealed class Escrita
    {
        public readonly record struct Nota(long De, long Ate, int Tecla, int Forca, int Canal, int Pista);
        /// <summary>Passos por tempo (semínima). Zero: o arquivo conta em quadros de vídeo, sem andamento.</summary>
        public int PorTempo; public long Fim;
        /// <summary>Tocado à vontade e gravado aqui: os tempos do arquivo não são os da música.</summary>
        public bool Livre;
        public readonly List<Nota> Notas = new();
        public readonly List<(long Passo, int Em, int Por)> Compassos = new();
        /// <summary>Quantos sustenidos (ou bemóis, negativo) e se é menor.</summary>
        public readonly List<(long Passo, int Quintas, bool Menor)> Tons = new();
        readonly List<(long Passo, double Micro)> _relogio = new() { (0, 0) };

        internal void Relogio(long passo, double micro) { if (_relogio[^1].Passo < passo) _relogio.Add((passo, micro)); else _relogio[^1] = (passo, micro); }

        /// <summary>Um instante em segundos, também entre dois eventos.</summary>
        public double Segundos(double passo)
        {
            int i = 0, j = _relogio.Count - 1;
            while (i < j) { int m = (i + j + 1) / 2; if (_relogio[m].Passo <= passo) i = m; else j = m - 1; }
            var a = _relogio[i];
            if (i + 1 >= _relogio.Count)
            {
                if (i == 0) return a.Micro / 1e6;
                var z = _relogio[i - 1]; return (a.Micro + (passo - a.Passo) * (a.Micro - z.Micro) / (a.Passo - z.Passo)) / 1e6;
            }
            var b = _relogio[i + 1];
            return passo <= a.Passo ? a.Micro / 1e6 : (a.Micro + (passo - a.Passo) * (b.Micro - a.Micro) / (b.Passo - a.Passo)) / 1e6;
        }

        internal void PorPista(List<(long Passo, int Ordem, uint Msg)> tudo, int desde, int pista)
        {
            var aberta = new Dictionary<int, (long De, int Forca)>(); long passo = 0;
            void Fechar(int qual, long ate) { if (aberta.Remove(qual, out var a) && ate > a.De) Notas.Add(new(a.De, ate, qual & 0x7F, a.Forca, qual >> 7, pista)); }
            for (int i = desde; i < tudo.Count; i++)
            {
                uint m = tudo[i].Msg; passo = tudo[i].Passo;
                if ((m & 0xFF) == 0xFF) continue;
                int qual = (int)(m & 0xF) << 7 | Mensagem.Um(m);
                if (Mensagem.Solta(m)) Fechar(qual, passo);
                else if (Mensagem.Aperta(m)) { Fechar(qual, passo); aberta[qual] = (passo, Mensagem.Dois(m)); }
            }
            foreach (int q in aberta.Keys.ToList()) Fechar(q, passo);
        }
    }
}
