using System.Collections.Generic;

namespace Utilo.Addons.Gamepad
{
    /// <summary>Como cada coisa se chama na tela, nas palavras que estão no controle da pessoa.</summary>
    static class Nomes
    {
        public static readonly (Familia Familia, string Nome)[] Familias =
        [
            (Familia.Xbox, "Xbox"), (Familia.DualSense, "PlayStation 5 (DualSense)"), (Familia.DualShock4, "PlayStation 4 (DualShock 4)"), (Familia.Switch, "Nintendo Switch Pro"), (Familia.Bitdo, "8BitDo"), (Familia.Generico, "Genérico"),
        ];
        public static string Da(Familia f) { foreach (var (x, n) in Familias) if (x == f) return n; return "Genérico"; }

        static bool Ps(Familia f) => f is Familia.DualSense or Familia.DualShock4;

        /// <summary>O que está escrito no botão.</summary>
        public static string Curto(Botao b, Familia f) => b switch
        {
            Botao.A => Ps(f) ? "✕" : f == Familia.Switch ? "B" : "A",
            Botao.B => Ps(f) ? "○" : f == Familia.Switch ? "A" : "B",
            Botao.X => Ps(f) ? "□" : f == Familia.Switch ? "Y" : "X",
            Botao.Y => Ps(f) ? "△" : f == Familia.Switch ? "X" : "Y",
            Botao.LB => Ps(f) ? "L1" : f == Familia.Switch ? "L" : "LB",
            Botao.RB => Ps(f) ? "R1" : f == Familia.Switch ? "R" : "RB",
            Botao.LT => Ps(f) ? "L2" : f == Familia.Switch ? "ZL" : "LT",
            Botao.RT => Ps(f) ? "R2" : f == Familia.Switch ? "ZR" : "RT",
            _ => b.ToString(),
        };

        /// <summary>O nome inteiro: título do cartão e dica do controle desenhado.</summary>
        public static string Inteiro(Botao b, Familia f) => b switch
        {
            Botao.A or Botao.B or Botao.X or Botao.Y => "Botão " + (Ps(f) ? b switch { Botao.A => "Xis", Botao.B => "Círculo", Botao.X => "Quadrado", _ => "Triângulo" } : Curto(b, f)),
            Botao.LB or Botao.RB => "Botão " + Curto(b, f),
            Botao.LT or Botao.RT => "Gatilho " + Curto(b, f),
            Botao.L3 => "Analógico esquerdo (L3)",
            Botao.R3 => "Analógico direito (R3)",
            Botao.Cima => "Direcional para cima",
            Botao.Baixo => "Direcional para baixo",
            Botao.Esquerda => "Direcional para a esquerda",
            Botao.Direita => "Direcional para a direita",
            Botao.Menu => "Botão " + (Ps(f) ? "Options" : f == Familia.Switch ? "+" : f == Familia.Xbox ? "Menu" : "Start"),
            Botao.Ver => "Botão " + (f == Familia.DualSense ? "Create" : f == Familia.DualShock4 ? "Share" : f == Familia.Switch ? "-" : f == Familia.Xbox ? "Exibir" : "Select"),
            Botao.Guia => "Botão " + (Ps(f) ? "PS" : f == Familia.Xbox ? "Xbox" : "Home"),
            Botao.Touch => "Clique do touchpad",
            Botao.Captura => "Botão de captura",
            Botao.PalhetaE => "Palheta traseira esquerda",
            _ => "Palheta traseira direita",
        };

        public static string Da(Ligacao l) => l switch { Ligacao.Usb => "USB", Ligacao.Bluetooth => "Bluetooth", Ligacao.SemFio => "Sem fio", _ => "Desconectado" };

        // ---------------- o que o botão faz ----------------

