using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Utilo
{
    /// <summary>
    /// "Utilo.exe --ditado-motor": o processo que escuta. Fica fora do Utilo porque o modelo ocupa mais de 1 GB e uma falha nativa derrubaria
    /// tudo; quando ele fecha, a memória volta. Recebe o som pela entrada e devolve linhas pela saída:
    ///   entrada: [quantas amostras, int32][amostras float, 16 kHz mono]; zero amostras = acabou a fala, devolva o que falta
    ///   saída:   P pronto | V voz começou | T texto | F terminou o que faltava
    /// Só o processador: nenhuma placa de vídeo é usada.
    /// </summary>
    static class DitadoMotor
    {
        public const string Argumento = "--ditado-motor";
        public const int Taxa = 16000;
        const int Janela = 512;

        public static int Executar()
        {
            try
            {
                using var entrada = new BinaryReader(new BufferedStream(Console.OpenStandardInput(), 1 << 16));
                using var saida = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                // as DLLs ficam travadas e conferidas enquanto são carregadas: a pasta é da pessoa, qualquer programa dela grava ali
                using (var travas = DitadoModelo.Travar())
                {
                    if (travas == null) return 2;
                    DitadoModelo.Carregar();
                }
                using var escuta = new Escuta(DitadoModelo.Pasta);
                saida.WriteLine("P");
                Atender(entrada, saida, escuta);
                return 0;
            }
            catch (Exception ex) when (ex is EndOfStreamException or IOException) { return 0; }     // o Utilo fechou a ligação
            catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); return 1; }
        }

        static void Atender(BinaryReader entrada, TextWriter saida, Escuta escuta)
        {
            while (true)
            {
                int n = entrada.ReadInt32();
                if (n is < 0 or > Taxa * 10) return;
                if (n == 0) { escuta.Fim(t => saida.WriteLine("T" + t)); saida.WriteLine("F"); continue; }
                var som = new float[n];
                entrada.BaseStream.ReadExactly(MemoryMarshal.AsBytes(som.AsSpan()));
                escuta.Ouvir(som, () => saida.WriteLine("V"), t => saida.WriteLine("T" + t));
            }
        }

        /// <summary>O detector de voz corta a fala nas pausas, e cada trecho vira texto assim que fecha.</summary>
        internal sealed unsafe class Escuta : IDisposable
        {
            readonly IntPtr _voz, _fala;
            readonly float[] _resto = new float[Janela];
            int _tem;
            bool _falando;

            public Escuta(string pasta)
            {
                _fala = CriarFala(pasta);
                _voz = CriarVoz(pasta);
                if (_fala == IntPtr.Zero || _voz == IntPtr.Zero) throw new InvalidOperationException("ditado: o motor não abriu o modelo");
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

            public void Ouvir(ReadOnlySpan<float> som, Action voz, Action<string> texto)
            {
                while (som.Length > 0)
                {
                    int n = Math.Min(som.Length, Janela - _tem);
                    som[..n].CopyTo(_resto.AsSpan(_tem)); som = som[n..];
                    if ((_tem += n) < Janela) return;
                    _tem = 0;
                    fixed (float* p = _resto) SherpaOnnxVoiceActivityDetectorAcceptWaveform(_voz, p, Janela);
                    bool agora = SherpaOnnxVoiceActivityDetectorDetected(_voz) != 0;
                    if (agora && !_falando) voz();
                    _falando = agora;
                    Transcrever(texto);
                }
            }

            /// <summary>Acabou: transcreve a última frase, mesmo sem pausa depois dela, e fica pronto para o próximo ditado.</summary>
            public void Fim(Action<string> texto)
            {
                SherpaOnnxVoiceActivityDetectorFlush(_voz);
                Transcrever(texto);
                SherpaOnnxVoiceActivityDetectorReset(_voz);
                _tem = 0; _falando = false;
            }

            void Transcrever(Action<string> texto)
            {
                while (SherpaOnnxVoiceActivityDetectorEmpty(_voz) == 0)
                {
                    var s = (byte*)SherpaOnnxVoiceActivityDetectorFront(_voz);
                    string t;
                    try { t = Ler(*(float**)(s + 8), *(int*)(s + 16)); }
                    finally { SherpaOnnxDestroySpeechSegment(s); SherpaOnnxVoiceActivityDetectorPop(_voz); }
                    if (t.Length > 0) texto(t);
                }
            }

            internal string Ler(float* som, int n)
            {
                var f = SherpaOnnxCreateOfflineStream(_fala);
                try
                {
                    SherpaOnnxAcceptWaveformOffline(f, Taxa, som, n);
                    SherpaOnnxDecodeOfflineStream(_fala, f);
                    var r = SherpaOnnxGetOfflineStreamResult(f);
                    try { return r == null ? "" : (Marshal.PtrToStringUTF8(*(IntPtr*)r) ?? "").ReplaceLineEndings(" ").Trim(); }
                    finally { SherpaOnnxDestroyOfflineRecognizerResult(r); }
                }
                finally { SherpaOnnxDestroyOfflineStream(f); }
            }

            public void Dispose()
            {
                if (_voz != IntPtr.Zero) SherpaOnnxDestroyVoiceActivityDetector(_voz);
                if (_fala != IntPtr.Zero) SherpaOnnxDestroyOfflineRecognizer(_fala);
            }
        }

        /// <summary>Textos em UTF-8 que vivem só durante a chamada.</summary>
        sealed class Textos : IDisposable
        {
            readonly System.Collections.Generic.List<IntPtr> _p = new();
            public IntPtr De(string s) { var p = Marshal.StringToCoTaskMemUTF8(s); _p.Add(p); return p; }
            public void Dispose() { foreach (var p in _p) Marshal.FreeCoTaskMem(p); }
        }

        const string Dll = DitadoModelo.Biblioteca;
        [DllImport(Dll)] static extern unsafe IntPtr SherpaOnnxCreateOfflineRecognizer(byte* config);
        [DllImport(Dll)] static extern void SherpaOnnxDestroyOfflineRecognizer(IntPtr r);
        [DllImport(Dll)] static extern IntPtr SherpaOnnxCreateOfflineStream(IntPtr r);
        [DllImport(Dll)] static extern void SherpaOnnxDestroyOfflineStream(IntPtr s);
        [DllImport(Dll)] static extern unsafe void SherpaOnnxAcceptWaveformOffline(IntPtr s, int taxa, float* som, int n);
        [DllImport(Dll)] static extern void SherpaOnnxDecodeOfflineStream(IntPtr r, IntPtr s);
        [DllImport(Dll)] static extern unsafe byte* SherpaOnnxGetOfflineStreamResult(IntPtr s);
        [DllImport(Dll)] static extern unsafe void SherpaOnnxDestroyOfflineRecognizerResult(byte* r);
        [DllImport(Dll)] static extern unsafe IntPtr SherpaOnnxCreateVoiceActivityDetector(byte* config, float segundos);
        [DllImport(Dll)] static extern void SherpaOnnxDestroyVoiceActivityDetector(IntPtr v);
        [DllImport(Dll)] static extern unsafe void SherpaOnnxVoiceActivityDetectorAcceptWaveform(IntPtr v, float* som, int n);
        [DllImport(Dll)] static extern int SherpaOnnxVoiceActivityDetectorEmpty(IntPtr v);
        [DllImport(Dll)] static extern int SherpaOnnxVoiceActivityDetectorDetected(IntPtr v);
        [DllImport(Dll)] static extern void SherpaOnnxVoiceActivityDetectorPop(IntPtr v);
        [DllImport(Dll)] static extern IntPtr SherpaOnnxVoiceActivityDetectorFront(IntPtr v);
        [DllImport(Dll)] static extern void SherpaOnnxVoiceActivityDetectorReset(IntPtr v);
        [DllImport(Dll)] static extern void SherpaOnnxVoiceActivityDetectorFlush(IntPtr v);
        [DllImport(Dll)] static extern unsafe void SherpaOnnxDestroySpeechSegment(byte* s);
    }
}
