using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Utilo
{
    /// <summary>Arruma o texto no estilo escolhido e o escreve na caixa como se fosse digitado, sem passar pela área de transferência.</summary>
    static class DitadoTextInjector
    {
        /// <summary>
        /// Espera a janela do ditado estar na frente, com uma caixa de texto em foco (fora dela, cada letra pode ser um atalho do site) e nenhum Ctrl, Alt,
        /// Shift ou Win apertado (com "Segurar para falar" eles ainda estão). Falso: 30 s sem uma chance, ou o Windows recusou.
        /// </summary>
        public static async Task<bool> Escrever(IntPtr janela, string texto)
        {
            var limite = Stopwatch.StartNew();
            while (DitadoFocusDetector.NaFrente != janela || Segurando() || !await DitadoFocusDetector.TemCaixa(janela) || DitadoFocusDetector.NaFrente != janela || Segurando())
            {
                if (limite.Elapsed.TotalSeconds > 30) return false;
                await Task.Delay(30);
            }
            var teclas = new INPUT[texto.Length * 2];
            for (int i = 0; i < texto.Length; i++)
            {
                teclas[i * 2] = new INPUT { Tipo = 1, Letra = texto[i], Marcas = 4 /*UNICODE*/ };
                teclas[i * 2 + 1] = new INPUT { Tipo = 1, Letra = texto[i], Marcas = 4 | 2 /*KEYUP*/ };
            }
            return SendInput((uint)teclas.Length, teclas, Marshal.SizeOf<INPUT>()) == teclas.Length;
        }

        static bool Segurando() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(t => GetAsyncKeyState(t) < 0);

        /// <summary>Natural: como o modelo escreveu. Direto: sem vírgulas, pontos e maiúsculas de começo de frase. Vazio: não havia fala.</summary>
        public static string Arrumar(string t, bool direto)
        {
            t = t.Trim();
            if (!t.Any(char.IsLetterOrDigit)) return "";
            if (!direto) return char.ToUpperInvariant(t[0]) + t[1..];
            var r = new StringBuilder(t.Length);
            bool comeco = true;
            for (int i = 0; i < t.Length; i++)
            {
                char c = t[i];
                bool solta = i + 1 == t.Length || !char.IsLetterOrDigit(t[i + 1]);     // "3,5", "14:30" e "utilo.com" ficam inteiros
                if (c is '.' or ',' or ';' or ':' or '!' or '…' && solta) { comeco |= c is '.' or '!' or '…'; continue; }
                // sigla ("AP") continua em maiúsculas
                r.Append(comeco && char.IsUpper(c) && (solta || !char.IsUpper(t[i + 1])) ? char.ToLowerInvariant(c) : c);
                if (char.IsLetterOrDigit(c)) comeco = false; else if (c == '?') comeco = true;
            }
            return r.ToString().Trim();
        }

        [StructLayout(LayoutKind.Explicit, Size = 40)]
        struct INPUT { [FieldOffset(0)] public int Tipo; [FieldOffset(10)] public char Letra; [FieldOffset(12)] public uint Marcas; }
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] t, int tamanho);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    }
}