        public static readonly (AcaoDoMouse Qual, string Nome)[] Mouse =
        [
            (AcaoDoMouse.Esquerdo, "Clique esquerdo"), (AcaoDoMouse.Direito, "Clique direito"), (AcaoDoMouse.Meio, "Clique do meio"), (AcaoDoMouse.Voltar, "Voltar"), (AcaoDoMouse.Avancar, "Avançar"), (AcaoDoMouse.RodaCima, "Roda para cima"), (AcaoDoMouse.RodaBaixo, "Roda para baixo"),
        ];
        public static readonly (int Tecla, string Nome)[] Midia =
        [
            (0xB3, "Tocar ou pausar"), (0xB0, "Próxima faixa"), (0xB1, "Faixa anterior"), (0xB2, "Parar"), (0xAF, "Aumentar o volume"), (0xAE, "Diminuir o volume"), (0xAD, "Mudo"),
        ];
        /// <summary>As que não dá para gravar apertando: o Windows ou a própria tela as usam.</summary>
        public static readonly (int Tecla, int Junto, string Nome)[] Especiais =
        [
            (0x1B, 0, "Esc"), (0x09, 0, "Tab"), (0x0D, 0, "Enter"), (0x20, 0, "Espaço"), (0x08, 0, "Backspace"), (0x09, 4, "Alt + Tab"), (0x5B, 0, "Windows"), (0x44, 8, "Windows + D"), (0x47, 8, "Windows + G"), (0x2C, 0, "Print Screen"), (0x73, 4, "Alt + F4"),
        ];
        public static readonly (UsoDoAnalogico Uso, string Nome)[] Usos =
        [
            (UsoDoAnalogico.Jogo, "Só o jogo"), (UsoDoAnalogico.Mouse, "Mover o mouse"), (UsoDoAnalogico.Rolagem, "Rolar a página"), (UsoDoAnalogico.Wasd, "Teclas W A S D"), (UsoDoAnalogico.Setas, "Setas do teclado"),
        ];

        static readonly Dictionary<int, string> _teclas = new()
        {
            [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x13] = "Pause", [0x14] = "Caps Lock", [0x1B] = "Esc", [0x20] = "Espaço", [0x21] = "Page Up", [0x22] = "Page Down", [0x23] = "End", [0x24] = "Home",
            [0x25] = "Seta esquerda", [0x26] = "Seta para cima", [0x27] = "Seta direita", [0x28] = "Seta para baixo", [0x2C] = "Print Screen", [0x2D] = "Insert", [0x2E] = "Delete", [0x5B] = "Windows", [0x5C] = "Windows direita", [0x5D] = "Menu",
            [0x6A] = "Num *", [0x6B] = "Num +", [0x6D] = "Num -", [0x6E] = "Num ,", [0x6F] = "Num /", [0x90] = "Num Lock", [0x91] = "Scroll Lock",
            [0xA0] = "Shift", [0xA1] = "Shift direito", [0xA2] = "Ctrl", [0xA3] = "Ctrl direito", [0xA4] = "Alt", [0xA5] = "Alt Gr",
        };

        public static string Tecla(int vk)
        {
            if (_teclas.TryGetValue(vk, out var n)) return n;
            if (vk is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A) return ((char)vk).ToString();
            if (vk is >= 0x60 and <= 0x69) return "Num " + (vk - 0x60);
            if (vk is >= 0x70 and <= 0x87) return "F" + (vk - 0x6F);
            return GamepadNative.NomeDaTecla(vk) ?? "Tecla " + vk;
        }

        public static string Da(Acao a)
        {
            switch (a.Tipo)
            {
                case TipoDeAcao.Tecla:
                    if (!a.Envia) return "Escolha uma tecla";
                    string s = "";
                    foreach (var (bit, n) in new[] { (1, "Ctrl"), (2, "Shift"), (4, "Alt"), (8, "Windows") }) if ((a.Junto & bit) != 0) s += (s == "" ? "" : " + ") + n;
                    return a.Tecla == 0 ? s : s == "" ? Tecla(a.Tecla) : s + " + " + Tecla(a.Tecla);
                case TipoDeAcao.Mouse: foreach (var (q, n) in Mouse) if (q == a.Mouse) return n; break;
                case TipoDeAcao.Midia: foreach (var (q, n) in Midia) if (q == a.Tecla) return n; return "Escolha uma ação";
                case TipoDeAcao.Desativado: return "Desativado";
            }
            return "Padrão";
        }
    }
}
