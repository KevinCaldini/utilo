using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Separa uma música em faixas no próprio PC. O resultado vai para o cache: abrir a mesma música de novo é imediato. Nada fica na
    /// memória depois: a sessão da IA, os rascunhos e o som decodificado são soltos no fim, no cancelamento e no erro.
    /// </summary>
    static class StemSeparationService
    {
        const string Versao = "v1";
        static readonly SemaphoreSlim _uma = new(1, 1);
        public readonly record struct Etapa(string Texto, double Parte);

        static readonly Instrumento[] DeDuas = { Instrumento.Voz, Instrumento.Instrumental }, DeQuatro = { Instrumento.Voz, Instrumento.Bateria, Instrumento.Baixo, Instrumento.Outros };
        public static Instrumento[] Instrumentos(int modo) => modo == 4 ? DeQuatro : DeDuas;

        /// <summary>A pasta das faixas prontas desta música, ou nulo se ela ainda não foi separada.</summary>
        static string Pronta(string chave, int modo)
        {
            var p = Path.Combine(Pastas.Cache, chave);
            if (!Directory.Exists(p)) return null;
            long tam = -1;
            foreach (var i in Instrumentos(modo))
            {
                var f = new FileInfo(Path.Combine(p, i + ".pcm"));
                if (!f.Exists || f.Length == 0 || tam >= 0 && f.Length != tam || !File.Exists(Path.Combine(p, i + ".onda"))) return null;
                tam = f.Length;
            }
            return p;
        }

        public static async Task<(Musica Musica, string Pasta)> Separar(string arquivo, int modo, bool soCpu, IProgress<Etapa> diz, CancellationToken fim)
        {
            diz.Report(new("Lendo a música...", 0));
            var chave = await Task.Run(() => Chave(arquivo, modo), fim).ConfigureAwait(false);
            var pasta = Pronta(chave, modo);
            if (pasta == null)
            {
                var m = Modelo.De(modo);
                if (!m.Instalado) await ModelDownloadService.Garantir(m, new Direto<double>(p => diz.Report(new($"Baixando o modelo de IA ({m.Peso}, só na primeira vez)...", p))), fim).ConfigureAwait(false);
                // uma por vez: a que acabou de ser cancelada ainda leva um instante para largar os arquivos e a memória
                await _uma.WaitAsync(fim).ConfigureAwait(false);
                try { pasta = Pronta(chave, modo) ?? await EmLinhaPropria(() => Fazer(arquivo, modo, chave, soCpu, diz, fim)).ConfigureAwait(false); }
                finally { _uma.Release(); }
            }
            return (await Task.Run(() => Abrir(arquivo, modo, pasta), fim).ConfigureAwait(false), pasta);
        }

        sealed class Direto<T>(Action<T> f) : IProgress<T> { public void Report(T v) => f(v); }

        // o Media Foundation e as placas de vídeo preferem uma linha comum inteira, e não uma emprestada do conjunto
        static Task<T> EmLinhaPropria<T>(Func<T> f)
        {
            var t = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            var l = new Thread(() => { try { t.SetResult(f()); } catch (OperationCanceledException) { t.SetCanceled(); } catch (Exception ex) { t.SetException(ex); } }) { IsBackground = true, Name = "Utilo Faixas separação", Priority = ThreadPriority.BelowNormal };
            l.Start();
            return t.Task;
        }

        static string Chave(string arquivo, int modo)
        {
            using var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20);
            return Convert.ToHexString(SHA256.HashData(f))[..32].ToLowerInvariant() + "-" + modo + "-" + Versao;
        }

        static Musica Abrir(string arquivo, int modo, string pasta)
        {
            var l = new List<Trilha>();
            try
            {
                foreach (var i in Instrumentos(modo))
                {
                    var g = new Gravada(Path.Combine(pasta, i + ".pcm"));
                    l.Add(new Trilha { Qual = i, Som = g, Quadros = g.Quadros, Onda = null });
                    l[^1] = new Trilha { Qual = i, Som = g, Quadros = g.Quadros, Onda = Picos.Abrir(Path.Combine(pasta, i + ".onda")) };
                }
                return new Musica { Arquivo = arquivo, Modo = modo, Trilhas = l };
            }
            catch { foreach (var t in l) t.Som.Dispose(); throw; }
        }

        static string Fazer(string arquivo, int modo, string chave, bool soCpu, IProgress<Etapa> diz, CancellationToken fim)
        {
            Directory.CreateDirectory(Pastas.Cache);
            // sobras de uma separação interrompida pelo desligamento do PC
            foreach (var d in Directory.GetDirectories(Pastas.Cache, "*.parcial")) Pastas.ApagarPasta(d);
            string obra = Path.Combine(Pastas.Cache, chave + ".parcial"), pronta = Path.Combine(Pastas.Cache, chave);
            Directory.CreateDirectory(obra);
            var soltar = new List<IDisposable>();
            try
            {
                var original = Decodificador.Ler(arquivo, Path.Combine(obra, "original.tmp"), p => diz.Report(new("Lendo a música...", p * 0.03)), fim);
                soltar.Add(original);
                var para44 = new Reamostrador(original, Separador.Taxa);
                using (var sep = Separador.Novo(modo, soCpu))
                {
                    var rascunhos = new Rascunho[sep.Saidas.Length];
                    for (int i = 0; i < rascunhos.Length; i++) { rascunhos[i] = new Rascunho(Path.Combine(obra, i + ".tmp"), para44.Quadros, Separador.Taxa, true); soltar.Add(rascunhos[i]); }
                    sep.Rodar(para44, rascunhos, p => diz.Report(new("Separando faixas 100% no seu PC...", 0.03 + p * 0.92)), fim);
                    Guardar(original, sep.Saidas, rascunhos, modo, obra, p => diz.Report(new("Preparando as ondas...", 0.95 + p * 0.05)), fim);
                }
                foreach (var s in soltar) s.Dispose();
                soltar.Clear();
                foreach (var t in Directory.GetFiles(obra, "*.tmp")) File.Delete(t);
                Pastas.ApagarPasta(pronta);
                Directory.Move(obra, pronta);
                return pronta;
            }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 112 or 39) { throw new Decodificador.SemSuporte("Não há espaço livre no disco para separar esta música.", ex); }
            finally
            {
                foreach (var s in soltar) s.Dispose();
                Pastas.ApagarPasta(obra);
            }
        }

        /// <summary>
        /// Volta para 48000 Hz e guarda. A última faixa é a música original menos as outras: a soma de todas é sempre a música inteira, com
        /// os agudos que o modelo não enxerga.
        /// </summary>
        static unsafe void Guardar(Rascunho original, Instrumento[] quais, Rascunho[] feitas, int modo, string pasta, Action<double> diz, CancellationToken fim)
        {
            var orig = new Reamostrador(original, Som.Taxa);
            long total = orig.Quadros; const int Bloco = 48000;
            var ordem = Instrumentos(modo);
            var volta = ordem.Take(ordem.Length - 1).Select(i => new Reamostrador(feitas[Array.IndexOf(quais, i)], Som.Taxa)).ToArray();
            var arqs = new FileStream[ordem.Length]; var ondas = ordem.Select(_ => new Picos.Coletor(total)).ToArray();
            try
            {
                for (int i = 0; i < arqs.Length; i++) arqs[i] = new FileStream(Path.Combine(pasta, ordem[i] + ".pcm"), FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
                var som = ordem.Select(_ => new float[Bloco * 2]).ToArray(); var bytes = new short[Bloco * 2];
                uint acaso = 0x9E3779B9;
                for (long q = 0; q < total; q += Bloco)
                {
                    fim.ThrowIfCancellationRequested();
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

    /// <summary>Um modelo carregado, na placa de vídeo quando dá (DirectML) e no processador quando não.</summary>
    abstract class Separador : IDisposable
    {
        public const int Taxa = 44100;
        readonly string _arquivo;
        InferenceSession _s;
        protected bool NaPlaca { get; private set; }
        public abstract Instrumento[] Saidas { get; }
        /// <summary>Quadros por pedaço e quantos deles se repetem no pedaço seguinte.</summary>
        protected abstract int Pedaco { get; }
        protected abstract int Juncao { get; }

        public static Separador Novo(int modo, bool soCpu) => modo == 4 ? new Demucs(Modelo.Quatro.Arquivo, soCpu) : new Mdx(Modelo.Duas.Arquivo, soCpu);

        protected Separador(string arquivo, bool soCpu)
        {
            _arquivo = arquivo;
            Nativas.Preparar();
            if (!soCpu)
                try { _s = Abrir(true); NaPlaca = true; Shell.Log("separação na placa de vídeo (DirectML)"); }
                catch (Exception ex) when (Recusa(ex)) { Shell.Log("DirectML indisponível: " + ex.Message); }
            if (_s == null) { _s = Abrir(false); Shell.Log("separação no processador"); }
        }

        static bool Recusa(Exception ex) => ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or SEHException or NotSupportedException;

        InferenceSession Abrir(bool placa)
        {
            using var o = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };
            o.AddFreeDimensionOverrideByName("batch_size", 1);
            if (placa) { o.EnableMemoryPattern = false; o.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL; o.AppendExecutionProvider_DML(Nativas.MelhorPlaca()); }
            // os núcleos de verdade: usar também os virtuais deixa o PC pesado e não acelera
            else { o.IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount / 2); o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0"); }
            return new InferenceSession(_arquivo, o);
        }

        /// <summary>
        /// Percorre a música em pedaços que se sobrepõem um pouco; na sobreposição, um some enquanto o outro aparece, e a emenda não se ouve.
        /// </summary>
        public unsafe void Rodar(Reamostrador de, Rascunho[] para, Action<double> diz, CancellationToken fim)
        {
            int p = Pedaco, j = Juncao, passo = p - j, ns = Saidas.Length;
            var entra = new float[p * 2]; var sai = new float[ns][]; for (int i = 0; i < ns; i++) sai[i] = new float[p * 2];
            long total = de.Quadros, pedacos = Math.Max(1, (total - j + passo - 1) / passo);
            using var opcoes = new RunOptions();
            using var _ = fim.Register(() => opcoes.Terminate = true);
            for (long k = 0; k < pedacos; k++)
            {
                fim.ThrowIfCancellationRequested();
                long inicio = k * passo;
                fixed (float* e = entra) de.Ler(inicio, e, p);
                try { Separar(entra, sai, opcoes); }
                catch (OnnxRuntimeException) when (fim.IsCancellationRequested) { throw new OperationCanceledException(fim); }
                if (NaPlaca && !Sadio(sai)) { ParaCpu("resultado inválido"); Separar(entra, sai, opcoes); }
                for (int s = 0; s < ns; s++)
                {
                    float* d = para[s].Dados + inicio * 2; var v = sai[s];
                    int n = (int)Math.Min(p, total - inicio);
                    for (int i = 0; i < n; i++)
                    {
                        float f = k > 0 && i < j ? (i + 0.5f) / j : k < pedacos - 1 && i >= passo ? 1 - (i - passo + 0.5f) / j : 1;
                        if (k > 0 && i < j) { d[i * 2] += v[i * 2] * f; d[i * 2 + 1] += v[i * 2 + 1] * f; }
                        else { d[i * 2] = v[i * 2] * f; d[i * 2 + 1] = v[i * 2 + 1] * f; }
                    }
                }
                diz((k + 1.0) / pedacos);
            }
        }

        static bool Sadio(float[][] s) { foreach (var x in s) for (int i = 0; i < x.Length; i += 61) if (!float.IsFinite(x[i])) return false; return true; }

        void ParaCpu(string porque)
        {
            Shell.Log("a placa de vídeo falhou no meio da separação (" + porque + "); continua no processador");
            _s.Dispose(); _s = null; NaPlaca = false;
            _s = Abrir(false);
        }

        protected abstract void Separar(float[] entra, float[][] sai, RunOptions o);

        protected void Inferir(string nomeEntra, float[] dados, long[] forma, string nomeSai, float[] sai, long[] formaSai, RunOptions o)
        {
            using var a = OrtValue.CreateTensorValueFromMemory(OrtMemoryInfo.DefaultInstance, dados.AsMemory(), forma);
            using var b = OrtValue.CreateTensorValueFromMemory(OrtMemoryInfo.DefaultInstance, sai.AsMemory(), formaSai);
            try { _s.Run(o, new[] { nomeEntra }, new[] { a }, new[] { nomeSai }, new[] { b }); }
            catch (OnnxRuntimeException ex) when (NaPlaca && !o.Terminate)
            {
                // placa sem memória, driver reiniciado: o mesmo pedaço, no processador
                ParaCpu(ex.Message);
                _s.Run(o, new[] { nomeEntra }, new[] { a }, new[] { nomeSai }, new[] { b });
            }
        }

        public void Dispose() { _s?.Dispose(); _s = null; }

        /// <summary>HT-Demucs: recebe a onda e devolve as quatro faixas.</summary>
        sealed class Demucs : Separador
        {
            public Demucs(string arquivo, bool soCpu) : base(arquivo, soCpu) { }
            public override Instrumento[] Saidas { get; } = { Instrumento.Bateria, Instrumento.Baixo, Instrumento.Outros, Instrumento.Voz };
            protected override int Pedaco => 343980;
            protected override int Juncao => 343980 / 4;
            readonly float[] _e = new float[343980 * 2], _s4 = new float[343980 * 8];

            protected override void Separar(float[] entra, float[][] sai, RunOptions o)
            {
                int n = Pedaco;
                for (int i = 0; i < n; i++) { _e[i] = entra[i * 2]; _e[n + i] = entra[i * 2 + 1]; }
                Inferir("mix", _e, new long[] { 1, 2, n }, "stems", _s4, new long[] { 1, 4, 2, n }, o);
                for (int s = 0; s < 4; s++) { var d = sai[s]; int b = s * 2 * n; for (int i = 0; i < n; i++) { d[i * 2] = _s4[b + i]; d[i * 2 + 1] = _s4[b + n + i]; } }
            }
        }

        /// <summary>MDX-Net: recebe o espectro e devolve o da voz. O que sobra da música é o instrumental.</summary>
        sealed class Mdx : Separador
        {
            const int N = Fft6144.N, Salto = 1024, Faixas = 2048, Quadros = 256, Beira = N / 2;
            /// <summary>O modelo devolve a voz um pouco baixa: a compensação medida pelos autores.</summary>
            const float Ganho = 1.035f;
            public Mdx(string arquivo, bool soCpu) : base(arquivo, soCpu) { }
            public override Instrumento[] Saidas { get; } = { Instrumento.Voz };
            protected override int Pedaco => Salto * (Quadros - 1);
            protected override int Juncao => Salto * 32;

            static readonly float[] _jan = Janela();
            static float[] Janela() { var w = new float[N]; for (int i = 0; i < N; i++) w[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / N)); return w; }
            readonly float[] _e = new float[4 * Faixas * Quadros], _v = new float[4 * Faixas * Quadros];

            protected override void Separar(float[] entra, float[][] sai, RunOptions o)
            {
                int p = Pedaco;
                // fora do pedaço, o som espelhado, como no treino do modelo
                int Onde(int i) => i < 0 ? -i : i >= p ? 2 * (p - 1) - i : i;
                Parallel.For(0, Quadros, () => (F: new Fft6144(), R: new float[N], I: new float[N]), (t, _, x) =>
                {
                    int b = t * Salto - Beira;
                    for (int i = 0; i < N; i++) { int q = Onde(b + i); x.R[i] = entra[q * 2] * _jan[i]; x.I[i] = entra[q * 2 + 1] * _jan[i]; }
                    x.F.Fazer(x.R, x.I, false);
                    for (int k = 0; k < Faixas; k++)
                    {
                        // separa os dois canais, que foram juntos numa transformada só
                        int m = k == 0 ? 0 : N - k; float ar = x.R[k], ai = x.I[k], br = x.R[m], bi = x.I[m];
                        _e[k * Quadros + t] = (ar + br) * 0.5f; _e[(Faixas + k) * Quadros + t] = (ai - bi) * 0.5f;
                        _e[(2 * Faixas + k) * Quadros + t] = (ai + bi) * 0.5f; _e[(3 * Faixas + k) * Quadros + t] = (br - ar) * 0.5f;
                    }
                    return x;
                }, _ => { });
                var forma = new long[] { 1, 4, Faixas, Quadros };
                Inferir("input", _e, forma, "output", _v, forma, o);

                var d = sai[0]; Array.Clear(d);
                var peso = new float[p];
                var trava = new object();
                Parallel.For(0, Quadros, () => (F: new Fft6144(), R: new float[N], I: new float[N]), (t, _, x) =>
                {
                    Array.Clear(x.R); Array.Clear(x.I);
                    for (int k = 0; k < Faixas; k++)
                    {
                        float er = _v[k * Quadros + t], ei = _v[(Faixas + k) * Quadros + t], dr = _v[(2 * Faixas + k) * Quadros + t], di = _v[(3 * Faixas + k) * Quadros + t];
                        if (k == 0) { x.R[0] = er; x.I[0] = dr; continue; }
                        x.R[k] = er - di; x.I[k] = ei + dr;
                        x.R[N - k] = er + di; x.I[N - k] = dr - ei;
                    }
                    x.F.Fazer(x.R, x.I, true);
                    int b = t * Salto - Beira;
                    lock (trava)
                        for (int i = Math.Max(0, -b); i < N && b + i < p; i++) { int q = b + i; float w = _jan[i]; d[q * 2] += x.R[i] * w; d[q * 2 + 1] += x.I[i] * w; peso[q] += w * w; }
                    return x;
                }, _ => { });
                for (int i = 0; i < p; i++) { float g = Ganho / Math.Max(peso[i], 1e-6f); d[i * 2] *= g; d[i * 2 + 1] *= g; }
            }
        }
    }
}
