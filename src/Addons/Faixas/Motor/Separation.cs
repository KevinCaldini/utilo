using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Utilo.Addons.Faixas
{
    /// <summary>A separação inteira: lê a música, passa pelo modelo e grava as faixas e as ondas na pasta de obra.</summary>
    static class Separacao
    {
        /// <param name="motor">"auto", "gpu" ou "cpu".</param>
        public static void Fazer(string arquivo, string obra, string modelo, string sha256, int modo, string motor)
        {
            var soltar = new List<IDisposable>();
            try
            {
                Program.Etapa("Lendo a música...");
                var original = Decodificador.Ler(arquivo, Path.Combine(obra, "original.tmp"), p => Program.Andar(p * 0.02), default);
                soltar.Add(original);
                var para44 = new Reamostrador(original, Separador.Taxa);
                Program.Etapa("Preparando a IA...");
                using (var sep = Separador.Novo(modo, Conferido(modelo, sha256), motor))
                {
                    var rascunhos = new Rascunho[sep.Saidas.Length];
                    for (int i = 0; i < rascunhos.Length; i++) { rascunhos[i] = new Rascunho(Path.Combine(obra, i + ".tmp"), para44.Quadros, Separador.Taxa, true); soltar.Add(rascunhos[i]); }
                    sep.Rodar(para44, rascunhos, p => Program.Andar(0.03 + p * 0.92));
                    // a memória da IA sai antes de gravar
                    sep.Dispose();
                    Program.Etapa("Preparando as ondas...");
                    Guardar(original, sep.Saidas, rascunhos, modo, obra, p => Program.Andar(0.95 + p * 0.05));
                }
            }
            finally { foreach (var s in soltar) s.Dispose(); }
            foreach (var t in Directory.GetFiles(obra, "*.tmp")) File.Delete(t);
        }

        /// <summary>O modelo, só se for byte a byte o que foi conferido ao baixar: um disco com defeito também estraga arquivo.</summary>
        static byte[] Conferido(string modelo, string sha256)
        {
            var b = File.ReadAllBytes(modelo);
            if (!Convert.ToHexString(SHA256.HashData(b)).Equals(sha256, StringComparison.OrdinalIgnoreCase)) throw new ModeloRuim("SHA-256 diferente em " + Path.GetFileName(modelo));
            return b;
        }

        /// <summary>
        /// Volta para 48000 Hz e guarda. A última faixa é a música original menos as outras: a soma de todas é sempre a música inteira, com
        /// os agudos que o modelo não enxerga.
        /// </summary>
        static unsafe void Guardar(Rascunho original, Instrumento[] quais, Rascunho[] feitas, int modo, string pasta, Action<double> diz)
        {
            var orig = new Reamostrador(original, Som.Taxa);
            long total = orig.Quadros; const int Bloco = 48000;
            var ordem = Modos.Instrumentos(modo);
            var volta = ordem.Take(ordem.Length - 1).Select(i => new Reamostrador(feitas[Array.IndexOf(quais, i)], Som.Taxa)).ToArray();
            var arqs = new FileStream[ordem.Length]; var ondas = ordem.Select(_ => new Picos.Coletor(total)).ToArray();
            try
            {
                for (int i = 0; i < arqs.Length; i++) arqs[i] = new FileStream(Path.Combine(pasta, ordem[i] + ".pcm"), FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
                var som = ordem.Select(_ => new float[Bloco * 2]).ToArray(); var bytes = new short[Bloco * 2];
                uint acaso = 0x9E3779B9;
                for (long q = 0; q < total; q += Bloco)
                {
                    int n = (int)Math.Min(Bloco, total - q);
                    Parallel.For(0, som.Length, t => { fixed (float* d = som[t]) (t < volta.Length ? volta[t] : orig).Ler(q, d, n); });
                    var resto = som[^1];
                    for (int t = 0; t < volta.Length; t++) { var s = som[t]; for (int i = 0; i < n * 2; i++) resto[i] -= s[i]; }
                    for (int t = 0; t < som.Length; t++)
                    {
                        var s = som[t]; var o = ondas[t];
                        for (int i = 0; i < n * 2; i++)
                        {
                            // um chiado mínimo (dither) no lugar da distorção de arredondar; silêncio continua silêncio
                            acaso ^= acaso << 13; acaso ^= acaso >> 17; acaso ^= acaso << 5;
                            float v = s[i] / Gravada.Escala, ch = v == 0 ? 0 : ((acaso & 0xFFFF) - (float)(acaso >> 16)) / 65536f;
                            bytes[i] = (short)Math.Clamp(MathF.Round(v + ch), -32768, 32767);
                        }
                        for (int i = 0; i < n; i++) o.Por(s[i * 2], s[i * 2 + 1]);
                        arqs[t].Write(MemoryMarshal.AsBytes(bytes.AsSpan(0, n * 2)));
                    }
                    diz((double)(q + n) / total);
                }
                for (int t = 0; t < ordem.Length; t++) ondas[t].Gravar(Path.Combine(pasta, ordem[t] + ".onda"));
            }
            finally { foreach (var a in arqs) a?.Dispose(); }
        }
    }
}
