using System;
using System.Buffers.Binary;

namespace Utilo.Addons.Gamepad
{
    /// <summary>
    /// Os relatórios HID do DualShock 4 e do DualSense, no cabo e no Bluetooth. Só bytes, sem aparelho: dá para conferir sem um controle ligado.
    /// </summary>
    static class PlayStation
    {
        public const int Sony = 0x054C;
        public static bool EhDs4(int pid) => pid is 0x05C4 or 0x09CC or 0x0BA0;
        public static bool EhDs5(int pid) => pid is 0x0CE6 or 0x0DF2;
        public static bool EhEdge(int pid) => pid == 0x0DF2;

        /// <summary>Um relatório de entrada. Falso: não é um dos que se conhece, e a leitura não muda.</summary>
        public static bool Ler(ReadOnlySpan<byte> r, bool ds5, bool bluetooth, ref Leitura l, ref Bateria b)
        {
            if (r.Length < 10) return false;
            // no Bluetooth, até alguém pedir o relatório completo, os dois mandam um curto, com a mesma ordem do começo do DualShock 4
            if (bluetooth && r[0] == 0x01) { Comum(r.Slice(1), 4, 7, ref l); return true; }
            int c = (ds5, bluetooth, r[0]) switch { (true, true, 0x31) => 2, (true, false, 0x01) => 1, (false, true, 0x11) => 3, (false, false, 0x01) => 1, _ => 0 };
            if (c == 0 || r.Length < c + (ds5 ? 54 : 31)) return false;
            var d = r.Slice(c);
            if (ds5)
            {
                Comum(d, 7, 4, ref l);
                l.Por(Botao.PalhetaE, (d[9] & 0x40) != 0); l.Por(Botao.PalhetaD, (d[9] & 0x80) != 0);
                int carga = Math.Min((d[52] & 15) * 10 + 5, 100), estado = d[52] >> 4;
                b = estado switch { 0 => new(carga, false), 1 => new(carga, true), 2 => new(100, true), _ => default };
            }
            else
            {
                Comum(d, 4, 7, ref l);
                int carga = d[29] & 15; bool cabo = (d[29] & 0x10) != 0;
                b = new(carga < 10 ? carga * 10 + 5 : 100, cabo);
            }
            return true;
        }

        static float Eixo(byte v) => v >= 128 ? (v - 128) / 127f : (v - 128) / 128f;

        static void Comum(ReadOnlySpan<byte> d, int botoes, int gatilhos, ref Leitura l)
        {
            l.Lx = Eixo(d[0]); l.Ly = -Eixo(d[1]); l.Rx = Eixo(d[2]); l.Ry = -Eixo(d[3]);
            l.Lt = d[gatilhos] / 255f; l.Rt = d[gatilhos + 1] / 255f;
            byte a = d[botoes], m = d[botoes + 1], f = d[botoes + 2];
            Cruz(a & 15, ref l);
            l.Por(Botao.X, (a & 0x10) != 0); l.Por(Botao.A, (a & 0x20) != 0); l.Por(Botao.B, (a & 0x40) != 0); l.Por(Botao.Y, (a & 0x80) != 0);
            l.Por(Botao.LB, (m & 0x01) != 0); l.Por(Botao.RB, (m & 0x02) != 0);
            l.Por(Botao.Ver, (m & 0x10) != 0); l.Por(Botao.Menu, (m & 0x20) != 0); l.Por(Botao.L3, (m & 0x40) != 0); l.Por(Botao.R3, (m & 0x80) != 0);
            l.Por(Botao.Guia, (f & 0x01) != 0); l.Por(Botao.Touch, (f & 0x02) != 0);
        }

        /// <summary>O direcional em oito sentidos, do norte no sentido do relógio; 8 ou mais: solto.</summary>
        public static void Cruz(int h, ref Leitura l)
        {
            l.Por(Botao.Cima, h is 7 or 0 or 1); l.Por(Botao.Direita, h is 1 or 2 or 3);
            l.Por(Botao.Baixo, h is 3 or 4 or 5); l.Por(Botao.Esquerda, h is 5 or 6 or 7);
        }

