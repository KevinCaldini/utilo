using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace Utilo.Addons.Synth
{
    /// <summary>Uma gravação guardada: o som inteiro em WAV e, ao lado, as teclas em MIDI.</summary>
    sealed record Gravacao(string Wav, DateTime Quando, double Segundos)
    {
        public string Mid => Path.ChangeExtension(Wav, ".mid");
        /// <summary>Lido na linha de fundo, junto com o arquivo de som.</summary>
        public bool TemMid { get; } = File.Exists(Path.ChangeExtension(Wav, ".mid"));
        public string Nome => Path.GetFileNameWithoutExtension(Wav);
    }

    /// <summary>
    /// Uma gravação em andamento. A linha do áudio só deixa o som e as teclas em dois anéis; outra, comum, os leva ao disco. O que aguenta
    /// de disco parado são uns 10 s.
    /// </summary>
    sealed class Gravador
    {
        // o WAV comum guarda no máximo 4 GB: para com folga (~5 h 30) e o arquivo fica inteiro
        const long Maximo = 3_800_000_000;
        readonly Anel<float> _som = new(20);
        readonly Anel<Tecla> _teclas = new(14);
        readonly float[] _junto = new float[2048];
        readonly List<Tecla> _guardadas = new(4096);
        readonly Thread _disco;
        long _quadros, _ultima;
        volatile bool _fim, _cheio; volatile string _erro;

        public int Taxa { get; }
        public string Arquivo { get; }
        public double Segundos => (double)Volatile.Read(ref _quadros) / Taxa;
        /// <summary>Por que não dá para continuar (nulo: tudo bem).</summary>
        public string Problema => _erro != null ? "Não deu para escrever no disco, e a gravação parou." : _cheio ? "A gravação chegou ao tamanho máximo e foi guardada." : null;

        public Gravador(string arquivo, int taxa)
        {
            Arquivo = arquivo; Taxa = taxa;
            _disco = new Thread(Gravar) { IsBackground = true, Name = "Utilo Synth gravação" };
            _disco.Start();
        }

        // ---------------- linha do áudio ----------------

        /// <param name="desvio">Quantos quadros depois do começo do próximo bloco. A ordem em que chegaram nunca muda.</param>
        public void Tecla(uint m, int desvio) { _ultima = Math.Max(_ultima, _quadros + desvio); _teclas.Escrever([new Tecla(_ultima, m)]); }

        public void Som(float[] e, float[] d, int n)
        {
            for (int i = 0; i < n; i++) { _junto[i * 2] = e[i]; _junto[i * 2 + 1] = d[i]; }
            if (!_cheio && _erro == null && _som.Escrever(_junto.AsSpan(0, n * 2))) Volatile.Write(ref _quadros, _quadros + n);
        }

        // ---------------- linha do disco ----------------

        void Gravar()
        {
            var f = new float[8192]; var s = new short[f.Length]; var t = new Tecla[256];
            long marca = Environment.TickCount64;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Arquivo));
                using var w = new WaveFileWriter(Arquivo, new WaveFormat(Taxa, 16, 2));
                while (true)
                {
                    bool fim = _fim;
                    int k; while ((k = _teclas.Ler(t)) > 0) _guardadas.AddRange(t.AsSpan(0, k));
                    int n = _som.Ler(f);
                    if (n == 0)
                    {
                        if (fim) break;
                        Thread.Sleep(20);
                        // atualiza o cabeçalho de tempos em tempos: se o computador desligar, a gravação continua abrindo
                        if (Environment.TickCount64 - marca > 5000) { marca = Environment.TickCount64; w.Flush(); }
                        continue;
                    }
                    for (int i = 0; i < n; i++) s[i] = (short)Math.Clamp(MathF.Round(f[i] * 32767f), -32768, 32767);
                    var b = MemoryMarshal.AsBytes(s.AsSpan(0, n));
                    w.Write(b);
                    if (w.Length > Maximo) { _cheio = true; break; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _erro = ex.Message; Falha.Registrar(ex); }
        }

        /// <summary>Quem para com o pedal apertado corta o som no meio: os últimos 60 ms somem numa rampa, e o fim não estala.</summary>
        void Apagar()
        {
            using var f = new FileStream(Arquivo, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            int n = (int)Math.Min(Taxa * 6L / 100, Volatile.Read(ref _quadros)) * 4;
            if (n <= 0 || f.Length < 44 + n) return;
            var b = new byte[n];
            f.Position = f.Length - n; f.ReadExactly(b);
            var s = MemoryMarshal.Cast<byte, short>(b.AsSpan());
            for (int i = 0; i < s.Length; i++) s[i] = (short)(s[i] * (1 - (i / 2 + 1f) / (s.Length / 2)));
            f.Position = f.Length - n; f.Write(b);
        }

        /// <summary>Fecha os arquivos (linha de fundo). Nulo: não sobrou nada que preste.</summary>
        public Gravacao Fechar()
        {
            _fim = true;
            _disco.Join(8000);
            var t = new Tecla[256]; int k; while ((k = _teclas.Ler(t)) > 0) _guardadas.AddRange(t.AsSpan(0, k));
            try
            {
                if (!File.Exists(Arquivo)) return null;
                Apagar();
                if (_guardadas.Any(x => Mensagem.Aperta(x.Msg))) MidiFile.Gravar(Path.ChangeExtension(Arquivo, ".mid"), _guardadas, Taxa, _quadros);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
            return new Gravacao(Arquivo, DateTime.Now, Segundos);
        }
    }

    /// <summary>As gravações guardadas: onde ficam, a lista, exportar e apagar. Tudo aqui roda fora da linha da interface.</summary>
    static class MidiRecorderService
    {
        public sealed class SemMp3 : Exception { public SemMp3(Exception e) : base("O Windows não tem o conversor de MP3 neste PC. Salve em WAV.", e) { } }

        public static string Pasta => Path.Combine(SynthSettings.Local, "Gravacoes");

        public static Gravador Comecar(int taxa)
        {
            string nome = "Gravação " + DateTime.Now.ToString("dd-MM-yyyy HH'h'mm'min'ss"), arquivo = Path.Combine(Pasta, nome + ".wav");
            for (int i = 2; File.Exists(arquivo); i++) arquivo = Path.Combine(Pasta, $"{nome} ({i}).wav");
            return new Gravador(arquivo, taxa);
        }

        /// <summary>Da mais nova à mais antiga.</summary>
        public static List<Gravacao> Listar()
        {
            var r = new List<Gravacao>();
            try
            {
                var d = new DirectoryInfo(Pasta);
                if (!d.Exists) return r;
                foreach (var f in d.GetFiles("*.wav").OrderByDescending(f => f.LastWriteTimeUtc))
                    try { using var w = new WaveFileReader(f.FullName); if (w.Length > 0) r.Add(new Gravacao(f.FullName, f.LastWriteTime, w.TotalTime.TotalSeconds)); }
                    catch (Exception ex) when (ex is IOException or FormatException or UnauthorizedAccessException or InvalidDataException) { /* ainda sendo gravada, ou pela metade: não entra na lista */ }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
            return r;
        }

        /// <summary>Grava uma cópia onde a pessoa pediu, em "wav", "mp3" ou "mid". O arquivo só ganha o nome final depois de inteiro.</summary>
        public static void Exportar(Gravacao g, string destino)
        {
            var tipo = Path.GetExtension(destino).ToLowerInvariant();
            var obra = Path.Combine(Path.GetDirectoryName(destino), ".utilo-" + Guid.NewGuid().ToString("N")[..8] + tipo);
            try
            {
                if (tipo == ".mp3")
                    try { using var r = new WaveFileReader(g.Wav); MediaFoundationEncoder.EncodeToMp3(r, obra, 320000); }
                    catch (Exception ex) when (ex is COMException or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException) { throw new SemMp3(ex); }
                else File.Copy(tipo == ".mid" ? g.Mid : g.Wav, obra);
                File.Move(obra, destino, true);
            }
            finally { if (File.Exists(obra)) File.Delete(obra); }
        }

        /// <summary>Para a Lixeira, sem perguntar: dá para desfazer lá.</summary>
        public static void Apagar(Gravacao g)
        {
            var op = new SHFILEOPSTRUCT { wFunc = 3, pFrom = g.Wav + "\0" + (g.TemMid ? g.Mid + "\0" : "") + "\0", fFlags = 0x40 | 0x10 | 0x400 | 0x4 };
            int r = SHFileOperationW(ref op);
            if (r != 0) Shell.Log("gravações: apagar devolveu " + r);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd; public uint wFunc; public string pFrom, pTo; public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref SHFILEOPSTRUCT op);
    }
}
