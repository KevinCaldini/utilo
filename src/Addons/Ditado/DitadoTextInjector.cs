using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Ditado
{
    /// <summary>Arruma o texto no estilo escolhido e o escreve na caixa em foco, sem passar pela área de transferência.</summary>
    static class DitadoTextInjector
    {
        /// <summary>
        /// Espera a janela do ditado estar na frente, com uma caixa de texto em foco (fora dela, cada letra pode ser um atalho do site). Devolve o que
        /// não deu para escrever: 30 s sem uma chance depois de parar de ouvir, ou o Windows recusou. Vazio: foi tudo.
        ///
        /// Nunca mande o trecho inteiro num SendInput só. O Bloco de Notas do Windows 11 lê a letra de cada tecla "Unicode" depois que ela chega, e numa
        /// rajada ele já encontra a letra seguinte: a conta de letras sai certa e o conteúdo vira "ááááááágrafos" e espaços. Caixa clássica recebe o
        /// texto numa mensagem só, sem teclas; nas outras, vai uma letra por vez.
        /// </summary>
        public static async Task<string> Escrever(IntPtr janela, string texto, Func<bool> ouvindo)
        {
            var limite = Stopwatch.StartNew();
            while (texto.Length > 0)
            {
                if (DitadoFocusDetector.NaFrente == janela && await DitadoFocusDetector.TemCaixa(janela) && DitadoFocusDetector.NaFrente == janela)
                {
                    var caixa = DitadoFocusDetector.CaixaClassica(janela);
                    if (caixa != IntPtr.Zero) return await Task.Run(() => Inserir(caixa, texto)) ? "" : texto;
                    int foi = await Task.Run(() => Digitar(janela, texto));
                    if (foi < 0) return texto;
                    if (foi > 0) { texto = texto[foi..]; limite.Restart(); continue; }
                }
                // com "Segurar para falar" a tecla ainda está apertada: enquanto ouve, a espera não conta
                if (ouvindo()) limite.Restart();
                if (limite.Elapsed.TotalSeconds > 30) return texto;
                await Task.Delay(30);
            }
            return "";
        }

        /// <summary>Põe o texto no lugar do cursor, e o Ctrl + Z o tira de uma vez. Falso: o Windows recusou (o programa está como administrador).</summary>
        static bool Inserir(IntPtr caixa, string texto)
        {
            if (SendMessageTimeout(caixa, 0xC2 /*EM_REPLACESEL*/, 1, texto, 2 /*ABORTIFHUNG*/, 5000, out _) != IntPtr.Zero) return true;
            return Marshal.GetLastWin32Error() != 5;     // demorou a responder: a mensagem já foi, e repetir escreveria duas vezes
        }

        /// <summary>Quantas letras foram: para se a pessoa trocar de janela ou apertar Ctrl, Alt, Shift ou Win. -1: o Windows recusou.</summary>
        static int Digitar(IntPtr janela, string texto)
        {
            for (int i = 0; i < texto.Length; i++)
            {
                if (DitadoFocusDetector.NaFrente != janela || Segurando()) return i;
                var tecla = new[] { new INPUT { Tipo = 1, Letra = texto[i], Marcas = 4 /*UNICODE*/ }, new INPUT { Tipo = 1, Letra = texto[i], Marcas = 4 | 2 /*KEYUP*/ } };
                if (SendInput(2, tecla, Marshal.SizeOf<INPUT>()) != 2) return i == 0 ? -1 : i;
                Thread.Sleep(8);
            }
            return texto.Length;
        }

        static bool Segurando() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(t => GetAsyncKeyState(t) < 0);

        /// <summary>
        /// Natural: como o modelo escreveu. Direto: sem vírgulas, pontos e maiúsculas de começo de frase. Vazio: não havia fala.
        /// A frase chega em pedaços: "comeco" diz se este abre uma frase e volta dizendo se o próximo abre outra.
        /// </summary>
        public static string Arrumar(string t, bool direto, ref bool comeco)
        {
            t = t.Trim();
            if (!t.Any(char.IsLetterOrDigit)) return "";
            if (!direto) { if (comeco) t = char.ToUpperInvariant(t[0]) + t[1..]; comeco = false; return t; }
            var r = new StringBuilder(t.Length);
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
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, nint w, string l, uint marcas, uint ms, out nint r);
    }
}
