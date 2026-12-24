using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Um modelo carregado. A música passa por ele em pedaços de tamanho fixo (6 ou 8 segundos), um de cada vez: a memória gasta é a
    /// mesma para uma música de 1 ou de 90 minutos. Na placa de vídeo quando dá (DirectML) e no processador quando não.
    /// </summary>
    abstract class Separador : IDisposable
    {
        public const int Taxa = 44100;

        /// <summary>Do mais rápido ao mais garantido. "Separada": sem juntar a rede numa operação só da placa.</summary>
        enum Jeito { Placa, PlacaSeparada, Processador }
        readonly Queue<Jeito> _faltam;
        readonly byte[] _modelo;
        readonly Placa _placa;
        InferenceSession _s;
        Jeito _jeito;
        readonly bool _pediuPlaca;
        bool _contou;
        protected readonly record struct Tensor(string Nome, float[] Dados, long[] Forma);

        public abstract Instrumento[] Saidas { get; }
        /// <summary>Quadros por pedaço e quantos deles se repetem no pedaço seguinte.</summary>
        protected abstract int Pedaco { get; }
        protected abstract int Juncao { get; }

        public static Separador Novo(int modo, byte[] modelo, string motor) => modo >= 4 ? new Demucs(modo, modelo, motor) : new Mdx(modelo, motor);

        /// <param name="funde">
        /// Se a DirectML pode juntar a rede toda numa operação só. Com os HT-Demucs ela junta errado: responde sem erro nenhum e devolve
        /// ruído de até 100000 no lugar de som de até 1 (medido numa RTX 3050, ONNX Runtime 1.24.4). Operação por operação, o mesmo modelo
        /// bate com o processador até a quarta casa, no mesmo tempo.
        /// </param>
        protected Separador(byte[] modelo, string motor, bool funde)
        {
            _modelo = modelo;
            _pediuPlaca = motor != "cpu";
            var placa = funde ? new[] { Jeito.Placa, Jeito.PlacaSeparada } : new[] { Jeito.PlacaSeparada };
            _faltam = new(motor switch { "cpu" => new[] { Jeito.Processador }, "gpu" => placa, _ => placa.Append(Jeito.Processador) });
            Nativas.Preparar();
            if (motor != "cpu") { _placa = Placa.Melhor(); Registro.Log(_placa == null ? "nenhuma placa de vídeo com DirectX 12" : $"placa de vídeo: {_placa.Nome}, {_placa.MegaBytes} MB próprios"); }
            Proximo(null);
        }

        static bool Recusa(Exception ex) => ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or SEHException or NotSupportedException;

        /// <summary>Abre o modelo do próximo jeito que funcionar. Sem mais nenhum, o último erro sobe.</summary>
        void Proximo(Exception erro)
        {
            _s?.Dispose(); _s = null;
            while (_faltam.TryDequeue(out var j))
            {
                if (j != Jeito.Processador && _placa == null) { erro ??= new SemPlaca(); continue; }
                var t = Stopwatch.StartNew();
                try { _s = Abrir(j); _jeito = j; _contou = false; }
                catch (Exception ex) when (Recusa(ex) && j != Jeito.Processador) { Registro.Log($"{Nome(j)} não abriu o modelo ({Motivo(ex)}): {ex.Message}"); erro = ex; continue; }
                Registro.Log($"separação: {Nome(j)}, pedaços de {Pedaco} quadros ({Pedaco / (double)Taxa:0.0} s), modelo aberto em {t.ElapsedMilliseconds} ms");
                Program.Etapa(j == Jeito.Processador && _pediuPlaca ? "Separando no processador, porque a placa de vídeo não deu conta..." : "Separando faixas 100% no seu PC...");
                return;
            }
            throw new PlacaFalhou(erro == null ? "" : Motivo(erro), erro);
        }

        sealed class SemPlaca : Exception { public SemPlaca() : base("nenhuma placa de vídeo com DirectX 12") { } }

        sealed class Ruido : Exception { public Ruido() : base("a placa devolveu ruído no lugar da música") { } }

        static string Nome(Jeito j) => j switch { Jeito.Placa => "placa de vídeo (DirectML)", Jeito.PlacaSeparada => "placa de vídeo (DirectML, operação por operação)", _ => "processador (CPU)" };

        /// <summary>O tipo da falha, pelo código que a DirectML põe no texto do erro.</summary>
        static string Motivo(Exception ex)
        {
            if (ex is SemPlaca or Ruido) return ex.Message;
            var t = ex.Message;
            bool Tem(string c) => t.Contains(c, StringComparison.OrdinalIgnoreCase);
            return Tem("8007000E") ? "memória recusada pela placa" : Tem("887A0005") || Tem("887A0006") || Tem("887A0007") || Tem("887A0020") ? "o driver da placa parou ou reiniciou" : "operação que a placa não aceitou";
        }

        InferenceSession Abrir(Jeito j)
        {
            using var o = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_FATAL };
            o.AddFreeDimensionOverrideByName("batch_size", 1);
            if (j != Jeito.Processador)
            {
                o.EnableMemoryPattern = false; o.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL;
                if (j == Jeito.PlacaSeparada) o.AddSessionConfigEntry("ep.dml.disable_graph_fusion", "1");
                o.AppendExecutionProvider_DML(_placa.Numero);
            }
            else
            {
                // os núcleos de verdade: usar também os virtuais deixa o PC pesado e não acelera
                o.IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount / 2); o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
                // sem a reserva própria do ONNX, que cresce até o dobro e não devolve
                o.EnableCpuMemArena = false;
            }
            return new InferenceSession(_modelo, o);
        }

        /// <summary>
        /// Percorre a música em pedaços que se sobrepõem um pouco; na sobreposição, um some enquanto o outro aparece, e a emenda não se ouve.
        /// </summary>
        public unsafe void Rodar(Reamostrador de, Rascunho[] para, Action<double> diz)
        {
            int p = Pedaco, j = Juncao, passo = p - j, ns = Saidas.Length;
            var entra = new float[p * 2]; var sai = new float[ns][]; for (int i = 0; i < ns; i++) sai[i] = new float[p * 2];
            long total = de.Quadros, pedacos = Math.Max(1, (total - j + passo - 1) / passo);
            for (long k = 0; k < pedacos; k++)
            {
                long inicio = k * passo;
                fixed (float* e = entra) de.Ler(inicio, e, p);
                Separar(entra, sai);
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

        protected abstract void Separar(float[] entra, float[][] sai);

        /// <summary>Um pedaço pela rede. Falhou na placa: o mesmo pedaço, do jeito seguinte. O que já foi feito vale.</summary>
        /// <param name="confere">Se o que saiu da placa é mesmo a música separada. Uma placa pode responder sem erro e com ruído.</param>
        protected void Inferir(Tensor[] entra, Tensor[] sai, Func<bool> confere = null)
        {
            for (; ; )
            {
                var t = Stopwatch.StartNew();
                try
                {
                    Uma(entra, sai);
                    bool certo = confere == null || confere();
                    if (_jeito == Jeito.Processador || certo && Sadio(sai)) { Contar(t.ElapsedMilliseconds); return; }
                    Registro.Log(Nome(_jeito) + " devolveu um resultado errado: " + Medidas(sai));
                    Proximo(new Ruido());
                }
                catch (Exception ex) when (_jeito != Jeito.Processador && Recusa(ex))
                {
                    Registro.Log($"{Nome(_jeito)} falhou no meio da separação ({Motivo(ex)}); memória da placa em uso: {_placa.EmUso()} MB. {ex.Message}");
                    Proximo(ex);
                }
            }
        }

        void Uma(Tensor[] entra, Tensor[] sai)
        {
            var a = new List<OrtValue>(); var b = new List<OrtValue>();
            try
            {
                foreach (var x in entra) a.Add(OrtValue.CreateTensorValueFromMemory(OrtMemoryInfo.DefaultInstance, x.Dados.AsMemory(), x.Forma));
                foreach (var x in sai) b.Add(OrtValue.CreateTensorValueFromMemory(OrtMemoryInfo.DefaultInstance, x.Dados.AsMemory(), x.Forma));
                using var o = new RunOptions();
                _s.Run(o, entra.Select(x => x.Nome).ToArray(), a, sai.Select(x => x.Nome).ToArray(), b);
            }
            finally { foreach (var x in a) x.Dispose(); foreach (var x in b) x.Dispose(); }
        }

        static bool Sadio(Tensor[] s) { foreach (var x in s) for (int i = 0; i < x.Dados.Length; i += 61) if (!float.IsFinite(x.Dados[i])) return false; return true; }

        static string Medidas(Tensor[] s) => string.Join("; ", s.Select(x =>
        {
            float a = float.MaxValue, b = float.MinValue; double q = 0; long ruins = 0;
            foreach (var v in x.Dados) if (!float.IsFinite(v)) ruins++; else { a = Math.Min(a, v); b = Math.Max(b, v); q += (double)v * v; }
            return $"{x.Nome} de {a:G4} a {b:G4}, rms {Math.Sqrt(q / x.Dados.Length):G4}, {ruins} inválidos";
        }));

        /// <summary>O primeiro pedaço de cada jeito fica no registro, com o que ele gastou.</summary>
        void Contar(long ms)
        {
            if (_contou) return;
            _contou = true;
            using var p = Process.GetCurrentProcess();
            Registro.Log($"primeiro pedaço em {ms} ms; memória do processo: {p.PrivateMemorySize64 >> 20} MB" + (_jeito == Jeito.Processador ? "" : $"; memória da placa em uso: {_placa.EmUso()} de {_placa.MegaBytes} MB"));
        }

        public void Dispose() { _s?.Dispose(); _s = null; }

        /// <summary>
        /// HT-Demucs de quatro ou seis faixas: recebe a onda e o espectro dela, e devolve, para cada faixa, um pedaço em onda e outro em
        /// espectro, que somados são a faixa. As transformadas são as mesmas do treino: 4096 pontos, salto de 1024, janela de Hann.
        /// </summary>
        sealed class Demucs : Separador
        {
            const int N = 4096, Salto = 1024, Linhas = N / 2, Tempos = 336, Quadros = 343980, Beira = Salto * 3 / 2;
            static readonly Instrumento[] _quatro = { Instrumento.Bateria, Instrumento.Baixo, Instrumento.Outros, Instrumento.Voz },
                _seis = { Instrumento.Bateria, Instrumento.Baixo, Instrumento.Outros, Instrumento.Voz, Instrumento.Guitarra, Instrumento.Piano };
            static readonly float[] _jan = Janela();
            static float[] Janela() { var w = new float[N]; for (int i = 0; i < N; i++) w[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / N)); return w; }

            readonly int _n;
            readonly float[] _onda = new float[Quadros * 2], _esp = new float[4 * Linhas * Tempos], _saiEsp, _saiOnda;

            public Demucs(int faixas, byte[] modelo, string motor) : base(RecorteDoModelo.Fazer(modelo, faixas, Quadros, Linhas, Tempos), motor, funde: false)
            {
                _n = faixas; Saidas = faixas == 6 ? _seis : _quatro;
                _saiEsp = new float[_n * 4 * Linhas * Tempos]; _saiOnda = new float[_n * 2 * Quadros];
            }
            public override Instrumento[] Saidas { get; }
            protected override int Pedaco => Quadros;
            protected override int Juncao => Quadros / 4;

            protected override void Separar(float[] entra, float[][] sai)
            {
                const int R = Linhas * Tempos;
                for (int i = 0; i < Quadros; i++) { _onda[i] = entra[i * 2]; _onda[Quadros + i] = entra[i * 2 + 1]; }
                // fora do pedaço, o som espelhado
                static int Onde(int i) => i < 0 ? -i : i >= Quadros ? 2 * (Quadros - 1) - i : i;
                Parallel.For(0, Tempos, () => (F: new Fft(N), R: new float[N], I: new float[N]), (t, _, x) =>
                {
                    int b = t * Salto - Beira;
                    for (int i = 0; i < N; i++) { int q = Onde(b + i); x.R[i] = _onda[q] * _jan[i]; x.I[i] = _onda[Quadros + q] * _jan[i]; }
                    x.F.Fazer(x.R, x.I, false);
                    const float g = 0.5f / 64;       // metade (os dois canais juntos) e a raiz de 4096, a escala do treino
                    for (int k = 0; k < Linhas; k++)
                    {
                        int m = k == 0 ? 0 : N - k, o = k * Tempos + t; float ar = x.R[k], ai = x.I[k], br = x.R[m], bi = x.I[m];
                        _esp[o] = (ar + br) * g; _esp[R + o] = (ai - bi) * g; _esp[2 * R + o] = (ai + bi) * g; _esp[3 * R + o] = (br - ar) * g;
                    }
                    return x;
                }, _ => { });
                Inferir(new[] { new Tensor(RecorteDoModelo.Som, _onda, new long[] { 1, 2, Quadros }), new Tensor(RecorteDoModelo.Espectro, _esp, new long[] { 1, 2, 2, Linhas, Tempos }) },
                    new[] { new Tensor(RecorteDoModelo.NoEspectro, _saiEsp, new long[] { 1, _n, 4, Linhas, Tempos }), new Tensor(RecorteDoModelo.NaOnda, _saiOnda, new long[] { 1, _n, 2, Quadros }) },
                    () => { Juntar(sai); return Bate(entra, sai); });
            }

            /// <summary>As faixas somadas são a música, com folga: certas, a diferença medida foi de 3 a 11%; o ruído da placa passou de 600000%.</summary>
            static bool Bate(float[] musica, float[][] faixas)
            {
                double erro = 0, som = 0;
                for (int i = 0; i < musica.Length; i++) { float v = musica[i], r = v; foreach (var f in faixas) r -= f[i]; erro += (double)r * r; som += (double)v * v; }
                return Math.Sqrt(erro / musica.Length) <= 0.5 * Math.Sqrt(som / musica.Length) + 0.01;
            }

            /// <summary>O pedaço em onda mais o em espectro, de volta para o tempo.</summary>
            void Juntar(float[][] sai)
            {
                const int R = Linhas * Tempos;
                Parallel.For(0, _n, s =>
                {
                    var f = new Fft(N); float[] re = new float[N], im = new float[N], d = sai[s]; int e = s * 4 * R, w = s * 2 * Quadros;
                    for (int i = 0; i < Quadros; i++) { d[i * 2] = _saiOnda[w + i]; d[i * 2 + 1] = _saiOnda[w + Quadros + i]; }
                    const float g = 64 / 1.5f;       // desfaz a escala; 1,5 é a soma das quatro janelas ao quadrado em cada ponto
                    for (int t = 0; t < Tempos; t++)
                    {
                        re[0] = _saiEsp[e + t]; im[0] = _saiEsp[e + 2 * R + t]; re[Linhas] = im[Linhas] = 0;
                        for (int k = 1; k < Linhas; k++)
                        {
                            int o = e + k * Tempos + t; float er = _saiEsp[o], ei = _saiEsp[R + o], dr = _saiEsp[2 * R + o], di = _saiEsp[3 * R + o];
                            re[k] = er - di; im[k] = ei + dr; re[N - k] = er + di; im[N - k] = dr - ei;
                        }
                        f.Fazer(re, im, true);
                        int b = t * Salto - Beira;
                        for (int i = Math.Max(0, -b), ate = Math.Min(N, Quadros - b); i < ate; i++) { int q = (b + i) * 2; float j = _jan[i] * g; d[q] += re[i] * j; d[q + 1] += im[i] * j; }
                    }
                });
            }
        }

        /// <summary>MDX-Net: recebe o espectro e devolve o da voz. O que sobra da música é o instrumental.</summary>
        sealed class Mdx : Separador
        {
            const int N = 6144, Salto = 1024, Faixas = 2048, Quadros = 256, Beira = N / 2;
            /// <summary>O modelo devolve a voz um pouco baixa: a compensação medida pelos autores.</summary>
            const float Ganho = 1.035f;
            public Mdx(byte[] modelo, string motor) : base(modelo, motor, funde: true) { }
            public override Instrumento[] Saidas { get; } = { Instrumento.Voz };
            protected override int Pedaco => Salto * (Quadros - 1);
            protected override int Juncao => Salto * 32;

            static readonly float[] _jan = Janela();
            static float[] Janela() { var w = new float[N]; for (int i = 0; i < N; i++) w[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / N)); return w; }
            readonly float[] _e = new float[4 * Faixas * Quadros], _v = new float[4 * Faixas * Quadros];

            protected override void Separar(float[] entra, float[][] sai)
            {
                int p = Pedaco;
                // fora do pedaço, o som espelhado, como no treino do modelo
                int Onde(int i) => i < 0 ? -i : i >= p ? 2 * (p - 1) - i : i;
                Parallel.For(0, Quadros, () => (F: new Fft(N), R: new float[N], I: new float[N]), (t, _, x) =>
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
                Inferir(new[] { new Tensor("input", _e, forma) }, new[] { new Tensor("output", _v, forma) });

                var d = sai[0]; Array.Clear(d);
                var peso = new float[p];
                var trava = new object();
                Parallel.For(0, Quadros, () => (F: new Fft(N), R: new float[N], I: new float[N]), (t, _, x) =>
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
