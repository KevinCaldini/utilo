using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// O som do vídeo tutorial: a música tocada pelos timbres escolhidos fora do tempo real, com os mesmos sintetizadores que tocam ao vivo. Fica num
    /// arquivo temporário, porque o volume só é acertado depois de conhecida a parte mais forte.
    /// </summary>
    sealed class LessonSound : IDisposable
    {
        public const int Taxa = 48000;
        const int Bateria = 9, Bloco = 128; const float Teto = 0.89f, MaisForte = 10;
        readonly FileStream _f; float _ganho = 1; readonly float[] _le = new float[4096];

        LessonSound() => _f = new FileStream(Path.Combine(Path.GetTempPath(), "Utilo.Synth." + Guid.NewGuid().ToString("N") + ".som"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose);

        /// <param name="zero">O instante da música em que o som começa (pode ser antes dela).</param>
        /// <param name="anda">De 0 a 1.</param>
        public static async Task<LessonSound> Gerar(Musica m, double zero, double segundos, IReadOnlyList<Instrumento> sons, Action<double> anda, CancellationToken fim)
        {
            var c = new Conjunto(Taxa, true); var vozes = new List<Voz>(); var arquivos = new Dictionary<string, ArquivoSf2>(StringComparer.OrdinalIgnoreCase); LessonSound s = null;
            try
            {
                foreach (var i in sons) { var v = await LayerRack.Avulso(i, Taxa, arquivos, fim).ConfigureAwait(false); vozes.Add(v); c.Entrar(v); }
                Esquentar(c, vozes, m, fim); c.Segura = m.TemCorte;
                s = new LessonSound(); s.Escrever(c, vozes, m, zero, (long)(segundos * Taxa), anda, fim);
                return s;
            }
            catch { s?.Dispose(); throw; }
            finally { foreach (var v in vozes) v.Som.Dispose(); }
        }

        /// <summary>
        /// Os plugins que leem o som do disco começam mudos: a primeira nota da música é tocada, no ritmo de verdade, até sair som, e depois jogada
        /// fora com o que sobrou dela.
        /// </summary>
        static void Esquentar(Conjunto c, List<Voz> vozes, Musica m, CancellationToken fim)
        {
            var e = new float[Bloco]; var d = new float[Bloco];
            c.Gerar(e, d);
            if (!vozes.Exists(v => v.Som is VstVoice)) return;
            var teclas = new SortedSet<int>(); foreach (var t in m.Notas) if (Mensagem.Aperta(t.Msg)) teclas.Add(Mensagem.Um(t.Msg));
            foreach (var v in vozes)
            {
                if (v.Som is not VstVoice) continue;
                int primeira = -1; foreach (int t in teclas) if (primeira < 0 || Math.Abs(t - 60) < Math.Abs(primeira - 60)) primeira = t;
                bool saiu = false;
                for (int volta = 0; volta < 20 && !saiu; volta++)
                {
                    v.Som.Midi(Mensagem.Nota(primeira, 80));
                    for (int i = 0; i < Taxa / Bloco / 2; i++) { v.Som.Gerar(e, d); foreach (float x in e) saiu |= Math.Abs(x) > 1e-4f; }
                    v.Som.Midi(Mensagem.Nota(primeira, 0));
                    if (!saiu) { fim.ThrowIfCancellationRequested(); Thread.Sleep(400); }
                }
                // cada tecla uma vez: a primeira leitura do disco acontece aqui, e não no vídeo
                foreach (int t in teclas) { v.Som.Midi(Mensagem.Nota(t, 70)); for (int i = 0; i < 12; i++) v.Som.Gerar(e, d); v.Som.Midi(Mensagem.Nota(t, 0)); fim.ThrowIfCancellationRequested(); }
                Thread.Sleep(300);
                // o eco do que foi tocado acaba antes do vídeo
                int calado = 0; for (int i = 0; i < 12 * Taxa / Bloco && calado < Taxa / Bloco / 4; i++) { v.Som.Gerar(e, d); bool mudo = true; foreach (float x in e) mudo &= Math.Abs(x) < 1e-5f; calado = mudo ? calado + 1 : 0; }
            }
        }

        void Escrever(Conjunto c, List<Voz> vozes, Musica m, double zero, long quadros, Action<double> anda, CancellationToken fim)
        {
            var e = new float[Bloco]; var d = new float[Bloco]; var junto = new float[Bloco * 2]; var soa = new int[128];
            int proxima = 0; float maior = 0; long some = (long)(1.2 * Taxa);
            for (long q = 0; q < quadros;)
            {
                fim.ThrowIfCancellationRequested();
                long ate = Math.Min(quadros, q + Bloco);
                for (; proxima < m.Notas.Count; proxima++)
                {
                    long quando = (long)((m.Notas[proxima].Quadro / 1e6 - zero) * Taxa);
                    if (quando > q) { ate = Math.Min(ate, quando); break; }
                    uint x = m.Notas[proxima].Msg; int tipo = Mensagem.Tipo(x), a = Mensagem.Um(x);
                    if ((x & 0xF) == Bateria || tipo == 0xC0 || tipo == 0xB0 && a is 0 or 32 or >= 120) continue;
                    // a mesma tecla em duas pistas ao mesmo tempo é uma só: ela solta quando a última soltar
                    if (Mensagem.Aperta(x)) soa[a]++; else if (Mensagem.Solta(x) && soa[a] > 0 && --soa[a] > 0) continue;
                    c.Midi(x & Mensagem.SemCanal);
                }
                int n = (int)(ate - q);
                c.Gerar(e.AsSpan(0, n), d.AsSpan(0, n));
                for (int i = 0; i < n; i++)
                {
                    float g = quadros - (q + i) is var falta && falta < some ? falta / (float)some : 1;
                    maior = Math.Max(maior, Math.Max(Math.Abs(junto[2 * i] = e[i] * g), Math.Abs(junto[2 * i + 1] = d[i] * g)));
                }
                _f.Write(MemoryMarshal.AsBytes(junto.AsSpan(0, 2 * n)));
                q = ate;
                if ((q / Bloco) % 64 == 0) anda(q / (double)quadros);
            }
            if (vozes.Exists(v => v.Som is VstVoice { Morreu: true })) throw new SemSom("Um dos plugins fechou sozinho no meio do vídeo.");
            _ganho = maior > 0 ? Math.Min(MaisForte, Teto / maior) : 1; _f.Position = 0;
        }

        /// <summary>O próximo pedaço, em 16 bits, esquerda e direita. Volta com quantos quadros havia.</summary>
        public int Ler(Span<short> saida)
        {
            int n = 0;
            while (n < saida.Length)
            {
                int quer = Math.Min(_le.Length, saida.Length - n), leu = _f.ReadAtLeast(MemoryMarshal.AsBytes(_le.AsSpan(0, quer)), quer * 4, false) / 4;
                for (int i = 0; i < leu; i++) saida[n + i] = (short)Math.Clamp(MathF.Round(_le[i] * _ganho * 32767), -32768, 32767);
                n += leu; if (leu < quer) break;
            }
            return n / 2;
        }

        public void Volta() => _f.Position = 0;
        public void Dispose() => _f.Dispose();
    }
}
