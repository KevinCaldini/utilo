using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Utilo.Addons.Ditado
{
    /// <summary>
    /// Utilo.Ditado.Motor.exe: o processo que escuta. Fica fora do Utilo porque o modelo ocupa mais de 1 GB e uma falha nativa derrubaria
    /// tudo; quando ele fecha, a memória volta. Recebe o som pela entrada e devolve linhas pela saída:
    ///   entrada: [quantas amostras, int32][amostras float, 16 kHz mono]; zero amostras = acabou a fala, devolva o que falta
    ///   saída:   V a voz começou | S silêncio | T começo de uma frase | C mais um pedaço dela | F terminou o que faltava | L para o registro
    /// Só o processador: nenhuma placa de vídeo é usada.
    /// </summary>
    static class DitadoMotor
    {
        const int Taxa = DitadoModelo.Taxa, Janela = 512;

        static int Main()
        {
            using var saida = TextWriter.Synchronized(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" });
            try
            {
                using var entrada = new BinaryReader(new BufferedStream(Console.OpenStandardInput(), 1 << 16));
                // as DLLs ficam travadas e conferidas enquanto são carregadas: a pasta é da pessoa, qualquer programa dela grava ali
                using (var travas = DitadoModelo.Travar())
                {
                    if (travas == null) return 2;
                    DitadoModelo.Carregar();
                }
                var escuta = new Escuta(DitadoModelo.Pasta, saida);
                // sem esperar a outra linha: o processo acaba aqui, e o Windows recolhe tudo
                while (true)
                {
                    int n = entrada.ReadInt32();
                    if (n is < 0 or > Taxa * 10) return 0;
                    if (n == 0) { escuta.Fim(); continue; }
                    var som = new float[n];
                    entrada.BaseStream.ReadExactly(MemoryMarshal.AsBytes(som.AsSpan()));
                    escuta.Ouvir(som);
                }
            }
            catch (Exception ex) when (ex is EndOfStreamException or IOException) { return 0; }     // o Utilo fechou a ligação
            catch (Exception ex) { saida.WriteLine("L" + ex.ToString().ReplaceLineEndings(" / ")); return 1; }
        }

        /// <summary>
        /// Duas linhas. Uma recebe o som e passa pelo detector de voz, que corta a fala nas pausas. A outra transcreve: enquanto a pessoa fala, lê de novo
        /// o que já foi dito da frase e solta as palavras que saíram iguais em duas leituras seguidas; na pausa, lê a frase inteira e solta o resto.
        /// Palavra que já saiu está na caixa da pessoa e não volta atrás.
        /// </summary>
        internal sealed unsafe class Escuta
        {
            const int Antes = Taxa / 2;          // a voz é percebida um pouco depois de começar
            readonly IntPtr _voz;
            readonly TextWriter _diz;
            readonly float[] _resto = new float[Janela];
            readonly object _tranca = new();
            readonly Queue<float[]> _frases = new();     // fechadas pela pausa, à espera; nulo: a pessoa parou de ditar
            readonly List<float> _agora = new();         // a frase que está sendo dita (calada: o último meio segundo)
            int _tem;
            bool _falando;

            public Escuta(string pasta, TextWriter diz)
            {
                _diz = diz;
                _voz = CriarVoz(pasta);
                if (_voz == IntPtr.Zero) throw new InvalidOperationException("o detector de voz não abriu");
                // o modelo demora alguns segundos para abrir; a voz já é percebida antes disso, e nada do que foi dito se perde
                new Thread(() =>
                {
                    try { Transcrever(pasta); }
                    catch (Exception ex) { _diz.WriteLine("L" + ex.ToString().ReplaceLineEndings(" / ")); Environment.Exit(1); }
                }) { IsBackground = true, Name = "Transcrever" }.Start();
            }

            // As duas configurações da sherpa-onnx têm dezenas de campos de outros modelos, todos zero aqui (zero = o padrão dela). Os lugares são
            // os de c-api.h da versão fixa em DitadoModelo, tirados com offsetof: trocou a versão da biblioteca, confira todos de novo.
            static IntPtr CriarFala(string pasta)
            {
                byte* c = stackalloc byte[640]; new Span<byte>(c, 640).Clear();
                using var t = new Textos();
                *(int*)(c + 0) = Taxa; *(int*)(c + 4) = 80;
                *(IntPtr*)(c + 8) = t.De(Path.Combine(pasta, DitadoModelo.Codificador));
                *(IntPtr*)(c + 16) = t.De(Path.Combine(pasta, DitadoModelo.Decodificador));
                *(IntPtr*)(c + 24) = t.De(Path.Combine(pasta, DitadoModelo.Juntador));
                *(IntPtr*)(c + 104) = t.De(Path.Combine(pasta, DitadoModelo.Simbolos));
                *(int*)(c + 112) = Math.Clamp(Environment.ProcessorCount / 2, 2, 6);
                *(IntPtr*)(c + 120) = t.De("cpu"); *(IntPtr*)(c + 128) = t.De("nemo_transducer");
                *(IntPtr*)(c + 544) = t.De("greedy_search");
                return SherpaOnnxCreateOfflineRecognizer(c);
            }

            static IntPtr CriarVoz(string pasta)
            {
                byte* c = stackalloc byte[88]; new Span<byte>(c, 88).Clear();
                using var t = new Textos();
                *(IntPtr*)(c + 0) = t.De(Path.Combine(pasta, DitadoModelo.Voz));
                *(float*)(c + 8) = 0.5f;      // certeza de que é voz
                *(float*)(c + 12) = 0.7f;     // pausa que fecha um trecho, em segundos
                *(float*)(c + 16) = 0.25f;    // menos que isto é um estalo, não fala
                *(int*)(c + 20) = Janela;
                *(float*)(c + 24) = 20f;      // fala sem nenhuma pausa: o trecho fecha aqui, senão o texto demoraria demais
                *(int*)(c + 32) = Taxa; *(int*)(c + 36) = 1;
                *(IntPtr*)(c + 40) = t.De("cpu");
                return SherpaOnnxCreateVoiceActivityDetector(c, 60);
            }

            public void Ouvir(ReadOnlySpan<float> som)
            {
                while (som.Length > 0)
                {
                    int n = Math.Min(som.Length, Janela - _tem);
                    som[..n].CopyTo(_resto.AsSpan(_tem)); som = som[n..];
                    if ((_tem += n) < Janela) return;
                    _tem = 0;
                    fixed (float* p = _resto) SherpaOnnxVoiceActivityDetectorAcceptWaveform(_voz, p, Janela);
                    bool falando = SherpaOnnxVoiceActivityDetectorDetected(_voz) != 0;
                    lock (_tranca)
                    {
                        _agora.AddRange(_resto);
                        Fechadas();
                        if (!falando && _agora.Count > Antes) _agora.RemoveRange(0, _agora.Count - Antes);
                        if (falando != _falando) _diz.WriteLine(falando ? "V" : "S");
                        _falando = falando;
                        Monitor.Pulse(_tranca);
                    }
                }
            }

            /// <summary>Acabou: a última frase vale mesmo sem pausa depois dela, e fica tudo pronto para o próximo ditado.</summary>
            public void Fim()
            {
                lock (_tranca)
                {
                    SherpaOnnxVoiceActivityDetectorFlush(_voz);
                    Fechadas();
                    SherpaOnnxVoiceActivityDetectorReset(_voz);
                    _agora.Clear(); _tem = 0; _falando = false;
                    _frases.Enqueue(null);
                    Monitor.Pulse(_tranca);
                }
            }

            void Fechadas()
            {
                while (SherpaOnnxVoiceActivityDetectorEmpty(_voz) == 0)
                {
                    SherpaOnnxVoiceActivityDetectorPop(_voz);
                    // o corte dele vem rente à voz e comia a primeira palavra: vale o nosso, com o meio segundo de antes
                    if (_agora.Count > 0) _frases.Enqueue(_agora.ToArray());
                    _agora.Clear();
                }
            }

            void Transcrever(string pasta)
            {
                var fala = CriarFala(pasta);
                if (fala == IntPtr.Zero) throw new InvalidOperationException("o modelo não abriu");
                var frase = new Frase();
                int lidas = 0; double custo = 0;      // quanto da frase a última leitura já tinha; quantos segundos ela levou
                while (true)
                {
                    float[] som; bool inteira;
                    lock (_tranca)
                        while (true)
                        {
                            if (inteira = _frases.TryDequeue(out som)) break;
                            // num PC lento as leituras se espaçam sozinhas: o processador passa no máximo metade do tempo nelas
                            if (_falando && _agora.Count - lidas >= Taxa * Math.Max(0.6, custo * 2)) { som = _agora.ToArray(); lidas = som.Length; break; }
                            Monitor.Wait(_tranca);
                        }
                    if (inteira && som == null) { _diz.WriteLine("F"); continue; }
                    var antes = Environment.TickCount64;
                    var texto = Ler(fala, som);
                    custo = (Environment.TickCount64 - antes) / 1000.0;
                    bool comeco = frase.Nova;
                    if (frase.Ler(texto, inteira) is { Length: > 0 } novo) _diz.WriteLine((comeco ? "T" : "C") + novo);
                    if (inteira) { frase = new Frase(); lidas = 0; }
                }
            }

            static string Ler(IntPtr fala, float[] som)
            {
                var f = SherpaOnnxCreateOfflineStream(fala);
                try
                {
                    fixed (float* p = som) SherpaOnnxAcceptWaveformOffline(f, Taxa, p, som.Length);
                    SherpaOnnxDecodeOfflineStream(fala, f);
                    var r = SherpaOnnxGetOfflineStreamResult(f);
                    try { return r == null ? "" : Marshal.PtrToStringUTF8(*(IntPtr*)r) ?? ""; }
                    finally { SherpaOnnxDestroyOfflineRecognizerResult(r); }
                }
                finally { SherpaOnnxDestroyOfflineStream(f); }
            }
        }

        /// <summary>Textos em UTF-8 que vivem só durante a chamada.</summary>
        sealed class Textos : IDisposable
        {
            readonly List<IntPtr> _p = new();
            public IntPtr De(string s) { var p = Marshal.StringToCoTaskMemUTF8(s); _p.Add(p); return p; }
            public void Dispose() { foreach (var p in _p) Marshal.FreeCoTaskMem(p); }
        }

        const string Dll = DitadoModelo.Biblioteca;
        [DllImport(Dll)] static extern unsafe IntPtr SherpaOnnxCreateOfflineRecognizer(byte* config);
        [DllImport(Dll)] static extern IntPtr SherpaOnnxCreateOfflineStream(IntPtr r);
        [DllImport(Dll)] static extern void SherpaOnnxDestroyOfflineStream(IntPtr s);
        [DllImport(Dll)] static extern unsafe void SherpaOnnxAcceptWaveformOffline(IntPtr s, int taxa, float* som, int n);
        [DllImport(Dll)] static extern void SherpaOnnxDecodeOfflineStream(IntPtr r, IntPtr s);
        [DllImport(Dll)] static extern unsafe byte* SherpaOnnxGetOfflineStreamResult(IntPtr s);
        [DllImport(Dll)] static extern unsafe void SherpaOnnxDestroyOfflineRecognizerResult(byte* r);
        [DllImport(Dll)] static extern unsafe IntPtr SherpaOnnxCreateVoiceActivityDetector(byte* config, float segundos);
        [DllImport(Dll)] static extern unsafe void SherpaOnnxVoiceActivityDetectorAcceptWaveform(IntPtr v, float* som, int n);
        [DllImport(Dll)] static extern int SherpaOnnxVoiceActivityDetectorEmpty(IntPtr v);
        [DllImport(Dll)] static extern int SherpaOnnxVoiceActivityDetectorDetected(IntPtr v);
        [DllImport(Dll)] static extern void SherpaOnnxVoiceActivityDetectorPop(IntPtr v);
        [DllImport(Dll)] static extern void SherpaOnnxVoiceActivityDetectorReset(IntPtr v);
        [DllImport(Dll)] static extern void SherpaOnnxVoiceActivityDetectorFlush(IntPtr v);
    }
}
