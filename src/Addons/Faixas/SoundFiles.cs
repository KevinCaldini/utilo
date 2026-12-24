using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;
using NAudio.Wave;

namespace Utilo.Addons.Faixas
{
    /// <summary>Tudo no Utilo Faixas anda em quadros estéreo a 48000 Hz: 1 ms são exatamente 48 quadros.</summary>
    static class Som
    {
        public const int Taxa = 48000, QuadrosPorMs = Taxa / 1000;
        public static readonly string[] Extensoes = { ".mp3", ".wav", ".flac", ".ogg", ".m4a" };
        /// <summary>Só áudio: recipientes de vídeo (.mkv, .mp4...) não entram.</summary>
        public static bool Aceita(string arquivo) => arquivo != null && Extensoes.Contains(Path.GetExtension(arquivo), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Um arquivo de amostras aberto direto na memória: o Windows traz e devolve as páginas, e nada fica preso no programa.</summary>
    abstract unsafe class Mapa : IDisposable
    {
        readonly MemoryMappedFile _m;
        readonly MemoryMappedViewAccessor _v;
        protected readonly byte* P;
        int _solto;

        protected Mapa(string arquivo, long bytes, bool novo)
        {
            _m = novo
                ? MemoryMappedFile.CreateFromFile(arquivo, FileMode.Create, null, Math.Max(1, bytes), MemoryMappedFileAccess.ReadWrite)
                : MemoryMappedFile.CreateFromFile(File.Open(arquivo, FileMode.Open, FileAccess.Read, FileShare.Read), null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, false);
            try
            {
                _v = _m.CreateViewAccessor(0, 0, novo ? MemoryMappedFileAccess.ReadWrite : MemoryMappedFileAccess.Read);
                byte* p = null;
                _v.SafeMemoryMappedViewHandle.AcquirePointer(ref p);
                P = p + _v.PointerOffset;
            }
            catch { _v?.Dispose(); _m.Dispose(); throw; }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _solto, 1) != 0) return;
            _v.SafeMemoryMappedViewHandle.ReleasePointer();
            _v.Dispose(); _m.Dispose();
        }
    }

    /// <summary>Amostras em ponto flutuante, estéreo intercalado: o rascunho da separação.</summary>
    sealed unsafe class Rascunho : Mapa
    {
        public readonly long Quadros;
        public readonly int Taxa;
        public float* Dados => (float*)P;
        public Rascunho(string arquivo, long quadros, int taxa, bool novo) : base(arquivo, quadros * 8, novo) { Quadros = quadros; Taxa = taxa; }
    }

    /// <summary>
    /// Uma faixa separada, guardada no cache em 16 bits. A escala deixa 3,5 dB de folga: uma faixa sozinha pode passar de 1,0, e a soma
    /// delas precisa voltar a ser a música original.
    /// </summary>
    sealed unsafe class Gravada : Mapa
    {
        public const float Escala = 1.5f / 32767f;
        public readonly long Quadros;
        public short* Dados => (short*)P;
        public Gravada(string arquivo) : base(arquivo, 0, false) => Quadros = new FileInfo(arquivo).Length / 4;

        /// <summary>Lê tudo uma vez, fora da linha de som, para o disco não ser preciso no meio da música.</summary>
        public void Aquecer(CancellationToken fim)
        {
            long n = Quadros * 4; byte x = 0;
            for (long i = 0; i < n; i += 4096) { x ^= P[i]; if ((i & 0xFFFFFF) == 0 && fim.IsCancellationRequested) return; }
            GC.KeepAlive(x);
        }
    }

    /// <summary>Lê mp3, wav, flac, ogg e m4a inteiros para um <see cref="Rascunho"/> estéreo, na taxa do próprio arquivo.</summary>
    static class Decodificador
    {
        public sealed class SemSuporte : Exception { public SemSuporte(string m, Exception e = null) : base(m, e) { } }
        /// <summary>Acima disso a separação levaria horas e dezenas de GB.</summary>
        public const int MaiorDuracao = 90 * 60;

