using System;

namespace Utilo.Addons.Gamepad
{
    /// <summary>O controle de mentira do Modo Demonstração: analógicos dando voltas, gatilhos enchendo e um botão de cada vez, em ciclos de 12 s.</summary>
    static class DemoSource
    {
        static readonly Botao[] _ordem = [Botao.A, Botao.B, Botao.Y, Botao.X, Botao.Cima, Botao.Direita, Botao.Baixo, Botao.Esquerda, Botao.LB, Botao.RB, Botao.Ver, Botao.Menu, Botao.L3, Botao.R3, Botao.Guia, Botao.Touch, Botao.Captura, Botao.PalhetaE, Botao.PalhetaD];

        public static Leitura Ler(double s)
        {
            s %= 12;
            // parado entre uma volta e outra, com um desvio pequeno, para a folga interna ter o que mostrar
            var l = new Leitura { Lx = 0.06f, Ly = -0.03f, Rx = -0.02f, Ry = 0.025f };
            if (s < 4) { double r = Math.Sin(s / 4 * Math.PI), a = s * 2.4; l.Lx += (float)(r * Math.Cos(a)); l.Ly += (float)(r * Math.Sin(a)); }
            if (s is >= 4 and < 8) { double r = Math.Sin((s - 4) / 4 * Math.PI), a = -s * 2.4; l.Rx += (float)(r * Math.Cos(a)); l.Ry += (float)(r * Math.Sin(a)); }
            if (s is >= 1 and < 4) l.Lt = (float)(0.5 - 0.5 * Math.Cos((s - 1) / 3 * Math.Tau));
            if (s is >= 5 and < 8) l.Rt = (float)(0.5 - 0.5 * Math.Cos((s - 5) / 3 * Math.Tau));
            double vez = s / 12 * _ordem.Length;
            if (vez % 1 < 0.6) l.Por(_ordem[(int)vez % _ordem.Length], true);
            l.Lx = Math.Clamp(l.Lx, -1, 1); l.Ly = Math.Clamp(l.Ly, -1, 1); l.Rx = Math.Clamp(l.Rx, -1, 1); l.Ry = Math.Clamp(l.Ry, -1, 1);
            return l;
        }

        /// <summary>O mais completo de cada família: assim dá para ver todos os botões dela.</summary>
        public static Identidade Quem(Familia f) => new("demo", "DEMO", Nomes.Da(f), f, Ligacao.Bluetooth, f != Familia.Generico, f is Familia.DualSense or Familia.DualShock4, f is Familia.DualSense or Familia.Bitdo);
    }
}