        /// <summary>
        /// Vibração e luz numa mensagem só. "Forte" é o motor da esquerda. Sem "vibra", os motores do DualSense ficam como o jogo os deixou. "Cor"
        /// nula: a luz não é mexida. "Soltar" tira o DualSense da
        /// animação de ligar, que segura a luz no Bluetooth.
        /// </summary>
        public static byte[] Saida(bool ds5, bool bluetooth, byte forte, byte fraco, (byte R, byte G, byte B)? cor, int vez, bool vibra, bool soltar = false)
        {
            byte[] r; int c;
            if (ds5)
            {
                r = new byte[bluetooth ? 78 : 48]; c = bluetooth ? 3 : 1;
                if (bluetooth) { r[0] = 0x31; r[1] = (byte)((vez & 15) << 4); r[2] = 0x10; } else r[0] = 0x02;
                r[c] = (byte)(vibra ? 0x03 : 0); r[c + 2] = fraco; r[c + 3] = forte;
                if (soltar) { r[c + 38] = 0x02; r[c + 41] = 0x02; }
                if (cor is { } x) { r[c + 1] = 0x04; r[c + 44] = x.R; r[c + 45] = x.G; r[c + 46] = x.B; }
            }
            else
            {
                r = new byte[bluetooth ? 78 : 32]; c = bluetooth ? 3 : 1;
                if (bluetooth) { r[0] = 0x11; r[1] = 0xC0; } else r[0] = 0x05;
                r[c] = (byte)(cor == null ? 0x01 : 0x03); r[c + 3] = fraco; r[c + 4] = forte;
                if (cor is { } x) { r[c + 5] = x.R; r[c + 6] = x.G; r[c + 7] = x.B; }
            }
            if (bluetooth) BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(74), Crc(0xA2, r.AsSpan(0, 74)));
            return r;
        }

        /// <summary>CRC-32 comum, com o byte do tipo de mensagem do Bluetooth na frente.</summary>
        public static uint Crc(byte semente, ReadOnlySpan<byte> d)
        {
            static uint Passo(uint c, byte b) { c ^= b; for (int i = 0; i < 8; i++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; return c; }
            uint crc = Passo(0xFFFFFFFF, semente);
            foreach (var b in d) crc = Passo(crc, b);
            return ~crc;
        }
    }

    /// <summary>O Pro Controller do Switch. A, B, X e Y pelo lugar: o de baixo, escrito "B" nele, é o A daqui.</summary>
    static class SwitchPro
    {
        public const int Nintendo = 0x057E, Pid = 0x2009;

        public static bool Ler(ReadOnlySpan<byte> r, ref Leitura l, ref Bateria b)
        {
            // 0x30 é o completo; 0x21, a resposta de um comando, com o mesmo começo
            if (r.Length < 12 || r[0] is not (0x30 or 0x21)) return false;
            int carga = r[2] >> 5;
            b = new(carga > 4 ? null : carga * 25, (r[2] & 0x10) != 0);
            byte d = r[3], m = r[4], e = r[5];
            l.Por(Botao.X, (d & 1) != 0); l.Por(Botao.Y, (d & 2) != 0); l.Por(Botao.A, (d & 4) != 0); l.Por(Botao.B, (d & 8) != 0);
            l.Por(Botao.RB, (d & 0x40) != 0); l.Rt = (d & 0x80) != 0 ? 1 : 0;
            l.Por(Botao.Ver, (m & 1) != 0); l.Por(Botao.Menu, (m & 2) != 0); l.Por(Botao.R3, (m & 4) != 0); l.Por(Botao.L3, (m & 8) != 0);
            l.Por(Botao.Guia, (m & 0x10) != 0); l.Por(Botao.Captura, (m & 0x20) != 0);
            l.Por(Botao.Baixo, (e & 1) != 0); l.Por(Botao.Cima, (e & 2) != 0); l.Por(Botao.Direita, (e & 4) != 0); l.Por(Botao.Esquerda, (e & 8) != 0);
            l.Por(Botao.LB, (e & 0x40) != 0); l.Lt = (e & 0x80) != 0 ? 1 : 0;
            (l.Lx, l.Ly) = Alavanca(r.Slice(6)); (l.Rx, l.Ry) = Alavanca(r.Slice(9));
            return true;
        }

        // shortcut: calibração de fábrica comum (centro 2000, curso de 1500) em vez da gravada no controle; ler a SPI se o desvio incomodar
        static (float, float) Alavanca(ReadOnlySpan<byte> d)
        {
            static float E(int v) => Math.Clamp((v - 2000) / 1500f, -1, 1);
            return (E(d[0] | (d[1] & 15) << 8), E(d[1] >> 4 | d[2] << 4));
        }

        /// <summary>Um comando com a vibração parada na frente.</summary>
        public static byte[] Comando(int vez, byte qual, byte valor) => [0x01, (byte)(vez & 15), 0, 1, 0x40, 0x40, 0, 1, 0x40, 0x40, qual, valor];

        /// <summary>A mesma força dos dois lados, em 160 e 320 Hz.</summary>
        public static byte[] Vibrar(int vez, double forca)
        {
            // a força do controle é em passos de 0 a 100, com resposta de logaritmo: isto segue a tabela do hid-nintendo do Linux de perto
            int passo = forca <= 0 ? 0 : (int)Math.Clamp(Math.Round(30 + 70 * Math.Log2(1 + Math.Clamp(forca, 0, 1) * 7) / 3), 0, 100);
            byte a = 0, b = (byte)(1 + passo * 2), c = (byte)(0x40 | (passo % 2 == 1 ? 0x80 : 0)), d = (byte)(0x40 + passo / 2);
            return [0x10, (byte)(vez & 15), a, b, c, d, a, b, c, d];
        }
    }
}
