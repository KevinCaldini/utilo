using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Um vídeo tutorial sendo criado, numa linha de fundo: primeiro o som, depois os quadros. Continua com a janela escondida e para no Cancelar. O
    /// arquivo da pessoa só aparece quando está inteiro.
    /// </summary>
    sealed class LessonVideo
    {
        const double DoSom = 0.12;
        readonly CancellationTokenSource _fim = new();
        double _quanto;
        public string Destino { get; }
        /// <summary>De 0 a 1.</summary>
        public double Andamento => Volatile.Read(ref _quanto);
        public bool NoSom { get; private set; } = true;
        /// <summary>Acaba com o vídeo pronto, com <see cref="OperationCanceledException"/> ou com <see cref="SemSom"/>, que traz a frase para a pessoa.</summary>
        public Task Pronto { get; }
        /// <summary>Trocável nos testes: aqui o Windows não tem codificador.</summary>
        public static Func<string, bool, ISaidaDeVideo> Abrir = (arquivo, placa) => new VideoFile(arquivo, LessonRenderer.Largura, LessonRenderer.Altura, LessonRenderer.PorSegundo, LessonSound.Taxa, placa);

        /// <param name="partitura">Com o cartão da partitura em cima.</param>
        public LessonVideo(string musica, IReadOnlyList<Instrumento> sons, string destino, bool partitura = true) { Destino = destino; Pronto = Task.Run(() => Criar(musica, sons, partitura)); }
        public void Cancelar() => _fim.Cancel();
        public bool Cancelado => _fim.IsCancellationRequested;
        /// <summary>O que está sendo criado agora (nulo: nenhum). É um de cada vez.</summary>
        public static LessonVideo Atual { get; set; }
        /// <summary>A extensão vai parar: nada de meio vídeo deixado na pasta da pessoa.</summary>
        public static void Encerrar() { if (Atual is not { } v) return; v.Cancelar(); try { v.Pronto.Wait(5000); } catch (AggregateException) { } }

        /// <summary>
        /// Lê a música e prepara os quadros dela, já com o que a pessoa mudou no editor: a prévia, o editor e o vídeo passam todos por aqui. As
        /// frases são para a pessoa.
        /// </summary>
        /// <param name="editor">A música volta como está no arquivo, e os quadros mostram também o tamanho original das notas mudadas.</param>
        public static (Musica Musica, LessonRenderer Quadros, Licao Licao) Ler(string arquivo, bool partitura, bool editor = false)
        {
            var e = new Escrita(); Musica m;
            try { m = MidiFile.Abrir(arquivo, e); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { throw new SemSom("A música não está mais no lugar."); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { Falha.Registrar(ex); throw new SemSom("Não deu para ler este arquivo .mid."); }
            var l = Licao.De(e, n => HandOverrides.Ler(arquivo, n)) ?? throw new SemSom("Esta música não tem notas de piano para mostrar.");
            return (editor ? m : l.Soar(m).NaVelocidade(l.Velocidade), new LessonRenderer(l, partitura, editor), l);
        }

        async Task Criar(string musica, IReadOnlyList<Instrumento> sons, bool partitura)
        {
            var fim = _fim.Token; var relogio = System.Diagnostics.Stopwatch.StartNew();
            var (m, r, l) = Ler(musica, partitura);
            using (r)
            using (var som = await LessonSound.Gerar(m, r.Zero / l.Velocidade, r.Quadros / (double)LessonRenderer.PorSegundo, sons, v => Volatile.Write(ref _quanto, v * DoSom), fim).ConfigureAwait(false))
            {
                NoSom = false; double doSom = relogio.Elapsed.TotalSeconds;
                string Parte() => Path.Combine(Path.GetDirectoryName(Destino), Path.GetFileNameWithoutExtension(Destino) + "." + Guid.NewGuid().ToString("N")[..6] + ".criando.mp4");
                string parte = Parte(); bool placa = true;
                try
                {
                    try { Escrever(r, som, parte, true, fim); }
                    catch (COMException ex)
                    {
                        // o driver da placa recusou: do começo, no processador
                        Shell.Log("vídeo: a placa não codificou (" + ex.Message + "); vai no processador"); som.Volta(); placa = false; Sumir(parte); parte = Parte();
                        Escrever(r, som, parte, false, fim);
                    }
                    File.Move(parte, Destino, true);
                    Shell.Log($"vídeo: {r.Quadros} quadros em {relogio.Elapsed.TotalSeconds:0.0} s ({doSom:0.0} s no som), {(placa ? "codificador do Windows" : "processador")}, {new FileInfo(Destino).Length >> 20} MB");
                }
                catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { Falha.Registrar(ex); throw new SemSom("Este Windows não tem o codificador de vídeo. Instale o Pacote de Recursos de Mídia, da Microsoft."); }
                catch (COMException ex) { Falha.Registrar(ex); throw new SemSom(ex.HResult == unchecked((int)0x80070070) ? "O disco encheu antes de o vídeo acabar." : "O Windows não conseguiu criar o vídeo."); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); throw new SemSom("Não deu para salvar neste lugar."); }
                finally { Sumir(parte); }
            }
        }

        static void Sumir(string arquivo)
        {
            for (int n = 0; ; n++)
                try { File.Delete(arquivo); return; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { if (n == 10) { Falha.Registrar(ex); return; } Thread.Sleep(100); }
        }

        /// <summary>Enquanto um punhado de quadros é gravado, o seguinte já está sendo desenhado.</summary>
        void Escrever(LessonRenderer r, LessonSound som, string arquivo, bool placa, CancellationToken fim)
        {
            // sobra processador para a pessoa continuar usando o PC
            int linhas = Math.Clamp(Environment.ProcessorCount / 2, 1, 6), n = linhas * 2;
            const int Bytes = LessonRenderer.Largura * LessonRenderer.Altura * 3 / 2, Um = LessonSound.Taxa / LessonRenderer.PorSegundo;
            byte[][] A = Lote(n), B = Lote(n); var telas = new ThreadLocal<uint[]>(() => new uint[LessonRenderer.Largura * LessonRenderer.Altura]);
            static byte[][] Lote(int n) { var l = new byte[n][]; for (int i = 0; i < n; i++) l[i] = new byte[Bytes]; return l; }
            void Desenhar(byte[][] l, int de) => Parallel.For(0, Math.Min(n, r.Quadros - de), new ParallelOptions { MaxDegreeOfParallelism = linhas, CancellationToken = fim }, i =>
            {
                var t = telas.Value; r.Desenhar(de + i, t);
                unsafe { fixed (byte* p = l[i]) LessonRenderer.ParaNv12(t, p); }
            });
            using (telas)
            using (var v = Abrir(arquivo, placa))
            {
                var pedaco = new short[Um * 2 * n]; Desenhar(A, 0);
                for (int q = 0; q < r.Quadros; q += n)
                {
                    int depois = q + n; var proximo = depois < r.Quadros ? Task.Run(() => Desenhar(B, depois)) : Task.CompletedTask;
                    try
                    {
                        int leu = som.Ler(pedaco); if (leu > 0) v.Som(pedaco.AsSpan(0, leu * 2));
                        for (int i = 0; i < n && q + i < r.Quadros; i++) { v.Quadro(A[i]); Volatile.Write(ref _quanto, DoSom + (1 - DoSom) * (q + i + 1) / r.Quadros); }
                    }
                    finally { try { proximo.Wait(); } catch (AggregateException) { } }
                    fim.ThrowIfCancellationRequested(); proximo.GetAwaiter().GetResult();
                    (A, B) = (B, A);
                }
                v.Fechar();
            }
        }
    }
}
