using System;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>O que a tela conta de si mesma (EDID, 128 bytes guardados pelo Windows no registro): nome, série e tamanho físico.</summary>
    sealed class Edid
    {
        public string Fabricante, Nome, Serie;
        public int Produto;
        /// <summary>Tamanho da imagem em milímetros; 0 quando a tela não diz (projetores).</summary>
        public double Largura, Altura;
        public double Polegadas => Largura > 0 && Altura > 0 ? Math.Sqrt(Largura * Largura + Altura * Altura) / 25.4 : 0;

        public static Edid Ler(byte[] b)
        {
            if (b == null || b.Length < 128 || b[0] != 0 || b[1] != 0xFF || b[6] != 0xFF || b[7] != 0) return null;
            var e = new Edid();
            int f = b[8] << 8 | b[9];
            e.Fabricante = new string(new[] { (char)('@' + (f >> 10 & 31)), (char)('@' + (f >> 5 & 31)), (char)('@' + (f & 31)) });
            e.Produto = b[10] | b[11] << 8;
            uint serie = BitConverter.ToUInt32(b, 12);
            if (serie is not (0 or 0x01010101 or 0xFFFFFFFF)) e.Serie = serie.ToString("X");
            // o tamanho em centímetros (21 e 22) é arredondado; o do primeiro modo de vídeo vem em milímetros. Alguns só trazem a proporção (16 x 9)
            e.Largura = b[21] * 10; e.Altura = b[22] * 10;
            for (int i = 54; i + 18 <= 126; i += 18)
            {
                if (b[i] != 0 || b[i + 1] != 0)
                {
                    double w = b[i + 12] | (b[i + 14] >> 4) << 8, h = b[i + 13] | (b[i + 14] & 15) << 8;
                    if (i == 54 && w > 40 && h > 40 && (e.Largura <= 0 || Math.Abs(w - e.Largura) < 30)) { e.Largura = w; e.Altura = h; }
                    continue;
                }
                var texto = Encoding.ASCII.GetString(b, i + 5, 13).Split('\n')[0].Replace("\0", "").Trim();
                if (b[i + 3] == 0xFC) e.Nome = (e.Nome + texto).Trim();
                else if (b[i + 3] == 0xFF && texto.Any(c => c is not ('0' or ' '))) e.Serie = texto;
            }
            return e;
        }

        /// <param name="caminho">O caminho da tela no Windows: \\?\DISPLAY#DEL4123#5&amp;1a2b&amp;0&amp;UID4352#{...}.</param>
        public static Edid DoRegistro(string caminho)
        {
            var p = caminho?.Split('#');
            if (p is not { Length: >= 3 }) return null;
            using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{p[1]}\{p[2]}\Device Parameters");
            return Ler(k?.GetValue("EDID") as byte[]);
        }
    }
}