        public static unsafe Rascunho Ler(string arquivo, string destino, Action<double> andamento, CancellationToken fim)
        {
            using var fonte = Abrir(arquivo, out var s, out double duracao);
            int taxa = s.WaveFormat.SampleRate, canais = s.WaveFormat.Channels;
            if (duracao > MaiorDuracao) throw new SemSuporte("O arquivo tem mais de 90 minutos. Use uma música menor.");
            long quadros = 0;
            using (var f = new FileStream(destino, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            {
                var b = new float[canais * 16384]; var d = new float[16384 * 2];
                int resto = 0, n;
                while ((n = s.Read(b.AsSpan(resto))) > 0)
                {
                    fim.ThrowIfCancellationRequested();
                    n += resto;
                    int q = n / canais;
                    for (int i = 0; i < q; i++)
                    {
                        float e = b[i * canais], r = canais > 1 ? b[i * canais + 1] : e;
                        if (canais >= 6)
                        {
                            // 5.1: o centro (as vozes) e os traseiros também entram, senão somem
                            float c = b[i * canais + 2] * 0.7071f;
                            e = (e + c + b[i * canais + 4] * 0.7071f) * 0.6f; r = (r + c + b[i * canais + 5] * 0.7071f) * 0.6f;
                        }
                        d[i * 2] = float.IsFinite(e) ? e : 0; d[i * 2 + 1] = float.IsFinite(r) ? r : 0;
                    }
                    f.Write(MemoryMarshal.AsBytes(d.AsSpan(0, q * 2)));
                    quadros += q;
                    if (quadros > (long)MaiorDuracao * taxa) throw new SemSuporte("O arquivo tem mais de 90 minutos. Use uma música menor.");
                    resto = n - q * canais;
                    if (resto > 0) Array.Copy(b, q * canais, b, 0, resto);
                    if (duracao > 0) andamento(Math.Min(1, quadros / (duracao * taxa)));
                }
            }
            if (quadros < taxa / 10) throw new SemSuporte("Não há som neste arquivo.");
            return new Rascunho(destino, quadros, taxa, false);
        }

        static IDisposable Abrir(string arquivo, out ISampleProvider s, out double duracao)
        {
            var ext = Path.GetExtension(arquivo).ToLowerInvariant();
            try
            {
                if (ext == ".ogg")
                {
                    var v = new NVorbis.VorbisReader(arquivo);
                    s = new Vorbis(v); duracao = v.TotalTime.TotalSeconds;
                    return v;
                }
                if (ext == ".wav")
                    try
                    {
                        // direto, sem o Media Foundation: funciona também nas edições N do Windows
                        var w = new WaveFileReader(arquivo);
                        try { s = w.ToSampleProvider(); duracao = w.TotalTime.TotalSeconds; return w; }
                        catch { w.Dispose(); throw; }
                    }
                    catch (Exception ex) when (ex is ArgumentException or FormatException or InvalidOperationException or NotSupportedException) { /* wav comprimido: o Windows sabe ler */ }
                var m = new MediaFoundationReader(arquivo, new MediaFoundationReader.MediaFoundationReaderSettings { RequestFloatOutput = true, SingleReaderObject = true, RepositionInRead = false });
                s = m.ToSampleProvider(); duracao = m.TotalTime.TotalSeconds;
                return m;
            }
            catch (Exception ex) when (ex is COMException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or EndOfStreamException)
            { throw new SemSuporte("O Windows não conseguiu ler este arquivo de áudio.", ex); }
        }

        sealed class Vorbis : ISampleProvider
        {
            readonly NVorbis.VorbisReader _v;
            public Vorbis(NVorbis.VorbisReader v) { _v = v; WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(v.SampleRate, v.Channels); }
            public WaveFormat WaveFormat { get; }
            public int Read(Span<float> b) => _v.ReadSamples(b);
        }
    }

    /// <summary>
    /// Troca de taxa com filtro longo (sinc com janela de Kaiser), que lê de qualquer ponto: cada bloco sai igual, não importa a ordem
    /// em que é pedido.
    /// </summary>
    sealed unsafe class Reamostrador
    {
        readonly Rascunho _r;
        readonly int _l, _m, _meio, _toques;
        readonly float[] _h;      // por fase, cada coeficiente repetido (esquerda e direita)
        public readonly long Quadros;

        public Reamostrador(Rascunho r, int taxa)
        {
            _r = r;
            int g = (int)BigInteger.GreatestCommonDivisor(r.Taxa, taxa);
            _l = taxa / g; _m = r.Taxa / g;
            Quadros = (r.Quadros * _l + _m - 1) / _m;
            if (_l == _m) return;
            double corte = Math.Min(1, (double)taxa / r.Taxa) * 0.965;
            _meio = (int)Math.Ceiling(36 / Math.Min(1, (double)taxa / r.Taxa));
            _toques = _meio * 2;
            _h = new float[_l * _toques * 2];
            for (int f = 0; f < _l; f++)
            {
                double soma = 0; var c = new double[_toques];
                for (int k = 0; k < _toques; k++)
                {
                    double x = k - _meio + 1 - (double)f / _l, u = x / _meio;
                    c[k] = (x == 0 ? 1 : Math.Sin(Math.PI * corte * x) / (Math.PI * corte * x)) * (Math.Abs(u) >= 1 ? 0 : Bessel(9.5 * Math.Sqrt(1 - u * u)));
                    soma += c[k];
                }
                for (int k = 0; k < _toques; k++) _h[(f * _toques + k) * 2] = _h[(f * _toques + k) * 2 + 1] = (float)(c[k] / soma);
            }
        }

        static double Bessel(double x) { double s = 1, t = 1; for (int k = 1; k < 40; k++) { t *= x / (2 * k) * (x / (2 * k)); s += t; } return s; }

        /// <summary>Quadros [inicio, inicio + n) na taxa nova; fora do arquivo, silêncio.</summary>
        public void Ler(long inicio, float* d, int n)
        {
            long fimR = _r.Quadros; float* s = _r.Dados;
            if (_l == _m)
            {
                for (int i = 0; i < n; i++) { long q = inicio + i; bool ha = q >= 0 && q < fimR; d[i * 2] = ha ? s[q * 2] : 0; d[i * 2 + 1] = ha ? s[q * 2 + 1] : 0; }
                return;
            }
            var borda = new float[_toques * 2];
            fixed (float* h0 = _h, b0 = borda)
                for (int i = 0; i < n; i++)
                {
                    long t = (inicio + i) * _m, q = Math.DivRem(t, _l, out long f);
                    if (f < 0) { f += _l; q--; }
                    float* h = h0 + f * _toques * 2;
                    long de = q - _meio + 1;
                    float* x = s + de * 2;
                    if (de < 0 || de + _toques > fimR)
                    {
                        for (int k = 0; k < _toques; k++) { long w = de + k; bool ha = w >= 0 && w < fimR; b0[k * 2] = ha ? s[w * 2] : 0; b0[k * 2 + 1] = ha ? s[w * 2 + 1] : 0; }
                        x = b0;
                    }
                    var a = Vector128<float>.Zero; int j = 0, tot = _toques * 2;
                    for (; j + 4 <= tot; j += 4) a += Vector128.Load(h + j) * Vector128.Load(x + j);
                    float e = a[0] + a[2], r = a[1] + a[3];
                    for (; j < tot; j += 2) { e += h[j] * x[j]; r += h[j + 1] * x[j + 1]; }
                    d[i * 2] = e; d[i * 2 + 1] = r;
                }
        }
    }
}
